using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

/// Kullanıcı ayarları (ayarlar.json)
class Settings
{
    public bool AdBlock { get; set; }
    public bool PopupBlock { get; set; }
    public bool LeavePageOnPlay { get; set; }
    public string Quality { get; set; }        // auto | max | 1080 | 720 | 480
    public bool Resume { get; set; }
    public bool StartFullScreen { get; set; }
    public string Engine { get; set; }         // ddg | google | bing
    public bool SaveHistory { get; set; }
    public bool AutoWatch { get; set; }        // video başlayınca İzle'ye basmadan aç
    public string OpenMode { get; set; }       // video açılınca: full (tam ekran) | window (pencerede)

    public Settings()
    {
        AutoWatch = true; OpenMode = "full";
        AdBlock = true; PopupBlock = true; LeavePageOnPlay = false; Quality = "auto";
        Resume = true; StartFullScreen = false; Engine = "ddg"; SaveHistory = true;
    }

    public string SearchUrl(string q)
    {
        string e = Uri.EscapeDataString(q);
        if (Engine == "google") return "https://www.google.com/search?q=" + e;
        if (Engine == "bing") return "https://www.bing.com/search?q=" + e;
        return "https://duckduckgo.com/?q=" + e;
    }
}

/// Favorilere eklenen film / dizi sayfası
class Favorite
{
    public string Id { get; set; }
    public string PageUrl { get; set; }
    public string Title { get; set; }
    public string Site { get; set; }
    public string Poster { get; set; }     // favoriye ait kapak resmi (geçmiş silinse de kalır)
    public long Added { get; set; }
}

/// Ana sayfadaki hızlı erişim kutucuğu
class QuickLink
{
    public string Name { get; set; }
    public string Url { get; set; }

    public static List<QuickLink> Defaults()
    {
        return new List<QuickLink>
        {
            new QuickLink { Name = "Internet Archive", Url = "https://archive.org/details/feature_films" },
            new QuickLink { Name = "Vimeo", Url = "https://vimeo.com/watch" },
            new QuickLink { Name = "Dailymotion", Url = "https://www.dailymotion.com/" }
        };
    }
}

/// İzleme geçmişindeki bir kayıt (sayfa başına bir kayıt)
class HistoryEntry
{
    public string Id { get; set; }
    public string PageUrl { get; set; }
    public string Title { get; set; }
    public string Site { get; set; }
    public string Poster { get; set; }      // sayfanın kapak resmi (yerel dosya adı)
    public string Frame { get; set; }       // videodan alınan kare (yerel dosya adı)
    public long FirstWatched { get; set; }  // unix ms
    public long LastWatched { get; set; }
    public double Position { get; set; }    // saniye
    public double Duration { get; set; }
    public string Quality { get; set; }     // en son oynatılan kalite, ör. 1080p
    public int Count { get; set; }
    // Son oynatılan video adresi (süreli olabilir; açılmazsa sayfa yeniden açılır)
    public string MediaUrl { get; set; }
    public string MediaExt { get; set; }
    public string MediaReferer { get; set; }
    public string MediaUserAgent { get; set; }
    // Sitenin yüklediği altyazı dosyaları (geçmişten devam ederken de gösterilsin)
    public List<SubtitleSource> Subtitles { get; set; }
}

static class Store
{
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
    public static Settings Settings = new Settings();
    public static List<HistoryEntry> History = new List<HistoryEntry>();
    public static List<string> Searches = new List<string>();
    public static List<QuickLink> QuickLinks = new List<QuickLink>();
    public static List<Favorite> Favorites = new List<Favorite>();

    static string F(string n) { return Path.Combine(Program.DataDir, n); }
    public static string ThumbDir { get { string d = F("kapaklar"); Directory.CreateDirectory(d); return d; } }

