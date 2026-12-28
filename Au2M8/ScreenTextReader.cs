using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace Au2M8;

/// <summary>
/// Reads text exposed by Windows UI Automation in a selected screen rectangle.
/// It never uses or changes the Windows clipboard. OCR is a separate fallback phase.
/// </summary>
public static class ScreenTextReader
{
    private const int MaximumElements = 2500;
    private const int MaximumCharacters = 2_000_000;

    public static Task<ScreenTextResult> ReadAccessibleTextAsync(
        int x, int y, int width, int height, CancellationToken cancellationToken = default)
    {
        return Task.Run(() => ReadAccessibleText(x, y, width, height, cancellationToken), cancellationToken);
    }

    private static ScreenTextResult ReadAccessibleText(
        int x, int y, int width, int height, CancellationToken cancellationToken)
    {
        if (x < 0 || y < 0 || width < 8 || height < 8 ||
            (long)x + width > int.MaxValue || (long)y + height > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), "The selected screen rectangle is invalid.");

        var region = new Rect(x, y, width, height);
        var center = new System.Windows.Point(x + width / 2.0, y + height / 2.0);
        var hit = AutomationElement.FromPoint(center);
        if (hit is null)
            return new ScreenTextResult("", new List<ScreenTextRegion>(), 0, "No accessible control was found at the center of the selected area.");

        var root = hit;
        for (var parent = TreeWalker.ControlViewWalker.GetParent(root);
             parent is not null && parent != AutomationElement.RootElement;
             parent = TreeWalker.ControlViewWalker.GetParent(root))
        {
            root = parent;
            if (root.Current.ControlType == ControlType.Window) break;
        }

        var found = new List<ScreenTextRegion>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var elements = root.FindAll(TreeScope.Element | TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
        var count = Math.Min(elements.Count, MaximumElements);

        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var element = elements[i];
            try
            {
                var bounds = element.Current.BoundingRectangle;
                if (bounds.IsEmpty || !region.IntersectsWith(bounds)) continue;

                var controlType = element.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                var name = element.Current.Name ?? "";
                var text = ReadText(element);
                var scroll = ReadScrollDescription(element);
                if (scroll is not null)
                {
                    // UIA text providers often expose only the visible viewport. Walk each
                    // independently scrollable control and restore its original position.
                    foreach (var viewportText in ReadScrollableViewports(element, cancellationToken))
                    {
                        if (string.IsNullOrWhiteSpace(viewportText.Text)) continue;
                        var key = $"{controlType}|{name}|{viewportText.Text}";
                        if (seen.Add(key))
                            found.Add(new ScreenTextRegion(controlType, name, bounds,
                                viewportText.Text, $"{scroll}; inspected viewport {viewportText.Position}"));
                    }
                }

                if (!string.IsNullOrWhiteSpace(text))
                {
                    var key = $"{controlType}|{name}|{text}";
                    if (seen.Add(key))
                        found.Add(new ScreenTextRegion(controlType, name, bounds, text, scroll));
                }
                else if (scroll is not null && found.All(item => item.Name != name || item.ControlType != controlType))
                {
                    found.Add(new ScreenTextRegion(controlType, name, bounds, "", scroll));
                }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
        }

        var builder = new StringBuilder();
        foreach (var item in found.Where(item => !string.IsNullOrWhiteSpace(item.Text)))
        {
            if (builder.Length + item.Text.Length + 128 > MaximumCharacters) break;
            builder.AppendLine($"[{item.ControlType}] {item.Name}".TrimEnd());
            if (!string.IsNullOrWhiteSpace(item.ScrollDescription))
                builder.AppendLine($"Scroll: {item.ScrollDescription}");
            builder.AppendLine(item.Text.Trim());
            builder.AppendLine();
        }

        var scrollCount = found.Count(item => item.ScrollDescription is not null);
        var note = elements.Count > MaximumElements
            ? $"Scan limited to the first {MaximumElements} controls. "
            : "";
        note += scrollCount > 0
            ? $"Found {scrollCount} scrollable control(s). Text is limited to what the application currently exposes to Windows accessibility APIs; off-screen content may not be included."
            : "No scrollable controls were exposed in this selected region.";
        return new ScreenTextResult(builder.ToString().Trim(), found, count, note);
    }

