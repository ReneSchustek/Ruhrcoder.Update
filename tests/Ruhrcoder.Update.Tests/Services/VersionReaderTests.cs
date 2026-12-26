using Ruhrcoder.Update.Services;

namespace Ruhrcoder.Update.Tests.Services;

public sealed class VersionReaderTests
{
    [Fact]
    public void ProductVersionOf_BuiltAssembly_ReturnsVersion() =>
        Assert.NotNull(VersionReader.ProductVersionOf(typeof(VersionReader).Assembly.Location));

    [Fact]
    public void ProductVersionOf_MissingFile_ReturnsNull() =>
        Assert.Null(VersionReader.ProductVersionOf("gibt-es-nicht.exe"));
}
