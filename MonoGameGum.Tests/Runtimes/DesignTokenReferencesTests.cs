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

    [Theory]
    [InlineData("{Brand:spacing.md} * 2 + {Brand:x}.Red", "[{Brand:spacing.md}|] * 2 + [{Brand:x}|Red]")]
    [InlineData("\"{Brand:x}\" + {Brand:y}", "\"{Brand:x}\" + [{Brand:y}|]")]
    [InlineData("Other.Width", "Other.Width")]
    public void ReplaceTokens_EachTokenAndItsMember_GoToTheCallback(string rightSide, string expected)
    {
        DesignTokenReferences.ReplaceTokens(rightSide, (token, member) => $"[{token}|{member}]").ShouldBe(expected);
    }

    [Fact]
    public void ReplaceTokens_CallbackReturnsNull_ReturnsNull()
    {
        DesignTokenReferences.ReplaceTokens("{Brand:x} + 1", (_, _) => null).ShouldBeNull();
    }

    [Theory]
    [InlineData(" {Brand:color.primary} ", true)]
    [InlineData("{Brand:spacing.md} * 2", false)]
    [InlineData("{Brand:color.primary}.Red", false)]
    [InlineData("Other.Color", false)]
    public void IsSingleToken_ReturnsWhetherTheRightSideIsOneTokenAlone(string rightSide, bool expected)
    {
        DesignTokenReferences.IsSingleToken(rightSide).ShouldBe(expected);
    }
}
