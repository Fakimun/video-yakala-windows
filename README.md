# Video Yakala (Windows)

**[Türkçe](#tr) · [English](#en)**

![Video Yakala ana sayfa](ekran-goruntuleri/ana-sayfa.png)

---

<a name="tr"></a>
## Türkçe

Web sitelerindeki videoları ağır ve reklam dolu oynatıcılar yerine sade, hızlı bir pencerede izleyin.
Sayfayı uygulamanın içindeki tarayıcıda açarsınız; video başlayınca uygulama onu yakalar ve kendi oynatıcısında açar.

Tek dosyadır, kurulum gerektirmez.

### Neler yapar?

- **Videoyu yakalar:** Sayfadaki video başlayınca **İzle** düğmesi renklenir veya video kendiliğinden açılır.
- **Sade oynatıcı:** Kalite, ses dili ve altyazı seçimi. Tam ekran veya pencere.
- **Reklam koruması:** Bilinen reklam sunucuları, açılır pencereler ve yönlendirmeler engellenir.
- **Kaldığın yerden devam:** İzleme geçmişi, favoriler ve hızlı erişim.
- **Yedekleme:** Geçmiş, favoriler ve ayarlar tek dosyaya kaydedilip geri yüklenebilir.
- **Veriler sizde kalır:** Geçmiş ve ayarlar yalnızca bilgisayarınızda (`%LOCALAPPDATA%\VideoYakala`) saklanır.

| Favoriler | Ayarlar |
|---|---|
| ![Favoriler](ekran-goruntuleri/favoriler.png) | ![Ayarlar](ekran-goruntuleri/ayarlar.png) |

Görüntüler örnek verilerle, uygulamanın kendi sayfalarından alındı; üstteki Windows penceresi ve adres çubuğu görünmez.

### Kullanım

1. [Sürümler (Releases)](../../releases/latest) sayfasından `VideoYakala.exe` dosyasını indirin.
2. Dosyaya çift tıklayın.
3. Bir video sayfası açın ve sitenin oynatıcısında ▶ düğmesine basın.

**Windows uyarısı:** Program dijital olarak imzalı olmadığı için ilk açılışta "Windows bilgisayarınızı korudu" yazısı çıkabilir. Dosyayı bu sayfadan indirdiyseniz *Ek bilgi › Yine de çalıştır* ile açabilirsiniz. İsterseniz kaynak koddan kendiniz de derleyebilirsiniz.

**Gereken:** 64 bit Windows 10 veya 11 ve Microsoft Edge WebView2 (çoğu bilgisayarda kuruludur; yoksa program indirme sayfasını açmayı önerir).

### Bilinmesi gerekenler

- Uygulama şimdilik yalnızca Türkçedir.
- Netflix gibi kopya korumalı (DRM) yayınları oynatmaz.
- Bazı sitelerde video yakalanamayabilir.

### Önemli

Video Yakala hiçbir video barındırmaz, dağıtmaz ve hiçbir siteyle bağlantılı değildir. **Yalnızca izleme hakkınız olan içerikleri açın.** Sitelerin kullanım koşullarına uymak kullanıcının sorumluluğundadır.

Hata bulduysanız veya öneriniz varsa [Issues](../../issues) sayfasından yazın.

Android TV sürümü: [video-yakala-tv](https://github.com/Fakimun/video-yakala-tv)

---

<a name="en"></a>
## English

Watch videos from websites in a light, fast window instead of heavy, ad-filled players.
Open the page in the app's built-in browser; when the video starts, the app catches it and plays it in its own player.

It is a single file with no installation.

### Features

- **Catches the video:** when a video starts on the page, the **İzle** (Watch) button lights up or the video opens by itself.
- **Clean player:** choose quality, audio language and subtitles. Full screen or windowed.
- **Ad protection:** blocks known ad servers, pop-ups and redirects.
- **Resume where you left off:** watch history, favorites and quick access.
- **Backup:** save and restore history, favorites and settings as one file.
- **Your data stays with you:** history and settings are stored only on your computer (`%LOCALAPPDATA%\VideoYakala`).

Screenshots show the app's own pages with sample data; the Windows title bar and address bar are not visible.

### How to use

1. Download `VideoYakala.exe` from [Releases](../../releases/latest).
2. Double-click it.
3. Open a page with a video and press ▶ in the site's player.

**Windows warning:** the program is not digitally signed, so Windows may show "Windows protected your PC" the first time. If you downloaded it from this page, choose *More info › Run anyway*. You can also build it yourself from source.

**Requires** 64-bit Windows 10 or 11 and Microsoft Edge WebView2 (already present on most PCs; otherwise the app offers to open its download page).

### Good to know

- The interface is currently in Turkish only.
- Copy-protected (DRM) services such as Netflix are not supported.
- Videos on some sites may not be caught.

### Disclaimer

Video Yakala does not host or distribute any videos and is not affiliated with any website. **Only watch content you have the right to watch.** Users are responsible for following the terms of the sites they use.

Found a bug or have an idea? Open an [issue](../../issues).

Android TV version: [video-yakala-tv](https://github.com/Fakimun/video-yakala-tv)

---

## Geliştiriciler için / For developers

- C# (WinForms, .NET Framework 4.8), Microsoft Edge WebView2, hls.js. No Visual Studio needed.
- Build on Windows, from the repository root:

  ```powershell
  powershell -ExecutionPolicy Bypass -File kaynak\build.ps1 -Pkg kaynak\webview2-paket
  ```

  Output: `kaynak\bin\VideoYakala.exe`
- Set the `VIDEOYAKALA_VERI` environment variable to use a separate data folder while testing.

## Lisans / License

GPL-3.0. Third-party components keep their own licenses:
[hls.js](kaynak/hls.js-LICENSE.txt) (Apache-2.0) and [Microsoft WebView2 SDK](kaynak/webview2-paket/WebView2-LICENSE.txt).
