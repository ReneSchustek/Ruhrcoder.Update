using System.Text.Json.Serialization;
using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Services;

/// <summary>
/// Die drei Felder der Release-Antwort, die die Prüfung braucht. Alle nullbar: Die Antwort
/// kommt von außen. Ein fehlendes Feld führt zu einem Rückfall statt zu einer Ausnahme:
/// ohne Tag <see cref="UpdateCheckStatus.Failed"/>, ohne Adresse die allgemeine
/// Releases-Seite, ohne Anhänge kein Installationspaket.
/// </summary>
internal sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset>? Assets);
