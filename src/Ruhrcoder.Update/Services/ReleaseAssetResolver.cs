using System.Text;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Options;
using Microsoft.Extensions.Logging;

namespace Ruhrcoder.Update.Services;

/// <summary>Sucht im Release das Installationspaket samt Prüfsumme und Signatur.</summary>
internal sealed partial class ReleaseAssetResolver(HttpClient httpClient, UpdateOptions options, ILogger logger)
{
    /// <summary>Endung der Prüfsummen-Datei neben dem Paket.</summary>
    private const string ChecksumSuffix = ".sha256";

    /// <summary>Endung der Signatur-Datei neben dem Paket.</summary>
    private const string SignatureSuffix = ".sig";

    /// <summary>Länge eines SHA-256 in Hex-Schreibweise.</summary>
    private const int Sha256HexLength = 64;

    /// <summary>Obergrenze der Prüfsummen-Datei. Sie enthält eine Zeile von rund hundert Zeichen.</summary>
    private const int MaxChecksumBytes = 4096;

    /// <summary>Obergrenze der Signatur. Eine ECDSA-Signatur über P-256 im DER-Format hat höchstens 72 Byte.</summary>
    private const int MaxSignatureBytes = 512;

    /// <summary>Trenner in der Prüfsummen-Datei (Format: <c>&lt;hex&gt;  &lt;dateiname&gt;</c>).</summary>
    private static readonly char[] ChecksumSeparators = [' ', '\t', '\r', '\n'];

    /// <summary>
    /// Sucht im Release das Installationspaket und die zugehörige Prüfsummen-Datei und lädt
    /// deren Inhalt. Fehlt eines von beidem, liefert die Methode ein Paket ohne Prüfwert
    /// (oder <see langword="null"/>); installiert wird dann nicht, der Weg über die
    /// Release-Seite bleibt.
    /// </summary>
    public async Task<UpdateAsset?> ResolveAsync(GitHubRelease release, CancellationToken cancellationToken)
    {
        IReadOnlyList<GitHubAsset> assets = release.Assets ?? [];
        if (FindSetup(assets) is not (string name, Uri setupUrl))
        {
            return null;
        }

        Uri? checksumUrl = FindCompanion(assets, name, ChecksumSuffix);
        Uri? signatureUrl = FindCompanion(assets, name, SignatureSuffix);
        ReadOnlyMemory<byte> checksum = await TryReadCompanionAsync(checksumUrl, MaxChecksumBytes, cancellationToken).ConfigureAwait(false);
        ReadOnlyMemory<byte> signature = await TryReadCompanionAsync(signatureUrl, MaxSignatureBytes, cancellationToken).ConfigureAwait(false);
        return new UpdateAsset(name, setupUrl, ParseChecksum(checksum), signature);
    }

    [LoggerMessage(EventId = 715, Level = LogLevel.Information, Message = "Release enthält kein Installationspaket — nur der Weg über die Release-Seite bleibt.")]
    private static partial void LogNoSetupAsset(ILogger logger);

    [LoggerMessage(EventId = 716, Level = LogLevel.Information, Message = "Zu {FileName} fehlt die Datei {Suffix} im Release — es wird nicht automatisch installiert.")]
    private static partial void LogMissingCompanion(ILogger logger, string fileName, string suffix);

    [LoggerMessage(EventId = 717, Level = LogLevel.Warning, Message = "Prüfsummen-Datei ist nicht interpretierbar.")]
    private static partial void LogUnparsableChecksum(ILogger logger);

    [LoggerMessage(EventId = 718, Level = LogLevel.Warning, Message = "Begleitdatei {Path} des Releases konnte nicht geladen werden.")]
    private static partial void LogCompanionFetchFailed(ILogger logger, string path, Exception exception);

    [LoggerMessage(EventId = 735, Level = LogLevel.Warning, Message = "Paket-Adresse gehört nicht zum Repository oder nutzt kein https — sie wird nicht verwendet.")]
    private static partial void LogUntrustedDownload(ILogger logger);

    private (string Name, Uri Address)? FindSetup(IReadOnlyList<GitHubAsset> assets)
    {
        GitHubAsset? setup = assets.FirstOrDefault(a => a.Name is not null && options.IsSetupAsset(a.Name));
        if (setup?.Name is null || !Uri.TryCreate(setup.DownloadUrl, UriKind.Absolute, out Uri? address))
        {
            LogNoSetupAsset(logger);
            return null;
        }

        if (!IsOwnReleaseAsset(address))
        {
            LogUntrustedDownload(logger);
            return null;
        }

        return (setup.Name, address);
    }

    /// <summary>
    /// Liest den Prüfwert aus der Prüfsummen-Datei. Erwartet wird das übliche Format
    /// <c>&lt;hex&gt;  &lt;dateiname&gt;</c>; genommen wird der erste Token, sofern er wie ein SHA-256 aussieht.
    /// </summary>
    private string? ParseChecksum(ReadOnlyMemory<byte> body)
    {
        if (body.IsEmpty)
        {
            return null;
        }

        string token = Encoding.UTF8.GetString(body.Span).Trim().Split(ChecksumSeparators, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (token.Length == Sha256HexLength && token.All(Uri.IsHexDigit))
        {
            return token;
        }

        LogUnparsableChecksum(logger);
        return null;
    }

    // Eine Begleitdatei zählt nur, wenn sie im selben Release des Repositorys liegt.
    private Uri? FindCompanion(IReadOnlyList<GitHubAsset> assets, string setupName, string suffix)
    {
        string name = setupName + suffix;
        GitHubAsset? companion = assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        if (companion is not null
            && Uri.TryCreate(companion.DownloadUrl, UriKind.Absolute, out Uri? address)
            && IsOwnReleaseAsset(address))
        {
            return address;
        }

        LogMissingCompanion(logger, setupName, suffix);
        return null;
    }

    // Leer heißt: nicht vorhanden oder nicht ladbar; beides verhindert die Installation.
    private async Task<ReadOnlyMemory<byte>> TryReadCompanionAsync(Uri? address, int maxBytes, CancellationToken cancellationToken)
    {
        if (address is null)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        try
        {
            return await LimitedResponseReader
                .ReadAsync(httpClient, address, maxBytes, ReleaseAddressPolicy.IsTransferAddress, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            LogCompanionFetchFailed(logger, address.AbsolutePath, ex);
            return ReadOnlyMemory<byte>.Empty;
        }
    }

    private bool IsOwnReleaseAsset(Uri address) =>
        ReleaseAddressPolicy.IsReleaseAsset(address, options.RepositoryOwner, options.RepositoryName);
}
