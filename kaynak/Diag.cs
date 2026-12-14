using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

/// Tanılama günlüğü: bir sitede video / dublaj / altyazı gelmediğinde ne yakalandığını gösterir.
/// Çerez ve kimlik bilgisi yazılmaz; yalnızca adresler, türler ve hatalar.
static class Diag
{
    static readonly object Lock = new object();
    static readonly LinkedList<string> Lines = new LinkedList<string>();

    public static void Add(string line)
    {
        lock (Lock)
        {
            Lines.AddLast(DateTime.Now.ToString("HH:mm:ss") + "  " + line);
            while (Lines.Count > 400) Lines.RemoveFirst();
        }
    }

    public static void Clear() { lock (Lock) Lines.Clear(); }

    public static string Short(string url)
    {
        if (url == null) return "";
        string u = url;
        int q = u.IndexOf('?');
        if (q > 0 && u.Length - q > 40) u = u.Substring(0, q) + "?…";
        return u.Length > 180 ? u.Substring(0, 120) + "…" + u.Substring(u.Length - 50) : u;
    }

    public static string Report(string header)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Video Yakala " + MainForm.Version + " — tanılama raporu (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
        sb.AppendLine(header);
        sb.AppendLine(new string('-', 60));
        lock (Lock) foreach (string l in Lines) sb.AppendLine(l);
        return sb.ToString();
    }
}
