using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using LimitMonitor;

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
var token = deadline.Token;

if (args.Contains("--live", StringComparer.Ordinal))
{
    var probes = await Task.WhenAll(ReportCodex(), ReportAntigravity(), ReportRoute("ChatGPT", Egress.ReadChatGptAsync(token)),
        ReportRoute("Antigravity", Egress.ReadAntigravityAsync(token)));
    return probes.All(success => success) ? 0 : 1;
}

var limits = Parse("""
    {
      "rateLimits": {"primary":{"usedPercent":10,"windowDurationMins":300}},
      "rateLimitsByLimitId": {
        "codex_other":{"primary":{"usedPercent":0,"windowDurationMins":300}},
        "codex":{"limitId":"codex","primary":{"usedPercent":24,"windowDurationMins":300,"resetsAt":1900000000},
                 "secondary":{"usedPercent":103,"windowDurationMins":10080,"resetsAt":1700000000}}
      }
    }
    """);
Check(limits is [{ Remaining: 76, DurationMinutes: 300 }, { Remaining: 0, DurationMinutes: 10080 }],
    "Codex bucket, percentage and window durations");
Check(limits[0].ResetsAt == DateTimeOffset.FromUnixTimeSeconds(1900000000) &&
    limits[1].ResetsAt < DateTimeOffset.UtcNow, "reset timestamp and expired window");

limits = Parse("""
    {"rateLimitsByLimitId":{"codex":null},"rateLimits":{"primary":null,
     "secondary":{"usedPercent":20,"windowDurationMins":90,"resetsAt":9999999999999}}}
    """);
Check(limits is [{ Remaining: 80, DurationMinutes: 90, ResetsAt: null }], "missing primary, unknown reset and legacy shape");
Check(Parse("""{"rateLimits":{"limitId":"codex_other","primary":{"usedPercent":0}}}""").Count == 0,
    "reject unrelated bucket");
Check(Parse("""{"rateLimits":{"primary":{"usedPercent":"0"},"secondary":{"usedPercent":-1}}}""").Count == 0,
    "invalid usage never becomes a full quota");

var antigravity = AntigravityLimits.Parse("""
    {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
      {"name":"Gemini Models","buckets":[
        {"id":"gemini-weekly","window":"weekly","remaining_fraction":0.73451,"reset_time":"2030-03-10T17:23:00Z"},
        {"id":"gemini-5h","window":"5h","remaining_fraction":0,"reset_time":"2025-03-10T17:23:00Z"}]},
      {"name":"Claude and GPT models","buckets":[
        {"id":"3p-5h","window":"5h","remaining_fraction":1,"reset_time":"1970-01-01T00:00:00Z"},
        {"id":"3p-weekly","window":"weekly","remaining_fraction":0.5,"reset_time":"1970-01-01T03:00:00+03:00"},
        {"id":"3p-extra","window":"monthly","name":"Monthly","remaining_fraction":0.42,"reset_time":"unknown"}]},
      {"buckets":[null, {"remaining_fraction":1.2}, {"remaining_fraction":-0.1}, {"remaining_fraction":"1"}, {}]}
    ]}}}
    """);
Check(antigravity.Value is [
    { Group: "Gemini", Period: "7 дн.", Remaining: 73, NotStarted: false },
    { Group: "Gemini", Period: "5 ч", Remaining: 0, NotStarted: false },
    { Group: "Claude и GPT", Period: "5 ч", Remaining: 100, ResetsAt: null, NotStarted: true },
    { Group: "Claude и GPT", Period: "7 дн.", Remaining: 50, ResetsAt: null, NotStarted: false },
    { Group: "Claude и GPT", Period: "Monthly", Remaining: 42, ResetsAt: null, NotStarted: false }
], "Antigravity groups, supported and additional windows, percentages and idle windows");
Check(antigravity.Value![0].ResetsAt == new DateTimeOffset(2030, 3, 10, 17, 23, 0, TimeSpan.Zero) &&
    antigravity.Value[1].ResetsAt < DateTimeOffset.UtcNow, "Antigravity reset timestamps, including an expired window");
Check(AntigravityLimits.Parse("""{"status":"ERROR","response":"Please sign in first"}""").Error?.StartsWith("Войдите") == true,
    "Antigravity sign-in failure is translated");
Check(AntigravityLimits.FailureMessage("unexpected argument \"usage\"").StartsWith("Обновите"), "old Antigravity CLI");
Check(AntigravityLimits.FailureMessage("Please verify your Google account").StartsWith("Подтвердите"), "account verification required");
Check(AntigravityLimits.Parse("""{"status":"SUCCESS","command":{"data":{"groups":[]}}}""").Value is null &&
    AntigravityLimits.Parse("not JSON").Value is null, "empty or invalid Antigravity response does not assign a quota");

