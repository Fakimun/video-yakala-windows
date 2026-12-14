using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// Sade oynatıcı penceresi: yalnızca bir video öğesi, reklam ve site betiği yok.
/// Video isteklerine, sitenin oynatıcısının gönderdiği Referer ve çerez eklenir.
class PlayerForm : Form
{
    const string PlayerHost = "oynatici.yerel";
    const string PlayerUrl = "http://" + PlayerHost + "/";

    public class PlayRequest
    {
        public MediaItem Item;
        public string Title, Site, PageUrl, Cookie, HistoryId, Quality;
        public double StartAt;
        public bool FullScreen, Favorite;
        public List<SubtitleSource> Subs = new List<SubtitleSource>();
    }

    /// Oynatma durumu: kayıt kimliği, konum, süre (bilinmiyorsa -1), kalite etiketi (ör. 1080p), oynuyor mu
    public event Action<string, double, double, string, bool> Progress;
    /// Videodan kapak karesi alındı: kayıt kimliği, dosya adı
    public event Action<string, string> FrameSaved;
    /// Kullanıcı oynatıcıdan "Sayfayı aç" dedi
    public event Action<string> OpenPageRequested;
    /// Pencere kapandı
    public event Action<string> Stopped;
    /// Oynatıcıdan "Raporu kopyala" istendi
    public event Action ReportRequested;
    /// Oynatıcıdaki kalp: sayfa adresi, başlık
    public event Action<string, string> FavoriteRequested;
    string pageUrl, pageTitle;

    public void SetFavorite(bool on)
    {
        try { if (web.CoreWebView2 != null) web.CoreWebView2.ExecuteScriptAsync("setFav(" + (on ? "true" : "false") + ")"); } catch { }
    }

    readonly CoreWebView2Environment env;
    readonly WebView2 web;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    Task ready;
    string referer, mediaHost, cookie, pendingJs, historyId, lastQuality;
    MediaItem item;
    List<SubtitleSource> subs = new List<SubtitleSource>();
    readonly Dictionary<string, Task<string>> subCache = new Dictionary<string, Task<string>>();
    DateTime lastCapture = DateTime.MinValue;
    bool capturing;
    FormWindowState prevState;
    FormBorderStyle prevBorder;

    public string HistoryId { get { return historyId; } }
    public string CurrentQuality { get { return lastQuality; } }

    public PlayerForm(CoreWebView2Environment env)
    {
        this.env = env;
        Text = "Video Yakala — Oynatıcı";
        try { Icon = new Icon(new MemoryStream(Program.Res("app.ico"))); } catch { }
        BackColor = Color.Black;
        Size = new Size(Program.S(1280), Program.S(760));
        StartPosition = FormStartPosition.CenterScreen;
        MainForm.FitToScreen(this);
        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
        Controls.Add(web);
        ready = InitAsync();
        FormClosed += delegate
        {
            if (Stopped != null) Stopped(historyId);
            try { web.Dispose(); } catch { }
        };
    }

    async Task InitAsync()
    {
        await web.EnsureCoreWebView2Async(env);
        CoreWebView2 c = web.CoreWebView2;
        c.Settings.IsStatusBarEnabled = false;
        c.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("VIDEOYAKALA_TARAYICI_ARG") != null;
        c.Settings.AreDefaultContextMenusEnabled = false;
        c.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        c.WebResourceRequested += OnRequest;
        c.NewWindowRequested += (s, e) => { e.Handled = true; };
        // Oynatıcı sayfası yalnızca yakalanan videoyu yükler: video yerel ağdaki bir sunucudaysa
        // (ör. evdeki medya sunucusu) tarayıcının "yerel ağ erişimi" izni sorusunu bekletmeden ver.
        c.PermissionRequested += (s, e) =>
        {
            if (!e.Uri.StartsWith(PlayerUrl)) { e.State = CoreWebView2PermissionState.Deny; return; }
            e.State = e.PermissionKind == CoreWebView2PermissionKind.UnknownPermission ||
                      e.PermissionKind == CoreWebView2PermissionKind.Autoplay
                ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
            if (Environment.GetEnvironmentVariable("VIDEOYAKALA_TARAYICI_ARG") != null)
                try { File.AppendAllText(Path.Combine(Program.DataDir, "izin.log"), e.PermissionKind + " " + e.Uri + " -> " + e.State + "\r\n"); } catch { }
        };
        c.WebMessageReceived += OnMessage;
        c.NavigationCompleted += delegate
        {
            if (pendingJs != null) { string js = pendingJs; pendingJs = null; c.ExecuteScriptAsync(js); }
        };
        c.DocumentTitleChanged += delegate
        {
            Text = string.IsNullOrEmpty(c.DocumentTitle) ? "Video Yakala — Oynatıcı" : c.DocumentTitle + " — Video Yakala";
        };
        c.ContainsFullScreenElementChanged += delegate { SetFullScreen(c.ContainsFullScreenElement); };
    }

