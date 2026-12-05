using System.Collections.Generic;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

public class SpaceHyphenLineBreakerTests
{
    // Each break is "measure/wrap": a space is consumed (wrap = measure + 1), a hyphen and the end are not.
    [Theory]
    [InlineData("", "0/0")]
    [InlineData("word", "4/4")]
    [InlineData("a b", "1/2 3/3")]
    [InlineData("a  b ", "1/2 2/3 4/5 5/5")]
    [InlineData("self-made x", "5/5 9/10 11/11")]
    [InlineData("-a a- a-5 a--b a\n-b", "2/3 5/6 9/10 13/13 14/15 19/19")]
    [InlineData("a\nb\tc", "5/5")]
    public void NextBreak_ReportsEveryOpportunityThenTheEnd(string text, string expected)
    {
        SpaceHyphenLineBreaker breaker = new(text);
        List<string> breaks = new();

        while (breaker.NextBreak(out LineBreakOpportunity lineBreak))
        {
            breaks.Add($"{lineBreak.PositionMeasure}/{lineBreak.PositionWrap}");
        }

        string.Join(" ", breaks).ShouldBe(expected);
        breaker.NextBreak(out _).ShouldBeFalse();
    }
}
