using System.Security.Cryptography;
using System.Text;

namespace Ruhrcoder.Update.Services;

/// <summary>
/// Ein Prüfwert über alle Dateien eines Ordners samt Namen. Nur die EXE zu prüfen reichte nicht:
/// Eine ausgetauschte DLL liefe mit.
/// </summary>
internal static class DirectoryFingerprint
{
    public static async Task<string> ComputeAsync(string directory, CancellationToken cancellationToken)
    {
        StringBuilder listing = new();
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string hash = await PackageFile.ComputeSha256Async(file, cancellationToken).ConfigureAwait(false);
            _ = listing.Append(Path.GetRelativePath(directory, file)).Append('|').Append(hash).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(listing.ToString())));
    }
}
