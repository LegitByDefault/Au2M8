Add-Type -AssemblyName System.Drawing

# Generate a PNG-backed ICO using Windows' built-in drawing APIs.
$size = 256
$bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$rect = [System.Drawing.Rectangle]::new(0, 0, $size, $size)
$brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(0,153,245), [System.Drawing.Color]::FromArgb(75,205,255), 45)
$g.FillRectangle($brush, $rect)

$navy = [System.Drawing.Color]::FromArgb(9,35,83)
$white = [System.Drawing.Color]::White
$gearBrush = [System.Drawing.SolidBrush]::new($white)
$gearPen = [System.Drawing.Pen]::new($navy, 9)
$g.FillEllipse($gearBrush, 28, 25, 200, 200)
$g.DrawEllipse($gearPen, 28, 25, 200, 200)
$inner = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0,153,245))
$g.FillEllipse($inner, 53, 50, 150, 150)
$g.DrawEllipse($gearPen, 53, 50, 150, 150)

$font = [System.Drawing.Font]::new('Arial', 35, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$format = [System.Drawing.StringFormat]::new()
$format.Alignment = [System.Drawing.StringAlignment]::Center
$format.LineAlignment = [System.Drawing.StringAlignment]::Center
$shadow = [System.Drawing.SolidBrush]::new($navy)
$text = [System.Drawing.SolidBrush]::new($white)
$g.DrawString('Au2M8', $font, $shadow, [System.Drawing.RectangleF]::new(9,96,238,65), $format)
$g.DrawString('Au2M8', $font, $text, [System.Drawing.RectangleF]::new(6,92,238,65), $format)

$g.Dispose(); $brush.Dispose(); $gearBrush.Dispose(); $gearPen.Dispose()
$inner.Dispose(); $font.Dispose(); $format.Dispose(); $shadow.Dispose(); $text.Dispose()
$stream = [System.IO.MemoryStream]::new()
$bmp.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $stream.ToArray()
$stream.Dispose(); $bmp.Dispose()

# ICO header plus a single PNG image entry.
$output = Join-Path $PSScriptRoot 'app.ico'
$file = [System.IO.File]::Create($output)
$writer = [System.IO.BinaryWriter]::new($file)
$writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]1)
$writer.Write([Byte]0); $writer.Write([Byte]0); $writer.Write([Byte]0); $writer.Write([Byte]0)
$writer.Write([UInt16]1); $writer.Write([UInt16]32)
$writer.Write([UInt32]$png.Length); $writer.Write([UInt32]22)
$writer.Write($png)
$writer.Dispose(); $file.Dispose()
