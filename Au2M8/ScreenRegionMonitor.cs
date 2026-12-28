using System.Runtime.InteropServices;

namespace Au2M8;

public static class ScreenRegionMonitor
{
    public static async Task WaitUntilStableAsync(
        int x, int y, int width, int height, TimeSpan stableFor,
        CancellationToken cancellationToken, IProgress<string>? progress = null, bool waitForChangeFirst = false)
    {
        if (width < 8 || height < 8 || width > 2000 || height > 2000)
            throw new ArgumentOutOfRangeException(nameof(width), "Region width and height must be between 8 and 2000 pixels.");
        if (x < 0 || y < 0 || x + width > Native.GetSystemMetrics(0) || y + height > Native.GetSystemMetrics(1))
            throw new ArgumentOutOfRangeException(nameof(x), "The region must fit within the primary display. Coordinates start at its top-left corner.");
        if (stableFor < TimeSpan.FromSeconds(1) || stableFor > TimeSpan.FromMinutes(30))
            throw new ArgumentOutOfRangeException(nameof(stableFor), "Stable time must be between 1 second and 30 minutes.");

        var previous = CaptureSample(x, y, width, height);
        if (waitForChangeFirst)
        {
            progress?.Report($"Waiting for region {x},{y} {width}×{height} to change…");
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(500, cancellationToken);
                var changed = CaptureSample(x, y, width, height);
                if (!changed.AsSpan().SequenceEqual(previous))
                {
                    previous = changed;
                    break;
                }
            }
            progress?.Report("Change detected. Now waiting for the region to become stable…");
        }

        var stableSince = DateTime.UtcNow;
        var lastProgress = DateTime.MinValue;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(500, cancellationToken);
            var current = CaptureSample(x, y, width, height);
            if (!current.AsSpan().SequenceEqual(previous))
            {
                previous = current;
                stableSince = DateTime.UtcNow;
            }
            var stable = DateTime.UtcNow - stableSince;
            if (DateTime.UtcNow - lastProgress > TimeSpan.FromSeconds(2))
            {
                progress?.Report($"Watching region {x},{y} {width}×{height}. Stable for {stable.TotalSeconds:F0}/{stableFor.TotalSeconds:F0} seconds.");
                lastProgress = DateTime.UtcNow;
            }
            if (stable >= stableFor) return;
        }
    }

    private static uint[] CaptureSample(int x, int y, int width, int height)
    {
        var screen = Native.GetDC(0);
        if (screen == 0) throw new InvalidOperationException("Windows could not access the desktop for local screen monitoring.");
        try
        {
            const int columns = 16, rows = 16;
            var sample = new uint[columns * rows];
            for (var row = 0; row < rows; row++)
            for (var col = 0; col < columns; col++)
            {
                var px = x + (int)((long)col * (width - 1) / (columns - 1));
                var py = y + (int)((long)row * (height - 1) / (rows - 1));
                var pixel = Native.GetPixel(screen, px, py);
                if (pixel == 0xFFFFFFFF) throw new InvalidOperationException("A screen pixel could not be read. Check display permissions and region coordinates.");
                sample[row * columns + col] = pixel;
            }
            return sample;
        }
        finally { Native.ReleaseDC(0, screen); }
    }

    private static class Native
    {
        [DllImport("user32.dll")] public static extern nint GetDC(nint hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(nint hwnd, nint hdc);
        [DllImport("gdi32.dll")] public static extern uint GetPixel(nint hdc, int x, int y);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    }
}
