using System.Diagnostics;

namespace Ruhrcoder.Update.Services;

/// <summary>Die Produktversion, mit der eine Datei gebaut wurde.</summary>
internal static class VersionReader
{
    public static string? ProductVersionOf(string path)
    {
        // Das SDK hängt an die InformationalVersion den Commit an; SemanticVersion verwirft ihn.
        return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).ProductVersion : null;
    }
}
