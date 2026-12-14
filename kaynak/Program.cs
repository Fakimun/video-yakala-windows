// Video Yakala — tıkla çalıştır Windows uygulaması
// Tek dosya: WebView2 kütüphaneleri programın içine gömülüdür, çalışınca kullanıcı klasörüne açılır.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Program
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibrary(string path);

    [DllImport("user32")]
    static extern bool SetProcessDPIAware();

    public static string DataDir;
    public static string BinDir;
    public static float Scale = 1f;

    /// 96 dpi'ye göre piksel değeri (yüksek çözünürlüklü ekranlarda görüntü bulanık olmasın diye)
    public static int S(int px) { return (int)Math.Round(px * Scale); }

    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
        }
        catch { }
        DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoYakala");
        // Yalnızca geliştirme/test için: ayrı bir veri klasörü (kullanıcının geçmişine dokunmamak için)
        string testDir = Environment.GetEnvironmentVariable("VIDEOYAKALA_VERI");
        if (!string.IsNullOrEmpty(testDir)) DataDir = testDir;
        BinDir = Path.Combine(DataDir, "bin");
        Directory.CreateDirectory(BinDir);
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        // Altyazı parçaları gibi çok sayıda küçük dosya aynı sunucudan paralel indirilebilsin (varsayılan sınır 2)
        System.Net.ServicePointManager.DefaultConnectionLimit = 16;
        System.Net.ServicePointManager.Expect100Continue = false;   // her istekte fazladan bekleme olmasın
        System.Net.ServicePointManager.UseNagleAlgorithm = false;   // küçük istekler (liste, anahtar) gecikmesin
        // Günümüz siteleri TLS 1.2+ ister (derlenen program varsayılan olarak eski protokolleri kullanıyordu)
        try { System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12; } catch { }
        try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)12288; } catch { }   // TLS 1.3 (destekleniyorsa)

        string loader = Path.Combine(BinDir, "WebView2Loader.dll");
        byte[] lb = Res("WebView2Loader.dll");
        try
        {
            if (!File.Exists(loader) || new FileInfo(loader).Length != lb.Length) File.WriteAllBytes(loader, lb);
        }
        catch (IOException) { /* başka bir pencere kullanıyor olabilir */ }
        LoadLibrary(loader);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Run(args.Length > 0 ? args[0] : null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string startUrl)
    {
        Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(BinDir);
        Application.Run(new MainForm(startUrl));
    }

    public static byte[] Res(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (s == null) return null;
            MemoryStream ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    static Assembly Resolve(object sender, ResolveEventArgs e)
    {
        string n = new AssemblyName(e.Name).Name + ".dll";
        byte[] b = Res(n);
        return b == null ? null : Assembly.Load(b);
    }
}
