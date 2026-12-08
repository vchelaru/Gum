using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class DesignTokenReferencesTests
{
    [Theory]
    [InlineData("{Brand:color.primary}")]
    [InlineData("{Brand:spacing.md} * 2")]
    [InlineData("Other.Width + {Brand:spacing.md}")]
    [InlineData("{Brand:spacing.md} * 2 + Other.Width")]
    [InlineData("{Brand:a:b}")]
    [InlineData("{x{Brand:spacing.md}")]
    public void IsTokenReference_RightSideHasAToken_ReturnsTrue(string rightSide)
    {
        DesignTokenReferences.IsTokenReference(rightSide).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Other.Width")]
    [InlineData("Other.Width * 2")]
    [InlineData("Flag ? 1 : 2")]
    [InlineData("{Brand}")]
    [InlineData("{:spacing.md}")]
    [InlineData("{Brand:}")]
    [InlineData("{Brand:spacing.md")]
    [InlineData("Brand:spacing.md}")]
    [InlineData("\"{Brand:spacing.md}\"")]
    [InlineData("$\"{Width:F2}\"")]
    [InlineData("\"a\\\"{Brand:x}\"")]
    public void IsTokenReference_RightSideHasNoToken_ReturnsFalse(string? rightSide)
    {
        DesignTokenReferences.IsTokenReference(rightSide).ShouldBeFalse();
    }
}
