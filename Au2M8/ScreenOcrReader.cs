using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Au2M8;

/// <summary>
/// Offline OCR using the Windows OCR engine. Windows.Media.Ocr requires package identity,
/// so OCR is available in the MSIX build; the portable build falls back to UI Automation.
/// </summary>
public static class ScreenOcrReader
{
    private const long MaximumPixels = 20_000_000;

    public static async Task<ScreenOcrResult> ReadScreenRegionAsync(
        int x, int y, int width, int height, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (x < 0 || y < 0 || width < 8 || height < 8 ||
            (long)width * height > MaximumPixels ||
            (long)x + width > int.MaxValue || (long)y + height > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), "The OCR screen rectangle is invalid or too large.");

        OcrEngine? engine;
        try
        {
            engine = OcrEngine.TryCreateFromUserProfileLanguages();
        }
        catch (Exception ex)
        {
            return new ScreenOcrResult("", $"Windows OCR requires the installed MSIX build with package identity. {ex.Message}");
        }
        if (engine is null)
            return new ScreenOcrResult("", "Windows OCR is unavailable. Install an OCR language pack for one of your Windows display languages.");

        byte[] imageBytes;
        using (var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
            using var buffer = new MemoryStream();
            bitmap.Save(buffer, ImageFormat.Bmp);
            imageBytes = buffer.ToArray();
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(imageBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        cancellationToken.ThrowIfCancellationRequested();

        var result = await engine.RecognizeAsync(softwareBitmap);
        cancellationToken.ThrowIfCancellationRequested();
        var lines = result.Lines.Select(line => line.Text.Trim())
            .Where(line => line.Length > 0);
        var text = string.Join(Environment.NewLine, lines);
        return new ScreenOcrResult(text,
            $"Windows offline OCR; language: {engine.RecognizerLanguage.DisplayName}; {result.Lines.Count} line(s) detected.");
    }
}

public sealed record ScreenOcrResult(string Text, string CoverageNote);
