using System.Globalization;

namespace Ruhrcoder.Update.Models;

/// <summary>
/// Aufruf des Helfers: Das neue Programm läuft aus dem Ablageordner, wartet auf das Ende des alten
/// und ersetzt dessen Dateien.
/// </summary>
/// <param name="ProcessId">Prozess, auf dessen Ende gewartet wird.</param>
/// <param name="Source">Ordner mit dem entpackten Update.</param>
/// <param name="Target">Programmordner, der ersetzt wird.</param>
public readonly record struct UpdateApplyArgs(int ProcessId, string Source, string Target)
{
    private const string ApplyFlag = "--apply-update";
    private const int ArgumentCount = 4;
    private const int SourceOffset = 2;
    private const int TargetOffset = 3;

    /// <summary>Erkennt einen Helfer-Aufruf in der Befehlszeile.</summary>
    /// <param name="args">Argumente, mit oder ohne vorangestellten Programmpfad.</param>
    /// <param name="result">Das Ergebnis bei Erfolg.</param>
    /// <returns><see langword="true"/>, wenn es ein vollständiger Helfer-Aufruf ist.</returns>
    public static bool TryParse(IReadOnlyList<string>? args, out UpdateApplyArgs result)
    {
        result = default;
        int start = args?.ToList().IndexOf(ApplyFlag) ?? -1;
        if (args is null || start < 0 || args.Count < start + ArgumentCount
            || !int.TryParse(args[start + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int processId))
        {
            return false;
        }

        result = new UpdateApplyArgs(processId, args[start + SourceOffset], args[start + TargetOffset]);
        return processId > 0 && result.Source.Length > 0 && result.Target.Length > 0;
    }

    /// <summary>Die Argumente für den Start des Helfers.</summary>
    /// <returns>Schalter und drei Werte in fester Reihenfolge.</returns>
    public IReadOnlyList<string> ToArgumentList() =>
        [ApplyFlag, ProcessId.ToString(CultureInfo.InvariantCulture), Source, Target];
}
