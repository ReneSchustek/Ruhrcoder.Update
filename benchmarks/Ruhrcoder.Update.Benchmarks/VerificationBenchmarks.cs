using System.Security.Cryptography;
using BenchmarkDotNet.Attributes;
using Ruhrcoder.Update.Models;
using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.Benchmarks;

/// <summary>Misst, was bei jedem Update über das ganze Paket läuft: Signatur- und Versionsprüfung.</summary>
[MemoryDiagnoser]
public class VerificationBenchmarks
{
    private const int TypicalPackageBytes = 5 * 1024 * 1024;
    private const int LargePackageBytes = 100 * 1024 * 1024;

    private byte[] _package = [];
    private byte[] _signature = [];
    private ReleaseSignatureVerifier? _verifier;

    /// <summary>Größe eines üblichen und eines großen Setups in Byte.</summary>
    [Params(TypicalPackageBytes, LargePackageBytes)]
    public int PackageBytes { get; set; }

    /// <summary>Erzeugt Paket und Signatur.</summary>
    [GlobalSetup]
    public void Setup()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _package = new byte[PackageBytes];
        _signature = key.SignData(_package, HashAlgorithmName.SHA256);
        _verifier = new ReleaseSignatureVerifier(key.ExportSubjectPublicKeyInfoPem());
    }

    /// <summary>Signaturprüfung über das ganze Paket.</summary>
    [Benchmark]
    public bool VerifySignature()
    {
        using MemoryStream stream = new(_package, writable: false);
        return _verifier!.Verify(stream, _signature);
    }

    /// <summary>Versionsangabe lesen und vergleichen.</summary>
    [Benchmark]
    public bool ParseAndCompareVersion() =>
        SemanticVersion.TryParse("v2.10.3-beta.1+abc", out SemanticVersion version) && version > new SemanticVersion(2, 9, 0);
}
