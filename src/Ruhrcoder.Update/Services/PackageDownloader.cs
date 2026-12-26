using System.Net;
using Ruhrcoder.Update.Models;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Schreibt das Installationspaket in eine Datei und meldet den Fortschritt.</summary>
internal sealed partial class PackageDownloader(
    HttpClient httpClient,
    Func<Uri, bool> isAllowedSource,
    DownloadLimits limits,
    TimeProvider timeProvider,
    ILogger logger)
{
    public async Task<UpdateDownloadStatus> DownloadAsync(
        Uri downloadUrl,
        string targetPath,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteToFileAsync(downloadUrl, targetPath, progress, cancellationToken).ConfigureAwait(false);
            return UpdateDownloadStatus.Verified;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            PackageFile.TryDelete(targetPath);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            LogDownloadFailed(logger, ex);
            PackageFile.TryDelete(targetPath);
            return UpdateDownloadStatus.DownloadFailed;
        }
    }

    private static void ThrowIfIncomplete(long? announced, long written)
    {
        if (announced is not null && written != announced)
        {
            throw new HttpRequestException(
                HttpRequestError.ResponseEnded,
                $"Angekündigt waren {announced} Byte, geliefert wurden {written}.",
                inner: null,
                HttpStatusCode.OK);
        }
    }

    [LoggerMessage(EventId = 722, Level = LogLevel.Warning, Message = "Download des Update-Pakets fehlgeschlagen.")]
    private static partial void LogDownloadFailed(ILogger logger, Exception exception);

    private async Task WriteToFileAsync(
        Uri downloadUrl,
        string targetPath,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await httpClient
            .GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        LimitedResponseReader.ThrowIfUntrusted(response, isAllowedSource);

        long? total = response.Content.Headers.ContentLength;
        if (total > limits.MaxBytes)
        {
            throw LimitedResponseReader.TooLarge(limits.MaxBytes);
        }

        await SaveBodyAsync(response, targetPath, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task SaveBodyAsync(
        HttpResponseMessage response,
        string targetPath,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        long? total = response.Content.Headers.ContentLength;
        Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            FileStream target = new(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, PackageFile.BufferSize, useAsync: true);
            await using (target.ConfigureAwait(false))
            {
                long written = await CopyWithProgressAsync(source, target, total, progress, cancellationToken).ConfigureAwait(false);
                ThrowIfIncomplete(total, written);
            }
        }
    }

    private async Task<long> CopyWithProgressAsync(
        Stream source,
        Stream target,
        long? total,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[PackageFile.BufferSize];
        DownloadProgress reporter = new(total, progress);
        using StallGuard stall = new(limits.StallTimeout, timeProvider, cancellationToken);
        int read;
        while ((read = await stall.ReadAsync(source, buffer).ConfigureAwait(false)) > 0)
        {
            // Ohne Längenangabe ist das die einzige Grenze; ein endloser Strom füllte sonst die Platte.
            if (reporter.Written + read > limits.MaxBytes)
            {
                throw LimitedResponseReader.TooLarge(limits.MaxBytes);
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            reporter.Add(read);
        }

        return reporter.Written;
    }

    /// <summary>Zählt die geschriebenen Byte und meldet den Fortschritt nur bei neuem Prozentwert.</summary>
    private sealed class DownloadProgress(long? total, IProgress<int>? progress)
    {
        private int _lastPercent = -1;

        public long Written { get; private set; }

        public void Add(int read)
        {
            Written += read;
            if (progress is null || total is null or 0)
            {
                return;
            }

            // Nur bei tatsächlichem Prozentwechsel melden, sonst flutet der Fortschritt die UI.
            int percent = (int)(Written * 100 / total.Value);
            if (percent != _lastPercent)
            {
                _lastPercent = percent;
                progress.Report(percent);
            }
        }
    }
}
