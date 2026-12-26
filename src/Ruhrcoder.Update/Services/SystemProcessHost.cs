using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Ruhrcoder.Update.Services;

[ExcludeFromCodeCoverage(Justification = "Startet und beobachtet echte Prozesse; die Entscheidungen davor prüfen die Tests über eine Attrappe.")]
internal sealed class SystemProcessHost : IProcessHost
{
    public int CurrentProcessId => Environment.ProcessId;

    public void Start(string executable, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new(executable) { WorkingDirectory = Path.GetDirectoryName(executable) };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process? process = Process.Start(start);
    }

    public async Task WaitForExitAsync(int processId, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            await process.WaitForExitAsync(cancellationToken).WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or TimeoutException)
        {
            // Schon beendet, oder er hängt: Dann zeigt das Kopieren, ob die Dateien frei sind.
        }
    }
}
