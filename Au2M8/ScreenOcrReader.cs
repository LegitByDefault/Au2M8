using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Au2M8;

/// <summary>
/// Offline OCR using the Windows OCR engine. Windows.Media.Ocr requires package identity,
/// so OCR is available in the MSIX build; the portable build falls back to UI Automation.
/// Screen capture uses Windows GDI and WPF imaging APIs (no external imaging package).
/// </summary>
public static class ScreenOcrReader
{
    private const long MaximumPixels = 20_000_000;
    private const uint Srccopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(nint destination, int x, int y, int width, int height,
        nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint dc);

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

        var imageBytes = CaptureRegionAsBmp(x, y, width, height);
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
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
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

    private static byte[] CaptureRegionAsBmp(int x, int y, int width, int height)
    {
        var screenDc = GetDC(0);
        if (screenDc == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not access the screen for OCR.");
        nint memoryDc = 0, bitmap = 0, previous = 0;
        try
        {
            memoryDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memoryDc == 0 || bitmap == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate the screen capture bitmap.");
            previous = SelectObject(memoryDc, bitmap);
            if (previous == 0 || previous == new nint(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not select the screen capture bitmap.");
            if (!BitBlt(memoryDc, 0, 0, width, height, screenDc, x, y, Srccopy | CaptureBlt))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not capture the selected screen region.");

            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            var encoder = new BmpBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        finally
        {
            if (previous != 0 && previous != new nint(-1)) SelectObject(memoryDc, previous);
            if (bitmap != 0) DeleteObject(bitmap);
            if (memoryDc != 0) DeleteDC(memoryDc);
            ReleaseDC(0, screenDc);
        }
    }
}

public sealed record ScreenOcrResult(string Text, string CoverageNote);
