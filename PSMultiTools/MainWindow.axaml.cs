using Avalonia.Controls;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using PSMultiTools.Classes;
using PSMultiTools.PS1;
using PSMultiTools.PS2;
using PSMultiTools.PS3;
using PSMultiTools.PS4;
using PSMultiTools.PS5;
using PSMultiTools.PSP;
using PSMultiTools.PSV;
using PSMultiTools.PS3.Tools;
using Avalonia.Interactivity;
using IniParser;
using IniParser.Model;
using System;
using System.IO;

namespace PSMultiTools
{
    public partial class MainWindow : Window
    {
        private PS3SystemMonitor? _systemMonitor;

        private void PS3SystemMonitor_Click(object? sender, RoutedEventArgs e)
        {
            if (_systemMonitor != null) { _systemMonitor.Activate(); return; }
            string path = Path.Combine(Environment.CurrentDirectory, "psmt-config.ini");
            var parser = new FileIniDataParser();
            string address = "";
            try { if (File.Exists(path)) address = parser.ReadFile(path)["PS3 Tools"]["IP"] ?? ""; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
            var monitor = new PS3SystemMonitor { ConsoleAddress = address };
            _systemMonitor = monitor;
            monitor.Closed += (_, _) => _systemMonitor = null;
            monitor.AddressConnected = value =>
            {
                try
                {
                    IniData config = File.Exists(path) ? parser.ReadFile(path) : new IniData();
                    config["PS3 Tools"]["IP"] = value;
                    parser.WriteFile(path, config);
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
            };
            monitor.Show();
        }

        public MainWindow()
        {
            InitializeComponent();
        }

        private void PS1Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS1Library = new PS1Library() { ShowActivated = true };
            NewPS1Library.Show();
        }

        private void PS2Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS2Library = new PS2Library() { ShowActivated = true };
            NewPS2Library.Show();
        }

        private void PSXImage_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSXProjectManager = new PSXMainWindow() { ShowActivated = true };
            NewPSXProjectManager.Show();
        }

        private void PS3Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS3Library = new PS3Library() { ShowActivated = true };
            NewPS3Library.Show();
        }

        private void PS4Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS4Library = new PS4Library() { ShowActivated = true };
            NewPS4Library.Show();
        }

        private void PS5Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS5Library = new PS5Library() { ShowActivated = true };
            NewPS5Library.Show();
        }

        private void PSPImage_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSPLibrary = new PSPLibrary() { ShowActivated = true };
            NewPSPLibrary.Show();
        }
        private void PSVImage_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSVLibrary = new PSVLibrary() { ShowActivated = true };
            NewPSVLibrary.Show();
        }

        private void PS1TextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS1Library = new PS1Library() { ShowActivated = true };
            NewPS1Library.Show();
        }

        private void PS2TextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS2Library = new PS2Library() { ShowActivated = true };
            NewPS2Library.Show();
        }

        private void PSXTextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSXProjectManager = new PSXMainWindow() { ShowActivated = true };
            NewPSXProjectManager.Show();
        }

        private void PS3TextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS3Library = new PS3Library() { ShowActivated = true };
            NewPS3Library.Show();
        }

        private void PS4TextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS4Library = new PS4Library() { ShowActivated = true };
            NewPS4Library.Show();
        }

        private void PS5TextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPS5Library = new PS5Library() { ShowActivated = true };
            NewPS5Library.Show();
        }

        private void PSPTextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSPLibrary = new PSPLibrary() { ShowActivated = true };
            NewPSPLibrary.Show();
        }

        private void PSVTextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            var NewPSVLibrary = new PSVLibrary() { ShowActivated = true };
            NewPSVLibrary.Show();
        }

        private async void UpdateImage_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            if (await Utils.IsPSMultiToolsUpdateAvailable())
            {
                var box = MessageBoxManager.GetMessageBoxStandard("Update found", "An update is available, do you want to download it now ?", ButtonEnum.YesNo, MsBox.Avalonia.Enums.Icon.Question);
                var boxresult = await box.ShowWindowDialogAsync(this);
                if (boxresult == ButtonResult.Yes)
                {
                    Utils.DownloadAndExecuteUpdater();
                }
            }
            else
            {
                var box = MessageBoxManager.GetMessageBoxStandard("No update found", "PS Multi Tools is up to date!", ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Info);
                await box.ShowWindowAsync();
            }
        }

        private async void UpdateTextBlock_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
        {
            if (await Utils.IsPSMultiToolsUpdateAvailable())
            {
                var box = MessageBoxManager.GetMessageBoxStandard("Update found", "An update is available, do you want to download it now ?", ButtonEnum.YesNo, MsBox.Avalonia.Enums.Icon.Question);
                var boxresult = await box.ShowWindowDialogAsync(this);
                if (boxresult == ButtonResult.Yes)
                {
                    Utils.DownloadAndExecuteUpdater();
                }
            }
            else
            {
                var box = MessageBoxManager.GetMessageBoxStandard("No update found", "PS Multi Tools is up to date!", ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Info);
                await box.ShowWindowAsync();
            }
        }

    }
}