    public static void Load()
    {
        Settings = Read<Settings>("ayarlar.json") ?? new Settings();
        History = Read<List<HistoryEntry>>("gecmis.json") ?? new List<HistoryEntry>();
        foreach (HistoryEntry h in History) h.Title = CleanTitle(h.Title, h.PageUrl);   // eski kayıtların başlıklarını da düzelt
        Searches = Read<List<string>>("aramalar.json") ?? new List<string>();
        QuickLinks = Read<List<QuickLink>>("hizli-erisim.json") ?? QuickLink.Defaults();
        Favorites = Read<List<Favorite>>("favoriler.json") ?? new List<Favorite>();
    }

    static T Read<T>(string name) where T : class
    {
        try { string p = F(name); return File.Exists(p) ? Json.Deserialize<T>(File.ReadAllText(p, Encoding.UTF8)) : null; }
        catch { return null; }
    }

    static void Write(string name, object o)
    {
        try
        {
            string p = F(name), tmp = p + ".tmp";
            File.WriteAllText(tmp, Json.Serialize(o), Encoding.UTF8);
            if (File.Exists(p)) File.Delete(p);
            File.Move(tmp, p);
        }
        catch { }
    }

    public static void SaveSettings() { Write("ayarlar.json", Settings); }
    public static void SaveHistory() { Write("gecmis.json", History); }
    public static void SaveSearches() { Write("aramalar.json", Searches); }
    public static void SaveQuickLinks() { Write("hizli-erisim.json", QuickLinks); }
    public static void SaveFavorites() { Write("favoriler.json", Favorites); }

    public static Favorite FindFavorite(string pageUrl) { string id = IdOf(pageUrl); return Favorites.FirstOrDefault(f => f.Id == id); }
    public static Favorite FindFavoriteById(string id) { return Favorites.FirstOrDefault(f => f.Id == id); }

    public static Favorite AddFavorite(string pageUrl, string title)
    {
        Favorite f = FindFavorite(pageUrl);
        if (f != null) return f;
        f = new Favorite { Id = IdOf(pageUrl), PageUrl = pageUrl, Title = CleanTitle(title, pageUrl), Site = SiteName(pageUrl), Added = Now() };
        // geçmişte kapak resmi / video karesi varsa favoriye kopyala
        HistoryEntry h = Find(pageUrl);
        string src = h == null ? null : (h.Poster ?? h.Frame);
        if (src != null)
        {
            try { File.Copy(Path.Combine(ThumbDir, src), Path.Combine(ThumbDir, f.Id + "-fav.jpg"), true); f.Poster = f.Id + "-fav.jpg"; } catch { }
        }
        Favorites.Insert(0, f);
        SaveFavorites();
        return f;
    }

    public static void RemoveFavorite(Favorite f)
    {
        Favorites.Remove(f);
        if (!string.IsNullOrEmpty(f.Poster)) try { File.Delete(Path.Combine(ThumbDir, f.Poster)); } catch { }
        SaveFavorites();
    }

