using System.Globalization;
using System.Net;

namespace LimitMonitor;

internal enum RouteMethod { ChatGpt, AntigravityProxy, AntigravityDirect }

internal sealed record ExitCountry(string Code, RouteMethod Method)
{
    public string DisplayName
    {
        get
        {
            try { return new RegionInfo(Code).DisplayName; }
            catch (ArgumentException) { return Code; }
        }
    }
}

internal static class Egress
{
    private static readonly Uri ChatGptTrace = new("https://chatgpt.com/cdn-cgi/trace");
    private static readonly Uri Antigravity = new("https://antigravity.google/");
    private static readonly Uri ControlTrace = new("https://www.cloudflare.com/cdn-cgi/trace");

    internal const string RussianIpPause = "IP RU. Обновление лимитов приостановлено.";
    internal const string UnknownIpPause = "Страна IP не определена. Обновление лимитов приостановлено.";

    internal static string? LimitsPauseReason(string? chatGptCountry, string? antigravityCountry)
    {
        if (chatGptCountry == "RU" || antigravityCountry == "RU")
            return RussianIpPause;

        return chatGptCountry is null || antigravityCountry is null ? UnknownIpPause : null;
    }

    public static Task<ProbeResult<ExitCountry>> ReadChatGptAsync(CancellationToken token) =>
        ReadAsync(ChatGptTrace, RouteMethod.ChatGpt, HttpClient.DefaultProxy, token);

    public static Task<ProbeResult<ExitCountry>> ReadAntigravityAsync(CancellationToken token)
    {
        try
        {
            var policy = HttpClient.DefaultProxy;
            var proxy = SelectProxy(policy);
            var method = proxy is null ? RouteMethod.AntigravityDirect : RouteMethod.AntigravityProxy;
            return ReadAsync(ControlTrace, method, proxy, token);
        }
        catch (Exception e) when (e is InvalidOperationException or UriFormatException or NotSupportedException)
        {
            return Task.FromResult(ProbeResult<ExitCountry>.Failure("Не удалось определить прокси для Antigravity"));
        }
    }

    internal static WebProxy? SelectProxy(IWebProxy policy)
    {
        // Apply the proxy decision for the service, not the one for the trace host.
        if (policy.IsBypassed(Antigravity))
            return null;

        var address = policy.GetProxy(Antigravity);
        if (address is null || address == Antigravity)
            return null;

        return new WebProxy(address) { Credentials = policy.Credentials };
    }

    internal static async Task<ProbeResult<ExitCountry>> ReadAsync(
        Uri trace, RouteMethod method, IWebProxy? proxy, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = proxy is not null,
            Proxy = proxy
        })
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 8192
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, trace);
            request.Headers.CacheControl = new() { NoCache = true, NoStore = true };
            using var response = await client.SendAsync(request, token);

            if (!response.IsSuccessStatusCode)
                return ProbeResult<ExitCountry>.Failure($"Ответ сервера HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadAsStringAsync(token);
            var country = ParseCountry(body);
            return country is null
                ? ProbeResult<ExitCountry>.Failure("Сервер не сообщил страну выхода")
                : ProbeResult<ExitCountry>.Success(new ExitCountry(country, method));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return ProbeResult<ExitCountry>.Failure("Время ожидания ответа истекло");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or NotSupportedException)
        {
            return ProbeResult<ExitCountry>.Failure("Не удалось подключиться. Проверьте сеть и прокси");
        }
    }

    internal static string? ParseCountry(string body)
    {
        string? country = null;
        foreach (var line in body.Split('\n'))
        {
            if (!line.StartsWith("loc=", StringComparison.Ordinal))
                continue;

            var code = line[4..].TrimEnd('\r');
            if (country is not null || code.Length != 2 || code is "XX" or "ZZ" ||
                code[0] is < 'A' or > 'Z' || code[1] is < 'A' or > 'Z')
                return null;

            country = code;
        }

        return country;
    }
}
