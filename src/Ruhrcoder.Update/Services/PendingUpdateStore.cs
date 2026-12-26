using System.Text.Json;
using Ruhrcoder.Update.Models;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Merkt sich, welches Update bereitliegt und wie sein Ordner aussah.</summary>
internal sealed partial class PendingUpdateStore(string dataDirectory, ILogger logger)
{
    private readonly string _recordPath = Path.Combine(dataDirectory, "pending-update.json");

    public string StagingRoot { get; } = Path.Combine(dataDirectory, "staged");

    public string DirectoryFor(SemanticVersion version) => Path.Combine(StagingRoot, version.ToString());

    public async Task RecordAsync(SemanticVersion version, CancellationToken cancellationToken)
    {
        string fingerprint = await DirectoryFingerprint.ComputeAsync(DirectoryFor(version), cancellationToken).ConfigureAwait(false);
        string json = JsonSerializer.Serialize(new PendingRecord(version.ToString(), fingerprint));
        await File.WriteAllTextAsync(_recordPath, json, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Das vermerkte Update, sofern sein Ordner unverändert ist.</summary>
    public async Task<StagedUpdate?> FindAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_recordPath))
            {
                return null;
            }

            string json = await File.ReadAllTextAsync(_recordPath, cancellationToken).ConfigureAwait(false);
            PendingRecord? record = JsonSerializer.Deserialize<PendingRecord>(json);
            return await ConfirmAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LogUnreadable(logger, ex);
            return null;
        }
    }

    public void Discard()
    {
        PackageFile.TryDelete(_recordPath);
        try
        {
            if (Directory.Exists(StagingRoot))
            {
                Directory.Delete(StagingRoot, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Läuft noch ein Helfer aus dem Ordner, räumt ihn der nächste Start weg.
            LogUnreadable(logger, ex);
        }
    }

    [LoggerMessage(EventId = 740, Level = LogLevel.Warning, Message = "Bereitgelegtes Update ist nicht lesbar oder nicht zu entfernen.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 741, Level = LogLevel.Error, Message = "Bereitgelegtes Update {Version} wurde seit der Prüfung verändert.")]
    private static partial void LogChanged(ILogger logger, string version);

    private async Task<StagedUpdate?> ConfirmAsync(PendingRecord? record, CancellationToken cancellationToken)
    {
        // Die Version wird Teil eines Pfads; nur eine geparste kommt dafür in Frage.
        if (record is null || !SemanticVersion.TryParse(record.Version, out SemanticVersion version)
            || !Directory.Exists(DirectoryFor(version)))
        {
            return null;
        }

        string actual = await DirectoryFingerprint.ComputeAsync(DirectoryFor(version), cancellationToken).ConfigureAwait(false);
        if (actual != record.Fingerprint)
        {
            LogChanged(logger, record.Version);
            return null;
        }

        return new StagedUpdate(DirectoryFor(version), version);
    }

    private sealed record PendingRecord(string Version, string Fingerprint);
}
