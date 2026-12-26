using Ruhrcoder.Update.Models;

namespace Ruhrcoder.Update.Tests.Models;

public sealed class UpdateApplyArgsTests
{
    [Fact]
    public void TryParse_OwnArgumentsAfterProgramPath_ReturnsSameValues()
    {
        UpdateApplyArgs expected = new(42, @"C:\Ablage", @"C:\Programm");

        bool parsed = UpdateApplyArgs.TryParse(["werkzeug.exe", .. expected.ToArgumentList()], out UpdateApplyArgs actual);

        Assert.True(parsed);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("--apply-update")]
    [InlineData("--apply-update|x|a|b")]
    [InlineData("--apply-update|0|a|b")]
    [InlineData("--apply-update|7||b")]
    [InlineData("--apply-update|7|a|")]
    public void TryParse_IncompleteCall_ReturnsFalse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        Assert.False(UpdateApplyArgs.TryParse(line.Split('|'), out _));
    }

    [Fact]
    public void TryParse_NoArguments_ReturnsFalse() => Assert.False(UpdateApplyArgs.TryParse(null, out _));
}
