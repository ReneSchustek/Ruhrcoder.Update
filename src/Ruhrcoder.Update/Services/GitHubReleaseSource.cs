using System.Text.Json;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Holt die neueste Veröffentlichung des Repositorys von der GitHub-API.</summary>
internal sealed partial class GitHubReleaseSource(HttpClient httpClient, UpdateOptions options, ILogger logger)
{
    /// <summary>
    /// Obergrenze der Release-Antwort. Sie ist wenige Kilobyte groß, mit langen Release-Notizen
    /// und vielen Anhängen einige zehn; ein Megabyte lässt reichlich Luft.
    /// </summary>
    private const int MaxReleaseResponseBytes = 1024 * 1024;

    /// <summary>
    /// <c>Fetched=false</c> heißt: Netz- oder Parser-Fehler, schon protokolliert und nicht fatal.
    /// <c>Release=null</c> bei <c>Fetched=true</c> heißt: Die API hat mit leerem Inhalt geantwortet.
    /// </summary>
    public async Task<(bool Fetched, GitHubRelease? Release)> TryFetchLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            string requestUri = string.Concat(
                "repos/",
                Uri.EscapeDataString(options.RepositoryOwner),
                "/",
                Uri.EscapeDataString(options.RepositoryName),
                "/releases/latest");
            byte[] body = await LimitedResponseReader
                .ReadAsync(httpClient, new Uri(requestUri, UriKind.Relative), MaxReleaseResponseBytes, isTrustedSource: null, cancellationToken)
                .ConfigureAwait(false);
            return (true, JsonSerializer.Deserialize<GitHubRelease>(body));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException or UriFormatException)
        {
            // Kein Netz, Timeout, ungültige Antwort: bewusst nicht-fatal.
            LogCheckFailed(logger, ex);
            return (false, null);
        }
    }

    [LoggerMessage(EventId = 711, Level = LogLevel.Warning, Message = "Update-Prüfung fehlgeschlagen — kein Netz oder ungültige Antwort.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
