using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.Classes;

internal record ToolProcessResult(int ExitCode, string Diagnostics, bool Cancelled)
{
    public bool Succeeded => !Cancelled && ExitCode == 0;
}

internal static class ToolProcess
{
    public static async Task<ToolProcessResult> RunAsync(Process process, Action<string>? output = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.CreateNoWindow = true;
        process.Start();
        using var registration = cancellationToken.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // Already exited.
        });
        var stdout = DrainAsync(process.StandardOutput, output);
        var stderr = DrainAsync(process.StandardError, output);
        await process.WaitForExitAsync();
        await Task.WhenAll(stdout, stderr);
        return new ToolProcessResult(process.ExitCode, (await stdout) + (await stderr), cancellationToken.IsCancellationRequested);
    }

    private static async Task<string> DrainAsync(StreamReader reader, Action<string>? output)
    {
        var tail = new StringBuilder();
        while (await reader.ReadLineAsync() is { } line)
        {
            output?.Invoke(line);
            tail.AppendLine(line);
            if (tail.Length > 16384) tail.Remove(0, tail.Length - 16384);
        }
        return tail.ToString();
    }
}
