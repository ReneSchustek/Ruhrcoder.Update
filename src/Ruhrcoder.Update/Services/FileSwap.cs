using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Ersetzt Dateien eines Ordners und stellt bei einem Fehler den alten Stand wieder her.</summary>
internal sealed partial class FileSwap(TimeSpan retryDelay, TimeProvider timeProvider, ILogger logger)
{
    private const string BackupSuffix = ".bak-update";
    private const int Attempts = 10;

    public async Task ApplyAsync(string source, string target, IList<string> preserved, CancellationToken cancellationToken)
    {
        List<string> replaced = [];
        List<string> added = [];
        bool complete = false;
        try
        {
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                string destination = Path.Combine(target, relative);
                if (preserved.Contains(relative, StringComparer.OrdinalIgnoreCase) && File.Exists(destination))
                {
                    continue;
                }

                Remember(destination, replaced, added);
                await CopyAsync(file, destination, cancellationToken).ConfigureAwait(false);
            }

            complete = true;
        }
        finally
        {
            // Auch ein Abbruch darf keinen halb ersetzten Programmordner hinterlassen.
            Finish(complete, replaced, added);
        }
    }

    private static void Remember(string destination, List<string> replaced, List<string> added)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (!File.Exists(destination))
        {
            added.Add(destination);
            return;
        }

        File.Copy(destination, destination + BackupSuffix, overwrite: true);
        replaced.Add(destination);
    }

    [LoggerMessage(EventId = 743, Level = LogLevel.Error, Message = "Zurückrollen von {Path} misslungen.")]
    private static partial void LogRollbackFailed(ILogger logger, Exception exception, string path);

    private void Finish(bool complete, List<string> replaced, List<string> added)
    {
        if (!complete)
        {
            added.ForEach(PackageFile.TryDelete);
            replaced.ForEach(Restore);
            return;
        }

        replaced.ForEach(path => PackageFile.TryDelete(path + BackupSuffix));
    }

    private void Restore(string path)
    {
        try
        {
            File.Move(path + BackupSuffix, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogRollbackFailed(logger, ex, path);
        }
    }

    // Das alte Programm gibt seine Dateien nicht immer sofort frei, auch nicht nach seinem Ende.
    private async Task CopyAsync(string source, string destination, CancellationToken cancellationToken)
    {
        for (int attempt = 1; attempt < Attempts; attempt++)
        {
            try
            {
                File.Copy(source, destination, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(retryDelay, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }

        // Der letzte Versuch wirft; dann rollt der Aufrufer zurück.
        File.Copy(source, destination, overwrite: true);
    }
}
