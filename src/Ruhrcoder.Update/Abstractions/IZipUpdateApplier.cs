using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Abstractions;

/// <summary>Ersetzt die Programmdateien durch ein bereitgelegtes Update.</summary>
public interface IZipUpdateApplier
{
    /// <summary>Startet den Helfer aus dem Ablageordner. Danach beendet sich das Programm.</summary>
    /// <param name="update">Das bereitliegende Update.</param>
    /// <param name="targetDirectory">Der Programmordner.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns><see langword="true"/>, wenn der Helfer läuft.</returns>
    Task<bool> StartAsync(StagedUpdate update, string targetDirectory, CancellationToken cancellationToken);

    /// <summary>
    /// Läuft im Helfer: wartet auf das alte Programm, ersetzt die Dateien, rollt bei Fehlern zurück
    /// und startet das Programm wieder.
    /// </summary>
    /// <param name="args">Der Aufruf aus der Befehlszeile.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns><see langword="true"/>, wenn alle Dateien ersetzt sind.</returns>
    Task<bool> ApplyAsync(UpdateApplyArgs args, CancellationToken cancellationToken);
}
