using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Options;
using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.DependencyInjection;

/// <summary>Baut die Dienste für ZIP-Updates zusammen.</summary>
internal static class ZipUpdateServices
{
    private static readonly TimeSpan CopyRetryDelay = TimeSpan.FromMilliseconds(500);

    public static IZipUpdateInstaller CreateInstaller(IServiceProvider services)
    {
        UpdateOptions options = services.GetRequiredService<IOptions<UpdateOptions>>().Value;
        ILogger<ZipUpdateInstaller> logger = services.GetRequiredService<ILogger<ZipUpdateInstaller>>();
        ReleaseSignatureVerifier signature = new(options.PublicKeyPem);
        PackageVerifier verifier = new(signature, VersionReader.ProductVersionOf, logger);
        PackageFetcher fetcher = PackageFetchers.Create(
            services.GetRequiredService<IHttpClientFactory>().CreateClient(UpdateServiceCollectionExtensions.DownloadClientName),
            options.DownloadDirectory,
            new DownloadLimits(options.MaxPackageBytes, DownloadLimits.Default.StallTimeout),
            signature,
            verifier,
            services.GetRequiredService<TimeProvider>(),
            options.AdditionalDownloadHosts,
            logger);
        return new ZipUpdateInstaller(fetcher, verifier, new PendingUpdateStore(options.DataDirectory, logger), ArchiveExtractor.Default, options, logger);
    }

    public static IZipUpdateApplier CreateApplier(IServiceProvider services)
    {
        UpdateOptions options = services.GetRequiredService<IOptions<UpdateOptions>>().Value;
        ILogger<ZipUpdateApplier> logger = services.GetRequiredService<ILogger<ZipUpdateApplier>>();
        FileSwap swap = new(CopyRetryDelay, services.GetRequiredService<TimeProvider>(), logger);
        return new ZipUpdateApplier(new PendingUpdateStore(options.DataDirectory, logger), swap, new SystemProcessHost(), options, logger);
    }
}
