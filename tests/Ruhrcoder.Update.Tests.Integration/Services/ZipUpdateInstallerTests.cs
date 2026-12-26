using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Services;
using Ruhrcoder.Update.Tests.Integration.Fakes;

namespace Ruhrcoder.Update.Tests.Integration.Services;

public sealed class ZipUpdateInstallerTests : IDisposable
{
    private readonly ZipTestBench _bench = new();

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task StageAsync_ValidPackage_ExtractsAndRemembersUpdate()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"), ("sub/", ""), ("sub/a.dll", "a"));
        ZipUpdateInstaller sut = _bench.Installer([]);

        StagedUpdate? pending = await sut.FindPendingAsync(new SemanticVersion(1, 0, 0), TestContext.Current.CancellationToken);

        Assert.Equal(staged, pending);
        Assert.True(File.Exists(Path.Combine(staged.Directory, "sub", "a.dll")));
    }

    [Fact]
    public async Task StageAsync_EntryLeavingTarget_RejectsPackage()
    {
        byte[] zip = ZipTestBench.Zip(("../../fremd.dll", "x"));

        UpdateStageResult result = await _bench.Installer(zip).StageAsync(_bench.AssetFor(zip), null, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateDownloadStatus.PackageInvalid, result.Status);
        Assert.Empty(Directory.GetFiles(_bench.Root, "fremd.dll", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(10, 2)]
    public async Task StageAsync_ArchiveOverLimit_RejectsPackage(int maxEntries, long maxBytes)
    {
        byte[] zip = ZipTestBench.Zip((ZipTestBench.Executable, "neu"), ("a.dll", "abc"));

        UpdateStageResult result = await _bench.Installer(zip, new ArchiveExtractor(maxEntries, maxBytes))
            .StageAsync(_bench.AssetFor(zip), null, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateDownloadStatus.PackageInvalid, result.Status);
        Assert.False(Directory.Exists(_bench.Store.StagingRoot));
    }

    [Fact]
    public async Task StageAsync_PackageCarriesOtherVersion_RejectsPackage()
    {
        _bench.PackagedVersion = "1.0.0";
        byte[] zip = ZipTestBench.Zip((ZipTestBench.Executable, "alt"));

        UpdateStageResult result = await _bench.Installer(zip).StageAsync(_bench.AssetFor(zip), null, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateDownloadStatus.VersionMismatch, result.Status);
        Assert.False(Directory.Exists(_bench.Store.StagingRoot));
    }

    [Fact]
    public async Task StageAsync_NoAnnouncedVersion_RejectsPackage()
    {
        byte[] zip = ZipTestBench.Zip((ZipTestBench.Executable, "neu"));

        UpdateStageResult result = await _bench.Installer(zip)
            .StageAsync(_bench.AssetFor(zip) with { Version = null }, null, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateDownloadStatus.VersionMismatch, result.Status);
    }

    [Fact]
    public async Task StageAsync_ForeignSignature_DoesNotExtract()
    {
        byte[] zip = ZipTestBench.Zip((ZipTestBench.Executable, "neu"));
        using ZipTestBench other = new();

        UpdateStageResult result = await _bench.Installer(zip).StageAsync(other.AssetFor(zip), null, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateDownloadStatus.SignatureInvalid, result.Status);
        Assert.False(Directory.Exists(_bench.Store.StagingRoot));
    }

    [Fact]
    public async Task FindPendingAsync_FileChangedAfterStaging_DiscardsUpdate()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"), ("a.dll", "a"));
        await File.WriteAllTextAsync(Path.Combine(staged.Directory, "a.dll"), "ausgetauscht", TestContext.Current.CancellationToken);

        StagedUpdate? pending = await _bench.Installer([]).FindPendingAsync(new SemanticVersion(1, 0, 0), TestContext.Current.CancellationToken);

        Assert.Null(pending);
        Assert.False(Directory.Exists(staged.Directory));
    }

    [Fact]
    public async Task FindPendingAsync_AlreadyInstalled_DiscardsUpdate()
    {
        _ = await _bench.StageAsync((ZipTestBench.Executable, "neu"));

        StagedUpdate? pending = await _bench.Installer([]).FindPendingAsync(new SemanticVersion(2, 0, 0), TestContext.Current.CancellationToken);

        Assert.Null(pending);
    }

    [Theory]
    [InlineData("kein json")]
    [InlineData("null")]
    [InlineData("{\"Version\":\"../..\",\"Fingerprint\":\"x\"}")]
    public async Task FindPendingAsync_DamagedRecord_ReturnsNull(string record)
    {
        _ = Directory.CreateDirectory(_bench.Options.DataDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(_bench.Options.DataDirectory, "pending-update.json"), record, TestContext.Current.CancellationToken);

        StagedUpdate? pending = await _bench.Installer([]).FindPendingAsync(new SemanticVersion(1, 0, 0), TestContext.Current.CancellationToken);

        Assert.Null(pending);
    }
}
