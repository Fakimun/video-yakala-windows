using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// Ana pencere: uygulama arayüzü (ana sayfa, arama, geçmiş, ayarlar) + reklam engelli tarayıcı + video yakalama.
class MainForm : Form
{
    public const string Version = "2.1";
    public static readonly Color Bg = Color.FromArgb(14, 14, 19), Bar = Color.FromArgb(22, 22, 30),
        Btn = Color.FromArgb(38, 38, 50), Accent = Color.FromArgb(255, 92, 110), Dim = Color.FromArgb(154, 154, 171);
    const string AppHost = "uygulama.yerel";
    const string AppUrl = "http://" + AppHost + "/";

    static readonly string[] AdHosts = {
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "adservice.google.", "google-analytics.com",
        "googletagservices.com", "amazon-adsystem.com", "adnxs.com", "criteo.com", "criteo.net", "pubmatic.com", "rubiconproject.com",
        "openx.net", "taboola.com", "outbrain.com", "mgid.com", "popads.net", "popcash.net", "propellerads.com", "adsterra.com",
        "exoclick.com", "exosrv.com", "juicyads.com", "trafficjunky.net", "onclickads.net", "clickadu.com", "hilltopads.net",
        "a-ads.com", "ad-maven.com", "admaven.com", "monetag.com", "highperformanceformat.com", "profitablegatecpm.com",
        "realsrv.com", "adcash.com", "yllix.com", "popmyads.com", "revcontent.com", "zeropark.com", "adskeeper.com",
        "scorecardresearch.com", "mc.yandex.ru", "an.yandex.ru", "yandexadexchange.net", "imasdk.googleapis.com",
        "pagead2.googlesyndication.com", "adform.net", "smartadserver.com", "bidswitch.net", "casalemedia.com", "33across.com",
        "teads.tv", "spotxchange.com", "springserve.com", "vidoomy.com", "adtelligent.com", "aniview.com", "clickaine.com",
        "tsyndicate.com", "magsrv.com", "dtscout.com", "betterads.co", "adspyglass.com", "notifpush.com", "pushame.com" };

