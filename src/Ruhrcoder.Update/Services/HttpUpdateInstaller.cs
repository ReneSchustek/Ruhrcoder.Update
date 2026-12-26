using System.Diagnostics;
using System.Security.Cryptography;
using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ruhrcoder.Update.Services;

/// <summary>
/// Lädt das Installationspaket über HTTP in ein eigenes Verzeichnis, prüft es gegen den
/// veröffentlichten SHA-256-Wert und startet es auf Anforderung.
/// <para>
/// Die Prüfsumme kommt aus demselben Release wie das Paket und erkennt deshalb nur einen
/// abgebrochenen oder unterwegs veränderten Download. Die Herkunft belegt die Signatur, geprüft
/// gegen den eingebauten Schlüssel (<see cref="ReleaseSignatureVerifier"/>). Geladen wird nur mit
/// beidem und nur von den Adressen, die <see cref="ReleaseAddressPolicy"/> zulässt; bei jeder
/// Abweichung wird die Datei gelöscht statt gestartet.
/// </para>
/// </summary>
public sealed partial class HttpUpdateInstaller : IUpdateInstaller
{
    private const string InstallerExtension = ".exe";

    private readonly string[] _additionalDownloadHosts;
    private readonly DownloadFolder _folder;
    private readonly PackageDownloader _downloader;
    private readonly PackageVerifier _verifier;
    private readonly ReleaseSignatureVerifier _signature;
    private readonly Action<string> _launch;
    private readonly ILogger<HttpUpdateInstaller> _logger;
    private VerifiedInstaller? _verified;

    /// <summary>Erzeugt den Installer.</summary>
    /// <param name="httpClient">Client für den Paket-Download (nicht der API-Client).</param>
    /// <param name="options">Angaben des Programms: Schlüssel, Ablage, Grenzen und Schalter.</param>
    /// <param name="timeProvider">Uhr für die Stillstandserkennung.</param>
    /// <param name="logger">Protokoll.</param>
    public HttpUpdateInstaller(
        HttpClient httpClient,
        IOptions<UpdateOptions> options,
        TimeProvider timeProvider,
        ILogger<HttpUpdateInstaller> logger)
        : this(
            httpClient,
            Required(options).DownloadDirectory,
            new DownloadLimits(options.Value.MaxPackageBytes, DownloadLimits.Default.StallTimeout),
            new ReleaseSignatureVerifier(options.Value.PublicKeyPem),
            timeProvider,
            path => StartWithShell(path, options.Value.InstallerArguments),
            ReadProductVersion,
            logger,
            options.Value.AdditionalDownloadHosts)
    {
    }

    internal HttpUpdateInstaller(
        HttpClient httpClient,
        string downloadDirectory,
        DownloadLimits limits,
        ReleaseSignatureVerifier signature,
        TimeProvider timeProvider,
        Action<string> launch,
        Func<string, string?> readProductVersion,
        ILogger<HttpUpdateInstaller> logger,
        IEnumerable<string>? additionalDownloadHosts = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadDirectory);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(readProductVersion);
        ArgumentNullException.ThrowIfNull(logger);

        _additionalDownloadHosts = [.. additionalDownloadHosts ?? []];
        _folder = new DownloadFolder(downloadDirectory, logger);
        _downloader = new PackageDownloader(httpClient, IsAllowedSource, limits, timeProvider, logger);
        _verifier = new PackageVerifier(signature, readProductVersion, logger);
        _signature = signature;
        _launch = launch;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<UpdateDownloadResult> DownloadAndVerifyAsync(
        UpdateAsset asset,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asset);
        _verified = null;

        UpdateDownloadStatus? refusal = Refuse(asset);
        if (refusal is not null)
        {
            return UpdateDownloadResult.Failed(refusal.Value);
        }

        string? targetPath = _folder.TryPrepare(asset.FileName);
        return targetPath is null
            ? UpdateDownloadResult.Failed(UpdateDownloadStatus.StorageFailed)
            : await LoadAndVerifyAsync(asset, targetPath, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public bool StartInstaller(string installerPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installerPath);

        VerifiedInstaller? verified = _verified;
        if (verified is null || !string.Equals(Path.GetFullPath(installerPath), verified.Path, StringComparison.OrdinalIgnoreCase))
        {
            LogNotVerified(_logger, installerPath);
            return false;
        }

        try
        {
            return StartUnchanged(verified);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // Start verweigert (z. B. durch SmartScreen abgebrochen) oder Datei nicht mehr
            // lesbar: die Anwendung läuft unverändert weiter, der Nutzer kann neu laden.
            LogInstallerStartFailed(_logger, ex);
            return false;
        }
    }

    // Das Setup trägt die Version, mit der es gebaut wurde, als Produktversion (Inno: AppVersion).
    private static string? ReadProductVersion(string installerPath) => FileVersionInfo.GetVersionInfo(installerPath).ProductVersion;

    private static UpdateOptions Required(IOptions<UpdateOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Value;
    }

    private static void StartWithShell(string installerPath, string arguments)
    {
        using Process? process = Process.Start(new ProcessStartInfo(installerPath, arguments) { UseShellExecute = true });
    }

