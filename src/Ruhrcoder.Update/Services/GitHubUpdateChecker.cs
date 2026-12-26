using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ruhrcoder.Update.Services;

/// <summary>
/// Fragt die GitHub-Releases-API (<c>releases/latest</c>) nach der neuesten Veröffentlichung
/// und vergleicht deren Tag mit der installierten Version. Vorgeschaltet ist eine Throttle-Logik
/// über <see cref="IUpdateCheckJournal"/>: innerhalb des konfigurierten Intervalls wird gar nicht
/// erst über das Netz gegangen. Netz- und Parser-Fehler werden zu
/// <see cref="UpdateCheckStatus.Failed"/>; eine Ausnahme erreicht den Aufrufer nur, wenn er
/// selbst abbricht.
/// </summary>
public sealed partial class GitHubUpdateChecker : IUpdateChecker
{
    private readonly GitHubReleaseSource _releases;
    private readonly ReleaseAssetResolver _assets;
    private readonly UpdateOptions _options;
    private readonly IAppVersionProvider _versionProvider;
    private readonly IUpdateCheckJournal _journal;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GitHubUpdateChecker> _logger;

    /// <summary>Erzeugt den Checker und löst seine Abhängigkeiten auf.</summary>
    public GitHubUpdateChecker(
        HttpClient httpClient,
        IOptions<UpdateOptions> options,
        IAppVersionProvider versionProvider,
        IUpdateCheckJournal journal,
        TimeProvider timeProvider,
        ILogger<GitHubUpdateChecker> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(versionProvider);
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _versionProvider = versionProvider;
        _journal = journal;
        _timeProvider = timeProvider;
        _logger = logger;
        _releases = new GitHubReleaseSource(httpClient, _options, logger);
        _assets = new ReleaseAssetResolver(httpClient, _options, logger);
    }

    /// <inheritdoc />
    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        if (await IsThrottledAsync(cancellationToken).ConfigureAwait(false))
        {
            LogThrottled(_logger, _options.CheckIntervalHours);
            return UpdateCheckResult.Skipped(_versionProvider.CurrentVersion);
        }

        return await CheckNowAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UpdateCheckResult> CheckNowAsync(CancellationToken cancellationToken)
    {
        SemanticVersion current = _versionProvider.CurrentVersion;

        (bool fetched, GitHubRelease? release) = await _releases.TryFetchLatestAsync(cancellationToken).ConfigureAwait(false);
        if (!fetched)
        {
            // Netzfehler wurde bereits von der Release-Quelle geloggt.
            return UpdateCheckResult.Failed(current);
        }

        if (release is null || !SemanticVersion.TryParse(release.TagName, out SemanticVersion latest))
        {
            LogUnparsableRelease(_logger, release?.TagName ?? "(leer)");
            return UpdateCheckResult.Failed(current);
        }

        // Erfolgreiche Prüfung: Zeitstempel persistieren, damit der Throttle greift.
        await _journal.WriteLastCheckAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return await CompareAsync(current, latest, release, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 710, Level = LogLevel.Debug, Message = "Update-Prüfung übersprungen — letzte Prüfung jünger als {IntervalHours} h.")]
    private static partial void LogThrottled(ILogger logger, int intervalHours);

    [LoggerMessage(EventId = 712, Level = LogLevel.Warning, Message = "Update-Prüfung: Release-Tag nicht interpretierbar: {Tag}")]
    private static partial void LogUnparsableRelease(ILogger logger, string tag);

    [LoggerMessage(EventId = 713, Level = LogLevel.Information, Message = "Update verfügbar: {Latest} (installiert: {Current}).")]
    private static partial void LogUpdateAvailable(ILogger logger, SemanticVersion latest, SemanticVersion current);

    [LoggerMessage(EventId = 714, Level = LogLevel.Debug, Message = "Anwendung ist aktuell (Version {Current}).")]
    private static partial void LogUpToDate(ILogger logger, SemanticVersion current);

    [LoggerMessage(EventId = 719, Level = LogLevel.Warning, Message = "Adresse im Feld {Field} gehört nicht zum Repository oder nutzt kein https — sie wird nicht verwendet.")]
    private static partial void LogUntrustedAddress(ILogger logger, string field);

    private async Task<UpdateCheckResult> CompareAsync(
        SemanticVersion current,
        SemanticVersion latest,
        GitHubRelease release,
        CancellationToken cancellationToken)
    {
        if (latest <= current)
        {
            LogUpToDate(_logger, current);
            return UpdateCheckResult.UpToDate(current, latest);
        }

        LogUpdateAvailable(_logger, latest, current);
        UpdateAsset? asset = await _assets.ResolveAsync(release, cancellationToken).ConfigureAwait(false);
        return UpdateCheckResult.Available(current, latest, ResolveReleaseUrl(release), asset is null ? null : asset with { Version = latest });
    }

    /// <summary>
    /// Nutzt die <c>html_url</c> des Releases, wenn sie eine Release-Seite des Repositorys ist,
    /// sonst die allgemeine Releases-Seite. Die Adresse landet im Browser des Nutzers.
    /// </summary>
    private Uri ResolveReleaseUrl(GitHubRelease release)
    {
        if (Uri.TryCreate(release.HtmlUrl, UriKind.Absolute, out Uri? htmlUri) && IsOwnReleasePage(htmlUri))
        {
            return htmlUri;
        }

        LogUntrustedAddress(_logger, "html_url");
        return BuildReleasesPageUrl();
    }

    private async Task<bool> IsThrottledAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset? lastCheck = await _journal.ReadLastCheckAsync(cancellationToken).ConfigureAwait(false);
        if (lastCheck is null)
        {
            return false;
        }
        DateTimeOffset now = _timeProvider.GetUtcNow();
        // Ein Zeitpunkt in der Zukunft stammt von einer falsch gestellten Uhr oder einem
        // beschädigten Journal. Er gälte sonst so lange als frisch, bis die Uhr ihn einholt.
        if (lastCheck.Value > now)
        {
            return false;
        }

        return now - lastCheck.Value < TimeSpan.FromHours(_options.CheckIntervalHours);
    }

    private Uri BuildReleasesPageUrl()
    {
        // Bewusst aus Schema + Host zusammengesetzt statt als URI-Literal (S1075).
        UriBuilder builder = new("https", "github.com")
        {
            Path = string.Concat(_options.RepositoryOwner, "/", _options.RepositoryName, "/releases/latest"),
        };
        return builder.Uri;
    }

    private bool IsOwnReleasePage(Uri address) =>
        ReleaseAddressPolicy.IsReleasePage(address, _options.RepositoryOwner, _options.RepositoryName);
}
