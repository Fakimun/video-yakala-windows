# Uygulama simgesi (app.ico): küçük boyutlar klasik BMP, 256 px PNG
# (Windows pencere/görev çubuğu simgesini küçük boyutlarda yalnızca BMP olarak okur)
param([string]$OutFile)
Add-Type -AssemblyName System.Drawing

function New-Logo([int]$n) {
    $bmp = New-Object Drawing.Bitmap $n, $n, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = "AntiAlias"; $g.PixelOffsetMode = "HighQuality"; $g.Clear([Drawing.Color]::Transparent)
    $k = $n / 128.0
    $r = [Math]::Max(2.5, 28 * $k); $d = $r * 2; $w = $n - 1
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90); $path.AddArc($w - $d, 0, $d, $d, 270, 90)
    $path.AddArc($w - $d, $w - $d, $d, $d, 0, 90); $path.AddArc(0, $w - $d, $d, $d, 90, 90); $path.CloseFigure()
    $c1 = [Drawing.Color]::FromArgb(255, 255, 106, 85); $c2 = [Drawing.Color]::FromArgb(255, 170, 70, 210); $c3 = [Drawing.Color]::FromArgb(255, 70, 110, 255)
    $br = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Point 0, 0), (New-Object Drawing.Point $n, $n), $c1, $c3
    $blend = New-Object Drawing.Drawing2D.ColorBlend 3
    $blend.Colors = @($c1, $c2, $c3); $blend.Positions = @(0.0, 0.5, 1.0); $br.InterpolationColors = $blend
    $g.FillPath($br, $path)
    $tri = @((New-Object Drawing.PointF (48 * $k), (36 * $k)), (New-Object Drawing.PointF (48 * $k), (92 * $k)), (New-Object Drawing.PointF (95 * $k), (64 * $k)))
    $g.FillPolygon([Drawing.Brushes]::White, $tri)
    if ($n -ge 32) {
        $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(235, 255, 255, 255)), ([Math]::Max(2, 7 * $k))
        $pen.StartCap = "Round"; $pen.EndCap = "Round"
        $a = 22 * $k; $b = 106 * $k; $l = 20 * $k
        $g.DrawLines($pen, @((New-Object Drawing.PointF $a, ($a + $l)), (New-Object Drawing.PointF $a, $a), (New-Object Drawing.PointF ($a + $l), $a)))
        $g.DrawLines($pen, @((New-Object Drawing.PointF ($b - $l), $a), (New-Object Drawing.PointF $b, $a), (New-Object Drawing.PointF $b, ($a + $l))))
        $g.DrawLines($pen, @((New-Object Drawing.PointF $a, ($b - $l)), (New-Object Drawing.PointF $a, $b), (New-Object Drawing.PointF ($a + $l), $b)))
        $g.DrawLines($pen, @((New-Object Drawing.PointF ($b - $l), $b), (New-Object Drawing.PointF $b, $b), (New-Object Drawing.PointF $b, ($b - $l))))
    }
    $g.Dispose()
    $bmp
}

function Get-DibEntry([Drawing.Bitmap]$bmp) {
    $n = $bmp.Width
    $ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
    $maskRow = [int]([Math]::Ceiling($n / 32.0) * 4)
    $w.Write([uint32]40); $w.Write([int32]$n); $w.Write([int32]($n * 2)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]0); $w.Write([uint32]($n * $n * 4 + $maskRow * $n)); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    $data = $bmp.LockBits((New-Object Drawing.Rectangle 0, 0, $n, $n), "ReadOnly", ([Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $px = New-Object byte[] ($data.Stride * $n)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length); $bmp.UnlockBits($data)
    for ($y = $n - 1; $y -ge 0; $y--) { $w.Write($px, $y * $data.Stride, $n * 4) }   # alttan üste BGRA
    $mask = New-Object byte[] ($maskRow * $n); $w.Write($mask)                       # saydamlık alfa kanalında
    , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$entries = foreach ($s in $sizes) {
    $bmp = New-Logo $s
    if ($s -ge 256) { $m = New-Object IO.MemoryStream; $bmp.Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }
    else { , [byte[]](Get-DibEntry $bmp) }
    $bmp.Dispose()
}
$ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]([byte[]]$entries[$i]).Length); $w.Write([uint32]$offset)
    $offset += $entries[$i].Length
}
foreach ($e in $entries) { $w.Write([byte[]]$e) }
[IO.File]::WriteAllBytes($OutFile, $ms.ToArray())
