# VideoYakala.exe derleme betiği (.NET Framework 4.8 csc, ek araç gerekmez)
param([string]$Pkg)   # WebView2 NuGet paketinin açıldığı klasör
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$out = Join-Path $here "bin"; New-Item -ItemType Directory -Force $out | Out-Null

# Simge
& (Join-Path $here "simge.ps1") -OutFile (Join-Path $out "app.ico")

$core = Join-Path $Pkg "lib\net462\Microsoft.Web.WebView2.Core.dll"
$wf = Join-Path $Pkg "lib\net462\Microsoft.Web.WebView2.WinForms.dll"
$loader = Join-Path $Pkg "runtimes\win-x64\native\WebView2Loader.dll"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = "Program.cs", "Media.cs", "Diag.cs", "Store.cs", "WatchButton.cs", "TopBar.cs", "MainForm.cs", "PlayerForm.cs" | ForEach-Object { Join-Path $here $_ }
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/out:$(Join-Path $out 'VideoYakala.exe')" "/win32icon:$(Join-Path $out 'app.ico')" `
    "/reference:$core" "/reference:$wf" /reference:System.Web.Extensions.dll /reference:System.Net.Http.dll `
    "/resource:$core,Microsoft.Web.WebView2.Core.dll" "/resource:$wf,Microsoft.Web.WebView2.WinForms.dll" `
    "/resource:$loader,WebView2Loader.dll" "/resource:$(Join-Path $here 'player.html'),player.html" `
    "/resource:$(Join-Path $here 'app.html'),app.html" "/resource:$(Join-Path $here 'hls.min.js'),hls.min.js" "/resource:$(Join-Path $here 'player-script.js'),oynatici.js" "/resource:$(Join-Path $out 'app.ico'),app.ico" $src
if ($LASTEXITCODE -ne 0) { throw "derleme başarısız" }
Get-Item (Join-Path $out "VideoYakala.exe")
