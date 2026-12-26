using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Lädt ein ZIP-Paket, entpackt es nach allen Prüfungen und vermerkt es als bereit.</summary>
internal sealed partial class ZipUpdateInstaller(
    PackageFetcher fetcher,
    PackageVerifier verifier,
    PendingUpdateStore store,
    ArchiveExtractor extractor,
    UpdateOptions options,
    ILogger logger) : IZipUpdateInstaller
{
    private const string PackageExtension = ".zip";

    public async Task<UpdateStageResult> StageAsync(UpdateAsset asset, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asset);

        FetchedPackage package = await fetcher.FetchAsync(asset, PackageExtension, progress, cancellationToken).ConfigureAwait(false);
        if (package.Path is null)
        {
            return new UpdateStageResult(package.Status, null);
        }

        // Ohne angekündigte Version ließe sich nicht belegen, was entpackt wurde.
        if (asset.Version is not { } version)
        {
            PackageFile.TryDelete(package.Path);
            return new UpdateStageResult(UpdateDownloadStatus.VersionMismatch, null);
        }

        UpdateDownloadStatus status = await UnpackAsync(asset, version, package.Path, cancellationToken).ConfigureAwait(false);
        PackageFile.TryDelete(package.Path);
        return status == UpdateDownloadStatus.Verified
            ? new UpdateStageResult(status, new StagedUpdate(store.DirectoryFor(version), version))
            : new UpdateStageResult(status, null);
    }

    public async Task<StagedUpdate?> FindPendingAsync(SemanticVersion current, CancellationToken cancellationToken)
    {
        StagedUpdate? pending = await store.FindAsync(cancellationToken).ConfigureAwait(false);
        if (pending is not null && pending.Version > current)
        {
            return pending;
        }

        store.Discard();
        return null;
    }

    [LoggerMessage(EventId = 742, Level = LogLevel.Warning, Message = "Update-Paket ließ sich nicht entpacken.")]
    private static partial void LogUnpackFailed(ILogger logger, Exception exception);

    private async Task<UpdateDownloadStatus> UnpackAsync(
        UpdateAsset asset,
        SemanticVersion version,
        string zipPath,
        CancellationToken cancellationToken)
    {
        store.Discard();
        try
        {
            string directory = store.DirectoryFor(version);
            await extractor.ExtractAsync(zipPath, directory, cancellationToken).ConfigureAwait(false);
            if (!verifier.CarriesAnnouncedVersion(asset, Path.Combine(directory, options.ExecutableName)))
            {
                store.Discard();
                return UpdateDownloadStatus.VersionMismatch;
            }

            await store.RecordAsync(version, cancellationToken).ConfigureAwait(false);
            return UpdateDownloadStatus.Verified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            LogUnpackFailed(logger, ex);
            store.Discard();
            return ex is InvalidDataException ? UpdateDownloadStatus.PackageInvalid : UpdateDownloadStatus.StorageFailed;
        }
    }
}