    private static string ReadSubtreeText(AutomationElement root)
    {
        var builder = new StringBuilder();
        try
        {
            var descendants = root.FindAll(TreeScope.Element | TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            var limit = Math.Min(descendants.Count, 500);
            for (var index = 0; index < limit && builder.Length < MaximumCharacters; index++)
            {
                try
                {
                    var element = descendants[index];
                    var text = ReadText(element);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    if (builder.Length + text.Length + 2 > MaximumCharacters) break;
                    builder.AppendLine(text.Trim());
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        return builder.ToString().Trim();
    }

    private static string ReadText(AutomationElement element)
    {
        var pieces = new List<string>();
        try
        {
            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) &&
                pattern is TextPattern textPattern)
            {
                var text = textPattern.DocumentRange.GetText(MaximumCharacters);
                if (!string.IsNullOrWhiteSpace(text)) pieces.Add(text);
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }

        try
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                pattern is ValuePattern valuePattern &&
                !string.IsNullOrWhiteSpace(valuePattern.Current.Value))
            {
                var value = valuePattern.Current.Value;
                if (!pieces.Contains(value, StringComparer.Ordinal)) pieces.Add(value);
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }

        return string.Join(Environment.NewLine, pieces);
    }

    private static List<(string Text, string Position)> ReadScrollableViewports(
        AutomationElement element, CancellationToken cancellationToken)
    {
        var results = new List<(string Text, string Position)>();
        ScrollPattern? scroll = null;
        double originalVertical = ScrollPattern.NoScroll;
        double originalHorizontal = ScrollPattern.NoScroll;
        try
        {
            if (!element.TryGetCurrentPattern(ScrollPattern.Pattern, out var pattern) ||
                pattern is not ScrollPattern found) return results;
            scroll = found;
            var initial = scroll.Current;
            originalVertical = initial.VerticalScrollPercent;
            originalHorizontal = initial.HorizontalScrollPercent;
            var verticalPositions = initial.VerticallyScrollable
                ? new[] { 0d, 25d, 50d, 75d, 100d }
                : new[] { ScrollPattern.NoScroll };
            var horizontalPositions = initial.HorizontallyScrollable
                ? new[] { 0d, 25d, 50d, 75d, 100d }
                : new[] { ScrollPattern.NoScroll };

            foreach (var vertical in verticalPositions)
            foreach (var horizontal in horizontalPositions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    scroll.SetScrollPercent(horizontal, vertical);
                    Thread.Sleep(80);
                    var text = ReadSubtreeText(element);
                    if (!string.IsNullOrWhiteSpace(text))
                        results.Add((text, $"H={horizontal:F0}%, V={vertical:F0}%"));
                }
                catch (ElementNotAvailableException) { return results; }
                catch (InvalidOperationException) { }
            }
        }
        catch (ElementNotAvailableException) { return results; }
        catch (InvalidOperationException) { return results; }
        finally
        {
            if (scroll is not null)
            {
                try { scroll.SetScrollPercent(originalHorizontal, originalVertical); }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
            }
        }
        return results;
    }

    private static string? ReadScrollDescription(AutomationElement element)
    {
        try
        {
            if (!element.TryGetCurrentPattern(ScrollPattern.Pattern, out var pattern) ||
                pattern is not ScrollPattern scroll) return null;
            var state = scroll.Current;
            var axes = new List<string>();
            if (state.VerticallyScrollable)
                axes.Add($"vertical ({state.VerticalScrollPercent:F0}%)");
            if (state.HorizontallyScrollable)
                axes.Add($"horizontal ({state.HorizontalScrollPercent:F0}%)");
            return axes.Count == 0 ? null : string.Join(", ", axes);
        }
        catch (ElementNotAvailableException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
}

public sealed record ScreenTextRegion(
    string ControlType, string Name, Rect Bounds, string Text, string? ScrollDescription);

public sealed record ScreenTextResult(
    string Text, IReadOnlyList<ScreenTextRegion> Regions, int ElementsInspected, string CoverageNote);
