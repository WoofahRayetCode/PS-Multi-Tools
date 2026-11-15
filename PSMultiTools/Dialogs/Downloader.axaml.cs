using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using IronSoftware.Drawing;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using PSMultiTools.Classes;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.Dialogs;

public partial class Downloader : Window
{
    public string PackageConsole = "";
    public string PackageTitleID = "";
    public string PackageContentID = "";

    public bool IsDownloadClientBusy { get; private set; }
    private CancellationTokenSource? DownloadClientCTS;
    private bool IsClosed;

    public AnyBitmap? DownloadIcon = null;
    public DownloadQueueItem? DownloadQueueItem = null;
    public bool DownloadCompleted { get; private set; }
    public string DownloadFileName = "";

    public Downloader()
    {
        InitializeComponent();
        DownloadProgressBar.Value = 0;
        DownloadImage.Source = new Avalonia.Media.Imaging.Bitmap(AssetLoader.Open(new Uri("avares://PSMultiTools/Images/PKG.png")));
        Closing += Downloader_Closing;
        Closed += (_, _) => IsClosed = true;
    }

    public async Task<bool> CreateCatalogDownload(string relativePath, bool ModifyName = false, string NewName = "", string FileSize = "")
    {
        try
        {
            Uri source = Utils.GetCatalogDownloadUri(relativePath);
            return await CreateNewDownload(source.AbsoluteUri, ModifyName, NewName, FileSize);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(ex.Message);
            return false;
        }
    }

