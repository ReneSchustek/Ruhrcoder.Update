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

    private readonly PackageFetcher _fetcher;
    private readonly PackageVerifier _verifier;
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
            VersionReader.ProductVersionOf,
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

        _verifier = new PackageVerifier(signature, readProductVersion, logger);
        _fetcher = PackageFetchers.Create(httpClient, downloadDirectory, limits, signature, _verifier, timeProvider, additionalDownloadHosts, logger);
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

        FetchedPackage package = await _fetcher.FetchAsync(asset, InstallerExtension, progress, cancellationToken).ConfigureAwait(false);
        if (package.Path is null)
        {
            return UpdateDownloadResult.Failed(package.Status);
        }

        if (!_verifier.CarriesAnnouncedVersion(asset, package.Path))
        {
            PackageFile.TryDelete(package.Path);
            return UpdateDownloadResult.Failed(UpdateDownloadStatus.VersionMismatch);
        }

        _verified = new VerifiedInstaller(Path.GetFullPath(package.Path), package.Sha256);
        LogVerified(_logger, asset.FileName);
        return UpdateDownloadResult.Verified(package.Path);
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

    [LoggerMessage(EventId = 725, Level = LogLevel.Information, Message = "Installationsprogramm gestartet: {Path}")]
    private static partial void LogInstallerStarted(ILogger logger, string path);

    [LoggerMessage(EventId = 726, Level = LogLevel.Warning, Message = "Installationsprogramm konnte nicht gestartet werden.")]
    private static partial void LogInstallerStartFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 728, Level = LogLevel.Warning, Message = "Start abgelehnt: {Path} ist kein in diesem Lauf geprüftes Paket.")]
    private static partial void LogNotVerified(ILogger logger, string path);

    [LoggerMessage(EventId = 729, Level = LogLevel.Error, Message = "Start abgelehnt: {Path} hat sich seit der Prüfung verändert.")]
    private static partial void LogChangedSinceVerification(ILogger logger, string path);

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

    /// <summary>Das zuletzt geprüfte Paket: nur dieses darf gestartet werden.</summary>
    private sealed record VerifiedInstaller(string Path, string Sha256);
}
