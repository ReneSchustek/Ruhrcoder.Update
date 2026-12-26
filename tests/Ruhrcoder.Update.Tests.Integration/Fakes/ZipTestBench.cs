using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.Tests.Integration.Fakes;

/// <summary>Ablage, Schlüsselpaar und Programmordner für die ZIP-Tests.</summary>
internal sealed class ZipTestBench : IDisposable
{
    public const string Executable = "Werkzeug.exe";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("Ruhrcoder.Update.Tests-");
    private readonly List<IDisposable> _disposables = [];

    public ZipTestBench()
    {
        Options = new UpdateOptions { DataDirectory = Path.Combine(_root.FullName, "daten"), ExecutableName = Executable };
        Store = new PendingUpdateStore(Options.DataDirectory, NullLogger.Instance);
        Target = Directory.CreateDirectory(Path.Combine(_root.FullName, "programm")).FullName;
        File.WriteAllText(Path.Combine(Target, Executable), "alt");
    }

    public UpdateOptions Options { get; }

    public PendingUpdateStore Store { get; }

    public string Target { get; }

    public string Root => _root.FullName;

    public FakeProcessHost Processes { get; } = new();

    public string? PackagedVersion { get; set; } = "2.0.0";

    public static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using MemoryStream buffer = new();
        using (ZipArchive archive = new(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string content) in entries)
            {
                using Stream entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return buffer.ToArray();
    }

    public UpdateAsset AssetFor(byte[] content) => new(
        "Werkzeug-2.0.0.zip",
        new Uri("https://github.com/Beispiel/Werkzeug/releases/download/v2.0.0/Werkzeug-2.0.0.zip"),
        Convert.ToHexString(SHA256.HashData(content)),
        _key.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
    {
        Version = new SemanticVersion(2, 0, 0),
    };

    public ZipUpdateInstaller Installer(byte[] content, ArchiveExtractor? extractor = null)
    {
        StubHttpMessageHandler handler = StubHttpMessageHandler.WithStream(content, setContentLength: true);
        HttpClient client = new(handler);
        _disposables.Add(handler);
        _disposables.Add(client);
        ReleaseSignatureVerifier signature = new(_key.ExportSubjectPublicKeyInfoPem());
        PackageVerifier verifier = new(signature, _ => PackagedVersion, NullLogger.Instance);
        PackageFetcher fetcher = PackageFetchers.Create(
            client, Options.DownloadDirectory, DownloadLimits.Default, signature, verifier, TimeProvider.System, null, NullLogger.Instance);
        return new ZipUpdateInstaller(fetcher, verifier, Store, extractor ?? ArchiveExtractor.Default, Options, NullLogger.Instance);
    }

    public ZipUpdateApplier Applier() => new(
        Store,
        new FileSwap(TimeSpan.Zero, TimeProvider.System, NullLogger.Instance),
        Processes,
        Options,
        NullLogger.Instance);

    public async Task<StagedUpdate> StageAsync(params (string Name, string Content)[] entries)
    {
        byte[] zip = Zip(entries);
        UpdateStageResult result = await Installer(zip).StageAsync(AssetFor(zip), null, TestContext.Current.CancellationToken).ConfigureAwait(true);
        return result.Update!;
    }

    public void Dispose()
    {
        _disposables.ForEach(single => single.Dispose());
        _key.Dispose();
        _root.Delete(recursive: true);
    }
}
