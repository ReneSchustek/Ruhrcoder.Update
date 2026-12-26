using System.IO.Compression;

namespace Ruhrcoder.Update.Services;

/// <summary>Entpackt ein geprüftes ZIP mit Grenzen für Anzahl und Größe und ohne Ausbruch aus dem Ziel.</summary>
internal sealed class ArchiveExtractor(int maxEntries, long maxBytes)
{
    private const int DefaultMaxEntries = 20_000;
    private const long DefaultMaxBytes = 1024L * 1024 * 1024;

    public static ArchiveExtractor Default { get; } = new(DefaultMaxEntries, DefaultMaxBytes);

    /// <exception cref="InvalidDataException">Grenze überschritten oder Eintrag außerhalb des Ziels.</exception>
    public async Task ExtractAsync(string zipPath, string destination, CancellationToken cancellationToken)
    {
        string root = Path.GetFullPath(Directory.CreateDirectory(destination).FullName) + Path.DirectorySeparatorChar;
        using ZipArchive archive = await ZipFile.OpenReadAsync(zipPath, cancellationToken).ConfigureAwait(false);
        if (archive.Entries.Count > maxEntries)
        {
            throw new InvalidDataException($"Das Paket enthält zu viele Einträge ({archive.Entries.Count}).");
        }

        long written = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Eintrag verlässt den Zielordner: {entry.FullName}");
            }

            if (entry.Name.Length == 0)
            {
                _ = Directory.CreateDirectory(target);
                continue;
            }

            written = await WriteEntryAsync(entry, target, written, cancellationToken).ConfigureAwait(false);
        }
    }

    // Gezählt wird beim Schreiben: Die Größenangabe im Archiv kann lügen.
    private async Task<long> WriteEntryAsync(ZipArchiveEntry entry, string target, long written, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Stream source = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            FileStream file = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, PackageFile.BufferSize, useAsync: true);
            await using (file.ConfigureAwait(false))
            {
                byte[] buffer = new byte[PackageFile.BufferSize];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    written += read;
                    if (written > maxBytes)
                    {
                        throw new InvalidDataException("Das entpackte Paket ist zu groß.");
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return written;
    }
}
