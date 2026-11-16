using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using PSMultiTools.Classes;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.PS5.Tools.PKGBuilder;

public partial class PS5PKGBuilder : Window
{

    private CancellationTokenSource? BuildCancellation;
    private Process? ActiveBuilder;

    public PS5PKGBuilder()
    {
        InitializeComponent();

        Loaded += PS5PKGBuilder_Loaded;
    }

    private async void PS5PKGBuilder_Loaded(object? sender, RoutedEventArgs e)
    {
        if (!OperatingSystem.IsWindows())
        {
            //  Check if a wine prefix exists
            if (!Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wine", "drive_c")))
            {
                var WineNotInstalledMessage = MessageBoxManager.GetMessageBoxStandard("Wine installation not complete", "A wine prefix will be created, please close the Wine Configuration Tool when the initialization finished.", ButtonEnum.Ok);
                await WineNotInstalledMessage.ShowAsync();

                // Check if winetricks is updated if previously installed
                Process BashProcess = new();
                BashProcess.StartInfo.FileName = OperatingSystem.IsLinux() ? "/bin/bash" : "/bin/sh";
                BashProcess.StartInfo.Arguments = $"-c \"winecfg\"";
                BashProcess.StartInfo.RedirectStandardOutput = true;
                BashProcess.StartInfo.RedirectStandardError = true;
                BashProcess.StartInfo.UseShellExecute = false;
                BashProcess.StartInfo.CreateNoWindow = false;
                await ToolProcess.RunAsync(BashProcess);
                BashProcess.Close();
            }

            // Check if wine prefix is 64bit
            if (!Directory.Exists(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wine", "drive_c", "windows", "syswow64"))))
            {
                var Wine64NotInstalledMessage = MessageBoxManager.GetMessageBoxStandard("Wine prefix mismatch", "Current default wine prefix is 32bit only, please change to 64bit mode before continuing.", ButtonEnum.Ok);
                await Wine64NotInstalledMessage.ShowAsync();
            }
        }
    }

    private async void BrowseProjectButton_Click(object? sender, RoutedEventArgs e)
    {
        var gp5FileFilter = new FileDialogFilter
        {
            Name = "GP5 Project File",
            Extensions = ["gp5"]
        };
        var OFD = new OpenFileDialog() { Title = "Select your project.", Filters = { gp5FileFilter }, AllowMultiple = false };
        var OFDResult = await OFD.ShowAsync(this);
        if (OFDResult != null && OFDResult.Length > 0)
        {
            SelectedProjectTextBox.Text = OFDResult[0];
        }
    }

    private async void BrowseSavePathButton_Click(object? sender, RoutedEventArgs e)
    {
        var pkgFileFilter = new FileDialogFilter
        {
            Name = "PKG File",
            Extensions = ["pkg"]
        };
        var OFD = new SaveFileDialog() { Title = "Select a save path for the .pkg file.", Filters = { pkgFileFilter } };
        var OFDResult = await OFD.ShowAsync(this);
        if (OFDResult != null && OFDResult.Length > 0)
        {
            SaveToTextBox.Text = OFDResult;
        }
    }

    private async void BuildButton_Click(object? sender, RoutedEventArgs e)
    {
        if (BuildCancellation != null || string.IsNullOrWhiteSpace(SelectedProjectTextBox.Text)
            || string.IsNullOrWhiteSpace(SaveToTextBox.Text)) return;
        try
        {
            await BuildPKG(SelectedProjectTextBox.Text, SaveToTextBox.Text);
        }
        catch (Exception ex)
        {
            await MessageBoxManager.GetMessageBoxStandard("Error", "Could not build pkg: " + ex.Message,
                ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Error).ShowWindowAsync();
        }
    }

    private async void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            BuildCancellation?.Cancel();
            CancelButton.IsEnabled = false;
        }
        catch (Exception ex)
        {
            await MessageBoxManager.GetMessageBoxStandard("Error", "Could not stop build: " + ex.Message,
                ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Error).ShowWindowAsync();
        }
    }

    public async Task BuildPKG(string ProjectPath, string DestinationPath)
    {
        if (BuildCancellation != null) return;
        using var cancellation = new CancellationTokenSource();
        BuildCancellation = cancellation;
        BuildButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        Cursor = new Cursor(StandardCursorType.Wait);
        using Process PKGBuilder = new();
        ActiveBuilder = PKGBuilder;
        try
        {

            if (OperatingSystem.IsWindows())
            {
                PKGBuilder.StartInfo.FileName = Path.Combine(Environment.CurrentDirectory, "Tools", "PS5", "prospero-pub-cmd.exe");
                PKGBuilder.StartInfo.Arguments = "img_create --oformat nwonly \"" + ProjectPath + "\" \"" + DestinationPath + "\"";
            }
            else
            {
                var box = MessageBoxManager.GetMessageBoxStandard("PKG Builder", "Linux/macOS Notes:"
                    + Environment.NewLine +
                    "When trying to build a custom GP5 project (not created with PS Multi Tools) you have to manually re-create it first using wine and the pub tools or it will not find the source path of the selected files and folders."
                    + Environment.NewLine +
                    "Continue only when done corretly!", ButtonEnum.OkAbort, MsBox.Avalonia.Enums.Icon.Question);
                var boxresult = await box.ShowWindowDialogAsync(this);

                if (boxresult == ButtonResult.Ok)
                {
                    // Copy PS5 tools to the wine C:\ drive (if not exists)
                    string WinePubToolsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wine", "drive_c", "PS5");
                    if (!Directory.Exists(WinePubToolsPath))
                    {
                        Utils.CopyFilesRecursively(Path.Combine(Environment.CurrentDirectory, "Tools", "PS5"), WinePubToolsPath);
                    }

                    // Set process properties
                    string PUBCMD = $"wine \"c:\\PS5\\prospero-pub-cmd.exe\" img_create --oformat nwonly \"{ProjectPath}\" \"{DestinationPath}\"";
                    var EscapedArgs = PUBCMD.Replace("\"", "\\\"");
                    PKGBuilder.StartInfo.FileName = OperatingSystem.IsMacOS() ? "/bin/sh" : "/bin/bash";
                    PKGBuilder.StartInfo.Arguments = $"-c \"{EscapedArgs}\"";

                    // DEBUG: output everywhere
                    Console.WriteLine("Original: " + PUBCMD);
                    Console.WriteLine("Escaped: " + EscapedArgs);
                    Trace.WriteLine("Original: " + PUBCMD);
                    Trace.WriteLine("Escaped: " + EscapedArgs);
                    Debug.WriteLine("Original: " + PUBCMD);
                    Debug.WriteLine("Escaped: " + EscapedArgs);
                }
                else
                {
                    return;
                }

            }

            CancelButton.IsEnabled = true;
            var result = await ToolProcess.RunAsync(ActiveBuilder,
                line => Dispatcher.UIThread.Post(() => BuildLogTextBox.Text += line + Environment.NewLine),
                cancellation.Token);
            var title = result.Cancelled ? "Cancelled" : result.Succeeded ? "Success" : "Build failed";
            var message = result.Cancelled ? "PKG creation stopped." : result.Succeeded ? "PKG created!"
                : $"Builder exited with code {result.ExitCode}." + Environment.NewLine + result.Diagnostics;
            await MessageBoxManager.GetMessageBoxStandard(title, message, ButtonEnum.Ok,
                result.Succeeded ? MsBox.Avalonia.Enums.Icon.Info : MsBox.Avalonia.Enums.Icon.Warning).ShowWindowAsync();
        }
        finally
        {
            ActiveBuilder = null;
            BuildCancellation = null;
            BuildButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
            Cursor = new Cursor(StandardCursorType.Arrow);
        }
    }
}
