using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

/// Yakalanan bir video adresi ve oynatırken gereken bilgiler.
class MediaItem
{
    public string Url, Ext, Name, Host, Referer, UserAgent;
    public long Size;
    public bool Ad, Master, Inspected;
    public string VariantOf;
    public List<string> Qualities = new List<string>();
    public List<Media.Variant> Variants = new List<Media.Variant>();
    public List<Media.Rendition> Renditions = new List<Media.Rendition>();   // ses (dublaj) ve altyazı kanalları
    public string MasterText;                                                // ana liste metni (ses seçimi için yeniden yazılır)
    public int Duration;
    public List<Media.Rendition> Audio { get { return Renditions.Where(r => r.Type == "AUDIO").ToList(); } }
    public List<Media.Rendition> SubRenditions { get { return Renditions.Where(r => r.Type == "SUBTITLES" && !string.IsNullOrEmpty(r.Uri)).ToList(); } }
    public DateTime Time = DateTime.Now;

    public bool IsPlaylist { get { return Ext == "m3u8" || Ext == "mpd"; } }

    public string Label()
    {
        StringBuilder sb = new StringBuilder();
        if (Ext == "m3u8") sb.Append(Master ? "Yayın · tüm kaliteler" : "Yayın listesi");
        else if (Ext == "mpd") sb.Append("Yayın (DASH)");
        else sb.Append("Video dosyası (" + Ext.ToUpperInvariant() + ")");
        if (Qualities.Count > 0) sb.Append(" · " + string.Join("/", Qualities.Take(4).ToArray()));
        if (Duration > 0) sb.Append(" · " + Media.FormatDuration(Duration));
        if (Size > 0) sb.Append(" · " + Media.FormatSize(Size));
        sb.Append(" · " + Host);
        if (Ad) sb.Append(" · reklam olabilir");
        return sb.ToString();
    }
}

