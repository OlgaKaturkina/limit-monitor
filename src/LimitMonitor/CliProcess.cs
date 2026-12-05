using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace LimitMonitor;

internal static class CliProcess
{
    public static IEnumerable<string> PathDirectories() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(directory => directory.Trim().Trim('"'))
            .Where(Path.IsPathFullyQualified);

    public static ProcessStartInfo Create(string executable, string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        return start;
    }

    public static void Stop(Process process)
    {
        try { process.Kill(entireProcessTree: true); }
        catch (AggregateException)
        {
            try { process.Kill(); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }
}