    CoreWebView2Environment env;
    WebView2 web;
    TextBox address;           // adres kutusunun düzenleme alanı (omni.Edit)
    Omnibox omni;
    TopBarPanel top;
    IconButton back, fwd, reload, gear, pinBtn, favBtn;
    LogoButton home;
    WatchButton watch;
    Notice notice;   // kısa bildirim (eski alt durum çubuğunun yerine)
    PlayerForm player;
    readonly string startUrl;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };

    List<MediaItem> found = new List<MediaItem>();
    List<SubtitleSource> subsFound = new List<SubtitleSource>();
    // Otomatik açma: video başlayınca İzle'ye basmadan oynatıcıyı aç
    Timer autoTimer;
    string autoPlayedUrl;
    DateTime autoPlayedAt = DateTime.MinValue;
    HashSet<string> subSegmentDirs = new HashSet<string>();
    HashSet<string> variants = new HashSet<string>();
    List<CoreWebView2Frame> frames = new List<CoreWebView2Frame>();
    bool allowNav;
    int blocked;
    string lastBlockedUrl;
    // Oynatıcıda şu an açık olan (geçmiş kaydı, sayfa)
    string playingId, playingPage;
    double playPos, playDur;
    DateTime lastHistorySave = DateTime.MinValue;

    public MainForm(string startUrl)
    {
        this.startUrl = startUrl;
        Store.Load();
        Text = "Video Yakala";
        try { Icon = new Icon(new MemoryStream(Program.Res("app.ico"))); } catch { }
        BackColor = Bg; ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        Size = new Size(Program.S(1320), Program.S(840)); StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(Program.S(820), Program.S(500));
        FitToScreen(this);

        // ---------- Üst çubuk: logo · geri/ileri/yenile · akıllı adres kutusu (♥ 📌) · ayarlar · İzle ----------
        int H = Program.S(60);
        top = new TopBarPanel { Dock = DockStyle.Top, Height = H, Padding = new Padding(Program.S(10), Program.S(10), Program.S(12), Program.S(11)) };
        Image logo = null;
        try { logo = new Icon(new MemoryStream(Program.Res("app.ico")), 64, 64).ToBitmap(); } catch { }
        home = new LogoButton(logo) { Dock = DockStyle.Left, Width = Program.S(42) };
        back = new IconButton { Glyph = "", Dock = DockStyle.Left, Width = Program.S(40), GlyphSize = 11f };
        fwd = new IconButton { Glyph = "", Dock = DockStyle.Left, Width = Program.S(40), GlyphSize = 11f };
        reload = new IconButton { Glyph = "", Dock = DockStyle.Left, Width = Program.S(40), GlyphSize = 11f };
        gear = new IconButton { Glyph = "", Dock = DockStyle.Right, Width = Program.S(42), GlyphSize = 12.5f };
        watch = new WatchButton { Dock = DockStyle.Right, Width = Program.S(196), Name = "izle", AccessibleName = "İzle" };
        omni = new Omnibox { Dock = DockStyle.Fill };
        address = omni.Edit;
        favBtn = omni.Fav; pinBtn = omni.Pin;
        Panel omniWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Program.S(12), 0, Program.S(12), 0), BackColor = UI.Bar };
        omniWrap.Controls.Add(omni);
        Panel sp1 = new Panel { Dock = DockStyle.Left, Width = Program.S(8), BackColor = UI.Bar };
        Panel sp2 = new Panel { Dock = DockStyle.Right, Width = Program.S(6), BackColor = UI.Bar };
        // sıra: Fill en son eklenir ki kalan alanı kaplasın
        top.Controls.Add(omniWrap);
        top.Controls.Add(reload); top.Controls.Add(fwd); top.Controls.Add(back); top.Controls.Add(sp1); top.Controls.Add(home);
        top.Controls.Add(gear); top.Controls.Add(sp2); top.Controls.Add(watch);
        omniWrap.BringToFront();
        tips.SetToolTip(home, "Ana sayfa (Alt+Home)");
        tips.SetToolTip(back, "Geri (Alt+←)"); tips.SetToolTip(fwd, "İleri (Alt+→)"); tips.SetToolTip(reload, "Yenile (F5)");
        tips.SetToolTip(gear, "Ayarlar");

        omni.Submit += t => Go(t);
        pinBtn.Click += delegate { TogglePin(); };
        favBtn.Click += delegate { if (!OnAppPage) ToggleFavorite(CurrentUrl, web.CoreWebView2.DocumentTitle, true); };

        notice = new Notice();

        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Bg };
        Controls.Add(web); Controls.Add(top); Controls.Add(notice);
        notice.BringToFront();
        Resize += delegate { notice.Reposition(); };

        back.Click += delegate { if (web.CoreWebView2 != null && web.CoreWebView2.CanGoBack) { allowNav = true; web.CoreWebView2.GoBack(); } };
        fwd.Click += delegate { if (web.CoreWebView2 != null && web.CoreWebView2.CanGoForward) { allowNav = true; web.CoreWebView2.GoForward(); } };

        home.Click += delegate { ShowApp("ana"); };
        gear.Click += delegate { ShowApp("ayarlar"); };
        watch.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) OnWatchClick(false); else if (e.Button == MouseButtons.Right) OnWatchClick(true); };
        reload.Click += delegate { if (web.CoreWebView2 != null) { allowNav = true; if (top.Loading) web.CoreWebView2.Stop(); else web.CoreWebView2.Reload(); } };
        Shown += async delegate { await InitAsync(); };
        UpdateWatch();
    }

    /// Pencere ekrandan büyükse ekrana sığdır
    public static void FitToScreen(Form f)
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        if (f.Width > wa.Width * 0.92 || f.Height > wa.Height * 0.92)
        {
            f.StartPosition = FormStartPosition.Manual;
            f.Size = new Size(Math.Min(f.Width, (int)(wa.Width * 0.92)), Math.Min(f.Height, (int)(wa.Height * 0.92)));
            f.Location = new Point(wa.Left + (wa.Width - f.Width) / 2, wa.Top + (wa.Height - f.Height) / 2);
        }
    }

    Button MakeButton(string text, string tip, int width)
    {
        Button b = new FlatButton
        {
            Text = text, Width = Program.S(width), FlatStyle = FlatStyle.Flat, BackColor = Bar, ForeColor = Color.FromArgb(220, 220, 230),
            Font = new Font("Segoe UI Symbol", 12.5f), Cursor = Cursors.Hand, TabStop = false, Margin = new Padding(0)
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Btn;
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(50, 50, 64);
        if (tip != null) new ToolTip().SetToolTip(b, tip);
        return b;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.L) || keyData == Keys.F6) { omni.BeginEdit(); return true; }
        if (keyData == Keys.F5) { if (web.CoreWebView2 != null) { allowNav = true; web.CoreWebView2.Reload(); } return true; }
        if (keyData == (Keys.Alt | Keys.Left)) { if (web.CoreWebView2 != null && web.CoreWebView2.CanGoBack) { allowNav = true; web.CoreWebView2.GoBack(); } return true; }
        if (keyData == (Keys.Alt | Keys.Right)) { if (web.CoreWebView2 != null && web.CoreWebView2.CanGoForward) { allowNav = true; web.CoreWebView2.GoForward(); } return true; }
        if (keyData == (Keys.Alt | Keys.Home)) { ShowApp("ana"); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    async Task InitAsync()
    {
        try
        {
            // Ek tarayıcı ayarları yalnızca geliştirme/test için (ör. uzaktan hata ayıklama)
            CoreWebView2EnvironmentOptions opts = new CoreWebView2EnvironmentOptions(Environment.GetEnvironmentVariable("VIDEOYAKALA_TARAYICI_ARG"));
            env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "profil"), opts);
            await web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            if (MessageBox.Show(this, "Bu program Microsoft Edge WebView2 bileşenine ihtiyaç duyuyor (Windows 10/11'de genelde kuruludur).\n\n" +
                "İndirme sayfası açılsın mı?\n\nAyrıntı: " + ex.Message, "Video Yakala", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                System.Diagnostics.Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
            Close();
            return;
        }
        CoreWebView2 c = web.CoreWebView2;
        c.Settings.IsStatusBarEnabled = true;
        c.Settings.IsPasswordAutosaveEnabled = false;
        c.Settings.IsGeneralAutofillEnabled = false;

        // Performans: tüm istekleri programa sormak yerine yalnızca uygulama sayfaları ve bilinen reklam adresleri
        c.AddWebResourceRequestedFilter(AppUrl + "*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        foreach (string a in AdHosts)
        {
            if (a.EndsWith(".")) c.AddWebResourceRequestedFilter("*://" + a + "*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            else
            {
                c.AddWebResourceRequestedFilter("*://" + a + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                c.AddWebResourceRequestedFilter("*://*." + a + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            }
        }
        c.WebResourceRequested += OnRequest;
        c.WebResourceResponseReceived += OnResponse;
        c.NavigationStarting += OnNavigationStarting;
        c.NewWindowRequested += OnNewWindow;
        c.WebMessageReceived += OnAppMessage;
        c.FrameCreated += (s, e) =>
        {
            CoreWebView2Frame f = e.Frame;
            frames.Add(f);
            f.Destroyed += delegate { frames.Remove(f); };
        };
        c.SourceChanged += delegate { SyncAddress(); };
        c.HistoryChanged += delegate { back.Enabled = c.CanGoBack; fwd.Enabled = c.CanGoForward; };
        c.DocumentTitleChanged += delegate
        {
            Text = OnAppPage || string.IsNullOrEmpty(c.DocumentTitle) ? "Video Yakala" : c.DocumentTitle + " — Video Yakala";
        };
        c.NavigationCompleted += delegate { SyncAddress(); SetLoading(false); };
        c.FaviconChanged += async delegate
        {
            try
            {
                if (OnAppPage || string.IsNullOrEmpty(c.FaviconUri)) { omni.Favicon = null; omni.Invalidate(); return; }
                using (Stream s = await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png))
                {
                    MemoryStream ms = new MemoryStream(); byte[] buf = new byte[16384]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    omni.Favicon = ms.Length > 0 ? Image.FromStream(ms) : null;
                }
                omni.Invalidate();
            }
            catch { omni.Favicon = null; }
        };

        if (!string.IsNullOrEmpty(startUrl)) Go(startUrl); else ShowApp("ana");
    }

    string CurrentUrl { get { return web.Source == null ? "" : web.Source.ToString(); } }
    bool OnAppPage { get { return IsAppUrl(CurrentUrl); } }
    static bool IsAppUrl(string u) { return u.StartsWith(AppUrl) || !u.StartsWith("http"); }

    // ---------- Gezinme ----------
    void Go(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0 || web.CoreWebView2 == null) return;
        string url;
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) url = text;
        else if (!text.Contains(" ") && text.Contains(".")) url = "https://" + text;
        else { Store.AddSearch(text); url = Store.Settings.SearchUrl(text); }
        Navigate(url);
        omni.EndEdit();
        web.Focus();
    }

    void Navigate(string url)
    {
        allowNav = true;
        web.CoreWebView2.Navigate(url);
    }

    /// focus = false: arka planda (ör. oynatıcı açıkken) ana pencereyi öne getirmeden geç
    void ShowApp(string page, bool focus = true)
    {
        if (web.CoreWebView2 == null) return;
        if (OnAppPage && CurrentUrl.StartsWith(AppUrl))
            web.CoreWebView2.ExecuteScriptAsync("location.hash='#" + page + "'");
        else Navigate(AppUrl + "#" + page);
        omni.EndEdit();
        omni.Url = "";
        if (focus && page == "ana") omni.BeginEdit();
    }

    void SetLoading(bool on)
    {
        top.Loading = on;
        reload.Glyph = on ? "" : "";     // yüklenirken: durdur
        tips.SetToolTip(reload, on ? "Durdur" : "Yenile (F5)");
        reload.Invalidate();
    }

    void SyncAddress()
    {
        omni.Url = OnAppPage ? "" : CurrentUrl;
        UpdateWatch();
        UpdatePinFav();
    }

    void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
    {
        string u = e.Uri ?? "";
        string cur = CurrentUrl;
        if (u.StartsWith("mailto:")) { e.Cancel = true; OpenExternal(u); return; }
        bool web1 = u.StartsWith("http");
        if (!web1 && !u.StartsWith("data:") && !u.StartsWith("about:")) { e.Cancel = true; return; } // uygulama açma linkleri
        // Siteler uygulamanın kendi sayfalarına gidemez (yalnızca uygulama kendisi açar)
        if (u.StartsWith(AppUrl) && !allowNav && !IsAppUrl(cur)) { e.Cancel = true; return; }
        if (Store.Settings.PopupBlock && !allowNav && !e.IsUserInitiated && !e.IsRedirected && !IsAppUrl(cur) && Media.SiteOf(u) != Media.SiteOf(cur))
        {
            // Sayfanın kendi kendine başka siteye gitmesi: genelde reklam yönlendirmesi
            e.Cancel = true;
            lastBlockedUrl = u;
            string bu = u;
            notice.Show("Başka siteye yönlendirme engellendi: " + Media.HostOf(u), "Yine de git", () => { allowNav = true; web.CoreWebView2.Navigate(bu); });
            return;
        }
        allowNav = false;
        found = new List<MediaItem>(); variants.Clear(); blocked = 0;
        if (web1 && !IsAppUrl(u)) Diag.Add("——— sayfa: " + Diag.Short(u));
        subsFound = new List<SubtitleSource>(); subSegmentDirs.Clear();
        autoPlayedUrl = null;
        if (autoTimer != null) autoTimer.Stop();
        UpdateWatch();
        SetLoading(web1 && !IsAppUrl(u));
        if (web1 && !IsAppUrl(u)) omni.EndEdit();   // siteye geçerken adres kutusu düzenlemede kalmasın (adres boş görünüyordu)
        if (web1 && Media.HostOf(u) != Media.HostOf(cur)) omni.Favicon = null;
    }

    void OnNewWindow(object sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true; // ayrı pencere hiçbir zaman açılmaz
        string cur = CurrentUrl;
        bool sameSite = Media.SiteOf(e.Uri) == Media.SiteOf(cur) || IsAppUrl(cur);
        if (e.Uri.StartsWith("http") && (!Store.Settings.PopupBlock || (e.IsUserInitiated && sameSite)))
        {
            Navigate(e.Uri);
        }
        else
        {
            lastBlockedUrl = e.Uri.StartsWith("http") ? e.Uri : null;
            string pu = lastBlockedUrl;
            if (pu != null) notice.Show("Açılır pencere engellendi: " + Media.HostOf(pu), "Aç", () => { allowNav = true; web.CoreWebView2.Navigate(pu); });
            else notice.Show("Açılır pencere engellendi");
        }
    }

    void OnRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        Uri uri;
        try { uri = new Uri(e.Request.Uri); } catch { return; }
        string host = uri.Host.ToLowerInvariant();
        if (host == AppHost) { ServeApp(e, uri); return; }
        if (!Store.Settings.AdBlock) return;
        foreach (string a in AdHosts)
        {
            if (host == a || host.EndsWith("." + a) || (a.EndsWith(".") && host.Contains(a)))
            {
                e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
                blocked++;
                return;
            }
        }
    }

    /// Uygulama arayüzünü ve kapak resimlerini sunar.
    void ServeApp(CoreWebView2WebResourceRequestedEventArgs e, Uri uri)
    {
        string path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (path.StartsWith("/kapak/"))
        {
            string name = Path.GetFileName(path.Substring(7));
            string file = Path.Combine(Store.ThumbDir, name);
            if (name.Length > 0 && File.Exists(file))
            {
                e.Response = env.CreateWebResourceResponse(new MemoryStream(File.ReadAllBytes(file)), 200, "OK",
                    "Content-Type: image/jpeg\r\nCache-Control: no-cache");
                return;
            }
            e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        e.Response = env.CreateWebResourceResponse(new MemoryStream(Program.Res("app.html")), 200, "OK",
            "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
    }

    // ---------- Uygulama arayüzünden gelen istekler ----------
    void OnAppMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(AppUrl)) return;   // yalnızca kendi sayfalarımız
        Dictionary<string, object> m;
        try { m = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson); } catch { return; }
        string cmd = Str(m, "cmd");
        HistoryEntry h = Store.FindById(Str(m, "id") ?? "");
        switch (cmd)
        {
            case "state": SendState(); break;
            case "search":
                string q = (Str(m, "q") ?? "").Trim();
                if (q.Length == 0) break;
                Go(q);
                break;
            case "open": string u = Str(m, "url"); if (u != null && u.StartsWith("http")) Navigate(u); break;
            case "resume": if (h != null) Resume(h); break;
            case "openPage": if (h != null) Navigate(h.PageUrl); break;
            case "delete": if (h != null) { Store.RemoveEntry(h); Store.SaveHistory(); SendState(); Toast("Geçmişten kaldırıldı"); } break;
            case "clearHistory": Store.ClearHistory(); SendState(); Toast("İzleme geçmişi temizlendi"); break;
            case "clearSearches": Store.Searches.Clear(); Store.SaveSearches(); SendState(); Toast("Arama geçmişi temizlendi"); break;
            case "clearBrowsing": ClearBrowsing(); break;
            case "quickSave":
                if (m.ContainsKey("links") && m["links"] is System.Collections.IEnumerable)
                {
                    Store.SetQuickLinks((System.Collections.IEnumerable)m["links"]);
                    SendState();
                    string tm = Str(m, "toast");
                    if (!string.IsNullOrEmpty(tm)) Toast(tm);
                }
                break;
            case "favPlay":
                {
                    Favorite fv = Store.FindFavoriteById(Str(m, "id") ?? "");
                    if (fv == null) break;
                    HistoryEntry fh = Store.Find(fv.PageUrl);
                    if (fh != null && !string.IsNullOrEmpty(fh.MediaUrl)) Resume(fh); else Navigate(fv.PageUrl);
                    break;
                }
            case "favOpen": { Favorite fv = Store.FindFavoriteById(Str(m, "id") ?? ""); if (fv != null) Navigate(fv.PageUrl); break; }
            case "favRemove":
                {
                    Favorite fv = Store.FindFavoriteById(Str(m, "id") ?? "");
                    if (fv != null) { Store.RemoveFavorite(fv); SendState(); Toast(fv.Title + " favorilerden çıkarıldı"); UpdatePinFav(); SyncPlayerFav(); }
                    break;
                }
            case "favToggle":
                if (h != null) ToggleFavorite(h.PageUrl, h.Title, false);
                break;
            case "backup": Backup(); break;
            case "restore": Restore(); break;
            case "quickReset": Store.QuickLinks = QuickLink.Defaults(); Store.SaveQuickLinks(); SendState(); Toast("Hızlı erişim varsayılana döndü"); break;
            case "mail": OpenExternal("https://github.com/Fakimun/video-yakala-windows#tr"); break;
            case "settings":
                try
                {
                    Settings s = json.ConvertToType<Settings>(m["settings"]);
                    if (s != null) { Store.Settings = s; Store.SaveSettings(); }
                }
                catch { }
                break;
        }
    }

    static string Str(Dictionary<string, object> m, string k) { return m.ContainsKey(k) ? m[k] as string : null; }

    void SendState()
    {
        if (web.CoreWebView2 == null || !CurrentUrl.StartsWith(AppUrl)) return;
        var state = new
        {
            type = "state", settings = Store.Settings, history = Store.History, searches = Store.Searches, quick = Store.QuickLinks, favorites = Store.Favorites,
            version = Version, dataDir = Program.DataDir
        };
        try { web.CoreWebView2.PostWebMessageAsJson(json.Serialize(state)); } catch { }
    }

    void Toast(string t)
    {
        if (web.CoreWebView2 == null || !CurrentUrl.StartsWith(AppUrl)) { SetStatus(t); return; }
        try { web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { type = "toast", text = t })); } catch { }
    }

    async void ClearBrowsing()
    {
        try
        {
            await web.CoreWebView2.Profile.ClearBrowsingDataAsync(
                CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.AllDomStorage |
                CoreWebView2BrowsingDataKinds.CacheStorage | CoreWebView2BrowsingDataKinds.BrowsingHistory);
            Toast("Tarayıcı verileri silindi");
        }
        catch (Exception ex) { Toast("Silinemedi: " + ex.Message); }
    }

    static void OpenExternal(string u)
    {
        try { System.Diagnostics.Process.Start(u); } catch { }
    }

    // ---------- Video yakalama ----------
    static string Hdr(CoreWebView2HttpResponseHeaders h, string n)
    {
        try { return h.Contains(n) ? h.GetHeader(n) : null; } catch { return null; }
    }
    static string Hdr(CoreWebView2HttpRequestHeaders h, string n)
    {
        try { return h.Contains(n) ? h.GetHeader(n) : null; } catch { return null; }
    }
    static string Norm(string u)
    {
        try { return new Uri(u).AbsoluteUri; } catch { return u; }
    }

    void OnResponse(object sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        try
        {
            if (OnAppPage) return;
            int st = e.Response.StatusCode;
            if (st < 200 || st >= 300) return;
            string url = e.Request.Uri;
            string ctype = Hdr(e.Response.Headers, "Content-Type");
            if (IsSubtitle(url, ctype))
            {
                AddSubtitle(url, Hdr(e.Request.Headers, "Referer") ?? CurrentUrl, Hdr(e.Request.Headers, "User-Agent") ?? web.CoreWebView2.Settings.UserAgent, null);
                return;
            }
            string ext = Media.DetectExt(url, ctype);
            if (ext == null) { MaybeSniff(e, url, ctype); return; }
            long size = 0;
            string cr = Hdr(e.Response.Headers, "Content-Range");
            if (cr != null && cr.Contains("/")) long.TryParse(cr.Substring(cr.LastIndexOf('/') + 1), out size);
            if (size == 0) long.TryParse(Hdr(e.Response.Headers, "Content-Length") ?? "", out size);
            MediaItem f = new MediaItem
            {
                Url = url, Ext = ext, Size = size, Name = Media.FileName(url), Host = Media.HostOf(url),
                Referer = Hdr(e.Request.Headers, "Referer") ?? CurrentUrl,
                UserAgent = Hdr(e.Request.Headers, "User-Agent") ?? web.CoreWebView2.Settings.UserAgent,
                Ad = Media.LooksLikeAd(url)
            };
            AddMedia(f);
        }
        catch { }
    }

    // Uzantısı / türü yanıltıcı yanıtların içeriğine bak: altyazı (WEBVTT/SRT), yayın listesi (#EXTM3U),
    // oynatıcı ayarlarında (JSON, sayfa kaynağı, betik) yazılı altyazı adresleri.
    void MaybeSniff(CoreWebView2WebResourceResponseReceivedEventArgs e, string url, string ctype)
    {
        string ct = (ctype ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (ct.StartsWith("image/") || ct.StartsWith("video/") || ct.StartsWith("audio/") || ct.StartsWith("font/") || ct == "text/css") return;
        if (ct.Contains("javascript") || ct == "text/css" || ct.Contains("xml") && !ct.Contains("dash")) return;
        // HTML yalnızca adresi altyazı gibi görünüyorsa (sayfaların kendisi İzle'ye basınca ayrıca taranır)
        if (ct == "text/html" && !System.Text.RegularExpressions.Regex.IsMatch(url, @"(sub|altyazi|caption|track|vtt|srt|\.txt)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return;
        if (!(ct.Length == 0 || ct.StartsWith("text/") || ct.Contains("json") || ct.Contains("octet-stream") || ct.Contains("mpegurl"))) return;
        long len;
        if (long.TryParse(Hdr(e.Response.Headers, "Content-Length") ?? "", out len) && len > 2000000) return;
        int max = 2000000;
        string referer = Hdr(e.Request.Headers, "Referer") ?? CurrentUrl;
        string ua = Hdr(e.Request.Headers, "User-Agent") ?? web.CoreWebView2.Settings.UserAgent;
        SniffAsync(e.Response, url, referer, ua, max, ct);
    }

    async void SniffAsync(CoreWebView2WebResourceResponseView resp, string url, string referer, string ua, int max, string ct)
    {
        List<MediaItem> list = found;
        try
        {
            Stream s = await resp.GetContentAsync();
            if (s == null) { Diag.Add("içerik alınamadı (boş): " + Diag.Short(url)); return; }
            // WebView2'nin içerik akışı yalnızca baştan (ofset 0) okumayı destekler
            MemoryStream ms = new MemoryStream();
            byte[] tmp = new byte[65536];
            int r;
            while (ms.Length < max && (r = s.Read(tmp, 0, tmp.Length)) > 0) ms.Write(tmp, 0, r);
            if (ms.Length == 0 || list != found) return;
            byte[] b = ms.ToArray();
            string text = Media.DecodeText(b);
            string head = text.TrimStart((char)0xFEFF, ' ', '\r', '\n', '\t');
            if (head.StartsWith("#EXTM3U"))
            {
                Diag.Add("içeriğinden tanınan yayın listesi (" + (ct.Length > 0 ? ct : "türsüz") + "): " + Diag.Short(url));
                AddMedia(new MediaItem { Url = url, Ext = "m3u8", Name = Media.FileName(url), Host = Media.HostOf(url), Referer = referer, UserAgent = ua, Ad = Media.LooksLikeAd(url) });
                return;
            }
            if (Media.LooksLikeSubtitle(head))
            {
                string guess = Media.GuessLang(Media.FileName(url))[1].Length > 0 ? null : Media.GuessLangFromText(text);
                Diag.Add("içeriğinden tanınan altyazı (" + (ct.Length > 0 ? ct : "türsüz") + (guess != null ? ", dil: " + guess : "") + "): " + Diag.Short(url));
                AddSubtitle(url, referer, ua, guess);
                return;
            }
            if (text.IndexOf(".vtt", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf(".srt", StringComparison.OrdinalIgnoreCase) >= 0)
                foreach (string[] x in Media.ExtractSubtitleUrls(text, url))
                {
                    if (subsFound.Any(q => q.Url == x[0])) continue;
                    Diag.Add("oynatıcı ayarlarında altyazı adresi (" + Diag.Short(url) + "): " + Diag.Short(x[0]) + (x[1] != null ? " [" + x[1] + "]" : ""));
                    AddSubtitle(x[0], referer, ua, x[1]);
                }
        }
        catch (Exception ex) { Diag.Add("içerik okunamadı: " + ex.GetType().Name + " " + ex.Message + " — " + Diag.Short(url)); }
    }

    void AddMedia(MediaItem f)
    {
        string key = Norm(f.Url);
        if (found.Any(i => Norm(i.Url) == key)) return;
        Diag.Add("video: " + f.Ext + (f.Size > 0 ? " " + Media.FormatSize(f.Size) : "") + (f.Ad ? " (reklam olabilir)" : "") + " — " + Diag.Short(f.Url));
        // Yayın listesi varken gelen küçük mp4'ler büyük olasılıkla parçadır
        if (f.Ext == "mp4" && found.Any(i => i.IsPlaylist) && f.Size > 0 && f.Size < 8000000) return;
        if (variants.Contains(key)) f.VariantOf = "?";
        found.Add(f);
        if (found.Count > 80) found.RemoveAt(0);
        UpdateWatch();
        MaybeAutoPlay();
        if (f.Ext == "m3u8" && f.VariantOf == null) Inspect(f);
    }

    async void Inspect(MediaItem f)
    {
        List<MediaItem> list = found;
        await InspectInto(f);
        if (list != found) return;
        foreach (MediaItem i in found) if (i != f && variants.Contains(Norm(i.Url))) i.VariantOf = f.Url;
        UpdateWatch();
        MaybeAutoPlay();
    }

    /// HLS listesini okuyup kaliteleri, süreyi ve kalite listelerini öğeye yazar.
    async Task InspectInto(MediaItem f)
    {
        string cookie = await CookieHeader(f.Url);
        Media.PlaylistInfo info = await Task.Run(() => Media.InspectPlaylist(f, cookie));
        if (info == null) { f.Inspected = true; Diag.Add("liste okunamadı: " + Diag.Short(f.Url)); return; }
        f.Master = info.IsMaster;
        if (info.Qualities.Count > 0) f.Qualities = info.Qualities;
        if (info.Duration > 0) f.Duration = info.Duration;
        f.Inspected = true;
        f.Variants = info.VariantList;
        f.Renditions = info.Renditions;
        Diag.Add("liste: " + (info.IsMaster ? "ana liste, " + info.VariantList.Count + " kalite" : "tek kalite") +
            ", ses kanalları: " + (f.Audio.Count == 0 ? "yok" : string.Join(", ", f.Audio.Select(a => a.Name + "/" + a.Lang).ToArray())) +
            ", altyazı kanalları: " + (f.SubRenditions.Count == 0 ? "yok" : string.Join(", ", f.SubRenditions.Select(a => a.Name + "/" + a.Lang).ToArray())) +
            " — " + Diag.Short(f.Url));
        f.MasterText = info.Text;
        if (info.IsMaster) foreach (string v in info.Variants) variants.Add(Norm(v));
        // Ana listede süre yazmaz: en küçük kalite listesinden hesapla
        if (info.IsMaster && f.Duration == 0 && info.VariantList.Count > 0)
        {
            MediaItem low = new MediaItem { Url = info.VariantList[info.VariantList.Count - 1].Url, Referer = f.Referer, UserAgent = f.UserAgent };
            Media.PlaylistInfo vi = await Task.Run(() => Media.InspectPlaylist(low, cookie));
            if (vi != null && vi.Duration > 0) f.Duration = vi.Duration;
        }
    }

    // ---------- Altyazı dosyaları ----------
    static readonly System.Text.RegularExpressions.Regex SubExt =
        new System.Text.RegularExpressions.Regex(@"\.(vtt|srt|webvtt)(?=$|[?#&])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    static bool IsSubtitle(string url, string ctype)
    {
        if (!url.StartsWith("http")) return false;
        string ct = (ctype ?? "").Split(';')[0].Trim().ToLowerInvariant();
        return SubExt.IsMatch(url) || ct == "text/vtt" || ct == "application/x-subrip" || ct == "text/srt" || ct == "application/x-srt";
    }

    static string DirOf(string u)
    {
        try { Uri x = new Uri(u); return x.GetLeftPart(UriPartial.Authority) + x.AbsolutePath.Substring(0, x.AbsolutePath.LastIndexOf('/') + 1); }
        catch { return u; }
    }

    void AddSubtitle(string url, string referer, string ua, string labelHint)
    {
        string key = Norm(url), dir = DirOf(url);
        if (subSegmentDirs.Contains(dir) || subsFound.Any(s => Norm(s.Url) == key)) return;
        Diag.Add("altyazı dosyası: " + Diag.Short(url) + (labelHint != null ? " [" + labelHint + "]" : ""));
        // Aynı klasörden, yalnızca numarası değişen VTT dosyaları geliyorsa bunlar HLS altyazı parçalarıdır
        // (tr.vtt / en.vtt gibi dil dosyaları değil); altyazı listesi ana yayın listesinden okunur.
        string pattern = System.Text.RegularExpressions.Regex.Replace(Media.FileName(url), @"\d+", "#");
        if (pattern.Contains("#") && subsFound.Count(s => DirOf(s.Url) == dir &&
            System.Text.RegularExpressions.Regex.Replace(Media.FileName(s.Url), @"\d+", "#") == pattern) >= 2)
        {
            subSegmentDirs.Add(dir);
            Diag.Add("numaralı altyazı parçaları (yayının altyazı kanalı) ayrı dosya sayılmadı: " + Diag.Short(dir));
            subsFound.RemoveAll(s => DirOf(s.Url) == dir);
            UpdateWatch();
            return;
        }
        string name = Media.FileName(url);
        string[] lang = Media.GuessLang(labelHint, name, url);
        subsFound.Add(new SubtitleSource
        {
            Kind = "file", Url = url, Referer = referer, UserAgent = ua, Lang = lang[0],
            Label = lang[1].Length > 0 ? lang[1] : (labelHint ?? System.IO.Path.GetFileNameWithoutExtension(name))
        });
        UpdateWatch();
    }

    /// Sayfada ve çerçevelerde yazılı altyazı adreslerini arar (oynatıcı henüz yüklememiş olsa da).
    async Task ScanPageSubtitles()
    {
        // Her çerçevenin kaynağını (satır içi oynatıcı ayarları dahil) ve sayfadaki <track> öğelerini al
        const string js = "(function(){try{var t=[].slice.call(document.querySelectorAll('track[src],source[src]')).map(function(x){" +
            "return '\"file\":\"'+x.src+'\",\"label\":\"'+(x.label||x.srclang||'')+'\"'}).join('\\n');" +
            "return {h:(document.documentElement.outerHTML||'').slice(0,3000000)+'\\n'+t,ref:location.href}}catch(e){return {h:'',ref:location.href}}})()";
        List<Task<string>> jobs = new List<Task<string>>();
        try { jobs.Add(web.CoreWebView2.ExecuteScriptAsync(js)); } catch { }
        foreach (CoreWebView2Frame f in frames.ToArray()) { try { jobs.Add(f.ExecuteScriptAsync(js)); } catch { } }
        string ua = web.CoreWebView2.Settings.UserAgent;
        int before = subsFound.Count;
        foreach (Task<string> t in jobs)
        {
            try
            {
                Dictionary<string, object> r = json.Deserialize<Dictionary<string, object>>(await t);
                if (r == null) continue;
                string referer = r["ref"] as string, html = r["h"] as string;
                foreach (string[] x in Media.ExtractSubtitleUrls(html, referer)) AddSubtitle(x[0], referer, ua, x[1]);
            }
            catch { }
        }
        Diag.Add("sayfa taraması: " + jobs.Count + " çerçeve, " + (subsFound.Count - before) + " yeni altyazı adresi");
    }

    /// Oynatıcıya verilecek altyazı dosyaları (yayının kendi altyazı kanallarını oynatıcı doğrudan okur)
    List<SubtitleSource> SubtitlesFor()
    {
        List<SubtitleSource> list = subsFound.ToList();
        // aynı adı taşıyanları ayırt et
        foreach (var g in list.GroupBy(s => s.Label).Where(g => g.Count() > 1))
        {
            int n = 1;
            foreach (SubtitleSource s in g) s.Label = s.Label + " " + n++;
        }
        return list;
    }

    async Task<string> CookieHeader(string url)
    {
        try
        {
            List<CoreWebView2Cookie> cs = await web.CoreWebView2.CookieManager.GetCookiesAsync(url);
            return string.Join("; ", cs.Select(c => c.Name + "=" + c.Value).ToArray());
        }
        catch { return null; }
    }

    List<MediaItem> VisibleItems()
    {
        // Yayın listeleri dosyalardan önce; aralarında EN SON yakalanan önce (sitede "Dublaj" / "Altyazılı" ya da kaynak
        // değiştirilince yeni yayın gelir). Aynı anda gelenlerde ana liste (tüm kaliteler) tercih edilir.
        return found.Where(i => i.VariantOf == null && !i.Ad)
            .OrderByDescending(i => i.IsPlaylist ? 1 : 0)
            .ThenByDescending(i => i.IsPlaylist ? i.Time.Ticks / TimeSpan.TicksPerSecond : i.Size)
            .ThenByDescending(i => i.Master ? 1 : 0).ToList();
    }

    static string TypeName(MediaItem i)
    {
        if (i.Ext == "m3u8") return "HLS";
        if (i.Ext == "mpd") return "DASH";
        return i.Ext.ToUpperInvariant();
    }

    static string ShortDuration(double s)
    {
        int t = (int)s, h = t / 3600, m = t % 3600 / 60;
        return h > 0 ? h + " sa " + m + " dk" : m + " dk";
    }

    static string Clock(double s)
    {
        int t = (int)Math.Max(0, s), h = t / 3600, m = t % 3600 / 60, x = t % 60;
        return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, x) : string.Format("{0}:{1:00}", m, x);
    }

    string lastWatchTip;

    void SetWatchTip(string tip)
    {
        if (tip == lastWatchTip) return;
        lastWatchTip = tip;
        tips.SetToolTip(watch, tip);
    }

    void UpdateWatch()
    {
        List<MediaItem> vis = VisibleItems();
        bool playerOpen = player != null && !player.IsDisposed && player.Visible;
        if (playerOpen && playingPage != null && (playingPage == CurrentUrl || vis.Count == 0))
        {
            string q = player.CurrentQuality;
            watch.SetState(WatchButton.Mode.Playing, "Oynatılıyor", null, string.IsNullOrEmpty(q) ? null : new[] { q }, null);
            SetWatchTip("Oynatıcı açık" + (playDur > 0 ? " · " + Clock(playPos) + " / " + Clock(playDur) : "") +
                        (string.IsNullOrEmpty(q) ? "" : " · " + q) + "\nTıklayın: oynatıcıyı öne getir");
            return;
        }
        if (vis.Count == 0)
        {
            watch.SetState(WatchButton.Mode.Waiting, OnAppPage ? "Video yok" : "Video bekleniyor", null, null, null);
            SetWatchTip(OnAppPage ? "Bir film sayfası açıp videoyu başlatın; video yakalanınca burası renklenir."
                                  : "Sayfadaki oynatıcıda ▶'ye basın; video yakalanınca burası renklenir.\nSağ tık: tanılama raporu");
            return;
        }
        MediaItem best = vis[0];
        // Düğmede yalnızca kalite; ayrıntılar ipucunda
        List<string> d = new List<string>();
        if (best.Qualities.Count > 0) d.Add(best.Qualities[0] + (best.Qualities.Count > 1 ? " (" + best.Qualities.Count + " kalite)" : ""));
        int audioCount = best.Audio.Select(a => a.Name).Distinct().Count();
        int subCount = best.SubRenditions.Count + subsFound.Count;
        if (audioCount > 1) d.Add(audioCount + " ses seçeneği");
        if (subCount > 0) d.Add(subCount + " altyazı");
        if (best.Duration > 0) d.Add(ShortDuration(best.Duration));
        else if (best.Size > 0) d.Add(Media.FormatSize(best.Size));
        d.Add(TypeName(best));
        watch.SetState(WatchButton.Mode.Ready, "İzle", null, best.Qualities.Count > 0 ? new[] { best.Qualities[0] } : null,
            vis.Count > 1 ? vis.Count + " video" : null);
        SetWatchTip("Sade oynatıcıda aç · " + string.Join(" · ", d.ToArray()) +
                    (vis.Count > 1 ? "\n" + vis.Count + " video bulundu: en son seçilen açılır · sağ tık: hepsini listele" : "\nSağ tık: diğer adresler ve tanılama"));
    }

    /// Otomatik açmaya uygun mu: kısa reklam videolarını açmamak için yalnızca uzun içerik
    static bool AutoEligible(MediaItem i)
    {
        if (i.Ad || i.VariantOf != null) return false;
        if (i.Ext == "mpd") return false;
        if (i.IsPlaylist)
        {
            if (!i.Inspected) return false;                 // süresi henüz bilinmiyor
            if (i.Duration >= 150) return true;             // 2,5 dakikadan uzun yayın
            return i.Duration == 0 && i.Master;             // süresi okunamayan ana liste (çoğu film)
        }
        return i.Size >= 40000000;                          // 40 MB üstü video dosyası
    }

    void MaybeAutoPlay()
    {
        if (!Store.Settings.AutoWatch || OnAppPage || web.CoreWebView2 == null) return;
        MediaItem best = VisibleItems().FirstOrDefault(AutoEligible);
        if (best == null || best.Url == autoPlayedUrl) return;
        // birkaç saniye bekle: ana liste, kalite listeleri ve altyazı da gelsin; arada daha yenisi gelirse o açılır
        if (autoTimer == null)
        {
            autoTimer = new Timer { Interval = 1800 };
            autoTimer.Tick += delegate
            {
                autoTimer.Stop();
                if (!Store.Settings.AutoWatch || OnAppPage) return;
                MediaItem b = VisibleItems().FirstOrDefault(AutoEligible);
                if (b == null || b.Url == autoPlayedUrl) return;
                bool sameOpen = player != null && !player.IsDisposed && player.Visible && playingPage == CurrentUrl &&
                                (DateTime.Now - autoPlayedAt).TotalSeconds < 5;
                if (sameOpen) return;
                autoPlayedUrl = b.Url; autoPlayedAt = DateTime.Now;
                Diag.Add("otomatik açıldı: " + b.Ext + (b.Duration > 0 ? " " + ShortDuration(b.Duration) : "") + " — " + Diag.Short(b.Url));
                Play(b, null, true);
            };
        }
        autoTimer.Stop();
        autoTimer.Start();
        SetStatus("Video bulundu — oynatıcı açılıyor…");
    }

    void OnWatchClick(bool menu)
    {
        List<MediaItem> vis = VisibleItems();
        List<MediaItem> rest = found.Where(i => !vis.Contains(i)).ToList();
        bool playerOpen = player != null && !player.IsDisposed && player.Visible;
        if (!menu && vis.Count == 0 && playerOpen) { player.Activate(); return; }
        // Sol tık: en son seçilen kaynağı doğrudan oynat (diğerleri, kalite listeleri ve reklamlar sağ tık menüsünde)
        if (!menu && vis.Count >= 1) { autoPlayedUrl = vis[0].Url; if (autoTimer != null) autoTimer.Stop(); Play(vis[0], null); return; }
        if (!menu && vis.Count == 0 && rest.Count == 0)
        {
            SetStatus(OnAppPage ? "Önce bir sayfa açın: arayın ya da link yapıştırın." :
                "Henüz video yakalanmadı: sayfadaki oynatıcıda ▶ düğmesine basın, video yüklenince burada görünür. (Sağ tık: tanılama raporu)");
            return;
        }
        ContextMenuStrip m = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 10f), BackColor = Color.FromArgb(28, 28, 36), ForeColor = Color.White };
        m.Renderer = new DarkRenderer();
        bool first = true;
        foreach (MediaItem i in vis)
        {
            MediaItem it = i;
            int ago = (int)(DateTime.Now - it.Time).TotalSeconds;
            ToolStripMenuItem mi = new ToolStripMenuItem((first ? "★  " : "     ") + it.Label() +
                (vis.Count > 1 ? " · " + (ago < 60 ? ago + " sn önce" : ago / 60 + " dk önce") + " yakalandı" : "")) { ForeColor = Color.White };
            if (first) mi.Font = new Font(m.Font, FontStyle.Bold);
            mi.ToolTipText = it.Url;
            mi.Click += delegate { Play(it, null); };
            m.Items.Add(mi); first = false;
        }
        if (rest.Count > 0)
        {
            ToolStripMenuItem other = new ToolStripMenuItem("Diğer adresler (" + rest.Count + ") — kalite listeleri, olası reklamlar") { ForeColor = Color.FromArgb(190, 190, 200) };
            foreach (MediaItem i in rest)
            {
                MediaItem it = i;
                ToolStripMenuItem mi = new ToolStripMenuItem(it.Label() + " · " + it.Name) { ForeColor = Color.White };
                mi.Click += delegate { Play(it, null); };
                other.DropDownItems.Add(mi);
            }
            other.DropDown.BackColor = m.BackColor;
            m.Items.Add(other);
        }
        if (vis.Count + rest.Count > 0)
        {
            MediaItem best = vis.Count > 0 ? vis[0] : rest[0];
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem copy = new ToolStripMenuItem("En iyisinin linkini kopyala") { ForeColor = Color.FromArgb(190, 190, 200) };
            copy.Click += delegate { Clipboard.SetText(best.Url); SetStatus("Link panoya kopyalandı"); };
            m.Items.Add(copy);
        }
        else m.Items.Add(new ToolStripMenuItem("Henüz video yakalanmadı") { Enabled = false });
        ToolStripMenuItem rep = new ToolStripMenuItem("Tanılama raporunu kopyala (video / dublaj / altyazı gelmiyorsa)") { ForeColor = Color.FromArgb(190, 190, 200) };
        rep.Click += delegate { CopyReport(); };
        m.Items.Add(rep);
        m.Closed += delegate { BeginInvoke(new Action(m.Dispose)); };
        m.Show(watch, new Point(watch.Width - m.PreferredSize.Width, watch.Height + 2));
        AutoCloseMenu(m);
    }

    // ---------- Hızlı erişim ve favoriler (adres çubuğundaki düğmeler) ----------
    static string OriginOf(string u)
    {
        try { return new Uri(u).GetLeftPart(UriPartial.Authority) + "/"; } catch { return u; }
    }

    void UpdatePinFav()
    {
        bool web1 = !OnAppPage;
        pinBtn.Enabled = favBtn.Enabled = web1;
        bool pinned = web1 && Store.QuickLinks.Any(q => OriginOf(q.Url) == OriginOf(CurrentUrl));
        bool fav = web1 && Store.FindFavorite(CurrentUrl) != null;
        pinBtn.Active = pinned;
        favBtn.Active = fav;
        tips.SetToolTip(pinBtn, pinned ? "Bu site hızlı erişimde (kaldırmak için tıklayın)" : "Bu sitenin ana sayfasını hızlı erişime ekle: " + OriginOf(CurrentUrl));
        tips.SetToolTip(favBtn, fav ? "Favorilerde (çıkarmak için tıklayın)" : "Bu filmi favorilere ekle");
    }
    readonly ToolTip tips = new ToolTip();

    /// Sitenin ana sayfasını (bulunulan film sayfasını değil) hızlı erişime ekler / çıkarır
    async void TogglePin()
    {
        if (OnAppPage || web.CoreWebView2 == null) return;
        string origin = OriginOf(CurrentUrl);
        int idx = Store.QuickLinks.FindIndex(q => OriginOf(q.Url) == origin);
        if (idx >= 0)
        {
            string n = Store.QuickLinks[idx].Name;
            Store.QuickLinks.RemoveAt(idx); Store.SaveQuickLinks();
            SetStatus(n + " hızlı erişimden kaldırıldı");
        }
        else
        {
            string name = await SiteDisplayName();
            Store.QuickLinks.Add(new QuickLink { Name = name, Url = origin }); Store.SaveQuickLinks();
            SetStatus(name + " hızlı erişime eklendi: " + origin);
        }
        UpdatePinFav();
    }

    /// Sitenin adı: sayfanın kendi bildirdiği ad (og:site_name), yoksa alan adı (ör. ornekfilm.com → Ornekfilm)
    async Task<string> SiteDisplayName()
    {
        try
        {
            string r = await web.CoreWebView2.ExecuteScriptAsync("(function(){var m=document.querySelector('meta[property=\"og:site_name\"]');return m&&m.content?m.content.trim():''})()");
            string s = json.Deserialize<string>(r);
            if (!string.IsNullOrEmpty(s) && s.Length <= 30) return s;
        }
        catch { }
        try
        {
            Uri cu = new Uri(CurrentUrl);
            if (cu.HostNameType != UriHostNameType.Dns || !cu.Host.Contains(".")) return cu.Authority;   // IP adresi / yerel ad
        }
        catch { }
        string site = Media.SiteOf(CurrentUrl);
        string lbl = site.Split('.')[0];
        return lbl.Length > 0 ? char.ToUpperInvariant(lbl[0]) + lbl.Substring(1) : site;
    }

    /// Film sayfasını favorilere ekler / çıkarır (adres çubuğu, oynatıcı ya da geçmiş ekranından)
    async void ToggleFavorite(string pageUrl, string title, bool fromCurrentPage)
    {
        if (string.IsNullOrEmpty(pageUrl) || !pageUrl.StartsWith("http") || pageUrl.StartsWith(AppUrl)) return;
        Favorite f = Store.FindFavorite(pageUrl);
        if (f != null)
        {
            Store.RemoveFavorite(f);
            Toast(f.Title + " favorilerden çıkarıldı");
        }
        else
        {
            f = Store.AddFavorite(pageUrl, title);
            Toast(f.Title + " favorilere eklendi");
            if (f.Poster == null && fromCurrentPage)
            {
                // sayfanın kapak resmini favoriye indir
                string img = await OgImage();
                if (img != null)
                {
                    string ua = web.CoreWebView2.Settings.UserAgent, name = f.Id + "-fav.jpg", pu = pageUrl;
                    string saved = await Task.Run(() => Store.DownloadImage(img, pu, ua, name));
                    if (saved != null && Store.Favorites.Contains(f)) { f.Poster = saved; Store.SaveFavorites(); }
                }
            }
        }
        UpdatePinFav();
        SyncPlayerFav();
        if (OnAppPage) SendState();
    }

    void SyncPlayerFav()
    {
        if (player != null && !player.IsDisposed && playingPage != null) player.SetFavorite(Store.FindFavorite(playingPage) != null);
    }

    /// Bulunulan sayfanın kapak resmi adresi (og:image / twitter:image)
    async Task<string> OgImage()
    {
        try
        {
            string r = await web.CoreWebView2.ExecuteScriptAsync(
                "(function(){var q=function(s){var m=document.querySelector(s);return m&&m.content?new URL(m.content,location.href).href:null};" +
                "return q('meta[property=\"og:image\"]')||q('meta[name=\"og:image\"]')||q('meta[name=\"twitter:image\"]')||q('meta[property=\"twitter:image\"]')})()");
            string img = json.Deserialize<string>(r);
            return !string.IsNullOrEmpty(img) && img.StartsWith("http") ? img : null;
        }
        catch { return null; }
    }

    // ---------- Yedekle / geri yükle ----------
    /// Favoriler, geçmiş, hızlı erişim, aramalar, ayarlar ve kapak resimleri tek bir .vyedek dosyasına
    void Backup()
    {
        using (SaveFileDialog d = new SaveFileDialog
        {
            Title = "Yedeği kaydet", Filter = "Video Yakala yedeği (*.vyedek)|*.vyedek",
            FileName = "VideoYakala-yedek-" + DateTime.Now.ToString("yyyy-MM-dd") + ".vyedek",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                Dictionary<string, string> imgs = new Dictionary<string, string>();
                IEnumerable<string> names = Store.History.SelectMany(h => new[] { h.Poster, h.Frame })
                    .Concat(Store.Favorites.Select(f => f.Poster)).Where(x => !string.IsNullOrEmpty(x)).Distinct();
                foreach (string n in names)
                {
                    string p = Path.Combine(Store.ThumbDir, Path.GetFileName(n));
                    if (File.Exists(p)) imgs[Path.GetFileName(n)] = Convert.ToBase64String(File.ReadAllBytes(p));
                }
                Dictionary<string, object> b = new Dictionary<string, object>
                {
                    { "app", "VideoYakala" }, { "version", Version }, { "created", DateTime.Now.ToString("o") },
                    { "settings", Store.Settings }, { "history", Store.History }, { "favorites", Store.Favorites },
                    { "quick", Store.QuickLinks }, { "searches", Store.Searches }, { "images", imgs }
                };
                JavaScriptSerializer big = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                File.WriteAllText(d.FileName, big.Serialize(b), new UTF8Encoding(false));
                Toast("Yedek kaydedildi: " + Store.Favorites.Count + " favori, " + Store.History.Count + " izleme kaydı, " + Store.QuickLinks.Count + " hızlı erişim");
            }
            catch (Exception ex) { Toast("Yedek kaydedilemedi: " + ex.Message); }
        }
    }

    /// Yedeği geri yükler: mevcut verilerin üzerine yazmaz, birleştirir (yeni olanlar eklenir, geçmişte daha yeni kayıt kalır)
    void Restore()
    {
        using (OpenFileDialog d = new OpenFileDialog
        {
            Title = "Yedeği geri yükle", Filter = "Video Yakala yedeği (*.vyedek)|*.vyedek|Tüm dosyalar (*.*)|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                JavaScriptSerializer big = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                Dictionary<string, object> m = big.Deserialize<Dictionary<string, object>>(File.ReadAllText(d.FileName, Encoding.UTF8));
                if (m == null || Str(m, "app") != "VideoYakala") { Toast("Bu dosya bir Video Yakala yedeği değil"); return; }
                int nf = 0, nh = 0, nq = 0;
                if (m.ContainsKey("favorites") && m["favorites"] != null)
                    foreach (Favorite f in big.ConvertToType<List<Favorite>>(m["favorites"]))
                        if (f != null && f.Id != null && f.PageUrl != null && f.PageUrl.StartsWith("http") && Store.FindFavoriteById(f.Id) == null) { Store.Favorites.Add(f); nf++; }
                if (m.ContainsKey("history") && m["history"] != null)
                    foreach (HistoryEntry h in big.ConvertToType<List<HistoryEntry>>(m["history"]))
                    {
                        if (h == null || h.Id == null || h.PageUrl == null || !h.PageUrl.StartsWith("http")) continue;
                        HistoryEntry ex = Store.FindById(h.Id);
                        if (ex == null) { Store.History.Add(h); nh++; }
                        else if (h.LastWatched > ex.LastWatched) { Store.History[Store.History.IndexOf(ex)] = h; nh++; }
                    }
                if (m.ContainsKey("quick") && m["quick"] != null)
                    foreach (QuickLink q in big.ConvertToType<List<QuickLink>>(m["quick"]))
                        if (q != null && q.Url != null && q.Url.StartsWith("http") && !Store.QuickLinks.Any(x => x.Url == q.Url)) { Store.QuickLinks.Add(q); nq++; }
                if (m.ContainsKey("searches") && m["searches"] != null)
                    foreach (string s in big.ConvertToType<List<string>>(m["searches"]))
                        if (!string.IsNullOrEmpty(s) && !Store.Searches.Contains(s)) Store.Searches.Add(s);
                if (m.ContainsKey("settings") && m["settings"] != null)
                {
                    Settings st = big.ConvertToType<Settings>(m["settings"]);
                    if (st != null) Store.Settings = st;
                }
                if (m.ContainsKey("images") && m["images"] is Dictionary<string, object>)
                    foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)m["images"])
                    {
                        string name = Path.GetFileName(kv.Key);
                        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[0-9a-f]{16}-(kapak|kare|fav)\.jpg$")) continue;
                        string p = Path.Combine(Store.ThumbDir, name);
                        if (!File.Exists(p)) try { File.WriteAllBytes(p, Convert.FromBase64String((string)kv.Value)); } catch { }
                    }
                Store.History = Store.History.OrderByDescending(h => h.LastWatched).Take(200).ToList();
                Store.Favorites = Store.Favorites.OrderByDescending(f => f.Added).ToList();
                if (Store.Searches.Count > 12) Store.Searches.RemoveRange(12, Store.Searches.Count - 12);
                Store.SaveHistory(); Store.SaveFavorites(); Store.SaveQuickLinks(); Store.SaveSearches(); Store.SaveSettings();
                SendState();
                UpdatePinFav();
                Toast("Geri yüklendi: " + nf + " yeni favori, " + nh + " izleme kaydı, " + nq + " hızlı erişim");
            }
            catch (Exception ex) { Toast("Yedek okunamadı: " + ex.Message); }
        }
    }

    /// Tanılama raporunu panoya kopyalar ve veri klasörüne kaydeder
    void CopyReport()
    {
        string header = "Sayfa: " + Diag.Short(CurrentUrl) + "\r\nYakalanan video: " + found.Count + ", altyazı dosyası: " + subsFound.Count +
                        "\r\nWebView2: " + (env != null ? env.BrowserVersionString : "?");
        string rep = Diag.Report(header);
        try { Clipboard.SetText(rep); } catch { }
        try { File.WriteAllText(Path.Combine(Program.DataDir, "tanilama.txt"), rep, Encoding.UTF8); } catch { }
        SetStatus("Tanılama raporu panoya kopyalandı (ayrıca " + Path.Combine(Program.DataDir, "tanilama.txt") + ")");
    }

    /// Odaklanınca / varsayılan düğme olunca beyaz çerçeve çizmeyen düz düğme
    class FlatButton : Button
    {
        public FlatButton() { SetStyle(ControlStyles.Selectable, false); }
        protected override bool ShowFocusCues { get { return false; } }
        public override void NotifyDefault(bool value) { base.NotifyDefault(false); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    /// Açık menü: sayfa alanına (ayrı süreçteki tarayıcıya) tıklanınca da kapansın
    void AutoCloseMenu(ContextMenuStrip m)
    {
        Timer watcher = new Timer { Interval = 60 };
        bool wasDown = true;   // menüyü açan tıklama bırakılana kadar bekle
        EventHandler deact = null;
        deact = delegate { m.Close(); };
        Deactivate += deact;
        watcher.Tick += delegate
        {
            if (!m.Visible) return;
            bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (down && !wasDown)
            {
                Point p = Cursor.Position;
                if (!InMenu(m, p)) m.Close();
            }
            wasDown = down;
        };
        m.Closed += delegate { watcher.Stop(); watcher.Dispose(); Deactivate -= deact; };
        watcher.Start();
    }

    static bool InMenu(ToolStripDropDown d, Point p)
    {
        if (d.Visible && d.Bounds.Contains(p)) return true;
        foreach (ToolStripItem it in d.Items)
        {
            ToolStripMenuItem mi = it as ToolStripMenuItem;
            if (mi != null && mi.HasDropDownItems && mi.DropDown.Visible && InMenu(mi.DropDown, p)) return true;
        }
        return false;
    }

    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Color.White; base.OnRenderArrow(e); }
    }
    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Color.FromArgb(52, 52, 66); } }
        public override Color MenuItemBorder { get { return Color.FromArgb(52, 52, 66); } }
        public override Color MenuBorder { get { return Color.FromArgb(50, 50, 62); } }
        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(28, 28, 36); } }
        public override Color SeparatorDark { get { return Color.FromArgb(50, 50, 62); } }
        public override Color SeparatorLight { get { return Color.FromArgb(28, 28, 36); } }
        public override Color ImageMarginGradientBegin { get { return Color.FromArgb(28, 28, 36); } }
        public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(28, 28, 36); } }
        public override Color ImageMarginGradientEnd { get { return Color.FromArgb(28, 28, 36); } }
    }

    // ---------- Oynatma ----------
    /// Sayfadan yakalanan videoyu oynat (history = geçmişten devam ederken kayıt)
    async void Play(MediaItem item, HistoryEntry fromHistory, bool auto = false)
    {
        string pageUrl, title;
        if (fromHistory != null) { pageUrl = fromHistory.PageUrl; title = fromHistory.Title; }
        else
        {
            PauseBrowser();
            pageUrl = OnAppPage ? item.Url : CurrentUrl;
            title = OnAppPage ? item.Name : web.CoreWebView2.DocumentTitle;
        }
        if (item.Ext == "m3u8" && item.Variants.Count == 0 && item.Renditions.Count == 0) await InspectInto(item);

        // Altyazılar: yayının kendi altyazı kanalları + sitenin yüklediği / sayfada yazılı dosyalar
        List<SubtitleSource> subs;
        if (fromHistory == null)
        {
            await ScanPageSubtitles();
            subs = SubtitlesFor();
        }
        else subs = (fromHistory.Subtitles ?? new List<SubtitleSource>()).ToList();

        HistoryEntry h = fromHistory;
        if (Store.Settings.SaveHistory)
        {
            h = Store.Touch(pageUrl, title, item);
            if (fromHistory == null)
            {
                h.Subtitles = subs.Where(s => s.Kind == "file").ToList();
                Store.SaveHistory();
                GrabPoster(h);
            }
        }
        double startAt = 0;
        if (h != null && Store.Settings.Resume && h.Duration > 120 && h.Position > 30 && h.Position < h.Duration - 90) startAt = h.Position;

        string cookie = await CookieHeader(item.Url);
        if (player == null || player.IsDisposed)
        {
            player = new PlayerForm(env);
            player.Progress += OnPlayerProgress;
            player.FrameSaved += (id, file) =>
            {
                HistoryEntry e = Store.FindById(id);
                if (e != null) { e.Frame = file; Store.SaveHistory(); }
            };
            player.OpenPageRequested += id =>
            {
                HistoryEntry e = Store.FindById(id ?? "");
                if (e != null) { Navigate(e.PageUrl); Activate(); }
            };
            player.Stopped += id => { playingId = null; playingPage = null; UpdateWatch(); Store.SaveHistory(); if (OnAppPage) SendState(); };
            player.ReportRequested += CopyReport;
            player.FavoriteRequested += (pu, tt) => ToggleFavorite(pu, tt, false);
        }
        playingId = h != null ? h.Id : null;
        playingPage = pageUrl; playPos = startAt; playDur = item.Duration;
        // "İzle'ye basınca siteden ayrıl" açıkken oynatıcı tam ekran açılır, site arka planda kapatılır
        bool leave = fromHistory == null && Store.Settings.LeavePageOnPlay;
        player.Show();
        player.BringToFrontNow();
        await player.Play(new PlayerForm.PlayRequest
        {
            Item = item, Title = h != null ? h.Title : Store.CleanTitle(title, pageUrl), Site = Store.SiteName(pageUrl),
            PageUrl = pageUrl, Cookie = cookie, HistoryId = playingId, StartAt = startAt,
            Quality = Store.Settings.Quality, FullScreen = Store.Settings.OpenMode != "window",
            Favorite = Store.FindFavorite(pageUrl) != null,
            // yayının kendi altyazı kanallarını oynatıcı (hls.js) doğrudan okur; burada yalnızca ayrı dosyalar
            Subs = subs.Where(s => s.Kind == "file").ToList()
        });
        UpdateWatch();
        Diag.Add("İZLE: " + item.Ext + " — " + Diag.Short(item.Url) + " | ses kanalı: " + item.Audio.Count + ", yayın altyazısı: " +
            item.SubRenditions.Count + ", dosya altyazısı: " + subs.Count(s => s.Kind == "file"));
        if (leave)
        {
            ShowApp("ana", false);           // siteyi arka planda kapat, ana pencereyi öne getirme
            player.BringToFrontNow();
            // sayfa geçişi bitince de oynatıcı önde kalsın
            Timer t = new Timer { Interval = 700 };
            t.Tick += delegate { t.Stop(); t.Dispose(); if (player != null && !player.IsDisposed && player.Visible) player.BringToFrontNow(); };
            t.Start();
        }
        else player.BringToFrontNow();
    }

    void OnPlayerProgress(string id, double pos, double dur, string quality, bool playing)
    {
        if (pos >= 0) { playPos = pos; if (dur > 0) playDur = dur; }
        UpdateWatch();
        HistoryEntry h = id == null ? null : Store.FindById(id);
        if (h == null) return;
        if (pos >= 0) { h.Position = pos; if (dur > 0 && !double.IsInfinity(dur)) h.Duration = dur; h.LastWatched = Store.Now(); }
        if (!string.IsNullOrEmpty(quality)) h.Quality = quality;
        if ((DateTime.Now - lastHistorySave).TotalSeconds > 10 || !playing)
        {
            lastHistorySave = DateTime.Now;
            Store.SaveHistory();
        }
    }

    /// Geçmişten devam: kayıtlı video adresini dener, yoksa sayfayı açar.
    void Resume(HistoryEntry h)
    {
        if (string.IsNullOrEmpty(h.MediaUrl)) { Navigate(h.PageUrl); return; }
        MediaItem m = new MediaItem
        {
            Url = h.MediaUrl, Ext = h.MediaExt ?? Media.DetectExt(h.MediaUrl, null) ?? "mp4", Referer = h.MediaReferer ?? h.PageUrl,
            UserAgent = h.MediaUserAgent, Name = h.Title, Host = Media.HostOf(h.MediaUrl), Duration = (int)h.Duration
        };
        Play(m, h);
    }

    /// Sayfanın kapak resmini (og:image) alıp geçmiş kaydına ekler.
    async void GrabPoster(HistoryEntry h)
    {
        try
        {
            string r = await web.CoreWebView2.ExecuteScriptAsync(
                "(function(){var q=function(s){var m=document.querySelector(s);return m&&m.content?new URL(m.content,location.href).href:null};" +
                "return q('meta[property=\"og:image\"]')||q('meta[name=\"og:image\"]')||q('meta[name=\"twitter:image\"]')||q('meta[property=\"twitter:image\"]')})()");
            string img = json.Deserialize<string>(r);
            if (string.IsNullOrEmpty(img) || !img.StartsWith("http")) return;
            string pageUrl = h.PageUrl, ua = web.CoreWebView2.Settings.UserAgent, name = h.Id + "-kapak.jpg";
            string saved = await Task.Run(() => Store.DownloadImage(img, pageUrl, ua, name));
            if (saved != null) { h.Poster = saved; Store.SaveHistory(); }
        }
        catch { }
    }

    void PauseBrowser()
    {
        const string js = "document.querySelectorAll('video,audio').forEach(function(v){try{v.pause()}catch(e){}})";
        try { web.CoreWebView2.ExecuteScriptAsync(js); } catch { }
        foreach (CoreWebView2Frame f in frames.ToArray())
        {
            try { f.ExecuteScriptAsync(js); } catch { }
        }
    }

    void SetStatus(string t) { notice.Show(t); }
}
