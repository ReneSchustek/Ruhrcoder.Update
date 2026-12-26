using System.Text.Json.Serialization;

namespace Ruhrcoder.Update.Services;

/// <summary>Eine angehängte Datei des Releases: Name und direkte Download-Adresse.</summary>
internal sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? DownloadUrl);
