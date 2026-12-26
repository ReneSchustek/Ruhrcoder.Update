using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Setzt den Ladeweg zusammen, den beide Installer gleich brauchen.</summary>
internal static class PackageFetchers
{
    public static PackageFetcher Create(
        HttpClient httpClient,
        string downloadDirectory,
        DownloadLimits limits,
        ReleaseSignatureVerifier signature,
        PackageVerifier verifier,
        TimeProvider timeProvider,
        IEnumerable<string>? additionalDownloadHosts,
        ILogger logger)
    {
        string[] hosts = [.. additionalDownloadHosts ?? []];
        Func<Uri, bool> isAllowedSource = address => ReleaseAddressPolicy.IsTransferAddress(address, hosts);
        return new PackageFetcher(
            new DownloadFolder(downloadDirectory, logger),
            new PackageDownloader(httpClient, isAllowedSource, limits, timeProvider, logger),
            verifier,
            signature,
            isAllowedSource,
            logger);
    }
}
