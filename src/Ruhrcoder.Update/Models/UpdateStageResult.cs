namespace Ruhrcoder.Update.Models;

/// <summary>Ergebnis von <see cref="Abstractions.IZipUpdateInstaller.StageAsync"/>.</summary>
/// <param name="Status">Ausgang des Vorgangs.</param>
/// <param name="Update">Das bereitliegende Update, sonst <see langword="null"/>.</param>
public sealed record UpdateStageResult(UpdateDownloadStatus Status, StagedUpdate? Update);
