using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using PSMultiTools.Classes;
using PSMultiTools.PS5.Tools.GamePatches;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PSMultiTools.PS5.Tools.PKGBuilder;

public partial class PS5PKGMerger : Window
{

    public string MergeBaseName = "";
    public string MergeDownloadSourceFolder = "";

    public PS5PKGMerger()
    {
        InitializeComponent();
        Loaded += PS5PKGMerger_Loaded;
    }

    private async void PS5PKGMerger_Loaded(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(MergeDownloadSourceFolder))
            await MergeAsync(MergeDownloadSourceFolder);
    }

    private async void BrowseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var FBD = new OpenFolderDialog();
        var FBDResult = await FBD.ShowAsync(this);

        if (FBDResult != null)
        {
            SelectedDirectoryTextBox.Text = FBDResult;
            MergeButton.IsEnabled = true;

            if (!string.IsNullOrEmpty(MergeLogTextBox.Text))
            {
                MergeLogTextBox.Clear();
            }
        }
    }

    private async void MergeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(SelectedDirectoryTextBox.Text))
            await MergeAsync(SelectedDirectoryTextBox.Text);
        else
            await MessageBoxManager.GetMessageBoxStandard("", "No folder selected!", ButtonEnum.Ok,
                MsBox.Avalonia.Enums.Icon.Warning).ShowWindowAsync();
    }

    private bool IsMerging;

    private async System.Threading.Tasks.Task MergeAsync(string folder)
    {
        if (IsMerging) return;
        IsMerging = true;
        MergeButton.IsEnabled = false;
        SelectedDirectoryTextBox.IsEnabled = false;
        BrowseFolderButton.IsEnabled = false;
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = Path.Combine(Environment.CurrentDirectory, "Tools",
                OperatingSystem.IsWindows() ? "pkg_merge.exe" : "pkg_merge");
            process.StartInfo.ArgumentList.Add(folder);
            var result = await ToolProcess.RunAsync(process, line =>
            {
                // Keep progress updates sparse for large merges.
                if (line.Contains("beginning") || line.Contains("25%") || line.Contains("50%")
                    || line.Contains("75%") || line.Contains("100%") || line.Contains("[success]"))
                    Dispatcher.UIThread.Post(() =>
                    {
                        MergeLogTextBox.Text += line + Environment.NewLine;
                        MergeLogTextBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToEnd();
                    });
            });
            if (!result.Succeeded)
            {
                await MessageBoxManager.GetMessageBoxStandard("Merge failed",
                    $"Merger exited with code {result.ExitCode}." + Environment.NewLine + result.Diagnostics,
                    ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Error).ShowWindowAsync();
                return;
            }
            if (!string.IsNullOrEmpty(MergeBaseName)
                && Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime)
            {
                foreach (var window in lifetime.Windows.OfType<PS5GamePatches>())
                    foreach (var item in window.DownloadQueueListBox.Items.OfType<DownloadQueueItem>())
                        if (item.FileName?.StartsWith(MergeBaseName, StringComparison.Ordinal) == true)
                            item.MergeState = "Merged";
            }
            var answer = await MessageBoxManager.GetMessageBoxStandard("Done merging",
                "Packages have been merged!" + Environment.NewLine + "Do you want to open the folder containing the merged PKG?",
                ButtonEnum.YesNo, MsBox.Avalonia.Enums.Icon.Question).ShowWindowDialogAsync(this);
            if (answer == ButtonResult.Yes) Utils.OpenFolder(folder);
        }
        catch (Exception ex)
        {
            await MessageBoxManager.GetMessageBoxStandard("Merge failed", ex.Message,
                ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Error).ShowWindowAsync();
        }
        finally
        {
            IsMerging = false;
            MergeButton.IsEnabled = true;
            SelectedDirectoryTextBox.IsEnabled = true;
            BrowseFolderButton.IsEnabled = true;
        }
    }
}
