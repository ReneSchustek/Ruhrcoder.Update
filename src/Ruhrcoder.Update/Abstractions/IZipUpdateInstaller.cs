using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Abstractions;

/// <summary>Lädt ein ZIP-Paket, prüft es und legt es entpackt bereit.</summary>
public interface IZipUpdateInstaller
{
    /// <summary>Laden, Prüfsumme, Signatur, Entpacken, Versionsabgleich.</summary>
    /// <param name="asset">Das Paket aus der Update-Prüfung.</param>
    /// <param name="progress">Fortschritt des Ladens in Prozent.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Ausgang und bei Erfolg das bereitliegende Update.</returns>
    Task<UpdateStageResult> StageAsync(UpdateAsset asset, IProgress<int>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Ein früher bereitgelegtes Update, sofern es neuer ist als <paramref name="current"/> und seitdem
    /// keine Datei verändert wurde. Alles andere wird verworfen.
    /// </summary>
    /// <param name="current">Die laufende Version.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Das Update oder <see langword="null"/>.</returns>
    Task<StagedUpdate?> FindPendingAsync(SemanticVersion current, CancellationToken cancellationToken);
}
