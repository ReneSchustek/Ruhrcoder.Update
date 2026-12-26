using System.Reflection;

namespace Ruhrcoder.Update.Options;

/// <summary>Alles, worin sich die Programme beim Aktualisieren unterscheiden.</summary>
public sealed class UpdateOptions
{
    private const int DefaultMaxPackageMegabytes = 200;

    private const long Megabyte = 1024 * 1024;

    /// <summary>Name des Programms; erscheint als Kennung in den Anfragen.</summary>
    public string AppName { get; set; } = string.Empty;

    /// <summary>Ordner für Prüfzeitpunkt und geladene Pakete, je Programm ein eigener.</summary>
    public string DataDirectory { get; set; } = string.Empty;

    /// <summary>Öffentlicher Schlüssel (PEM, P-256). Ohne ihn wird nichts installiert.</summary>
    public string PublicKeyPem { get; set; } = string.Empty;

    /// <summary>Eigentümer des Repositorys mit den Releases.</summary>
    public string RepositoryOwner { get; set; } = string.Empty;

    /// <summary>Name des Repositorys mit den Releases.</summary>
    public string RepositoryName { get; set; } = string.Empty;

    /// <summary>Welche Datei im Release das Setup ist. Vorgabe: der Name endet auf <c>-setup.exe</c>.</summary>
    public Func<string, bool> IsSetupAsset { get; set; } =
        name => name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Abstand zwischen zwei selbsttätigen Prüfungen.</summary>
    public int CheckIntervalHours { get; set; } = 24;

    /// <summary>Zeitgrenze für die Auskunft über das neueste Release.</summary>
    public int RequestTimeoutSeconds { get; set; } = 10;

    /// <summary>Größtes Paket, das geladen wird.</summary>
    public long MaxPackageBytes { get; set; } = DefaultMaxPackageMegabytes * Megabyte;

    /// <summary>Schalter für das Setup, etwa <c>/SILENT</c>.</summary>
    public string InstallerArguments { get; set; } = string.Empty;

    /// <summary>Nur für ZIP-Pakete: Dateiname des Programms im Paket, etwa <c>Werkzeug.exe</c>.</summary>
    public string ExecutableName { get; set; } = string.Empty;

    /// <summary>Nur für ZIP-Pakete: Dateien (relativ zum Programmordner), die ein Update nie überschreibt.</summary>
    public IList<string> PreservedFiles { get; } = [];

    /// <summary>Weitere Hosts neben denen von GitHub, etwa ein eigener Lizenzserver.</summary>
    public IList<string> AdditionalDownloadHosts { get; } = [];

    internal string DownloadDirectory => Path.Combine(DataDirectory, "updates");

    internal string JournalPath => Path.Combine(DataDirectory, "update-check.json");

    /// <summary>Liest den öffentlichen Schlüssel, den ein Programm als Ressource einbettet.</summary>
    /// <param name="assembly">Die Assembly mit der Ressource.</param>
    /// <param name="resourceName">Logischer Name der Ressource.</param>
    /// <returns>Der Schlüssel im PEM-Format.</returns>
    /// <exception cref="InvalidOperationException">Die Ressource fehlt.</exception>
    public static string ReadEmbeddedKey(Assembly assembly, string resourceName)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

        // Ein fehlender Schlüssel soll beim ersten Start auffallen, nicht erst beim ersten Update.
        using Stream resource = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Der öffentliche Schlüssel fehlt als Ressource: {resourceName}");
        using StreamReader reader = new(resource);
        return reader.ReadToEnd();
    }
}