Check(Egress.LimitsPauseReason("RU", "SG") == Egress.RussianIpPause, "pause for Russian ChatGPT route");
Check(Egress.LimitsPauseReason("SG", "RU") == Egress.RussianIpPause, "pause for Russian Antigravity route");
Check(Egress.LimitsPauseReason(null, "RU") == Egress.RussianIpPause, "prefer the confirmed country over the failed probe");
Check(Egress.LimitsPauseReason("SG", null) == Egress.UnknownIpPause, "pause when the route cannot be verified");
Check(Egress.LimitsPauseReason("SG", "DE") is null, "resume when both routes are outside Russia");

Check(Egress.ParseCountry("ip=192.0.2.1\r\ncolo=FRA\r\nloc=DE\r\n") == "DE", "country versus data center");
foreach (var body in new[] { "colo=FRA", "loc=T1", "loc=XX", "loc=DE\nloc=JP", "loc= DE" })
    Check(Egress.ParseCountry(body) is null, "invalid or ambiguous country");

var selectedProxy = new Uri("http://127.0.0.1:14441");
var otherProxy = new Uri("http://127.0.0.1:14442");
var rule = new DomainProxy(selectedProxy, otherProxy);
var proxy = Egress.SelectProxy(rule);
Check(proxy?.GetProxy(new Uri("https://www.cloudflare.com/")) == selectedProxy, "apply the Antigravity proxy to the control request");
Check(Egress.SelectProxy(new DomainProxy(null, otherProxy)) is null, "respect bypass for Antigravity");

var normal = await ServeTrace("200 OK", "loc=JP\n");
Check(normal.Value is { Code: "JP", Method: RouteMethod.AntigravityDirect }, "successful HTTP probe");
var redirect = await ServeTrace("302 Found", "loc=JP\n", "Location: http://127.0.0.1:1/\r\n");
Check(redirect.Value is null && redirect.Error?.Contains("302") == true, "never follow redirects");
var denied = await ServeTrace("403 Forbidden", "loc=JP\n");
Check(denied.Value is null && denied.Error?.Contains("403") == true, "never parse errors as country");
Console.WriteLine("All smoke checks passed.");
return 0;

static void Check(bool passed, string criterion)
{
    if (!passed)
        throw new InvalidOperationException(criterion);
}

static IReadOnlyList<LimitWindow> Parse(string json)
{
    using var document = JsonDocument.Parse(json);
    return CodexLimits.Parse(document.RootElement);
}

async Task<ProbeResult<ExitCountry>> ServeTrace(string status, string body, string additionalHeaders = "")
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    var probe = Egress.ReadAsync(new Uri($"http://127.0.0.1:{port}/"), RouteMethod.AntigravityDirect, null, token);
    using var socket = await listener.AcceptTcpClientAsync(token);
    using var stream = socket.GetStream();
    using var incoming = new StreamReader(stream);
    while (await incoming.ReadLineAsync(token) is { Length: > 0 }) { }

    var response = $"HTTP/1.1 {status}\r\nContent-Type: text/plain\r\nContent-Length: {Encoding.ASCII.GetByteCount(body)}\r\n" +
        additionalHeaders + "Connection: close\r\n\r\n" + body;
    await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
    return await probe;
}

async Task<bool> ReportCodex()
{
    var result = await CodexLimits.ReadAsync(token);
    Console.WriteLine(result.Value is { } limits
        ? $"Codex: окон {limits.Count}, длительность в минутах {string.Join(", ", limits.Select(window => window.DurationMinutes))}"
        : $"Codex: {result.Error}");
    return result.Value is not null;
}

async Task<bool> ReportAntigravity()
{
    var result = await AntigravityLimits.ReadAsync(token);
    Console.WriteLine(result.Value is { } limits
        ? $"Antigravity: групп {limits.Select(window => window.Group).Distinct().Count()}, окон {limits.Count}"
        : $"Antigravity: {result.Error}");
    return result.Value is not null;
}

static async Task<bool> ReportRoute(string label, Task<ProbeResult<ExitCountry>> probe)
{
    var result = await probe;
    Console.WriteLine(result.Value is { } country ? $"{label}: ответ принят ({country.Method})" : $"{label}: {result.Error}");
    return result.Value is not null;
}

file sealed class DomainProxy(Uri? selected, Uri other) : IWebProxy
{
    public ICredentials? Credentials { get; set; }
    public Uri? GetProxy(Uri destination) => destination.Host == "antigravity.google" ? selected : other;
    public bool IsBypassed(Uri destination) => destination.Host == "antigravity.google" && selected is null;
}
