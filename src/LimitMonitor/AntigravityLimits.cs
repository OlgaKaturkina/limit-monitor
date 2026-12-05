using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace LimitMonitor;

internal sealed record AntigravityWindow(string Group, string Period, int Remaining, DateTimeOffset? ResetsAt, bool NotStarted);

internal static class AntigravityLimits
{
    private const string CliRequired = "Установите Antigravity CLI (agy) версии 1.5.22 или новее";
    private const string NoQuotas = "Antigravity не сообщил окна лимита";
    private const string ReadFailed = "Не удалось прочитать лимиты Antigravity";

    public static async Task<ProbeResult<IReadOnlyList<AntigravityWindow>>> ReadAsync(CancellationToken cancellationToken)
    {
        var executable = FindExecutable();
        if (executable is null)
            return Failure(CliRequired);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var token = deadline.Token;

        try
        {
            token.ThrowIfCancellationRequested();
            var start = CliProcess.Create(executable, ["usage", "--json"]);
            start.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
            foreach (var key in new[] { "ANTHROPIC_API_KEY", "CODEX_API_KEY", "DEEPSEEK_API_KEY", "GEMINI_API_KEY", "GOOGLE_API_KEY", "OPENAI_API_KEY" })
                start.Environment.Remove(key);

            using var process = Process.Start(start) ?? throw new IOException();
            using var stop = token.Register(() => CliProcess.Stop(process));
            process.StandardInput.Close();

            try
            {
                var output = ReadBoundedAsync(process.StandardOutput, 256 * 1024, token);
                var errors = ReadBoundedAsync(process.StandardError, 16 * 1024, token);
                await Task.WhenAll(output, errors, process.WaitForExitAsync(token));
                var stdout = await output;
                var stderr = await errors;
                token.ThrowIfCancellationRequested();

                if (process.ExitCode != 0)
                    return Failure(FailureMessage(stderr + "\n" + stdout));
                if (stdout is null)
                    return Failure(ReadFailed);

                return Parse(stdout);
            }
            finally
            {
                if (!process.HasExited)
                    CliProcess.Stop(process);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure("Время ожидания ответа Antigravity истекло");
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return Failure(ReadFailed);
        }
    }

    internal static ProbeResult<IReadOnlyList<AntigravityWindow>> Parse(string stdout)
    {
        try
        {
            using var reply = JsonDocument.Parse(stdout);
            var root = reply.RootElement;
            if (PropertyText(root, "status") != "SUCCESS")
                return Failure(FailureMessage(PropertyText(root, "response") ?? ""));

            if (!ObjectProperty(root, "command", out var command) ||
                !ObjectProperty(command, "data", out var data) ||
                !data.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
                return Failure(NoQuotas);

            var windows = new List<AntigravityWindow>();
            foreach (var group in groups.EnumerateArray())
            {
                if (group.ValueKind != JsonValueKind.Object || !group.TryGetProperty("buckets", out var buckets) ||
                    buckets.ValueKind != JsonValueKind.Array)
                    continue;

                var groupName = GroupLabel(PropertyText(group, "name"));
                foreach (var bucket in buckets.EnumerateArray())
                {
                    if (bucket.ValueKind != JsonValueKind.Object || !bucket.TryGetProperty("remaining_fraction", out var remaining) ||
                        remaining.ValueKind != JsonValueKind.Number || !remaining.TryGetDouble(out var fraction) ||
                        !double.IsFinite(fraction) || fraction is < 0 or > 1)
                        continue;

                    var period = PropertyText(bucket, "window") switch
                    {
                        "5h" => "5 ч",
                        "weekly" => "7 дн.",
                        var other => PropertyText(bucket, "name") ?? other ?? "Окно лимита"
                    };

                    var percentage = (int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero);
                    DateTimeOffset? reset = bucket.TryGetProperty("reset_time", out var resetTime) &&
                        resetTime.ValueKind == JsonValueKind.String && resetTime.TryGetDateTimeOffset(out var timestamp)
                        ? timestamp : null;
                    var notStarted = reset == DateTimeOffset.UnixEpoch && fraction == 1;
                    windows.Add(new(groupName, period, percentage, reset > DateTimeOffset.UnixEpoch ? reset : null, notStarted));
                }
            }

            return windows.Count == 0 ? Failure(NoQuotas) : ProbeResult<IReadOnlyList<AntigravityWindow>>.Success(windows);
        }
        catch (JsonException)
        {
            return Failure(ReadFailed);
        }
    }

    internal static string FailureMessage(string diagnostic)
    {
        var text = diagnostic.ToLowerInvariant();
        if (text.Contains("verify your google account") || text.Contains("verify your account") || text.Contains("account verification"))
            return "Подтвердите аккаунт Google в Antigravity";
        if (text.Contains("sign in") || text.Contains("not logged in") || text.Contains("not authenticated") || text.Contains("login required"))
            return "Войдите в аккаунт Google в Antigravity CLI";
        if (text.Contains("usage") && (text.Contains("unexpected argument") || text.Contains("unknown command") || text.Contains("unrecognized")))
            return "Обновите Antigravity CLI (agy) до версии 1.5.22 или новее";

        return ReadFailed;
    }

    private static string? FindExecutable()
    {
        var folders = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "antigravity-cli")
        };
        return folders.Concat(CliProcess.PathDirectories()).Where(Path.IsPathFullyQualified)
            .Select(directory => Path.Combine(directory, "agy.exe")).FirstOrDefault(File.Exists);
    }

    private static async Task<string?> ReadBoundedAsync(StreamReader stream, int maxLength, CancellationToken token)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        var overflow = false;
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (!overflow && count <= maxLength - text.Length)
                text.Append(buffer, 0, count);
            else
                overflow = true;
        }

        return overflow ? null : text.ToString();
    }

    private static bool ObjectProperty(JsonElement element, string name, out JsonElement property)
    {
        property = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out property) &&
            property.ValueKind == JsonValueKind.Object;
    }

    private static string? PropertyText(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.String)
            return null;

        var value = property.GetString()?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string GroupLabel(string? group) => group switch
    {
        "Gemini Models" or "Gemini models" => "Gemini",
        "Claude and GPT models" or "Claude and GPT Models" => "Claude и GPT",
        null => "Antigravity",
        _ => group
    };

    private static ProbeResult<IReadOnlyList<AntigravityWindow>> Failure(string message) =>
        ProbeResult<IReadOnlyList<AntigravityWindow>>.Failure(message);
}
