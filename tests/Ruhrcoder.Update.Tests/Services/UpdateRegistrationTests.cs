using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ruhrcoder.Update.Abstractions;
using Ruhrcoder.Update.DependencyInjection;
using Ruhrcoder.Update.Options;

namespace Ruhrcoder.Update.Tests.Services;

public sealed class UpdateRegistrationTests
{
    [Fact]
    public void AddRuhrcoderUpdate_WithAllValues_ResolvesCheckerAndInstaller()
    {
        using ServiceProvider provider = Build(_ => { });

        Assert.NotNull(provider.GetRequiredService<IUpdateChecker>());
        Assert.NotNull(provider.GetRequiredService<IUpdateInstaller>());
    }

    [Theory]
    [InlineData(nameof(UpdateOptions.AppName))]
    [InlineData(nameof(UpdateOptions.DataDirectory))]
    [InlineData(nameof(UpdateOptions.PublicKeyPem))]
    [InlineData(nameof(UpdateOptions.RepositoryOwner))]
    [InlineData(nameof(UpdateOptions.RepositoryName))]
    public void AddRuhrcoderUpdate_WithoutRequiredValue_Throws(string property)
    {
        using ServiceProvider provider = Build(o => typeof(UpdateOptions).GetProperty(property)!.SetValue(o, string.Empty));

        _ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<UpdateOptions>>().Value);
    }

    [Fact]
    public void AddRuhrcoderUpdateInstaller_WithoutRepository_ResolvesInstaller()
    {
        ServiceCollection services = new();
        _ = services.AddLogging().AddRuhrcoderUpdateInstaller(o =>
        {
            Fill(o);
            o.RepositoryOwner = string.Empty;
            o.RepositoryName = string.Empty;
        });
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IUpdateInstaller>());
    }

    [Fact]
    public void AddRuhrcoderZipUpdate_WithExecutableName_ResolvesInstallerAndApplier()
    {
        ServiceCollection services = new();
        _ = services.AddLogging()
            .AddRuhrcoderUpdate(o =>
            {
                Fill(o);
                o.ExecutableName = "Werkzeug.exe";
            })
            .AddRuhrcoderZipUpdate();
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IZipUpdateInstaller>());
        Assert.NotNull(provider.GetRequiredService<IZipUpdateApplier>());
    }

    [Fact]
    public void ReadEmbeddedKey_WithoutResource_Throws()
    {
        _ = Assert.Throws<InvalidOperationException>(
            () => UpdateOptions.ReadEmbeddedKey(typeof(UpdateRegistrationTests).Assembly, "gibt-es-nicht.pem"));
    }

    private static ServiceProvider Build(Action<UpdateOptions> change)
    {
        ServiceCollection services = new();
        _ = services.AddLogging().AddRuhrcoderUpdate(o =>
        {
            Fill(o);
            change(o);
        });
        return services.BuildServiceProvider();
    }

    private static void Fill(UpdateOptions options)
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        options.AppName = "Werkzeug";
        options.DataDirectory = Path.Combine(Path.GetTempPath(), "Werkzeug");
        options.PublicKeyPem = key.ExportSubjectPublicKeyInfoPem();
        options.RepositoryOwner = "Beispiel";
        options.RepositoryName = "Werkzeug";
    }
}