    void OnRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        Uri u;
        try { u = new Uri(e.Request.Uri); } catch { return; }
        if (u.Host == PlayerHost && u.AbsolutePath == "/vekil") { ServeProxy(e, u); return; }
        if (u.Host == PlayerHost && (u.AbsolutePath == "/hls.min.js" || u.AbsolutePath == "/oynatici.js"))
        {
            e.Response = env.CreateWebResourceResponse(new MemoryStream(Program.Res(u.AbsolutePath.TrimStart('/'))), 200, "OK",
                "Content-Type: application/javascript; charset=utf-8\r\nCache-Control: no-store");
            return;
        }
        if (u.Host == PlayerHost && u.AbsolutePath.StartsWith("/altyazi/")) { ServeSubtitle(e, u); return; }
        if (u.Host == PlayerHost)
        {
            byte[] page = Program.Res("player.html");
            e.Response = env.CreateWebResourceResponse(new MemoryStream(page), 200, "OK",
                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
            return;
        }
        // Video sunucusu, isteğin kendi oynatıcısından geldiğini görmek ister
        if (!string.IsNullOrEmpty(referer)) e.Request.Headers.SetHeader("Referer", referer);
        if (!string.IsNullOrEmpty(cookie) && u.Authority == mediaHost) e.Request.Headers.SetHeader("Cookie", cookie);
    }

    /// Oynatıcının (hls.js) tüm yayın isteklerini aracı olarak yapar: sitenin oynatıcısıyla aynı Referer, Origin,
    /// tarayıcı kimliği ve çerezlerle. Böylece sunucunun erişim kısıtlamaları ve tarayıcının köken (CORS) engeli sorun olmaz.
    async void ServeProxy(CoreWebView2WebResourceRequestedEventArgs e, Uri u)
    {
        string target = Query(u, "u");
        Uri t;
        if (string.IsNullOrEmpty(target) || !Uri.TryCreate(target, UriKind.Absolute, out t) || (t.Scheme != "http" && t.Scheme != "https"))
        {
            e.Response = env.CreateWebResourceResponse(null, 400, "Bad Request", "");
            return;
        }
        CoreWebView2Deferral d = e.GetDeferral();
        string range = null;
        try { if (e.Request.Headers.Contains("Range")) range = e.Request.Headers.GetHeader("Range"); } catch { }
        string ck = null;
        try
        {
            List<CoreWebView2Cookie> cs = await web.CoreWebView2.CookieManager.GetCookiesAsync(target);
            if (cs.Count > 0) ck = string.Join("; ", cs.Select(c => c.Name + "=" + c.Value).ToArray());
        }
        catch { }
        if (string.IsNullOrEmpty(ck) && t.Authority == mediaHost) ck = cookie;
        string refr = referer, ua = item != null ? item.UserAgent : null;
        Media.ProxyResult res = await Task.Run(() => Media.ProxyFetch(target, refr, ua, ck, range));
        if (res.Error != null) Diag.Add("aracı hata: " + res.Error + " — " + Diag.Short(target));
        try
        {
            string headers = "Content-Type: " + (res.ContentType ?? "application/octet-stream") + "\r\nCache-Control: no-store";
            if (res.ContentRange != null) headers += "\r\nContent-Range: " + res.ContentRange + "\r\nAccept-Ranges: bytes";
            e.Response = env.CreateWebResourceResponse(res.Body == null ? null : new MemoryStream(res.Body), res.Status,
                res.Status == 200 ? "OK" : res.Status == 206 ? "Partial Content" : "Error", headers);
        }
        catch { }
        d.Complete();
    }