    [LoggerMessage(EventId = 724, Level = LogLevel.Information, Message = "Update-Paket {FileName} geladen und Prüfsumme bestätigt.")]
    private static partial void LogVerified(ILogger logger, string fileName);

    [LoggerMessage(EventId = 720, Level = LogLevel.Warning, Message = "Update-Paket {FileName} trägt keinen veröffentlichten Prüfwert — es wird nicht installiert.")]
    private static partial void LogNoChecksum(ILogger logger, string fileName);

    [LoggerMessage(EventId = 725, Level = LogLevel.Information, Message = "Installationsprogramm gestartet: {Path}")]
    private static partial void LogInstallerStarted(ILogger logger, string path);

    [LoggerMessage(EventId = 726, Level = LogLevel.Warning, Message = "Installationsprogramm konnte nicht gestartet werden.")]
    private static partial void LogInstallerStartFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 727, Level = LogLevel.Warning, Message = "Update-Paket {FileName} von {Host} abgelehnt: nur Programme von den Release-Adressen werden geladen.")]
    private static partial void LogRefused(ILogger logger, string fileName, string host);

    [LoggerMessage(EventId = 731, Level = LogLevel.Warning, Message = "Update-Paket {FileName} wird nicht installiert: keine Signatur (Schlüssel in dieser Fassung vorhanden: {KeyPresent}).")]
    private static partial void LogNoSignature(ILogger logger, string fileName, bool keyPresent);

    [LoggerMessage(EventId = 728, Level = LogLevel.Warning, Message = "Start abgelehnt: {Path} ist kein in diesem Lauf geprüftes Paket.")]
    private static partial void LogNotVerified(ILogger logger, string path);

    [LoggerMessage(EventId = 729, Level = LogLevel.Error, Message = "Start abgelehnt: {Path} hat sich seit der Prüfung verändert.")]
    private static partial void LogChangedSinceVerification(ILogger logger, string path);

    private async Task<UpdateDownloadResult> LoadAndVerifyAsync(
        UpdateAsset asset,
        string targetPath,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        UpdateDownloadStatus status = await _downloader.DownloadAsync(asset.DownloadUrl, targetPath, progress, cancellationToken).ConfigureAwait(false);
        if (status != UpdateDownloadStatus.Verified)
        {
            return UpdateDownloadResult.Failed(status);
        }

        (status, string sha256) = await _verifier.VerifyAsync(asset, targetPath, cancellationToken).ConfigureAwait(false);
        if (status != UpdateDownloadStatus.Verified)
        {
            return UpdateDownloadResult.Failed(status);
        }

        _verified = new VerifiedInstaller(Path.GetFullPath(targetPath), sha256);
        LogVerified(_logger, asset.FileName);
        return UpdateDownloadResult.Verified(targetPath);
    }

    // Die Datei bleibt bis nach dem Start geöffnet und lässt nur Lesen zu. Zwischen der zweiten
    // Prüfung und dem Start kann sie im benutzerbeschreibbaren Ordner so niemand austauschen.
    private bool StartUnchanged(VerifiedInstaller verified)
    {
        using FileStream locked = new(verified.Path, FileMode.Open, FileAccess.Read, FileShare.Read, PackageFile.BufferSize);
        string actual = Convert.ToHexString(SHA256.HashData(locked));
        if (!string.Equals(actual, verified.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            _verified = null;
            LogChangedSinceVerification(_logger, verified.Path);
            return false;
        }

        _launch(verified.Path);
        LogInstallerStarted(_logger, verified.Path);
        return true;
    }

    // Ablehnung vor jedem Netzzugriff: ohne Prüfwert oder Signatur, mit fremder Adresse oder mit einem Namen,
    // der kein Programm ist, wird gar nicht erst geladen.
    private UpdateDownloadStatus? Refuse(UpdateAsset asset)
    {
        if (string.IsNullOrWhiteSpace(asset.ExpectedSha256))
        {
            LogNoChecksum(_logger, asset.FileName);
            return UpdateDownloadStatus.NoChecksumPublished;
        }

        if (asset.Signature.IsEmpty || !_signature.IsConfigured)
        {
            LogNoSignature(_logger, asset.FileName, _signature.IsConfigured);
            return UpdateDownloadStatus.NoSignaturePublished;
        }

        if (!IsAllowedSource(asset.DownloadUrl)
            || !Path.GetFileName(asset.FileName).EndsWith(InstallerExtension, StringComparison.OrdinalIgnoreCase))
        {
            LogRefused(_logger, asset.FileName, asset.DownloadUrl.Host);
            return UpdateDownloadStatus.DownloadFailed;
        }

        return null;
    }

    private bool IsAllowedSource(Uri address) =>
        ReleaseAddressPolicy.IsTransferAddress(address, _additionalDownloadHosts);

    /// <summary>Das zuletzt geprüfte Paket: nur dieses darf gestartet werden.</summary>
    private sealed record VerifiedInstaller(string Path, string Sha256);
}
