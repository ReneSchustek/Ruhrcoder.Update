using Ruhrcoder.Update.Models;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Der gemeinsame Weg beider Paketarten: ablehnen, laden, Prüfsumme und Signatur prüfen.</summary>
internal sealed partial class PackageFetcher(
    DownloadFolder folder,
    PackageDownloader downloader,
    PackageVerifier verifier,
    ReleaseSignatureVerifier signature,
    Func<Uri, bool> isAllowedSource,
    ILogger logger)
{
    public async Task<FetchedPackage> FetchAsync(
        UpdateAsset asset,
        string extension,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (Refuse(asset, extension) is { } refusal)
        {
            return FetchedPackage.Failed(refusal);
        }

        string? targetPath = folder.TryPrepare(asset.FileName);
        if (targetPath is null)
        {
            return FetchedPackage.Failed(UpdateDownloadStatus.StorageFailed);
        }

        UpdateDownloadStatus status = await downloader.DownloadAsync(asset.DownloadUrl, targetPath, progress, cancellationToken).ConfigureAwait(false);
        if (status != UpdateDownloadStatus.Verified)
        {
            return FetchedPackage.Failed(status);
        }

        (status, string sha256) = await verifier.VerifyAsync(asset, targetPath, cancellationToken).ConfigureAwait(false);
        return status == UpdateDownloadStatus.Verified
            ? new FetchedPackage(status, targetPath, sha256)
            : FetchedPackage.Failed(status);
    }

    [LoggerMessage(EventId = 720, Level = LogLevel.Warning, Message = "Update-Paket {FileName} trägt keinen veröffentlichten Prüfwert — es wird nicht installiert.")]
    private static partial void LogNoChecksum(ILogger logger, string fileName);

    [LoggerMessage(EventId = 727, Level = LogLevel.Warning, Message = "Update-Paket {FileName} von {Host} abgelehnt: falsche Paketart oder fremde Adresse.")]
    private static partial void LogRefused(ILogger logger, string fileName, string host);

    [LoggerMessage(EventId = 731, Level = LogLevel.Warning, Message = "Update-Paket {FileName} wird nicht installiert: keine Signatur (Schlüssel in dieser Fassung vorhanden: {KeyPresent}).")]
    private static partial void LogNoSignature(ILogger logger, string fileName, bool keyPresent);

    // Ablehnung vor jedem Netzzugriff: ohne Prüfwert oder Signatur, mit fremder Adresse oder mit einem Namen
    // der falschen Paketart wird gar nicht erst geladen.
    private UpdateDownloadStatus? Refuse(UpdateAsset asset, string extension)
    {
        if (string.IsNullOrWhiteSpace(asset.ExpectedSha256))
        {
            LogNoChecksum(logger, asset.FileName);
            return UpdateDownloadStatus.NoChecksumPublished;
        }

        if (asset.Signature.IsEmpty || !signature.IsConfigured)
        {
            LogNoSignature(logger, asset.FileName, signature.IsConfigured);
            return UpdateDownloadStatus.NoSignaturePublished;
        }

        if (!isAllowedSource(asset.DownloadUrl)
            || !Path.GetFileName(asset.FileName).EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            LogRefused(logger, asset.FileName, asset.DownloadUrl.Host);
            return UpdateDownloadStatus.DownloadFailed;
        }

        return null;
    }
}