    static string Query(Uri u, string k)
    {
        foreach (string p in u.Query.TrimStart('?').Split('&'))
        {
            int i = p.IndexOf('=');
            if (i > 0 && p.Substring(0, i) == k) return Uri.UnescapeDataString(p.Substring(i + 1).Replace('+', ' '));
        }
        return null;
    }

    /// Altyazıyı indirip WebVTT olarak sunar (site adresiyle, sitenin Referer bilgisiyle; Türkçe karakterler düzeltilir)
    void ServeSubtitle(CoreWebView2WebResourceRequestedEventArgs e, Uri u)
    {
        int i;
        string name = Path.GetFileNameWithoutExtension(u.AbsolutePath);
        if (!int.TryParse(name, out i) || i < 0 || i >= subs.Count) { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", ""); return; }
        Task<string> job = SubtitleJob(subs[i]);
        CoreWebView2Deferral d = e.GetDeferral();
        job.ContinueWith(t => BeginInvoke(new Action(() =>
        {
            try
            {
                string vtt = t.Result;
                e.Response = vtt == null
                    ? env.CreateWebResourceResponse(null, 502, "Bad Gateway", "")
                    : env.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(vtt)), 200, "OK",
                        "Content-Type: text/vtt; charset=utf-8\r\nCache-Control: no-store");
            }
            catch { }
            d.Complete();
        })));
    }

    /// Altyazıyı indirip VTT'ye çeviren iş (bir kez başlatılır, sonuç saklanır)
    Task<string> SubtitleJob(SubtitleSource s)
    {
        Task<string> job;
        if (subCache.TryGetValue(s.Url, out job)) return job;
        string ck = s.Url != null && Media.HostOf(s.Url) == mediaHost ? cookie : null;
        job = Task.Run(() =>
        {
            try
            {
                return Media.ToVtt(Media.DecodeText(Media.Fetch(s.Url, s.Referer, s.UserAgent, ck)));
            }
            catch { return null; }
        });
        subCache[s.Url] = job;
        return job;
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(PlayerUrl)) return;
        Dictionary<string, object> m;
        try { m = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson); } catch { return; }
        string cmd = m.ContainsKey("cmd") ? m["cmd"] as string : null;
        if (cmd == "progress")
        {
            double pos = Num(m, "pos"), dur = Num(m, "dur");
            bool playing = m.ContainsKey("playing") && m["playing"] is bool && (bool)m["playing"];
            int h = (int)Num(m, "h");
            if (h > 0) lastQuality = QualityName(h);
            if (Progress != null) Progress(historyId, pos, dur, lastQuality, playing);
            // Kapak karesi: başta bir kez, sonra arada bir yenilenir
            if (playing && pos > 8 && (DateTime.Now - lastCapture).TotalMinutes > 4) CaptureFrame();
        }
        else if (cmd == "quality")
        {
            lastQuality = m["label"] as string;
            if (Progress != null) Progress(historyId, -1, -1, lastQuality, true);
        }
        else if (cmd == "diag")
        {
            Diag.Add("oynatıcı: " + (m["text"] as string));
        }
        else if (cmd == "fav")
        {
            if (FavoriteRequested != null && pageUrl != null) FavoriteRequested(pageUrl, pageTitle);
        }
        else if (cmd == "report")
        {
            if (ReportRequested != null) ReportRequested();
        }
        else if (cmd == "openPage")
        {
            if (OpenPageRequested != null) OpenPageRequested(historyId);
        }
    }

    static double Num(Dictionary<string, object> m, string k)
    {
        if (!m.ContainsKey(k) || m[k] == null) return 0;
        try { return Convert.ToDouble(m[k], System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; }
    }

    public static string QualityName(int h)
    {
        int[] std = { 2160, 1440, 1080, 720, 576, 480, 360, 240, 144 };
        int best = std.OrderBy(s => Math.Abs(s - h)).First();
        return best + "p";
    }

    async void CaptureFrame()
    {
        if (capturing || historyId == null || WindowState == FormWindowState.Minimized) return;
        capturing = true; lastCapture = DateTime.Now;
        string id = historyId;
        try
        {
            await web.CoreWebView2.ExecuteScriptAsync("hideUi(true)");
            await Task.Delay(450);
            string name = id + "-kare.jpg";
            using (MemoryStream ms = new MemoryStream())
            {
                await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
                byte[] b = ms.ToArray();
                if (b.Length > 8000 && !LooksBlack(b))   // siyah kareyi (yükleme anı) kaydetme
                {
                    File.WriteAllBytes(Path.Combine(Store.ThumbDir, name), b);
                    if (FrameSaved != null) FrameSaved(id, name);
                }
                else lastCapture = DateTime.Now.AddMinutes(-3.5);  // kısa süre sonra tekrar dene
            }
        }
        catch { }
        try { web.CoreWebView2.ExecuteScriptAsync("hideUi(false)"); } catch { }
        capturing = false;
    }

    static bool LooksBlack(byte[] jpg)
    {
        try
        {
            using (Bitmap bmp = new Bitmap(new MemoryStream(jpg)))
            {
                long sum = 0; int n = 0;
                for (int x = 0; x < bmp.Width; x += Math.Max(1, bmp.Width / 24))
                    for (int y = 0; y < bmp.Height; y += Math.Max(1, bmp.Height / 16))
                    {
                        Color c = bmp.GetPixel(x, y); sum += c.R + c.G + c.B; n++;
                    }
                return n == 0 || sum / n < 30;
            }
        }
        catch { return false; }
    }

    public async Task Play(PlayRequest r)
    {
        await ready;
        item = r.Item;
        pageUrl = r.PageUrl; pageTitle = r.Title;
        subs = r.Subs ?? new List<SubtitleSource>();
        subCache.Clear();
        foreach (SubtitleSource s in subs) SubtitleJob(s);   // seçilince beklemeden açılsın diye önceden hazırla
        historyId = r.HistoryId;
        referer = item.Referer;
        mediaHost = Media.HostOf(item.Url);
        cookie = r.Cookie;
        lastQuality = null;
        lastCapture = DateTime.MinValue;
        if (!string.IsNullOrEmpty(item.UserAgent)) web.CoreWebView2.Settings.UserAgent = item.UserAgent;
        Dictionary<string, object> o = new Dictionary<string, object>();
        o["url"] = item.Url; o["ext"] = item.Ext; o["title"] = r.Title ?? item.Name; o["site"] = r.Site ?? "";
        o["fav"] = r.Favorite && r.PageUrl != null && r.PageUrl.StartsWith("http");
        o["canFav"] = r.PageUrl != null && r.PageUrl.StartsWith("http") && !r.PageUrl.StartsWith("http://uygulama.yerel/");
        o["startAt"] = r.StartAt; o["quality"] = r.Quality ?? "auto"; o["fullscreen"] = r.FullScreen;
        o["subs"] = subs.Select((s, i) => new Dictionary<string, object> { { "i", i }, { "label", s.Label ?? "Altyazı" }, { "lang", s.Lang ?? "" } }).ToList();
        pendingJs = "start(" + json.Serialize(o) + ")";
        web.CoreWebView2.Navigate(PlayerUrl + "?t=" + DateTime.Now.Ticks);
    }

    /// Oynatıcıyı öne getirir ve klavye odağını videoya verir
    public void BringToFrontNow()
    {
        if (IsDisposed) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        bool top = TopMost;
        TopMost = true;      // Windows'un "arka plandan öne gelme" kısıtını aşmak için kısa süre en üstte
        Activate();
        BringToFront();
        TopMost = top;
        try { web.Focus(); } catch { }
    }

    void SetFullScreen(bool on)
    {
        if (on)
        {
            prevState = WindowState; prevBorder = FormBorderStyle;
            FormBorderStyle = FormBorderStyle.None;
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            FormBorderStyle = prevBorder;
            WindowState = prevState;
        }
    }
}
