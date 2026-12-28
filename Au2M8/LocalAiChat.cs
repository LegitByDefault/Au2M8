using System.Diagnostics;
using System.IO;
using System.Text;

namespace Au2M8;

/// <summary>
/// Runs the bundled llama.cpp CPU executable against the bundled Qwen3 GGUF model.
/// No HTTP endpoint, cloud service, account, or network connection is used.
/// </summary>
public static class LocalAiChat
{
    private const string ModelFileName = "Qwen3-0.6B-Q4_0.gguf";

    public static async Task<string> GenerateAsync(
        string conversationPrompt,
        Action<string> onOutput,
        CancellationToken cancellationToken)
    {
        var localRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8");
        var appRoot = AppContext.BaseDirectory;

        var localRuntime = Path.Combine(localRoot, "Runtime");
        var appRuntime = Path.Combine(appRoot, "Runtime");
        var runtimeDirectory = File.Exists(Path.Combine(localRuntime, "llama-cli.exe"))
            ? localRuntime
            : appRuntime;
        var localModel = Path.Combine(localRoot, "Models", ModelFileName);
        var appModel = Path.Combine(appRoot, "Models", ModelFileName);
        var modelPath = File.Exists(localModel) ? localModel : appModel;
        var executable = Path.Combine(runtimeDirectory, "llama-cli.exe");

        if (!File.Exists(executable))
            throw new FileNotFoundException("The bundled local AI runtime is missing. Use the complete Au2M8 Windows bundle.", executable);
        if (!File.Exists(modelPath))
            throw new FileNotFoundException("The bundled Qwen3 model is missing. Use the complete Au2M8 Windows bundle.", modelPath);

        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = runtimeDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        start.ArgumentList.Add("-m");
        start.ArgumentList.Add(modelPath);
        start.ArgumentList.Add("--system-prompt");
        start.ArgumentList.Add("You are Au2M8, a helpful private offline desktop assistant. Be accurate, concise, and practical. If unsure, say so. Never claim an action succeeded without a completion result. For an explicitly requested desktop action, emit only a supported [[AU2M8_ACTION:{...}]] directive as specified in the conversation prompt. Never emit arbitrary shell commands, scripts, or file operations. Do not reveal hidden reasoning.");
        start.ArgumentList.Add("-p");
        start.ArgumentList.Add(conversationPrompt);
        start.ArgumentList.Add("-n");
        start.ArgumentList.Add("384");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("4096");
        start.ArgumentList.Add("-t");
        start.ArgumentList.Add(Math.Clamp(Environment.ProcessorCount - 1, 1, 6).ToString());
        start.ArgumentList.Add("--temp");
        start.ArgumentList.Add("0.7");
        start.ArgumentList.Add("--top-k");
        start.ArgumentList.Add("20");
        start.ArgumentList.Add("--top-p");
        start.ArgumentList.Add("0.95");
        start.ArgumentList.Add("--jinja");
        start.ArgumentList.Add("--single-turn");
        start.ArgumentList.Add("--simple-io");
        start.ArgumentList.Add("--no-display-prompt");
        start.ArgumentList.Add("--no-show-timings");
        start.ArgumentList.Add("--no-warmup");

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        if (!process.Start())
            throw new InvalidOperationException("The local AI process could not be started.");

        using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });

        var output = new StringBuilder();
        var errorTask = process.StandardError.ReadToEndAsync();
        var buffer = new char[512];
        try
        {
            while (true)
            {
                var count = await process.StandardOutput.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (count == 0) break;
                var chunk = new string(buffer, 0, count);
                output.Append(chunk);
                onOutput(chunk);
            }

            await process.WaitForExitAsync(cancellationToken);
            var error = await errorTask;
            var answer = output.ToString().Trim();
            if (string.IsNullOrWhiteSpace(answer))
            {
                var detail = error.Length > 1800 ? error[^1800..] : error;
                throw new InvalidOperationException(
                    $"The local AI process returned no answer (exit code {process.ExitCode}). {detail}".Trim());
            }

            // Some llama.cpp Windows builds return a non-zero status after successfully
            // emitting a complete single-turn answer. Preserve usable local output; an
            // empty response remains a hard failure above.
            return answer;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch { }
            throw;
        }
    }
}

public sealed record LocalChatMessage(string Role, string Content);
