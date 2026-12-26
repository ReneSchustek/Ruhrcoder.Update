using Ruhrcoder.Update.Models;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Prüft ein geladenes Paket gegen Prüfwert, Signatur und Version; was durchfällt, wird gelöscht.</summary>
internal sealed partial class PackageVerifier(
    ReleaseSignatureVerifier signatureVerifier,
    Func<string, string?> readProductVersion,
    ILogger logger)
{
    public async Task<(UpdateDownloadStatus Status, string Sha256)> VerifyAsync(UpdateAsset asset, string targetPath, CancellationToken cancellationToken)
    {
        string? actual = await TryHashAsync(targetPath, cancellationToken).ConfigureAwait(false);
        UpdateDownloadStatus status = actual is null
            ? UpdateDownloadStatus.StorageFailed
            : await JudgeAsync(asset, targetPath, actual).ConfigureAwait(false);
        if (status != UpdateDownloadStatus.Verified)
        {
            PackageFile.TryDelete(targetPath);
        }

        return (status, actual ?? string.Empty);
    }

    [LoggerMessage(EventId = 723, Level = LogLevel.Error, Message = "Prüfsumme von {FileName} weicht ab (erwartet {Expected}, berechnet {Actual}) — Datei verworfen.")]
    private static partial void LogChecksumMismatch(ILogger logger, string fileName, string expected, string actual);

    [LoggerMessage(EventId = 732, Level = LogLevel.Error, Message = "Signatur von {FileName} passt nicht zum Paket — Datei verworfen.")]
    private static partial void LogSignatureInvalid(ILogger logger, string fileName);

    [LoggerMessage(EventId = 733, Level = LogLevel.Error, Message = "Paket {FileName} verworfen: Das Release kündigt {Announced} an, das Paket trägt {Carried}.")]
    private static partial void LogVersionMismatch(ILogger logger, string fileName, string announced, string carried);

    [LoggerMessage(EventId = 734, Level = LogLevel.Warning, Message = "Update-Paket ließ sich nicht lesen.")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);

    private async Task<UpdateDownloadStatus> JudgeAsync(UpdateAsset asset, string targetPath, string actual)
    {
        if (!string.Equals(actual, asset.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            LogChecksumMismatch(logger, asset.FileName, asset.ExpectedSha256 ?? string.Empty, actual);
            return UpdateDownloadStatus.ChecksumMismatch;
        }

        if (!await HasValidSignatureAsync(targetPath, asset.Signature).ConfigureAwait(false))
        {
            LogSignatureInvalid(logger, asset.FileName);
            return UpdateDownloadStatus.SignatureInvalid;
        }

        // Nach der Signatur: Erst jetzt ist die Versionsangabe im Paket echt, denn sie gehört zum
        // signierten Inhalt. Die Angabe des Release allein ist es nicht.
        return CarriesAnnouncedVersion(asset, targetPath) ? UpdateDownloadStatus.Verified : UpdateDownloadStatus.VersionMismatch;
    }

    private bool CarriesAnnouncedVersion(UpdateAsset asset, string targetPath)
    {
        string? packaged = readProductVersion(targetPath);
        if (asset.Version is { } announced
            && SemanticVersion.TryParse(packaged?.Trim(), out SemanticVersion carried)
            && carried == announced)
        {
            return true;
        }

        LogVersionMismatch(logger, asset.FileName, asset.Version?.ToString() ?? string.Empty, packaged ?? string.Empty);
        return false;
    }

    private async Task<string?> TryHashAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await PackageFile.ComputeSha256Async(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ein Virenscanner sperrt eine frisch geschriebene .exe gern für einen Moment.
            LogReadFailed(logger, ex);
            return null;
        }
    }

    private async Task<bool> HasValidSignatureAsync(string path, ReadOnlyMemory<byte> signature)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, PackageFile.BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            return signatureVerifier.Verify(stream, signature);
        }
    }
}
