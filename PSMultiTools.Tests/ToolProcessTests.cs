using System.Diagnostics;
using System.Text;
using PSMultiTools.Classes;
using Xunit;

namespace PSMultiTools.Tests;

public class ToolProcessTests
{
    private static Process Command(string windows, string unix)
    {
        var process = new Process();
        if (OperatingSystem.IsWindows())
        {
            process.StartInfo.FileName = "powershell.exe";
            process.StartInfo.ArgumentList.Add("-NoProfile");
            process.StartInfo.ArgumentList.Add("-EncodedCommand");
            process.StartInfo.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(windows)));
        }
        else
        {
            process.StartInfo.FileName = "/bin/sh";
            process.StartInfo.ArgumentList.Add("-c");
            process.StartInfo.ArgumentList.Add(unix);
        }
        return process;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task CapturesExitCodeAndDiagnostics(int code)
    {
        using var process = Command($"[Console]::Out.WriteLine('output'); [Console]::Error.WriteLine('diagnostic'); exit {code}",
            $"echo output; echo diagnostic >&2; exit {code}");
        var result = await ToolProcess.RunAsync(process).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(code, result.ExitCode);
        Assert.Equal(code == 0, result.Succeeded);
        Assert.Contains("output", result.Diagnostics);
        Assert.Contains("diagnostic", result.Diagnostics);
    }

    [Fact]
    public async Task MissingExecutablePropagates()
    {
        using var process = new Process { StartInfo = new ProcessStartInfo(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())) };
        await Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(() => ToolProcess.RunAsync(process));
    }

    [Fact]
    public async Task DrainsBothStreamsBeyondPipeCapacity()
    {
        using var process = Command("for ($i=0; $i -lt 10000; $i++) { [Console]::Out.WriteLine('stdout-data'); [Console]::Error.WriteLine('stderr-data') }",
            "i=0; while [ $i -lt 10000 ]; do echo stdout-data; echo stderr-data >&2; i=$((i+1)); done");
        var result = await ToolProcess.RunAsync(process).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(result.Succeeded);
        Assert.Contains("stdout-data", result.Diagnostics);
        Assert.Contains("stderr-data", result.Diagnostics);
        Assert.True(result.Diagnostics.Length <= 32768);
    }

    [Fact]
    public async Task CancellationOnlyStopsOwnedProcess()
    {
        using var first = Command("[Console]::Out.WriteLine('ready'); Start-Sleep 60", "echo ready; sleep 60");
        using var second = Command("[Console]::Out.WriteLine('ready'); Start-Sleep 60", "echo ready; sleep 60");
        using var cancelFirst = new CancellationTokenSource();
        using var cancelSecond = new CancellationTokenSource();
        var firstReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRun = ToolProcess.RunAsync(first, _ => firstReady.TrySetResult(), cancelFirst.Token);
        var secondRun = ToolProcess.RunAsync(second, _ => secondReady.TrySetResult(), cancelSecond.Token);
        try
        {
            await Task.WhenAll(firstReady.Task, secondReady.Task).WaitAsync(TimeSpan.FromSeconds(20));
            cancelFirst.Cancel();
            var result = await firstRun.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(result.Cancelled);
            Assert.False(result.Succeeded);
            Assert.False(second.HasExited);
        }
        finally
        {
            cancelFirst.Cancel();
            cancelSecond.Cancel();
            await Task.WhenAll(firstRun, secondRun).WaitAsync(TimeSpan.FromSeconds(20));
        }
    }
}
