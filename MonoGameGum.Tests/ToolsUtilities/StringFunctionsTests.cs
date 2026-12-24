using Shouldly;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.ToolsUtilities;

public class StringFunctionsTests
{
    [Theory]
    [InlineData(null, "1")]
    [InlineData("", "1")]
    [InlineData("Walk", "Walk1")]
    [InlineData("Walk1", "Walk2")]
    [InlineData("Walk9", "Walk10")]
    [InlineData("Walk007", "Walk8")]
    [InlineData("Walk00", "Walk1")]
    [InlineData("Walk2D", "Walk2D1")]
    [InlineData("41", "42")]
    [InlineData("Walk2147483646", "Walk2147483647")]
    public void IncrementNumberAtEnd_CountsUpOrAddsANumber(string? name, string expected) =>
        StringFunctions.IncrementNumberAtEnd(name!).ShouldBe(expected);

    [Theory]
    [InlineData("Walk2147483647", "Walk2147483648")]
    [InlineData("Walk20261224123456", "Walk20261224123457")]
    [InlineData("Walk0099999999999999999999", "Walk100000000000000000000")]
    public void IncrementNumberAtEnd_HasNoLargestNumber(string name, string expected) =>
        StringFunctions.IncrementNumberAtEnd(name).ShouldBe(expected);

    // Digits of other scripts are valid in names, but are not a number to count up.
    [Fact]
    public void IncrementNumberAtEnd_AddsANumberAfterADigitOfAnotherScript() =>
        StringFunctions.IncrementNumberAtEnd("Walk\u0663").ShouldBe("Walk\u06631");
}
