using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Das Verzeichnis, in das Installationspakete geladen werden.</summary>
internal sealed partial class DownloadFolder(string directory, ILogger logger)
{
    /// <summary>
    /// Legt für jeden Download einen frischen Unterordner an und räumt frühere weg.
    /// </summary>
    /// <remarks>
    /// Ein Setup, das sich erhöht ausführt, lädt unter Umständen Bibliotheken aus seinem eigenen
    /// Ordner. Im frischen Ordner liegt nichts, was vorher jemand dort abgelegt haben könnte.
    /// </remarks>
    public string? TryPrepare(string fileName)
    {
        try
        {
            _ = Directory.CreateDirectory(directory);
            RemovePreviousDownloads();
            string folder = Directory.CreateDirectory(Path.Combine(directory, Guid.NewGuid().ToString("N"))).FullName;
            return Path.Combine(folder, Path.GetFileName(fileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogStorageFailed(logger, ex);
            return null;
        }
    }

    [LoggerMessage(EventId = 721, Level = LogLevel.Warning, Message = "Update-Paket konnte nicht abgelegt werden.")]
    private static partial void LogStorageFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 730, Level = LogLevel.Debug, Message = "Früherer Download-Ordner bleibt vorerst liegen: {Folder}")]
    private static partial void LogCleanupSkipped(ILogger logger, string folder, Exception exception);

    private void RemovePreviousDownloads()
    {
        foreach (string folder in Directory.EnumerateDirectories(directory))
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ein Setup, das noch läuft, hält seine Datei offen. Der Ordner bleibt dann bis
                // zum nächsten Download liegen.
                LogCleanupSkipped(logger, folder, ex);
            }
        }
    }
}
