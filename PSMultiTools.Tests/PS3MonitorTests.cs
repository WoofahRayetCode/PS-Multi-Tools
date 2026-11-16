using System.Net;
using PSMultiTools.Classes;
using Xunit;

namespace PSMultiTools.Tests;

public class PS3MonitorTests
{
    [Theory]
    [InlineData("var cpu=53;var rsx=61;var fan=31;", 53, 61, 31)]
    [InlineData("cpu = 68, rsx=69, fan=40", 68, 69, 40)]
    public void ReadsLiveValues(string text, int cpu, int rsx, int fan) =>
        Assert.Equal(new PS3Telemetry(cpu, rsx, fan), PS3MonitorClient.ParseTelemetry(text));

    [Theory]
    [InlineData("<html>Login</html>")]
    [InlineData("cpu=53; rsx=61;")]
    [InlineData("cpu=0; rsx=61; fan=31;")]
    [InlineData("cpu=53; rsx=61; fan=101;")]
    public void RejectsMissingOrInvalidReadings(string text) =>
        Assert.Throws<FormatException>(() => PS3MonitorClient.ParseTelemetry(text));

    [Fact]
    public void ReadsOnlySelectedSystemFields()
    {
        var info = PS3MonitorClient.ParseSystemInfo("<script>Firmware: fake</script>" +
            "<p>CPU: 53&deg;C (AUTO)</p><p>MEM: 1,620 KB (XMB)</p><p>HDD: 261.7 GB free</p>" +
            "<p>Firmware: 4.93 CEX PS3HEN 3.6.0</p><p>IDPS: sensitive-value</p>" +
            "<p>webMAN 1.47.48q MOD - Simple Web Server</p>");
        Assert.Equal("4.93 CEX PS3HEN 3.6.0", info.Firmware);
        Assert.Equal("webMAN 1.47.48q MOD", info.WebMan);
        Assert.Equal("261.7 GB free", info.FreeStorage);
        Assert.Equal("1,620 KB", info.FreeMemory);
        Assert.Equal("AUTO", info.FanMode);
        Assert.DoesNotContain("sensitive-value", info.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://host/setup.ps3?fan=35")]
    [InlineData("http://user:password@host")]
    [InlineData("ftp://host")]
    [InlineData("http://host/#fragment")]
    public void RejectsAddressesWithCommandsOrCredentials(string address) =>
        Assert.Throws<ArgumentException>(() => PS3MonitorClient.NormalizeAddress(address));

    [Fact]
    public void AcceptsHostPortAndIPv6()
    {
        Assert.Equal("http://console:8080/", PS3MonitorClient.NormalizeAddress("console:8080").AbsoluteUri);
        Assert.Equal("http://[::1]/", PS3MonitorClient.NormalizeAddress("http://[::1]").AbsoluteUri);
    }

    private sealed class Handler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public Func<string, HttpResponseMessage> Respond { get; set; } = _ => new(HttpStatusCode.OK) { Content = new StringContent("ok") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Paths.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(Respond(Paths[^1]));
        }
    }

    [Fact]
    public async Task MonitoringDoesNotSendFanCommands()
    {
        var handler = new Handler { Respond = path => new(HttpStatusCode.OK) {
            Content = new StringContent(path == "/temp.js" ? "cpu=53;rsx=61;fan=31;" : "Firmware: 4.93 CEX") } };
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        await client.ReadTelemetryAsync(default);
        await client.ReadSystemInfoAsync(default);
        Assert.Equal(new[] { "/temp.js", "/cpursx.ps3" }, handler.Paths);
    }

    [Theory]
    [InlineData(PS3FanMode.Dynamic, 68, "/cpursx.ps3?max=68")]
    [InlineData(PS3FanMode.Manual, 35, "/cpursx.ps3?fan=35")]
    public async Task ExplicitApplyEnablesControllerBeforeSettingValue(PS3FanMode mode, int value, string command)
    {
        var handler = new Handler();
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        await client.ApplyFanAsync(mode, value, default);
        Assert.Equal(new[] { "/cpursx.ps3?fan=1", command }, handler.Paths);
    }

    [Theory]
    [InlineData(PS3FanMode.Auto2, "/cpursx.ps3?fan=2")]
    [InlineData(PS3FanMode.Syscon, "/cpursx.ps3?fan=0")]
    public async Task ControllerModesUseExplicitCommands(PS3FanMode mode, string command)
    {
        var handler = new Handler();
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        await client.ApplyFanAsync(mode, 0, default);
        Assert.Equal(new[] { command }, handler.Paths);
    }

    [Theory]
    [InlineData(PS3FanMode.Manual, 0)]
    [InlineData(PS3FanMode.Manual, 96)]
    [InlineData(PS3FanMode.Dynamic, 59)]
    [InlineData(PS3FanMode.Dynamic, 81)]
    [InlineData((PS3FanMode)100, 68)]
    public async Task InvalidFanSettingsNeverSendRequests(PS3FanMode mode, int value)
    {
        var handler = new Handler();
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ApplyFanAsync(mode, value, default));
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task PartialCommandFailureIsNotRetried()
    {
        var handler = new Handler { Respond = path => new(path.Contains("max=") ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK) };
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.ApplyFanAsync(PS3FanMode.Dynamic, 68, default));
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task CancellationStopsRequests()
    {
        var handler = new Handler();
        using var client = new PS3MonitorClient("console", new HttpClient(handler));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ReadTelemetryAsync(cancel.Token));
        Assert.Empty(handler.Paths);
    }
}
