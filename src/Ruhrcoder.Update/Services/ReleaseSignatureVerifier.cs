using System.Security.Cryptography;

namespace Ruhrcoder.Update.Services;

/// <summary>
/// Prüft die Signatur eines Installationspakets gegen den öffentlichen Schlüssel, der in die
/// Anwendung eingebaut ist.
/// </summary>
/// <remarks>
/// <para>
/// Die Prüfsumme kommt aus demselben Release wie das Paket; wer das Release übernimmt, liefert
/// beide passend. Die Signatur entsteht dagegen mit einem privaten Schlüssel, der nie auf GitHub
/// liegt, und belegt damit die Herkunft.
/// </para>
/// <para>
/// Verfahren: ECDSA mit P-256 über SHA-256 der Datei, Signatur im DER-Format. Das ist dasselbe,
/// was der Release-Workflow erzeugt und was <c>openssl dgst -sha256 -sign</c> liefert.
/// Fehlt der Schlüssel im Build, gilt nichts als geprüft, und die Anwendung installiert nicht
/// selbst; der Weg über die Release-Seite bleibt.
/// </para>
/// </remarks>
internal sealed class ReleaseSignatureVerifier
{

    private const int FixedWidthSignatureLength = 64;

    private readonly string? _publicKeyPem;

    /// <summary>Erzeugt den Prüfer für einen öffentlichen Schlüssel im PEM-Format.</summary>
    /// <param name="publicKeyPem">SubjectPublicKeyInfo als PEM, oder <see langword="null"/>, wenn keiner vorliegt.</param>
    internal ReleaseSignatureVerifier(string? publicKeyPem)
    {
        _publicKeyPem = string.IsNullOrWhiteSpace(publicKeyPem) ? null : publicKeyPem;
    }

    /// <summary>Ob ein Schlüssel vorliegt und damit überhaupt geprüft werden kann.</summary>
    public bool IsConfigured => _publicKeyPem is not null;

    /// <summary>Prüft <paramref name="signature"/> über den Inhalt von <paramref name="content"/>.</summary>
    /// <returns><see langword="false"/> auch dann, wenn kein Schlüssel vorliegt oder die Signatur kaputt ist.</returns>
    public bool Verify(Stream content, ReadOnlyMemory<byte> signature)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_publicKeyPem is null || signature.IsEmpty)
        {
            return false;
        }

        try
        {
            using ECDsa key = ECDsa.Create();
            key.ImportFromPem(_publicKeyPem);
            // Zwei Formate, weil installierte Programme mit beiden ausgeliefert wurden: openssl und die
            // neueren Skripte schreiben DER, die älteren die beiden Zahlen mit fester Breite (P1363).
            byte[] digest = SHA256.HashData(content);
            byte[] bytes = signature.ToArray();
            return key.VerifyHash(digest, bytes, DSASignatureFormat.Rfc3279DerSequence)
                || (bytes.Length == FixedWidthSignatureLength
                    && key.VerifyHash(digest, bytes, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            // Ein unlesbarer Schlüssel oder eine Signatur, die in keinem der beiden Formate vorliegt, beweist nichts.
            return false;
        }
    }
}
