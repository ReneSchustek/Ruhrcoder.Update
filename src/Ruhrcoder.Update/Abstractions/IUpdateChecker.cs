using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Abstractions;

/// <summary>
/// Prüft, ob eine neuere Version der Anwendung veröffentlicht wurde. Implementierungen
/// arbeiten bewusst fehlertolerant: fehlt das Netz oder antwortet die Quelle ungültig,
/// liefern sie <see cref="UpdateCheckStatus.Failed"/> statt eine Ausnahme zu werfen.
/// </summary>
public interface IUpdateChecker
{
    /// <summary>
    /// Die Prüfung beim Programmstart: Innerhalb des Intervalls geht nichts über das Netz, damit
    /// häufige Starts die GitHub-API nicht belasten. Wiederholt wird bei Fehlern nicht; der nächste
    /// Start prüft erneut.
    /// </summary>
    /// <param name="cancellationToken">Abbruch-Token; wird kooperativ beachtet.</param>
    /// <returns>Das Prüfergebnis, niemals <see langword="null"/>.</returns>
    Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Die vom Nutzer ausgelöste Prüfung ohne Drossel: Wer den Knopf drückt, erwartet eine echte
    /// Abfrage und keine Auskunft von gestern.
    /// </summary>
    /// <param name="cancellationToken">Abbruch-Token; wird kooperativ beachtet.</param>
    /// <returns>Das Prüfergebnis, niemals <see langword="null"/>.</returns>
    Task<UpdateCheckResult> CheckNowAsync(CancellationToken cancellationToken);
}
