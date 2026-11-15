using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PSMultiTools.Classes;

public readonly record struct DownloadProgress(long BytesReceived, long? TotalBytes);

public sealed class DownloadService
{
    // Use the platform trust store and reuse connections across downloads.
    public static DownloadService Shared { get; } = new(new HttpClient());
    private readonly HttpClient client;

    public DownloadService(HttpClient client)
    {
        this.client = client;
    }

    public async Task DownloadAsync(Uri source, string destination,
        IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!source.IsAbsoluteUri || source.Scheme is not ("https" or "http"))
            throw new ArgumentException("Downloads require an HTTP or HTTPS URL.", nameof(source));

        string fullDestination = Path.GetFullPath(destination);
        string directory = Path.GetDirectoryName(fullDestination)!;
        string temporaryFile = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.download");
        try
        {
            using var response = await client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? expectedBytes = response.Content.Headers.ContentLength;
            progress?.Report(new DownloadProgress(0, expectedBytes));

            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
            {
                byte[] buffer = new byte[65536];
                long received = 0;
                var progressClock = Stopwatch.StartNew();
                int count;
                while ((count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    received += count;
                    if (progressClock.ElapsedMilliseconds >= 100)
                    {
                        progress?.Report(new DownloadProgress(received, expectedBytes));
                        progressClock.Restart();
                    }
                }

                if (expectedBytes.HasValue && received != expectedBytes.Value)
                    throw new EndOfStreamException($"The download ended after {received} of {expectedBytes.Value} bytes.");

                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                progress?.Report(new DownloadProgress(received, expectedBytes));
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Publish only a complete file; failed or canceled transfers preserve an existing download.
            File.Move(temporaryFile, fullDestination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporaryFile); }
            catch (IOException ex) { Debug.WriteLine(ex.Message); }
            catch (UnauthorizedAccessException ex) { Debug.WriteLine(ex.Message); }
        }
    }
}
