using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.Tests.Integration.Fakes;

internal sealed class FakeProcessHost : IProcessHost
{
    public int CurrentProcessId => 42;

    public List<(string Executable, IReadOnlyList<string> Arguments)> Started { get; } = [];

    public List<int> Awaited { get; } = [];

    public Exception? StartFailure { get; set; }

    public void Start(string executable, IReadOnlyList<string> arguments)
    {
        if (StartFailure is not null)
        {
            throw StartFailure;
        }

        Started.Add((executable, arguments));
    }

    public Task WaitForExitAsync(int processId, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Awaited.Add(processId);
        return Task.CompletedTask;
    }
}
