namespace Ruhrcoder.Update.Services;

/// <summary>Die Prozesse hinter dem Einspielen; in Tests eine Attrappe.</summary>
internal interface IProcessHost
{
    int CurrentProcessId { get; }

    void Start(string executable, IReadOnlyList<string> arguments);

    Task WaitForExitAsync(int processId, TimeSpan timeout, CancellationToken cancellationToken);
}
