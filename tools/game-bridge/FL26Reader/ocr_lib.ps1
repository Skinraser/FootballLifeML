# Windows built-in OCR helpers (Windows.Media.Ocr) for Windows PowerShell 5.1. No extra downloads.
Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing
[void][Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]
[void][Windows.Globalization.Language, Windows.Globalization, ContentType = WindowsRuntime]
[void][Windows.Graphics.Imaging.BitmapDecoder, Windows.Foundation, ContentType = WindowsRuntime]
[void][Windows.Graphics.Imaging.SoftwareBitmap, Windows.Foundation, ContentType = WindowsRuntime]
[void][Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType = WindowsRuntime]
[void][Windows.Storage.Streams.DataWriter, Windows.Storage.Streams, ContentType = WindowsRuntime]

if (-not ('Prep' -as [type])) {
Add-Type -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class Prep {
  public static Bitmap BlackOnWhite(Bitmap src, int thr, int margin) { return Binarize(src, thr, margin, true); }
  public static Bitmap DarkOnLight(Bitmap src, int thr, int margin) { return Binarize(src, thr, margin, false); }
  // lightText: light text on a dark/coloured background -> black text on white; otherwise dark text on a light background
  public static Bitmap Binarize(Bitmap src, int thr, int margin, bool lightText) {
    var r = new Rectangle(0, 0, src.Width, src.Height);
    var d = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    byte[] buf = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, buf, 0, buf.Length); src.UnlockBits(d);
    var dst = new Bitmap(src.Width + 2 * margin, src.Height + 2 * margin, PixelFormat.Format32bppArgb);
    var o = dst.LockBits(new Rectangle(0, 0, dst.Width, dst.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
    byte[] ob = new byte[o.Stride * o.Height];
    for (int i = 0; i < ob.Length; i++) ob[i] = 255;
    for (int y = 0; y < src.Height; y++) for (int x = 0; x < src.Width; x++) {
      int p = y * d.Stride + x * 4; int lum = (buf[p] * 29 + buf[p + 1] * 150 + buf[p + 2] * 77) >> 8;
      byte v = (byte)((lum >= thr) == lightText ? 0 : 255);
      int q = (y + margin) * o.Stride + (x + margin) * 4; ob[q] = v; ob[q + 1] = v; ob[q + 2] = v; ob[q + 3] = 255;
    }
    Marshal.Copy(ob, 0, o.Scan0, ob.Length); dst.UnlockBits(o); return dst;
  }
}
'@ -ReferencedAssemblies System.Drawing
}

$script:asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await-WinRt($op, [Type]$resultType) {
  $t = $script:asTask.MakeGenericMethod($resultType).Invoke($null, @($op))
  [void]$t.Wait(-1)
  $t.Result
}

$script:engines = @{}
function Get-OcrEngine([string]$tag = 'en-US') {
  if (-not $script:engines.ContainsKey($tag)) {
    $script:engines[$tag] = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage([Windows.Globalization.Language]::new($tag))
  }
  $script:engines[$tag]
}

# OCR a System.Drawing.Bitmap, return the Windows OcrResult
function Invoke-OcrResult([System.Drawing.Bitmap]$bmp, [string]$lang = 'en-US') {
  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $ras = New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
  $dw = New-Object Windows.Storage.Streams.DataWriter($ras)
  $dw.WriteBytes($ms.ToArray()); [void](Await-WinRt ($dw.StoreAsync()) ([uint32]))
  $ras.Seek(0)
  $dec = Await-WinRt ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($ras)) ([Windows.Graphics.Imaging.BitmapDecoder])
  $sb = Await-WinRt ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
  Await-WinRt ((Get-OcrEngine $lang).RecognizeAsync($sb)) ([Windows.Media.Ocr.OcrResult])
}

# Crop a rectangle (1280x720 reference coordinates), upscale it, make it black-on-white.
function Get-Crop([System.Drawing.Bitmap]$src, [int]$x, [int]$y, [int]$w, [int]$h, [int]$scale = 3, [int]$thr = 150, [bool]$lightText = $true) {
  $sx = $src.Width / 1280.0; $sy = $src.Height / 720.0
  $rect = New-Object System.Drawing.Rectangle([int]($x * $sx), [int]($y * $sy), [int]($w * $sx), [int]($h * $sy))
  $big = New-Object System.Drawing.Bitmap([int]($rect.Width * $scale), [int]($rect.Height * $scale))
  $g = [System.Drawing.Graphics]::FromImage($big)
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, $big.Width, $big.Height)), $rect, [System.Drawing.GraphicsUnit]::Pixel)
  $g.Dispose()
  $out = [Prep]::Binarize($big, $thr, 12, $lightText)
  $big.Dispose(); $out
}

# OCR a region and return its words with their centre in 1280x720 reference coordinates
function Get-Words([System.Drawing.Bitmap]$src, [int]$x, [int]$y, [int]$w, [int]$h, [string]$lang = 'en-US', [int]$scale = 3, [int]$thr = 150, [bool]$lightText = $true) {
  $c = Get-Crop $src $x $y $w $h $scale $thr $lightText
  $res = Invoke-OcrResult $c $lang
  $sx = $src.Width / 1280.0; $sy = $src.Height / 720.0
  foreach ($line in $res.Lines) { foreach ($wd in $line.Words) {
    $r = $wd.BoundingRect
    [pscustomobject]@{ Text = $wd.Text
                       X = $x + (($r.X - 12) / $scale) / $sx + ($r.Width / $scale) / $sx / 2
                       Y = $y + (($r.Y - 12) / $scale) / $sy + ($r.Height / $scale) / $sy / 2 }
  } }
  $c.Dispose()
}
