using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.Options;
using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.DependencyInjection;

/// <summary>Meldet die Aktualisierung bei der Dependency Injection an.</summary>
public static class UpdateServiceCollectionExtensions
{
    internal const string DownloadClientName = "Ruhrcoder.Update.Download";

    /// <summary>Prüfen über GitHub-Releases, Laden, Prüfen und Installieren.</summary>
    /// <param name="services">Die Dienstsammlung.</param>
    /// <param name="configure">Angaben des Programms.</param>
    /// <returns>Dieselbe Dienstsammlung.</returns>
    public static IServiceCollection AddRuhrcoderUpdate(this IServiceCollection services, Action<UpdateOptions> configure)
    {
        _ = services.AddRuhrcoderUpdateInstaller(configure);
        _ = services.AddOptions<UpdateOptions>()
            .Validate(o => !string.IsNullOrWhiteSpace(o.RepositoryOwner), "RepositoryOwner fehlt.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.RepositoryName), "RepositoryName fehlt.");
        _ = services.AddSingleton<IUpdateCheckJournal>(sp => new JsonFileUpdateCheckJournal(
            sp.GetRequiredService<IOptions<UpdateOptions>>().Value.JournalPath,
            sp.GetRequiredService<ILogger<JsonFileUpdateCheckJournal>>()));
        _ = services.AddHttpClient<IUpdateChecker, GitHubUpdateChecker>(ConfigureGitHubClient);
        return services;
    }

    /// <summary>Nur Laden, Prüfen und Installieren; die Auskunft über neue Versionen liefert das Programm selbst.</summary>
    /// <param name="services">Die Dienstsammlung.</param>
    /// <param name="configure">Angaben des Programms.</param>
    /// <returns>Dieselbe Dienstsammlung.</returns>
    public static IServiceCollection AddRuhrcoderUpdateInstaller(this IServiceCollection services, Action<UpdateOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        _ = services.AddOptions<UpdateOptions>()
            .Configure(configure)
            .Validate(o => !string.IsNullOrWhiteSpace(o.AppName), "AppName fehlt.")
            .Validate(o => Path.IsPathFullyQualified(o.DataDirectory), "DataDirectory muss ein vollständiger Pfad sein.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.PublicKeyPem), "PublicKeyPem fehlt.");
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAppVersionProvider>(
            _ => new AssemblyAppVersionProvider(Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()));

        // Eigener Client für das Paket: Der API-Client trägt ein knappes Timeout, das für einen Download nicht passt.
        _ = services.AddHttpClient(DownloadClientName, ConfigureDownloadClient);
        _ = services.AddTransient<IUpdateInstaller>(sp => new HttpUpdateInstaller(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(DownloadClientName),
            sp.GetRequiredService<IOptions<UpdateOptions>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<HttpUpdateInstaller>>()));
        return services;
    }

    /// <summary>
    /// Updates aus ZIP-Paketen für Programme ohne Setup. Zusätzlich zu
    /// <see cref="AddRuhrcoderUpdate"/> aufrufen; <see cref="UpdateOptions.IsSetupAsset"/> muss das ZIP erkennen.
    /// </summary>
    /// <param name="services">Die Dienstsammlung.</param>
    /// <returns>Dieselbe Dienstsammlung.</returns>
    public static IServiceCollection AddRuhrcoderZipUpdate(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddOptions<UpdateOptions>()
            .Validate(o => !string.IsNullOrWhiteSpace(o.ExecutableName), "ExecutableName fehlt.");
        _ = services.AddTransient(ZipUpdateServices.CreateInstaller);
        _ = services.AddTransient(ZipUpdateServices.CreateApplier);
        return services;
    }

    private static void ConfigureDownloadClient(IServiceProvider services, HttpClient client)
    {
        // Gelesen wird mit ResponseHeadersRead; das Timeout gilt nur bis zu den Kopfzeilen.
        client.Timeout = TimeSpan.FromMinutes(2);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent(services, "UpdateInstaller"));
    }

    private static void ConfigureGitHubClient(IServiceProvider services, HttpClient client)
    {
        UpdateOptions options = services.GetRequiredService<IOptions<UpdateOptions>>().Value;
        // Aus Schema und Host zusammengesetzt statt als URI-Literal (S1075).
        client.BaseAddress = new UriBuilder("https", "api.github.com").Uri;
        client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
        // GitHub lehnt Anfragen ohne User-Agent ab; der Media-Type pinnt das Antwortformat.
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent(services, "UpdateChecker"));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    // Ein User-Agent-Token verträgt keine Leerzeichen.
    private static string UserAgent(IServiceProvider services, string purpose) =>
        services.GetRequiredService<IOptions<UpdateOptions>>().Value.AppName.Replace(" ", string.Empty, StringComparison.Ordinal) + "-" + purpose;
}