    public async Task<bool> CreateNewDownload(string Source, bool ModifyName = false, string NewName = "", string FileSize = "")
    {
        if (!Dispatcher.UIThread.CheckAccess())
            return await Dispatcher.UIThread.InvokeAsync(() => CreateNewDownload(Source, ModifyName, NewName, FileSize));

        if (IsClosed || IsDownloadClientBusy)
            return false;

        IsDownloadClientBusy = true;
        DownloadCompleted = false;
        using var cancellation = new CancellationTokenSource();
        DownloadClientCTS = cancellation;
        string savePath;
        try
        {
            if (!Uri.TryCreate(Source, UriKind.Absolute, out var source) || source.Scheme is not ("http" or "https"))
                throw new ArgumentException("Enter a valid HTTP or HTTPS download URL.");

            string fileName = ModifyName && !string.IsNullOrWhiteSpace(NewName)
                ? NewName : Uri.UnescapeDataString(source.Segments[^1]);
            Utils.ValidateFileName(fileName);

            if (DownloadIcon is not null)
                DownloadImage.Source = new Avalonia.Media.Imaging.Bitmap(DownloadIcon.GetStream());

            DownloadProgressBar.Value = 0;
            DownloadProgressBar.IsIndeterminate = true;
            DownloadFileSizeTB.Text = "File Size: " + (string.IsNullOrWhiteSpace(FileSize) ? "Unknown" : FileSize);
            string downloadsFolder = Utils.GetDownloadsFolderPath();
            savePath = Path.Combine(downloadsFolder, fileName);
            if (File.Exists(savePath))
            {
                var input = new InputDialog { Title = fileName + " already exists in the Downloads folder" };
                input.NewValueTextBox.Text = fileName;
                input.InputDialogTitleTextBlock.Text = "Enter a new name, or keep the current name to overwrite the existing file:";
                input.ConfirmButton.Content = "Confirm";
                string? newFileName = await input.ShowDialog<string?>(this);
                if (newFileName is null)
                {
                    SetQueueState("Download canceled");
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(newFileName))
                    fileName = newFileName;
                Utils.ValidateFileName(fileName);
                savePath = Path.Combine(downloadsFolder, fileName);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            DownloadFileName = fileName;
            FileToDownloadTB.Text = "Downloading " + fileName + " ...";
            SetQueueState("Download started");
            var clock = Stopwatch.StartNew();
            var progress = new Progress<DownloadProgress>(value =>
            {
                if (IsClosed || !IsDownloadClientBusy)
                    return;
                double speed = value.BytesReceived / Math.Max(clock.Elapsed.TotalSeconds, 0.001);
                DownloadSpeedTB.Text = $"Speed: {speed / 1024:F2} KB/s";
                if (value.TotalBytes.HasValue)
                {
                    long total = value.TotalBytes.Value;
                    DownloadFileSizeTB.Text = "File Size: " + Utils.HumanReadableBytes(total);
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = total > 0 ? value.BytesReceived * 100d / total : 100;
                    DownloadETA.Text = speed > 0 ? $"ETA: {(total - value.BytesReceived) / speed:F0} seconds left" : "Time left: calculating...";
                }
            });

            await DownloadService.Shared.DownloadAsync(source, savePath, progress, cancellation.Token);
            DownloadCompleted = true;
            SetQueueState("Downloaded");
            FileToDownloadTB.Text = "Download finished";
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = 100;
            DownloadETA.Text = "Download complete";
        }
        catch (OperationCanceledException)
        {
            SetQueueState("Download canceled");
            if (!IsClosed) FileToDownloadTB.Text = "Download canceled";
            return false;
        }
        catch (Exception ex)
        {
            SetQueueState("Download failed");
            await ShowErrorAsync(ex.Message);
            return false;
        }
        finally
        {
            IsDownloadClientBusy = false;
            DownloadClientCTS = null;
            DownloadProgressBar.IsIndeterminate = false;
            // Only this operation owns disposal; closing the window just requests cancellation.
        }

        if (!IsClosed)
        {
            try { await OfferExtractionAsync(savePath); }
            catch (Exception ex) { await ShowErrorAsync("The file was downloaded, but the follow-up action failed." + Environment.NewLine + ex.Message); }
        }
        return true;
    }

    private void SetQueueState(string state)
    {
        if (DownloadQueueItem is not null)
            DownloadQueueItem.DownloadState = state;
    }

    private async Task ShowErrorAsync(string message)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            await Dispatcher.UIThread.InvokeAsync(() => ShowErrorAsync(message));
            return;
        }
        if (IsClosed) return;
        if (!DownloadCompleted) FileToDownloadTB.Text = "Download failed";
        var box = MessageBoxManager.GetMessageBoxStandard("Download error", message, ButtonEnum.Ok, MsBox.Avalonia.Enums.Icon.Error);
        await box.ShowWindowAsync();
    }

    private async Task OfferExtractionAsync(string downloadedFile)
    {
        string extension = Path.GetExtension(downloadedFile);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".7z", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".rar", StringComparison.OrdinalIgnoreCase))
        {
            var box = MessageBoxManager.GetMessageBoxStandard("Extract download?", "Download completed! Extract the archive now?", ButtonEnum.YesNo, MsBox.Avalonia.Enums.Icon.Question);
            if (await box.ShowWindowDialogAsync(this) == ButtonResult.Yes && !IsClosed)
            {
                using var extractor = new Process();
                extractor.StartInfo.FileName = OperatingSystem.IsWindows()
                    ? Path.Combine(Environment.CurrentDirectory, "Tools", "7z.exe")
                    : Path.Combine(Environment.CurrentDirectory, "Tools", "7zz");
                extractor.StartInfo.UseShellExecute = false;
                extractor.StartInfo.CreateNoWindow = true;
                extractor.StartInfo.ArgumentList.Add("x");
                extractor.StartInfo.ArgumentList.Add(downloadedFile);
                extractor.StartInfo.ArgumentList.Add("-o" + Utils.GetDownloadsFolderPath());
                extractor.StartInfo.ArgumentList.Add("-y");
                extractor.Start();
                await extractor.WaitForExitAsync();
                if (extractor.ExitCode != 0)
                    throw new IOException($"Archive extraction failed (exit code {extractor.ExitCode}).");
            }
        }

        if (!IsClosed)
        {
            var box = MessageBoxManager.GetMessageBoxStandard("Completed", "Do you want to open the Downloads folder?", ButtonEnum.YesNo, MsBox.Avalonia.Enums.Icon.Question);
            if (await box.ShowWindowDialogAsync(this) == ButtonResult.Yes)
                Utils.OpenDownloadsFolder();
        }
    }

    private void Downloader_Closing(object? sender, CancelEventArgs e)
    {
        DownloadClientCTS?.Cancel();
    }
}
