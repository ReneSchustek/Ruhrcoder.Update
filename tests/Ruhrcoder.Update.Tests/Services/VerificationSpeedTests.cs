using System.Diagnostics;
using System.Security.Cryptography;
using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.Tests.Services;

public sealed class VerificationSpeedTests
{
    // Grober Wächter: 32 MB brauchen weit unter einer Sekunde; wer hier anschlägt, hat die
    // Prüfung etwa auf byteweises Lesen umgestellt. Genau gemessen wird im Messprojekt.
    [Fact]
    public void Verify_LargePackage_FinishesWithinLimit()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] package = new byte[32 * 1024 * 1024];
        byte[] signature = key.SignData(package, HashAlgorithmName.SHA256);
        ReleaseSignatureVerifier verifier = new(key.ExportSubjectPublicKeyInfoPem());
        using MemoryStream stream = new(package, writable: false);
        Stopwatch watch = Stopwatch.StartNew();

        bool valid = verifier.Verify(stream, signature);

        Assert.True(valid);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }
}
