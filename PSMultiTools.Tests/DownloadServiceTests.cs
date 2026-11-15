using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PSMultiTools.Classes;
using Xunit;

namespace PSMultiTools.Tests;

public class DownloadServiceTests
{
    private static readonly Uri Source = new("https://downloads.example/test.bin");

    [Fact]
    public async Task SuccessfulDownloadReplacesExistingFileAndReportsProgress()
    {
        using var folder = new TemporaryFolder();
        string destination = Path.Combine(folder.Path, "test.bin");
        await File.WriteAllTextAsync(destination, "old file");
        using var client = Client(new ByteArrayContent([1, 2, 3]));
        var progress = new CapturedProgress();

        await new DownloadService(client).DownloadAsync(Source, destination, progress);

        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(destination));
        Assert.Equal(new DownloadProgress(3, 3), progress.Values[^1]);
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task HttpErrorsPreserveExistingFile()
    {
        using var folder = new TemporaryFolder();
        string destination = Path.Combine(folder.Path, "test.bin");
        await File.WriteAllTextAsync(destination, "old file");
        using var client = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));

        await Assert.ThrowsAsync<HttpRequestException>(() => new DownloadService(client).DownloadAsync(Source, destination));

        Assert.Equal("old file", await File.ReadAllTextAsync(destination));
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task TruncatedResponsesPreserveExistingFileAndRemovePartialData()
    {
        using var folder = new TemporaryFolder();
        string destination = Path.Combine(folder.Path, "test.bin");
        await File.WriteAllTextAsync(destination, "old file");
        var content = new StreamContent(new MemoryStream([1, 2, 3]));
        content.Headers.ContentLength = 100;
        using var client = Client(content);

        await Assert.ThrowsAsync<EndOfStreamException>(() => new DownloadService(client).DownloadAsync(Source, destination));

        Assert.Equal("old file", await File.ReadAllTextAsync(destination));
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task DownloadsDoNotRequireHeadSupportOrContentLength()
    {
        using var folder = new TemporaryFolder();
        string destination = Path.Combine(folder.Path, "test.bin");
        using var client = Client(new UnknownLengthContent());
        var progress = new CapturedProgress();

        await new DownloadService(client).DownloadAsync(Source, destination, progress);

        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(destination));
        Assert.Equal(new DownloadProgress(3, null), progress.Values[^1]);
    }

    [Fact]
    public async Task CancellationDuringTransferPreservesExistingFileAndCleansUp()
    {
        using var folder = new TemporaryFolder();
        string destination = Path.Combine(folder.Path, "test.bin");
        await File.WriteAllTextAsync(destination, "old file");
        var stream = new WaitingStream();
        using var client = Client(new StreamContent(stream));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task download = new DownloadService(client).DownloadAsync(Source, destination, cancellationToken: cancellation.Token);
        await stream.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);

        Assert.Equal("old file", await File.ReadAllTextAsync(destination));
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task CancellationAlsoCoversWaitingForResponseHeaders()
    {
        using var folder = new TemporaryFolder();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new DelegateHandler(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task download = new DownloadService(client).DownloadAsync(Source, Path.Combine(folder.Path, "test.bin"), cancellationToken: cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task DefaultDownloaderRejectsUntrustedHttpsCertificates()
    {
        using var folder = new TemporaryFolder();
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var generatedCertificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Schannel needs an imported key rather than CreateSelfSigned's ephemeral key.
#if NET9_0_OR_GREATER
        using var certificate = X509CertificateLoader.LoadPkcs12(generatedCertificate.Export(X509ContentType.Pfx), "");
#else
        using var certificate = new X509Certificate2(generatedCertificate.Export(X509ContentType.Pfx), "");
#endif
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Exception? serverError = null;
        Task server = ServeAsync();
        try
        {
            var error = await Assert.ThrowsAsync<HttpRequestException>(() => DownloadService.Shared.DownloadAsync(
                new Uri($"https://127.0.0.1:{port}/test.bin"), Path.Combine(folder.Path, "test.bin"), cancellationToken: cancellation.Token));
            Assert.True(error.InnerException is AuthenticationException, $"Client: {error}; Server: {serverError}");
            Assert.Empty(Directory.GetFiles(folder.Path));
        }
        finally
        {
            cancellation.Cancel();
            listener.Stop();
            await server;
        }

        async Task ServeAsync()
        {
            try
            {
                using var connection = await listener.AcceptTcpClientAsync(cancellation.Token);
                using var ssl = new SslStream(connection.GetStream());
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellation.Token);
                byte[] buffer = new byte[4096];
                int count = await ssl.ReadAsync(buffer, cancellation.Token);
                if (count == 0) return;
                await ssl.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 3\r\nConnection: close\r\n\r\nabc"), cancellation.Token);
            }
            catch (AuthenticationException ex) { serverError = ex; }
            catch (IOException ex) { serverError = ex; }
            catch (OperationCanceledException) { }
        }
    }

    private static HttpClient Client(HttpContent content) => new(new DelegateHandler((request, _) =>
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }));

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }

    private sealed class CapturedProgress : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Values { get; } = [];
        public void Report(DownloadProgress value) => Values.Add(value);
    }

    private sealed class UnknownLengthContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(new byte[] { 1, 2, 3 }).AsTask();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
    }

    private sealed class WaitingStream : Stream
    {
        public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
