using PSMultiTools.Classes;
using Xunit;

namespace PSMultiTools.Tests;

public class RoutingAndFileTests
{
    [Theory]
    [InlineData("16.2.0", "16.10.0", true)]
    [InlineData("16.2.0", "16.2.0\r\n", false)]
    [InlineData("16.2.0+commit", "16.2.0", false)]
    [InlineData("16.2", "16.2.0", false)]
    [InlineData("16.10.0", "16.2.0", false)]
    [InlineData("16.2.0", "invalid", false)]
    [InlineData("invalid", "16.3.0", false)]
    public void UpdateChecksCompareReleaseNumbers(string installed, string available, bool expected)
    {
        Assert.Equal(expected, Utils.IsNewerVersion(installed, available));
    }

    [Theory]
    [InlineData("sample.PKG")]
    [InlineData("PARAM.JSON")]
    [InlineData("manifest.json")]
    [InlineData("payload.elf")]
    [InlineData("payload.bin")]
    public void StartupAcceptsSupportedFiles(string name)
    {
        Assert.Equal(name, StartupFile.GetSupportedPath([name]));
        Assert.Equal(name, StartupFile.GetSupportedPath(["\"" + name + "\""]));
    }

    [Fact]
    public void StartupDecodesFileUriAndEscapedSpaces()
    {
        string path = Path.Combine(Path.GetTempPath(), "game folder", "sample.pkg");
        Assert.Equal(path, StartupFile.GetSupportedPath([new Uri(path).AbsoluteUri]));
    }

    [Fact]
    public void StartupFallsBackForUnsupportedOrMultipleArguments()
    {
        Assert.Null(StartupFile.GetSupportedPath(null));
        Assert.Null(StartupFile.GetSupportedPath([]));
        Assert.Null(StartupFile.GetSupportedPath(["custom.json"]));
        Assert.Null(StartupFile.GetSupportedPath(["disc.iso"]));
        Assert.Null(StartupFile.GetSupportedPath(["a.pkg", "b.pkg"]));
    }

    [Fact]
    public void RenameTreatsApostrophesBracketsAndDollarSignsAsLiteralNames()
    {
        using var folder = new TemporaryFolder();
        string source = Path.Combine(folder.Path, "Original [backup]");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "marker.txt"), "preserve");
        const string newName = "Assassin's Creed [$game]";

        Assert.True(Utils.RenameFolder(source, newName));
        Assert.False(Directory.Exists(source));
        Assert.Equal("preserve", File.ReadAllText(Path.Combine(folder.Path, newName, "marker.txt")));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../escape")]
    [InlineData("sub/folder")]
    [InlineData("sub\\folder")]
    [InlineData("")]
    public void RenameRejectsPathsAndPreservesSource(string newName)
    {
        using var folder = new TemporaryFolder();
        string source = Path.Combine(folder.Path, "Original");
        Directory.CreateDirectory(source);
        Assert.Throws<ArgumentException>(() => Utils.RenameFolder(source, newName));
        Assert.True(Directory.Exists(source));
    }

    [Fact]
    public void RenameDoesNotOverwriteAnExistingFolder()
    {
        using var folder = new TemporaryFolder();
        string source = Directory.CreateDirectory(Path.Combine(folder.Path, "Original")).FullName;
        Directory.CreateDirectory(Path.Combine(folder.Path, "Existing"));
        Assert.Throws<IOException>(() => Utils.RenameFolder(source, "Existing"));
        Assert.True(Directory.Exists(source));
    }

    [Fact]
    public void CatalogPreservesConfiguredBaseDirectory()
    {
        Assert.Equal("https://downloads.example/catalog/ps1/tool.zip",
            DownloadCatalog.Resolve("https://downloads.example/catalog", "ps1/tool.zip").AbsoluteUri);
        Assert.Throws<InvalidOperationException>(() => DownloadCatalog.Resolve(null, "ps1/tool.zip"));
    }

    [Theory]
    [InlineData("http://downloads.example/")]
    [InlineData("https://X.X.X.X/")]
    [InlineData("https://user:password@downloads.example/")]
    [InlineData("https://downloads.example/?query=yes")]
    [InlineData("not a URL")]
    public void CatalogRejectsInvalidOrInsecureServers(string server)
    {
        Assert.Throws<ArgumentException>(() => DownloadCatalog.Resolve(server, "ps1/tool.zip"));
    }

    [Theory]
    [InlineData("../escape.zip")]
    [InlineData("https://other.example/tool.zip")]
    [InlineData("//other.example/tool.zip")]
    [InlineData("/tool.zip")]
    [InlineData("..\\escape.zip")]
    public void CatalogRejectsPathsOutsideTheServerDirectory(string path)
    {
        Assert.Throws<ArgumentException>(() => DownloadCatalog.Resolve("https://downloads.example/catalog/", path));
    }
}

internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PSMT-tests-" + Guid.NewGuid().ToString("N"));

    public TemporaryFolder() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        string fullPath = System.IO.Path.GetFullPath(Path);
        string temporaryRoot = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()));
        if (!string.Equals(System.IO.Path.GetDirectoryName(fullPath), temporaryRoot, StringComparison.OrdinalIgnoreCase) ||
            !System.IO.Path.GetFileName(fullPath).StartsWith("PSMT-tests-", StringComparison.Ordinal))
            throw new InvalidOperationException("Test cleanup must remain inside its temporary directory.");
        Directory.Delete(fullPath, recursive: true);
    }
}
