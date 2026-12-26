using System.Security.Cryptography;

namespace Ruhrcoder.Update.Services;

/// <summary>Zugriffe auf das abgelegte Paket, die Laden, Prüfen und Start gemeinsam brauchen.</summary>
internal static class PackageFile
{
    // Dieselbe Größe wie der Kopierpuffer von .NET, knapp unter der Grenze von 85.000 Byte,
    // ab der ein Array im Large Object Heap landet.
    public const int BufferSize = 81920;

    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aufräumen ist Kür: Ein liegengebliebenes Paket räumt der nächste Download weg,
            // und starten lässt es sich ohne erneute Prüfung nicht.
        }
    }

    /// <summary>Berechnet den SHA-256 der Datei in Hex-Großschreibung.</summary>
    public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash);
        }
    }
}
