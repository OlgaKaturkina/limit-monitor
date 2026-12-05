using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace LimitMonitor;

internal sealed record LimitWindow(int Remaining, int? DurationMinutes, DateTimeOffset? ResetsAt);

internal static class CodexLimits
{
    public static async Task<ProbeResult<IReadOnlyList<LimitWindow>>> ReadAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        var token = deadline.Token;

        try
        {
            var executable = await FindCodexAsync(token);
            if (executable is null)
                return Failure("Codex CLI не найден");

            var start = CliProcess.Create(executable, ["app-server", "--listen", "stdio://"]);
            foreach (var key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY" })
                start.Environment.Remove(key);

            using var process = Process.Start(start) ?? throw new IOException();
            using var stop = token.Register(() => CliProcess.Stop(process));
            var drainErrors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);

            try
            {
                await WriteAsync(process, """
                    {"id":1,"method":"initialize","params":{"clientInfo":{"name":"windows-limit-monitor","title":"Limit Monitor","version":"0.1.0"}}}
                    """, token);
                await ReadResponseAsync(process, 1, token);
                await WriteAsync(process, """{"method":"initialized"}""", token);
                await WriteAsync(process, """{"id":2,"method":"account/rateLimits/read"}""", token);
                var reply = await ReadResponseAsync(process, 2, token);
                var windows = Parse(reply);
                return windows.Count == 0
                    ? Failure("Codex не сообщил окна лимита подписки")
                    : ProbeResult<IReadOnlyList<LimitWindow>>.Success(windows);
            }
            finally
            {
                CliProcess.Stop(process);
                try { await drainErrors; }
                catch (Exception e) when (e is IOException or OperationCanceledException) { }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure("Время ожидания ответа Codex истекло");
        }
        catch (CodexReplyException e)
        {
            return Failure(e.Message);
        }
        catch (Exception e) when (e is Win32Exception or IOException or JsonException or InvalidOperationException)
        {
            return Failure("Не удалось прочитать данные Codex. Проверьте запуск Codex CLI");
        }
    }

    internal static IReadOnlyList<LimitWindow> Parse(JsonElement result)
    {
        JsonElement limits;
        if (result.ValueKind != JsonValueKind.Object)
            return [];

        if (!(result.TryGetProperty("rateLimitsByLimitId", out var buckets) &&
              buckets.ValueKind == JsonValueKind.Object && buckets.TryGetProperty("codex", out limits) &&
              limits.ValueKind == JsonValueKind.Object) &&
            !(result.TryGetProperty("rateLimits", out limits) && limits.ValueKind == JsonValueKind.Object))
            return [];

        if (limits.TryGetProperty("limitId", out var id) && id.ValueKind == JsonValueKind.String &&
            !string.Equals(id.GetString(), "codex", StringComparison.Ordinal))
            return [];

        var windows = new List<LimitWindow>(2);
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!limits.TryGetProperty(name, out var window) || window.ValueKind != JsonValueKind.Object ||
                !window.TryGetProperty("usedPercent", out var used) || used.ValueKind != JsonValueKind.Number ||
                !used.TryGetDouble(out var percentage) || !double.IsFinite(percentage) || percentage < 0)
                continue;

            int? duration = window.TryGetProperty("windowDurationMins", out var minutes) &&
                minutes.ValueKind == JsonValueKind.Number && minutes.TryGetInt32(out var length) && length > 0
                ? length : null;

            DateTimeOffset? reset = window.TryGetProperty("resetsAt", out var resetsAt) &&
                resetsAt.ValueKind == JsonValueKind.Number && resetsAt.TryGetInt64(out var seconds) &&
                seconds is > 0 and <= 253402300799
                ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

            var remaining = (int)Math.Round(Math.Max(0, 100 - percentage), MidpointRounding.AwayFromZero);
            windows.Add(new LimitWindow(remaining, duration, reset));
        }

        return windows;
    }

    private static async Task<string?> FindCodexAsync(CancellationToken token)
    {
        foreach (var rooted in CliProcess.PathDirectories())
        {
            var nativePath = Path.Combine(rooted, "codex.exe");
            if (File.Exists(nativePath))
                return nativePath;

            // npm installs a launcher next to node_modules. Use the native binary from that package.
            var openAiPackages = Path.Combine(rooted, "node_modules", "@openai");
            var npmPackage = Path.Combine(openAiPackages, "codex");
            var windowsPackages = new[]
            {
                Path.Combine(npmPackage, "node_modules", "@openai", "codex-win32-x64"),
                Path.Combine(openAiPackages, "codex-win32-x64"),
                npmPackage
            };
            foreach (var package in windowsPackages)
            {
                var platform = Path.Combine(package, "vendor", "x86_64-pc-windows-msvc");
                foreach (var bin in new[] { "bin", "codex" })
                {
                    var candidate = Path.Combine(platform, bin, "codex.exe");
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
        }

        // Explorer may not inherit the PATH used by Codex Desktop's terminal.
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = CliProcess.Create(powershell, ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", """
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
            Get-AppxPackage -Name OpenAI.Codex -ErrorAction SilentlyContinue |
                Sort-Object Version -Descending | ForEach-Object {
                    Join-Path $_.InstallLocation 'app\resources\codex.exe'
                }
            """]);
        using var process = Process.Start(start) ?? throw new IOException();
        using var stop = token.Register(() => CliProcess.Stop(process));
        var drainErrors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);

        try
        {
            var paths = await process.StandardOutput.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            return paths.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault(path => Path.IsPathFullyQualified(path) && File.Exists(path));
        }
        finally
        {
            CliProcess.Stop(process);
            try { await drainErrors; }
            catch (Exception e) when (e is IOException or OperationCanceledException) { }
        }
    }

    private static async Task WriteAsync(Process process, string message, CancellationToken token)
    {
        await process.StandardInput.WriteLineAsync(message.AsMemory(), token);
        await process.StandardInput.FlushAsync(token);
    }

    private static async Task<JsonElement> ReadResponseAsync(Process process, int id, CancellationToken token)
    {
        while (await process.StandardOutput.ReadLineAsync(token) is { } line)
        {
            using var message = JsonDocument.Parse(line);
            var root = message.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out var responseId) ||
                responseId.ValueKind != JsonValueKind.Number || !responseId.TryGetInt32(out var number) || number != id)
                continue;

            if (root.TryGetProperty("result", out var result))
                return result.Clone();

            if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out var messageText) && messageText.ValueKind == JsonValueKind.String)
            {
                var detail = messageText.GetString() ?? "";
                if (detail.Contains("authentication", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("not logged in", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("401 Unauthorized", StringComparison.OrdinalIgnoreCase))
                    throw new CodexReplyException("Войдите в Codex через аккаунт ChatGPT");
            }

            throw new CodexReplyException("Codex не вернул лимиты. Проверьте подключение и вход в аккаунт");
        }

        token.ThrowIfCancellationRequested();
        throw new IOException();
    }

    private static ProbeResult<IReadOnlyList<LimitWindow>> Failure(string message) =>
        ProbeResult<IReadOnlyList<LimitWindow>>.Failure(message);

    private sealed class CodexReplyException(string message) : Exception(message);
}
