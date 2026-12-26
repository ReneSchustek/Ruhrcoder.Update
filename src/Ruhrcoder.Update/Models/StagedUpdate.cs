namespace Ruhrcoder.Update.Models;

/// <summary>Ein entpacktes, geprüftes Update, das auf das Einspielen wartet.</summary>
/// <param name="Directory">Ordner mit den entpackten Dateien.</param>
/// <param name="Version">Version des Pakets.</param>
public sealed record StagedUpdate(string Directory, SemanticVersion Version);