static class Media
{
    static readonly Regex ExtRe = new Regex(@"\.(m3u8|mpd|mp4|m4v|webm|mkv|mov|flv)(?=$|[?#&/])", RegexOptions.IgnoreCase);
    static readonly Regex SegRe = new Regex(@"\.(ts|m4s|m4a|aac|vtt|srt|key|jpg|png|webp|gif|js|css|json)(?=$|[?#&])", RegexOptions.IgnoreCase);
    static readonly Dictionary<string, string> Ct = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "application/vnd.apple.mpegurl", "m3u8" }, { "application/x-mpegurl", "m3u8" }, { "audio/mpegurl", "m3u8" },
        { "audio/x-mpegurl", "m3u8" }, { "application/dash+xml", "mpd" }, { "video/mp4", "mp4" }, { "video/webm", "webm" },
        { "video/x-matroska", "mkv" }, { "video/quicktime", "mov" }, { "video/x-flv", "flv" }, { "video/x-m4v", "mp4" }
    };
    static readonly string[] AdWords = { "/ads/", "/ad/", "vast", "preroll", "pre-roll", "doubleclick", "adserver", "/banner",
        "popunder", "imasdk", "googlesyndication", "adsystem", "/promo/" };

    /// Ağ yanıtı bir video / yayın listesi mi? Değilse null.
    public static string DetectExt(string url, string contentType)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        Match m = ExtRe.Match(url);
        string ct = (contentType ?? "").Split(';')[0].Trim();
        if (ct.Equals("video/mp2t", StringComparison.OrdinalIgnoreCase)) return null; // tek HLS parçası
        string ext;
        if (m.Success) ext = m.Groups[1].Value.ToLowerInvariant();
        else if (!Ct.TryGetValue(ct, out ext)) return null;
        else if (SegRe.IsMatch(url)) return null; // parça dosyası
        if (ext == "m4v") ext = "mp4";
        return ext;
    }

    public static bool LooksLikeAd(string u)
    {
        string l = u.ToLowerInvariant();
        return AdWords.Any(w => l.Contains(w));
    }

    public static string FileName(string u)
    {
        try
        {
            string p = new Uri(u).AbsolutePath;
            string n = p.Substring(p.LastIndexOf('/') + 1);
            return n.Length > 0 ? Uri.UnescapeDataString(n) : u;
        }
        catch { return u; }
    }

    public static string HostOf(string u)
    {
        try { return new Uri(u).Authority; } catch { return ""; }
    }

    /// "www.site.com" ile "cdn.site.com" aynı site sayılır.
    public static string SiteOf(string u)
    {
        try
        {
            string h = new Uri(u).Host;
            string[] p = h.Split('.');
            if (p.Length <= 2) return h;
            string last2 = p[p.Length - 2] + "." + p[p.Length - 1];
            // co.uk, com.tr gibi uzantılar
            if (p[p.Length - 2].Length <= 3 && p[p.Length - 1].Length == 2 && p.Length >= 3) return p[p.Length - 3] + "." + last2;
            return last2;
        }
        catch { return ""; }
    }

    public static string FormatSize(long b)
    {
        if (b >= 1000000000) return (b / 1e9).ToString("0.00") + " GB";
        if (b >= 1000000) return (b / 1000000) + " MB";
        return (b / 1000) + " KB";
    }

    public static string FormatDuration(int s)
    {
        int h = s / 3600, m = s % 3600 / 60, ss = s % 60;
        return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, ss) : string.Format("{0}:{1:00}", m, ss);
    }

    public class Variant
    {
        public int Height;
        public long Bandwidth;
        public string Url;
    }

    /// Ana listedeki #EXT-X-MEDIA satırı: alternatif ses (dublaj) ya da altyazı
    public class Rendition
    {
        public string Type, Group, Name, Lang, Uri;
        public bool Default;
    }

    public class PlaylistInfo
    {
        public List<Variant> VariantList = new List<Variant>();
        public List<Rendition> Renditions = new List<Rendition>();
        public string Text;
        public bool IsMaster;
        public List<string> Variants = new List<string>();
        public List<string> Qualities = new List<string>();
        public int Duration;
    }

    /// HLS listesini okuyup kaliteleri ve alt listeleri çıkarır (tarayıcıyla aynı başlıklarla).
    public static PlaylistInfo InspectPlaylist(MediaItem f, string cookie)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(f.Url);
            r.Timeout = 8000; r.ReadWriteTimeout = 8000;
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (!string.IsNullOrEmpty(f.UserAgent)) r.UserAgent = f.UserAgent;
            if (!string.IsNullOrEmpty(f.Referer)) r.Referer = f.Referer;
            if (!string.IsNullOrEmpty(cookie)) r.Headers["Cookie"] = cookie;
            string text;
            using (WebResponse resp = r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                char[] buf = new char[400000];
                int n = sr.ReadBlock(buf, 0, buf.Length);
                text = new string(buf, 0, n);
            }
            if (!text.Contains("#EXTM3U")) return null;
            PlaylistInfo info = new PlaylistInfo();
            info.IsMaster = text.Contains("#EXT-X-STREAM-INF");
            Uri baseUri = new Uri(f.Url);
            double dur = 0;
            Variant pending = null;
            foreach (string raw in text.Split('\n'))
            {
                string l = raw.Trim();
                if (l.Length == 0) continue;
                if (info.IsMaster)
                {
                    if (l.StartsWith("#EXT-X-STREAM-INF"))
                    {
                        Match m = Regex.Match(l, @"RESOLUTION=\d+x(\d+)");
                        if (m.Success && !info.Qualities.Contains(m.Groups[1].Value + "p")) info.Qualities.Add(m.Groups[1].Value + "p");
                        pending = new Variant { Height = m.Success ? int.Parse(m.Groups[1].Value) : 0 };
                        Match bw = Regex.Match(l, @"[^-]BANDWIDTH=(\d+)");
                        if (bw.Success) pending.Bandwidth = long.Parse(bw.Groups[1].Value);
                    }
                    if (!l.StartsWith("#"))
                    {
                        AddAbs(info.Variants, baseUri, l);
                        if (pending != null && info.Variants.Count > 0)
                        {
                            pending.Url = info.Variants[info.Variants.Count - 1];
                            if (pending.Height > 0 && !info.VariantList.Any(v => v.Height == pending.Height)) info.VariantList.Add(pending);
                            pending = null;
                        }
                    }
                    foreach (Match mm in Regex.Matches(l, "URI=\"([^\"]+)\"")) AddAbs(info.Variants, baseUri, mm.Groups[1].Value);
                    if (l.StartsWith("#EXT-X-MEDIA:"))
                    {
                        Dictionary<string, string> a = Attrs(l);
                        Rendition rd = new Rendition { Type = Get(a, "TYPE"), Group = Get(a, "GROUP-ID"), Name = Get(a, "NAME"), Lang = Get(a, "LANGUAGE"), Default = Get(a, "DEFAULT") == "YES" };
                        string u = Get(a, "URI");
                        if (!string.IsNullOrEmpty(u)) try { rd.Uri = new Uri(baseUri, u).AbsoluteUri; } catch { }
                        if (rd.Type == "AUDIO" || rd.Type == "SUBTITLES") info.Renditions.Add(rd);
                    }
                }
                else if (l.StartsWith("#EXTINF:"))
                {
                    double d;
                    string v = l.Substring(8).Split(',')[0];
                    if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) dur += d;
                }
            }
            info.Qualities.Sort((a, b) => int.Parse(b.TrimEnd('p')).CompareTo(int.Parse(a.TrimEnd('p'))));
            info.VariantList.Sort((a, b) => b.Height.CompareTo(a.Height));
            info.Duration = (int)Math.Round(dur);
            if (info.IsMaster) info.Text = text;
            return info;
        }
        catch { return null; }
    }

    static void AddAbs(List<string> list, Uri b, string rel)
    {
        try { list.Add(new Uri(b, rel).AbsoluteUri); } catch { }
    }

    // ---------------- Ses (dublaj) seçimi ----------------

    static readonly Regex AttrRe = new Regex("([A-Z0-9-]+)=(\"[^\"]*\"|[^,]*)");

    public static Dictionary<string, string> Attrs(string line)
    {
        Dictionary<string, string> d = new Dictionary<string, string>();
        int c = line.IndexOf(':');
        foreach (Match m in AttrRe.Matches(c >= 0 ? line.Substring(c + 1) : line))
            d[m.Groups[1].Value] = m.Groups[2].Value.Trim('"');
        return d;
    }

    static string Get(Dictionary<string, string> d, string k) { string v; return d.TryGetValue(k, out v) ? v : null; }

    static string Abs(Uri b, string u) { try { return new Uri(b, u).AbsoluteUri; } catch { return u; } }

    static string AbsUriAttr(string line, Uri b)
    {
        return Regex.Replace(line, "URI=\"([^\"]+)\"", m => "URI=\"" + Abs(b, m.Groups[1].Value) + "\"");
    }

    // ---------------- Oynatıcı aracısı ----------------

    public class ProxyResult
    {
        public int Status = 502;
        public string ContentType, ContentRange, Error;
        public byte[] Body;
    }

    /// Yayın parçasını / listesini sitenin oynatıcısıyla aynı başlıklarla indirir.
    public static ProxyResult ProxyFetch(string url, string referer, string ua, string cookie, string range)
    {
        ProxyResult r = new ProxyResult();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url);
                q.Timeout = 20000; q.ReadWriteTimeout = 20000;
                q.AllowAutoRedirect = true;
                q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                q.Accept = "*/*";
                if (!string.IsNullOrEmpty(ua)) q.UserAgent = ua;
                if (!string.IsNullOrEmpty(referer))
                {
                    q.Referer = referer;
                    try { q.Headers["Origin"] = new Uri(referer).GetLeftPart(UriPartial.Authority); } catch { }
                }
                if (!string.IsNullOrEmpty(cookie)) q.Headers["Cookie"] = cookie;
                if (!string.IsNullOrEmpty(range))
                {
                    Match m = Regex.Match(range, @"bytes=(\d+)-(\d*)");
                    if (m.Success)
                    {
                        long from = long.Parse(m.Groups[1].Value);
                        if (m.Groups[2].Value.Length > 0) q.AddRange(from, long.Parse(m.Groups[2].Value)); else q.AddRange(from);
                    }
                }
                using (HttpWebResponse resp = (HttpWebResponse)q.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    r.Status = (int)resp.StatusCode;
                    r.ContentType = resp.ContentType;
                    r.ContentRange = resp.Headers["Content-Range"];
                    byte[] body = ms.ToArray();
                    // Yayın listesi: oynatıcı listeyi aracının adresinden aldığı için göreli adresler yanlış çözülür;
                    // hepsini (yönlendirme sonrası) gerçek adrese göre tam adrese çevir.
                    if (body.Length > 7 && body.Length < 8 * 1024 * 1024 && LooksLikePlaylist(body))
                    {
                        body = Encoding.UTF8.GetBytes(AbsolutizePlaylist(DecodeText(body), resp.ResponseUri.AbsoluteUri));
                        r.ContentType = "application/vnd.apple.mpegurl";
                        r.ContentRange = null;
                    }
                    r.Body = FixDisguisedSegment(body);
                    r.Error = null;
                    return r;
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse er = ex.Response as HttpWebResponse;
                r.Status = er != null ? (int)er.StatusCode : 502;
                r.Error = er != null ? "HTTP " + (int)er.StatusCode : ex.Message;
                if (er != null && (int)er.StatusCode < 500) return r;   // 403/404: tekrar denemenin anlamı yok
            }
            catch (Exception ex) { r.Status = 502; r.Error = ex.Message; }
        }
        return r;
    }

    static bool LooksLikePlaylist(byte[] b)
    {
        int i = 0;
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) i = 3;
        while (i < b.Length && (b[i] == ' ' || b[i] == '\r' || b[i] == '\n' || b[i] == '\t')) i++;
        return b.Length - i >= 7 && Encoding.ASCII.GetString(b, i, 7) == "#EXTM3U";
    }

    /// Listedeki tüm parça / alt liste / anahtar adreslerini tam adrese çevirir.
    public static string AbsolutizePlaylist(string text, string baseUrl)
    {
        Uri b = new Uri(baseUrl);
        StringBuilder sb = new StringBuilder();
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string l = raw.Trim();
            if (l.Length == 0) { sb.Append('\n'); continue; }
            if (l.StartsWith("#")) sb.Append(AbsUriAttr(l, b));
            else sb.Append(Abs(b, l));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// Bazı sunucular video parçalarının başına sahte bir resim başlığı ekler (ör. PNG gibi görünen .ts).
    /// Parçanın gerçek başlangıcını (MPEG-TS eşleme baytı 0x47, 188 bayt arayla) bulup öncesini atar.
    static byte[] FixDisguisedSegment(byte[] b)
    {
        if (b.Length < 188 * 4 || b[0] == 0x47) return b;
        if (b.Length > 8 && (Encoding.ASCII.GetString(b, 4, 4) == "ftyp" || Encoding.ASCII.GetString(b, 4, 4) == "moof" ||
                              Encoding.ASCII.GetString(b, 4, 4) == "styp")) return b;
        if (b[0] == (byte)'#') return b;   // metin (liste)
        int limit = Math.Min(b.Length - 188 * 3, 256 * 1024);
        for (int i = 1; i < limit; i++)
            if (b[i] == 0x47 && b[i + 188] == 0x47 && b[i + 376] == 0x47 && b[i + 564] == 0x47)
            {
                byte[] o = new byte[b.Length - i];
                Buffer.BlockCopy(b, i, o, 0, o.Length);
                return o;
            }
        return b;
    }

    /// Metin içindeki altyazı dosyası adreslerini (ve yakınındaki dil etiketini) bulur: oynatıcı ayarları, JSON yanıtları, sayfa kaynağı.
    public static List<string[]> ExtractSubtitleUrls(string text, string baseUrl)
    {
        List<string[]> found = new List<string[]>();
        if (string.IsNullOrEmpty(text)) return found;
        text = text.Replace("\\/", "/").Replace("\\u002F", "/").Replace("\\u0026", "&").Replace("&amp;", "&");
        Uri b; Uri.TryCreate(baseUrl, UriKind.Absolute, out b);
        foreach (Match m in Regex.Matches(text, @"((?:https?:)?//[^""'\s<>()\\]+?|/[^""'\s<>()\\]+?|[A-Za-z0-9_\-./]+?)\.(vtt|srt)(\?[^""'\s<>()\\]*)?(?=[""'\s<>()\\,]|$)", RegexOptions.IgnoreCase))
        {
            string raw = m.Value;
            Uri abs;
            if (b != null ? !Uri.TryCreate(b, raw, out abs) : !Uri.TryCreate(raw, UriKind.Absolute, out abs)) continue;
            if (abs.Scheme != "http" && abs.Scheme != "https") continue;
            // yakındaki "label": "Türkçe" / "lang": "tr" bilgisi
            int s = Math.Max(0, m.Index - 250), e = Math.Min(text.Length, m.Index + m.Length + 250);
            string around = text.Substring(s, e - s);
            Match lm = Regex.Match(around, @"[""']?(label|name|title|lang|language|srclang|kind)[""']?\s*[:=]\s*[""']([^""']{1,40})[""']", RegexOptions.IgnoreCase);
            string label = null;
            foreach (Match x in Regex.Matches(around, @"[""']?(label|name|title|lang|language|srclang)[""']?\s*[:=]\s*[""']([^""']{1,40})[""']", RegexOptions.IgnoreCase))
            {
                string v = x.Groups[2].Value;
                if (v.Contains("/") || v.Contains(".vtt") || v.Contains(".srt")) continue;
                label = v; break;
            }
            if (!found.Any(f => f[0] == abs.AbsoluteUri)) found.Add(new[] { abs.AbsoluteUri, label });
            if (found.Count >= 40) break;
        }
        return found;
    }

    /// Altyazı metninin dilini harflerinden tahmin eder (Türkçe / İngilizce), bilinmiyorsa null
    public static string GuessLangFromText(string t)
    {
        if (string.IsNullOrEmpty(t)) return null;
        string s = t.Length > 20000 ? t.Substring(0, 20000) : t;
        int tr = s.Count(c => "ğĞşŞıİ".IndexOf(c) >= 0);
        if (tr >= 3) return "Türkçe";
        string low = " " + s.ToLowerInvariant() + " ";
        int en = new[] { " the ", " you ", " and ", " what ", " is ", " i'm ", " don't " }.Sum(w => Regex.Matches(low, Regex.Escape(w)).Count);
        return en >= 5 ? "İngilizce" : null;
    }

    /// Metin bir altyazı dosyası mı (WebVTT ya da SRT)?
    public static bool LooksLikeSubtitle(string t)
    {
        if (string.IsNullOrEmpty(t)) return false;
        t = t.TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (t.StartsWith("WEBVTT")) return true;
        return Regex.IsMatch(t.Length > 600 ? t.Substring(0, 600) : t, @"^\d+\s*\r?\n\s*\d{1,2}:\d{2}:\d{2}[,.]\d{1,3}\s*-->\s*\d{1,2}:\d{2}:\d{2}");
    }

    // ---------------- Altyazı ----------------

    public static byte[] Fetch(string url, string referer, string ua, string cookie, int maxBytes = 20 * 1024 * 1024)
    {
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.Timeout = 15000; r.ReadWriteTimeout = 15000;
        r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        if (!string.IsNullOrEmpty(ua)) r.UserAgent = ua;
        if (!string.IsNullOrEmpty(referer)) { r.Referer = referer; try { r.Headers["Origin"] = new Uri(referer).GetLeftPart(UriPartial.Authority); } catch { } }
        if (!string.IsNullOrEmpty(cookie)) r.Headers["Cookie"] = cookie;
        using (WebResponse resp = r.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (MemoryStream ms = new MemoryStream())
        {
            byte[] buf = new byte[65536]; int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > maxBytes) break; }
            return ms.ToArray();
        }
    }

    /// Altyazı metnini çözer: UTF-8 değilse Türkçe Windows kodlaması (1254) varsayılır.
    public static string DecodeText(byte[] b)
    {
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('﻿'); }
        catch { return Encoding.GetEncoding(1254).GetString(b); }
    }

    /// SRT'yi WebVTT'ye çevirir (zaten VTT ise olduğu gibi döner).
    public static string ToVtt(string text)
    {
        text = text.Replace("\r\n", "\n").Replace("\r", "\n").TrimStart('﻿');
        if (text.TrimStart().StartsWith("WEBVTT")) return text;
        string body = Regex.Replace(text, @"(\d{1,2}:\d{2}:\d{2}),(\d{1,3})", "$1.$2");
        body = Regex.Replace(body, @"(^|\n)(\d):(\d{2}:\d{2}\.\d)", "$1" + "0$2:$3");
        return "WEBVTT\n\n" + body;
    }

    static readonly string[][] Langs = {
        new[] { "tr", "Türkçe", "tr|tur|turk|turkish|türkçe|turkce|dublaj" },
        new[] { "en", "İngilizce", "en|eng|english|ingilizce" },
        new[] { "de", "Almanca", "de|ger|deu|german|almanca" }, new[] { "fr", "Fransızca", "fr|fre|fra|french|fransızca" },
        new[] { "es", "İspanyolca", "es|spa|spanish|ispanyolca" }, new[] { "it", "İtalyanca", "it|ita|italian" },
        new[] { "ru", "Rusça", "ru|rus|russian" }, new[] { "ar", "Arapça", "ar|ara|arabic" },
        new[] { "ja", "Japonca", "ja|jpn|japanese" }, new[] { "ko", "Korece", "ko|kor|korean" },
        new[] { "pt", "Portekizce", "pt|por|portuguese" }, new[] { "nl", "Felemenkçe", "nl|dut|nld|dutch" } };

    /// Dil kodu / ad / dosya adından dil tahmini: (kod, Türkçe adı)
    public static string[] GuessLang(params string[] hints)
    {
        foreach (string h in hints)
        {
            if (string.IsNullOrEmpty(h)) continue;
            string[] tokens = Regex.Split(h.ToLowerInvariant(), @"[^a-zçğıöşü]+");
            foreach (string[] l in Langs)
            {
                string[] keys = l[2].Split('|');
                if (tokens.Any(t => keys.Contains(t))) return new[] { l[0], l[1] };
            }
        }
        return new[] { "", "" };
    }
}

/// Oynatıcıya verilecek bir altyazı kaynağı
class SubtitleSource
{
    public string Kind { get; set; }      // file (vtt/srt dosyası) | hls (altyazı listesi)
    public string Url { get; set; }
    public string Referer { get; set; }
    public string UserAgent { get; set; }
    public string Label { get; set; }
    public string Lang { get; set; }
}
