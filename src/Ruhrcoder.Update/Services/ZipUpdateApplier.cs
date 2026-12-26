using System.ComponentModel;
using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Startet den Helfer und spielt in ihm das bereitgelegte Update ein.</summary>
internal sealed partial class ZipUpdateApplier(
    PendingUpdateStore store,
    FileSwap swap,
    IProcessHost processes,
    UpdateOptions options,
    ILogger logger) : IZipUpdateApplier
{
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(30);

    public async Task<bool> StartAsync(StagedUpdate update, string targetDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);

        if (!await IsTrustedAsync(update.Directory, targetDirectory, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        UpdateApplyArgs args = new(processes.CurrentProcessId, update.Directory, targetDirectory);
        return TryStart(Path.Combine(update.Directory, options.ExecutableName), args.ToArgumentList());
    }

    public async Task<bool> ApplyAsync(UpdateApplyArgs args, CancellationToken cancellationToken)
    {
        // Die Befehlszeile kann jeder setzen: ersetzt wird nur aus dem vermerkten, unveränderten Ordner.
        if (!await IsTrustedAsync(args.Source, args.Target, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await processes.WaitForExitAsync(args.ProcessId, ExitTimeout, cancellationToken).ConfigureAwait(false);
        bool replaced = await TryReplaceAsync(args, cancellationToken).ConfigureAwait(false);
        _ = TryStart(Path.Combine(args.Target, options.ExecutableName), []);
        return replaced;
    }

    private static bool SamePath(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
        StringComparison.OrdinalIgnoreCase);

    [LoggerMessage(EventId = 744, Level = LogLevel.Error, Message = "Einspielen abgelehnt: Quelle {Source} oder Ziel {Target} ist nicht vertrauenswürdig.")]
    private static partial void LogRejected(ILogger logger, string source, string target);

    [LoggerMessage(EventId = 745, Level = LogLevel.Warning, Message = "Update konnte nicht eingespielt werden.")]
    private static partial void LogApplyFailed(ILogger logger, Exception exception);

    private async Task<bool> IsTrustedAsync(string source, string target, CancellationToken cancellationToken)
    {
        StagedUpdate? recorded = await store.FindAsync(cancellationToken).ConfigureAwait(false);
        bool trusted = recorded is not null
            && SamePath(recorded.Directory, source)
            && !Path.GetFullPath(target).StartsWith(Path.GetFullPath(store.StagingRoot), StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(target, options.ExecutableName));
        if (!trusted)
        {
            LogRejected(logger, source, target);
        }

        return trusted;
    }

    private async Task<bool> TryReplaceAsync(UpdateApplyArgs args, CancellationToken cancellationToken)
    {
        try
        {
            await swap.ApplyAsync(args.Source, args.Target, options.PreservedFiles, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogApplyFailed(logger, ex);
            return false;
        }
    }

    private bool TryStart(string executable, IReadOnlyList<string> arguments)
    {
        try
        {
            processes.Start(executable, arguments);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            LogApplyFailed(logger, ex);
            return false;
        }
    }
}
