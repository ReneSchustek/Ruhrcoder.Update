using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Services;

internal sealed record FetchedPackage(UpdateDownloadStatus Status, string? Path, string Sha256)
{
    public static FetchedPackage Failed(UpdateDownloadStatus status) => new(status, null, string.Empty);
}
