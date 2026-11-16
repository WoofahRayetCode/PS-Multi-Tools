using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.Classes;

public enum PS3FanMode { Dynamic, Manual, Auto2, Syscon }

public sealed record PS3Telemetry(int Cpu, int Rsx, int Fan);
public sealed record PS3SystemInfo(string Firmware, string WebMan, string FreeStorage, string FreeMemory, string FanMode);

/// <summary>Small webMAN HTTP client. Reading status never sends a fan command.</summary>
public sealed class PS3MonitorClient : IDisposable
{
    private readonly HttpClient _http;
    public Uri Address { get; }

    public PS3MonitorClient(string address, HttpClient? http = null)
    {
        Address = NormalizeAddress(address);
        _http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        _http.Timeout = TimeSpan.FromSeconds(6);
        _http.MaxResponseContentBufferSize = 512 * 1024;
    }

    public static Uri NormalizeAddress(string address)
    {
        address = address.Trim();
        if (!address.Contains("://", StringComparison.Ordinal)) address = "http://" + address;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https") || string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Enter the console IP or hostname, optionally with an HTTP port.");
        return uri;
    }

    private async Task<string> GetAsync(string path, CancellationToken token)
    {
        using var response = await _http.GetAsync(new Uri(Address, path), token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    }

    public async Task<PS3Telemetry> ReadTelemetryAsync(CancellationToken token) =>
        ParseTelemetry(await GetAsync("/temp.js", token).ConfigureAwait(false));

    public async Task<PS3SystemInfo> ReadSystemInfoAsync(CancellationToken token) =>
        ParseSystemInfo(await GetAsync("/cpursx.ps3", token).ConfigureAwait(false));

    public async Task ApplyFanAsync(PS3FanMode mode, int value, CancellationToken token)
    {
        // Validate the entire command before sending anything. Commands are never retried.
        var commands = BuildFanCommands(mode, value);
        foreach (string command in commands)
            await GetAsync(command, token).ConfigureAwait(false);
    }

    public static IReadOnlyList<string> BuildFanCommands(PS3FanMode mode, int value) => mode switch
    {
        PS3FanMode.Dynamic when value is >= 60 and <= 80 => new[] { "/cpursx.ps3?fan=1", "/cpursx.ps3?max=" + value.ToString(CultureInfo.InvariantCulture) },
        PS3FanMode.Manual when value is >= 20 and <= 95 => new[] { "/cpursx.ps3?fan=1", "/cpursx.ps3?fan=" + value.ToString(CultureInfo.InvariantCulture) },
        PS3FanMode.Auto2 => new[] { "/cpursx.ps3?fan=2" },
        PS3FanMode.Syscon => new[] { "/cpursx.ps3?fan=0" },
        _ => throw new ArgumentOutOfRangeException(nameof(value), "Use a target of 60–80 °C or a manual fan speed of 20–95%.")
    };

    private static Match Match(string text, string pattern) => Regex.Match(text, pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));

    public static PS3Telemetry ParseTelemetry(string text)
    {
        int Read(string key, int min, int max)
        {
            var match = Match(text, @"\b" + key + @"\s*=\s*(\d+)\s*(?:;|,|$)");
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int value) || value < min || value > max)
                throw new FormatException("webMAN returned an unrecognized temperature response. Enable HEN and check the console address.");
            return value;
        }
        return new PS3Telemetry(Read("cpu", 1, 125), Read("rsx", 1, 125), Read("fan", 0, 100));
    }

    public static PS3SystemInfo ParseSystemInfo(string html)
    {
        // Select named, non-sensitive fields only; never display the raw page or console IDs.
        string text = Regex.Replace(html, @"<(script|style)\b[^>]*>.*?</\1>", " ",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, TimeSpan.FromMilliseconds(150));
        text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", " ", RegexOptions.None, TimeSpan.FromMilliseconds(150)));
        text = Regex.Replace(text, @"\s+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(150));
        string Field(string pattern)
        {
            var match = Match(text, pattern);
            return match.Success ? match.Groups[1].Value.Trim() : "Unavailable";
        }
        return new PS3SystemInfo(
            Field(@"Firmware:\s*([\d.]+\s+(?:CEX|DEX|DECR)(?:\s+PS3HEN\s+[\d.]+)?)"),
            Field(@"\b(webMAN\s+[\d.]+[a-z]?\s+MOD)"),
            Field(@"(?:/dev_hdd0\s*:|HDD:)\s*([\d.,]+\s*[KMGT]?B\s+free)"),
            Field(@"MEM:\s*([\d.,]+\s*[KMGT]?B)(?:\s|$)"),
            Field(@"CPU:\s*\d+[^()]*\(([^)]+)\)"));
    }

    public void Dispose() => _http.Dispose();
}
