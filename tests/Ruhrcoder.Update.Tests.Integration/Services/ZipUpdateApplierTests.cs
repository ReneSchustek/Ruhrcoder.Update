using System.ComponentModel;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Tests.Integration.Fakes;

namespace Ruhrcoder.Update.Tests.Integration.Services;

public sealed class ZipUpdateApplierTests : IDisposable
{
    private readonly ZipTestBench _bench = new();

    public void Dispose() => _bench.Dispose();

    private string InTarget(string name) => Path.Combine(_bench.Target, name);

    [Fact]
    public async Task StartAsync_StagedUpdate_StartsHelperFromStagingFolder()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"));

        bool started = await _bench.Applier().StartAsync(staged, _bench.Target, TestContext.Current.CancellationToken);

        Assert.True(started);
        (string executable, IReadOnlyList<string> arguments) = Assert.Single(_bench.Processes.Started);
        Assert.Equal(Path.Combine(staged.Directory, ZipTestBench.Executable), executable);
        Assert.Equal(new UpdateApplyArgs(42, staged.Directory, _bench.Target).ToArgumentList(), arguments);
    }

    [Fact]
    public async Task StartAsync_ProcessStartRefused_ReturnsFalse()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"));
        _bench.Processes.StartFailure = new Win32Exception("abgebrochen");

        bool started = await _bench.Applier().StartAsync(staged, _bench.Target, TestContext.Current.CancellationToken);

        Assert.False(started);
    }

    [Fact]
    public async Task StartAsync_TargetWithoutProgram_ReturnsFalse()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"));

        bool started = await _bench.Applier().StartAsync(staged, _bench.Root, TestContext.Current.CancellationToken);

        Assert.False(started);
        Assert.Empty(_bench.Processes.Started);
    }

    [Fact]
    public async Task ApplyAsync_StagedUpdate_ReplacesFilesKeepsPreservedAndRestarts()
    {
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"), ("portable.flag", "neu"), ("sub/a.dll", "a"));
        await File.WriteAllTextAsync(InTarget("portable.flag"), "meins", TestContext.Current.CancellationToken);
        _bench.Options.PreservedFiles.Add("portable.flag");

        bool applied = await _bench.Applier().ApplyAsync(new UpdateApplyArgs(7, staged.Directory, _bench.Target), TestContext.Current.CancellationToken);

        Assert.True(applied);
        Assert.Equal("neu", await File.ReadAllTextAsync(InTarget(ZipTestBench.Executable), TestContext.Current.CancellationToken));
        Assert.Equal("meins", await File.ReadAllTextAsync(InTarget("portable.flag"), TestContext.Current.CancellationToken));
        Assert.Equal([7], _bench.Processes.Awaited);
        Assert.Equal(InTarget(ZipTestBench.Executable), Assert.Single(_bench.Processes.Started).Executable);
        Assert.Empty(Directory.GetFiles(_bench.Target, "*.bak-update", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ApplyAsync_FileLocked_RestoresOldStateAndRestarts()
    {
        // Die Reihenfolge der Dateien: erst die EXE, dann eine neue, zuletzt die gesperrte.
        StagedUpdate staged = await _bench.StageAsync((ZipTestBench.Executable, "neu"), ("a.dll", "neu"), ("z.dll", "neu"));
        await File.WriteAllTextAsync(InTarget("z.dll"), "alt", TestContext.Current.CancellationToken);
        bool applied;
        using (FileStream locked = new(InTarget("z.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            applied = await _bench.Applier().ApplyAsync(new UpdateApplyArgs(7, staged.Directory, _bench.Target), TestContext.Current.CancellationToken);
        }

        Assert.False(applied);
        Assert.Equal("alt", await File.ReadAllTextAsync(InTarget(ZipTestBench.Executable), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(InTarget("a.dll")));
        _ = Assert.Single(_bench.Processes.Started);
    }

    [Fact]
    public async Task ApplyAsync_SourceNotRecorded_LeavesTargetUntouched()
    {
        _ = await _bench.StageAsync((ZipTestBench.Executable, "neu"));
        string foreign = Directory.CreateDirectory(Path.Combine(_bench.Root, "fremd")).FullName;
        await File.WriteAllTextAsync(Path.Combine(foreign, ZipTestBench.Executable), "ausgetauscht", TestContext.Current.CancellationToken);

        bool applied = await _bench.Applier().ApplyAsync(new UpdateApplyArgs(7, foreign, _bench.Target), TestContext.Current.CancellationToken);

        Assert.False(applied);
        Assert.Equal("alt", await File.ReadAllTextAsync(InTarget(ZipTestBench.Executable), TestContext.Current.CancellationToken));
        Assert.Empty(_bench.Processes.Started);
    }
}
