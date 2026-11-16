using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PSMultiTools.Classes;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.PS3.Tools;

public partial class PS3SystemMonitor : Window
{
    public string ConsoleAddress { get; set; } = "";
    public Action<string>? AddressConnected { get; set; }
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly SemaphoreSlim _operation = new(1, 1);
    private CancellationTokenSource? _session;
    private PS3MonitorClient? _client;
    private DateTime _lastInfo = DateTime.MinValue;
    private bool _fresh;
    private bool _closed;
    private bool _addressReported;
    private int _generation;

    public PS3SystemMonitor()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshAsync();
        Opened += async (_, _) =>
        {
            AddressBox.Text = ConsoleAddress;
            if (!string.IsNullOrWhiteSpace(ConsoleAddress)) await ConnectAsync();
        };
        Closed += (_, _) => { _closed = true; Disconnect(); };
    }

    private void Disconnect()
    {
        _generation++;
        _timer.Stop();
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
        _client?.Dispose();
        _client = null;
        _fresh = false;
        ApplyButton.IsEnabled = false;
        ConnectButton.Content = "Connect";
        AddressBox.IsEnabled = true;
        ClearReadings();
    }

    private void ClearReadings()
    {
        CpuText.Text = RsxText.Text = FanText.Text = "—";
        InfoText.Text = "System information unavailable.";
    }

    private async void Connect_Click(object? sender, RoutedEventArgs e)
    {
        if (_client != null) { Disconnect(); StatusText.Text = "Disconnected"; return; }
        await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        try { _client = new PS3MonitorClient(AddressBox.Text ?? ""); }
        catch (ArgumentException ex) { StatusText.Text = ex.Message; return; }
        _session = new CancellationTokenSource();
        _lastInfo = DateTime.MinValue;
        _addressReported = false;
        CommandText.Text = "";
        UpdatedText.Text = "Waiting for first reading";
        AddressBox.IsEnabled = false;
        ConnectButton.Content = "Disconnect";
        StatusText.Text = "Connecting…";
        _timer.Start();
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_closed || _client == null || _session == null || !await _operation.WaitAsync(0)) return;
        var client = _client;
        var token = _session.Token;
        int generation = _generation;
        try
        {
            var reading = await client.ReadTelemetryAsync(token);
            if (_closed || generation != _generation) return;
            CpuText.Text = $"{reading.Cpu} °C";
            RsxText.Text = $"{reading.Rsx} °C";
            FanText.Text = $"{reading.Fan}%";
            UpdatedText.Text = $"Updated {DateTime.Now:T} · refreshes every 5 seconds";
            _fresh = true;
            StatusText.Text = "Connected to " + client.Address.Authority;
            if (!_addressReported)
            {
                AddressConnected?.Invoke(client.Address.Authority);
                _addressReported = true;
            }
            if (DateTime.UtcNow - _lastInfo > TimeSpan.FromSeconds(30))
            {
                try
                {
                    var info = await client.ReadSystemInfoAsync(token);
                    if (_closed || generation != _generation) return;
                    InfoText.Text = $"{info.Firmware} · {info.WebMan}\nStorage: {info.FreeStorage} · Free memory: {info.FreeMemory} · Fan mode: {info.FanMode}";
                    _lastInfo = DateTime.UtcNow;
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    InfoText.Text = "Live temperatures available; extended system information unavailable.";
                    _lastInfo = DateTime.UtcNow;
                }
            }
        }
        catch (Exception)
        {
            if (_closed || generation != _generation) return;
            _fresh = false;
            ClearReadings();
            StatusText.Text = "Cannot read webMAN. Check the address, network, and that HEN is enabled. Retrying…";
            UpdatedText.Text = "Readings unavailable; waiting for a fresh response";
        }
        finally
        {
            _operation.Release();
            if (!_closed && generation == _generation) ApplyButton.IsEnabled = _fresh;
        }
    }

    private void Mode_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (ValueBox == null || ValueLabel == null) return;
        bool manual = ModeBox.SelectedIndex == 1;
        ValueBox.IsVisible = ValueLabel.IsVisible = ModeBox.SelectedIndex < 2;
        ValueBox.Minimum = manual ? 20 : 60;
        ValueBox.Maximum = manual ? 95 : 80;
        ValueBox.Value = manual ? 35 : 68;
        ValueLabel.Text = manual ? "Fan speed %" : "Target °C";
    }

    private async void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (_closed || !_fresh || _client == null || _session == null || !await _operation.WaitAsync(0)) return;
        var client = _client;
        var token = _session.Token;
        int generation = _generation;
        var mode = (PS3FanMode)ModeBox.SelectedIndex;
        int value = (int)(ValueBox.Value ?? 68);
        ApplyButton.IsEnabled = false;
        try
        {
            await client.ApplyFanAsync(mode, value, token);
            if (_closed || generation != _generation) return;
            CommandText.Text = "Command sent. Checking current readings…";
            _lastInfo = DateTime.MinValue;
        }
        catch (Exception)
        {
            if (_closed || generation != _generation) return;
            _fresh = false;
            ClearReadings();
            CommandText.Text = "Could not confirm the command. Check webMAN before applying again; it may have received the change.";
        }
        finally { _operation.Release(); }
        if (!_closed && generation == _generation) await RefreshAsync();
    }

    private void OpenWebMAN_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var address = PS3MonitorClient.NormalizeAddress(AddressBox.Text ?? "");
            new PS3webMANBrowser { WebMANAddress = address.AbsoluteUri }.Show();
        }
        catch (ArgumentException ex) { StatusText.Text = ex.Message; }
    }
}