    /// Arayüzden gelen hızlı erişim listesini denetleyip kaydeder (yalnızca http/https adresler, en fazla 40)
    public static void SetQuickLinks(System.Collections.IEnumerable items)
    {
        List<QuickLink> list = new List<QuickLink>();
        foreach (object o in items)
        {
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d == null) continue;
            string name = (d.ContainsKey("Name") ? d["Name"] as string : null) ?? "";
            string url = ((d.ContainsKey("Url") ? d["Url"] as string : null) ?? "").Trim();
            if (url.Length > 0 && !url.StartsWith("http://") && !url.StartsWith("https://")) url = "https://" + url;
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) continue;
            name = name.Trim();
            if (name.Length == 0) name = SiteName(url);
            if (name.Length > 40) name = name.Substring(0, 40);
            list.Add(new QuickLink { Name = name, Url = u.AbsoluteUri });
            if (list.Count >= 40) break;
        }
        QuickLinks = list;
        SaveQuickLinks();
    }

    public static string IdOf(string pageUrl)
    {
        using (MD5 md5 = MD5.Create())
            return string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes(pageUrl ?? "")).Take(8).Select(b => b.ToString("x2")).ToArray());
    }

    public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

    public static HistoryEntry Find(string pageUrl)
    {
        string id = IdOf(pageUrl);
        return History.FirstOrDefault(h => h.Id == id);
    }

    public static HistoryEntry FindById(string id) { return History.FirstOrDefault(h => h.Id == id); }

    /// Oynatma başlarken kaydı oluşturur / günceller ve en üste taşır.
    public static HistoryEntry Touch(string pageUrl, string title, MediaItem m)
    {
        HistoryEntry h = Find(pageUrl);
        if (h == null)
        {
            h = new HistoryEntry { Id = IdOf(pageUrl), PageUrl = pageUrl, FirstWatched = Now() };
            History.Insert(0, h);
        }
        else { History.Remove(h); History.Insert(0, h); }
        h.Title = CleanTitle(title, pageUrl);
        h.Site = SiteName(pageUrl);
        h.LastWatched = Now();
        h.Count++;
        if (m != null)
        {
            h.MediaUrl = m.Url; h.MediaExt = m.Ext; h.MediaReferer = m.Referer; h.MediaUserAgent = m.UserAgent;
            if (m.Duration > 0 && h.Duration <= 0) h.Duration = m.Duration;
        }
        while (History.Count > 200) RemoveEntry(History[History.Count - 1]);
        SaveHistory();
        return h;
    }

    public static void RemoveEntry(HistoryEntry h)
    {
        History.Remove(h);
        foreach (string f in new[] { h.Poster, h.Frame })
            if (!string.IsNullOrEmpty(f)) try { File.Delete(Path.Combine(ThumbDir, f)); } catch { }
    }

    public static void ClearHistory()
    {
        History.Clear();
        SaveHistory();
        try { foreach (string f in Directory.GetFiles(ThumbDir)) File.Delete(f); } catch { }
    }

    public static void AddSearch(string q)
    {
        q = q.Trim();
        if (q.Length == 0) return;
        Searches.RemoveAll(s => s.Equals(q, StringComparison.OrdinalIgnoreCase));
        Searches.Insert(0, q);
        if (Searches.Count > 12) Searches.RemoveRange(12, Searches.Count - 12);
        SaveSearches();
    }

    /// "Film Adı izle | SiteAdı" gibi başlıklardaki site adını ayıklar.
    public static string CleanTitle(string title, string pageUrl)
    {
        string t = (title ?? "").Trim();
        if (t.Length == 0 || t.StartsWith("http")) return Media.FileName(pageUrl);
        // Ayraçtan sonrası genelde site adı ve slogandır: ilk parçayı al
        foreach (string sep in new[] { " | ", " – ", " — ", " :: ", " » " })
        {
            int i = t.IndexOf(sep, StringComparison.Ordinal);
            if (i >= 2) t = t.Substring(0, i).Trim();
        }
        // Sondaki "izle", "Full HD izle", "Türkçe Dublaj izle" gibi ekler
        string prev;
        do
        {
            prev = t;
            t = System.Text.RegularExpressions.Regex.Replace(t,
                @"\s+(izle|online izle|full ?hd|hd|1080p|720p|tek parça|türkçe dublaj|türkçe altyazılı|altyazılı|dublaj)\s*$", "",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant).Trim();
        } while (t != prev && t.Length > 2);
        return t.Length >= 2 ? t : (title ?? "").Trim();
    }

    public static string SiteName(string url)
    {
        string h = Media.HostOf(url);
        if (h.StartsWith("www.")) h = h.Substring(4);
        return h;
    }

    /// Kapak resmini indirip yerel klasöre kaydeder (sayfanın Referer'i ile).
    public static string DownloadImage(string url, string referer, string ua, string fileName)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Timeout = 10000; r.ReadWriteTimeout = 10000;
            if (!string.IsNullOrEmpty(referer)) r.Referer = referer;
            if (!string.IsNullOrEmpty(ua)) r.UserAgent = ua;
            using (WebResponse resp = r.GetResponse())
            {
                if (!(resp.ContentType ?? "").StartsWith("image/")) return null;
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    if (ms.Length < 2000 || ms.Length > 8 * 1024 * 1024) return null;
                    File.WriteAllBytes(Path.Combine(ThumbDir, fileName), ms.ToArray());
                    return fileName;
                }
            }
        }
        catch { return null; }
    }
}
