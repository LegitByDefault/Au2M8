using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace Au2M8;

public partial class MainWindow
{
    private static readonly Regex AiActionDirectiveRegex = new(
        @"\[\[AU2M8_ACTION:(.*?)\]\]", RegexOptions.Singleline | RegexOptions.Compiled);

    private async Task<string> ProcessAiActionDirectivesAsync(string answer, CancellationToken cancellationToken)
    {
        var matches = AiActionDirectiveRegex.Matches(answer);
        if (!_aiEnabled && matches.Count > 0)
            return AiActionDirectiveRegex.Replace(answer, "[Action blocked: the AI master switch is OFF.]").Trim();
        if (matches.Count == 0) return answer;
        if (matches.Count > 2)
            return AiActionDirectiveRegex.Replace(answer, "[Action blocked: too many action requests in one response (maximum two).]");

        foreach (Match match in matches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string result;
            try
            {
                using var document = JsonDocument.Parse(match.Groups[1].Value);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new InvalidOperationException("Action request must be a JSON object.");
                var type = root.TryGetProperty("type", out var typeElement)
                    ? typeElement.GetString() ?? ""
                    : "";
                result = type switch
                {
                    "screen.read" => await ExecuteScreenReadDirectiveAsync(root, cancellationToken),
                    "mouse.move" => await ExecuteMouseMoveDirectiveAsync(root, cancellationToken),
                    "mouse.click" => await ExecuteMouseClickDirectiveAsync(root, cancellationToken),
                    "keyboard.type" => await ExecuteKeyboardTypeDirectiveAsync(root, cancellationToken),
                    "keyboard.press" => await ExecuteKeyboardPressDirectiveAsync(root, cancellationToken),
                    _ => throw new InvalidOperationException("Unsupported action type. Allowed: screen.read, mouse.move, mouse.click, keyboard.type, keyboard.press.")
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                DeveloperDiagnostics.WriteException("AiActionDirective", ex);
                result = "[Action not executed: " + ex.Message + "]";
            }

            var markerIndex = answer.IndexOf(match.Value, StringComparison.Ordinal);
            if (markerIndex >= 0)
                answer = answer.Remove(markerIndex, match.Value.Length).Insert(markerIndex, result);
        }
        return answer.Trim();
    }

    private async Task<string> ExecuteScreenReadDirectiveAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var x = GetInt(root, "x", 0);
        var y = GetInt(root, "y", 0);
        var width = GetInt(root, "width", (int)Math.Max(8, SystemParameters.PrimaryScreenWidth));
        var height = GetInt(root, "height", (int)Math.Max(8, SystemParameters.PrimaryScreenHeight));
        var result = await AiActionExecutor.ReadScreenRegionAsync(x, y, width, height,
            ApproveAiActionAsync, cancellationToken);
        return string.IsNullOrWhiteSpace(result.Text)
            ? "[Screen read completed, but no accessible text or OCR text was detected. " + result.CoverageNote + "]"
            : "[Screen text read locally:\n" + result.Text[..Math.Min(result.Text.Length, 5000)] + "]";
    }

    private async Task<string> ExecuteMouseMoveDirectiveAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var x = GetInt(root, "x", -1);
        var y = GetInt(root, "y", -1);
        if (x < 0 || y < 0 || x >= SystemParameters.VirtualScreenWidth || y >= SystemParameters.VirtualScreenHeight) throw new InvalidOperationException("mouse.move coordinates must be inside the visible virtual desktop.");
        await AiActionExecutor.MoveMouseAsync(x, y, ApproveAiActionAsync, cancellationToken);
        return $"[Mouse moved to ({x}, {y}).]";
    }

    private async Task<string> ExecuteMouseClickDirectiveAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var x = GetInt(root, "x", -1);
        var y = GetInt(root, "y", -1);
        if (x < 0 || y < 0 || x >= SystemParameters.VirtualScreenWidth || y >= SystemParameters.VirtualScreenHeight) throw new InvalidOperationException("mouse.click requires coordinates inside the visible virtual desktop.");
        var button = root.TryGetProperty("button", out var buttonElement) ? buttonElement.GetString() ?? "Left" : "Left";
        if (button is not ("Left" or "Right" or "Middle"))
            throw new InvalidOperationException("Mouse button must be Left, Right, or Middle.");
        await AiActionExecutor.MoveMouseAsync(x, y, ApproveAiActionAsync, cancellationToken);
        await AiActionExecutor.ClickMouseAsync(button, ApproveAiActionAsync, cancellationToken);
        return $"[Mouse {button.ToLowerInvariant()} click completed at ({x}, {y}).]";
    }

    private async Task<string> ExecuteKeyboardTypeDirectiveAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var text = root.TryGetProperty("text", out var textElement) ? textElement.GetString() : null;
        if (text is null) throw new InvalidOperationException("keyboard.type requires a text value.");
        if (text.Length > 10000) throw new InvalidOperationException("One AI keyboard action is limited to 10,000 characters.");
        await AiActionExecutor.TypeTextAsync(text, ApproveAiActionAsync, cancellationToken);
        return $"[Typed {text.Length} character(s) through the permission-gated keyboard.]";
    }

    private async Task<string> ExecuteKeyboardPressDirectiveAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var key = root.TryGetProperty("key", out var keyElement) ? keyElement.GetString() ?? "" : "";
        var virtualKey = key switch
        {
            "Enter" => (ushort)0x0D,
            "Tab" => (ushort)0x09,
            "Escape" => (ushort)0x1B,
            "Backspace" => (ushort)0x08,
            "Delete" => (ushort)0x2E,
            "Space" => (ushort)0x20,
            "Up" => (ushort)0x26,
            "Down" => (ushort)0x28,
            "Left" => (ushort)0x25,
            "Right" => (ushort)0x27,
            "Home" => (ushort)0x24,
            "End" => (ushort)0x23,
            "PageUp" => (ushort)0x21,
            "PageDown" => (ushort)0x22,
            _ => throw new InvalidOperationException("Unsupported key. Allowed: Enter, Tab, Escape, Backspace, Delete, Space, Up, Down, Left, Right, Home, End, PageUp, PageDown.")
        };
        await AiActionExecutor.PressKeyAsync(virtualKey, ApproveAiActionAsync, cancellationToken);
        return $"[Pressed {key} through the permission-gated keyboard.]";
    }

    private static int GetInt(JsonElement root, string name, int fallback)
    {
        if (!root.TryGetProperty(name, out var value)) return fallback;
        if (!value.TryGetInt32(out var result)) throw new InvalidOperationException($"'{name}' must be a 32-bit integer.");
        return result;
    }

    private Task<bool> ApproveAiActionAsync(AiPermissionDecision decision)
    {
        var result = MessageBox.Show(this,
            $"Au2M8's local AI is requesting an action.\n\nAction: {decision.Action}\nTarget: {decision.TargetPath ?? "Desktop"}\n\n{decision.Reason}\n\nAllow this action?",
            "Approve AI action", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return Task.FromResult(result == MessageBoxResult.Yes);
    }
}
