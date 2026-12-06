using System.Collections.Generic;
using System.Text;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

public class UnicodeLineBreakerTests
{
    // Each break is "measure/wrap", with R for a required one: a run of spaces is consumed (wrap = measure + run
    // length); a hyphen, a hard break and the end are not.
    [Theory]
    [InlineData("", "0/0")]
    [InlineData("word", "4/4")]
    [InlineData("a b", "1/2 3/3")]
    [InlineData("a  b ", "1/3 4/5 5/5")]
    [InlineData("self-made x", "5/5 9/10 11/11")]
    [InlineData("-a a- a-5 a--b a\n-b", "1/1 2/3 5/6 9/10 13/13 14/15 17/17R 18/18 19/19")]
    [InlineData("a\nb\tc", "2/2R 4/4 5/5")]
    public void NextBreak_ReportsEveryOpportunityThenTheEnd(string text, string expected)
    {
        UnicodeLineBreaker breaker = new(text);
        List<string> breaks = new();

        while (breaker.NextBreak(out LineBreakOpportunity lineBreak))
        {
            breaks.Add($"{lineBreak.PositionMeasure}/{lineBreak.PositionWrap}{(lineBreak.Required ? "R" : "")}");
        }

        string.Join(" ", breaks).ShouldBe(expected);
        breaker.NextBreak(out _).ShouldBeFalse();
    }

    // Wrapping, measuring and the TextBox treat these characters as line ends, so they must be the data's hard breaks.
    [Fact]
    public void MandatoryLineBreak_IsBreak_MatchesTheHardBreakClasses()
    {
        for (int c = 0; c <= char.MaxValue; c++)
        {
            LineBreakClass lineBreakClass = UnicodeLineBreakData.GetClass((char)c);
            bool isHardBreak = lineBreakClass == LineBreakClass.BK || lineBreakClass == LineBreakClass.CR || lineBreakClass == LineBreakClass.LF;
            MandatoryLineBreak.IsBreak((char)c).ShouldBe(isHardBreak, $"U+{c:X4}");
        }
    }

    // Conformance to UAX #14 for Unicode 3.0 (tr14-6), which shipped no LineBreakTest.txt: one case per rule of
    // its pair table. '÷' marks a break opportunity and '¶' a mandatory one; neither is part of the text, and the
    // break at the end of the text is not marked.
    [Theory]
    [InlineData("a\n¶b", "LB 3a: after LF")]
    [InlineData("a\r¶b", "LB 3a: after a lone CR")]
    [InlineData("a\r\n¶b", "LB 3a: never between CR and LF")]
    [InlineData("a\f¶b", "LB 3a: after FF (BK)")]
    [InlineData("a\u2028¶b\u2029¶c", "LB 3a: after LS and PS (BK)")]
    [InlineData("a  \n¶b", "LB 3b: never before a hard break, even after spaces")]
    [InlineData("a   ÷b", "LB 4, LB 12: a run of spaces is one break, after the run")]
    [InlineData("  ÷a", "LB 7: leading spaces break after the run")]
    [InlineData("abc\u200B÷def", "LB 4, LB 5: after ZWSP, never before it")]
    [InlineData("wait !", "LB 8: never before EX, even after spaces")]
    [InlineData("what?÷now!÷ok", "EX ÷ AL: after ! and ?")]
    [InlineData("and/÷or ÷1/2", "SY ÷ AL, SY × NU: after / before a letter, not before a digit")]
    [InlineData("a,÷b ÷1,000.5", "IS ÷ AL, IS × NU: after a comma before a letter, not inside a number")]
    [InlineData("x ÷( a)÷b", "LB 9: never after OP, even after spaces; CL ÷ AL")]
    [InlineData("f÷(x)", "AL ÷ OP: before an opening parenthesis")]
    [InlineData("\" (a", "LB 10: QU SP* × OP")]
    [InlineData("a) \u3005", "LB 11: CL SP* × NS")]
    [InlineData("a\u00A0b\uFEFFc", "LB 13: never around GL")]
    [InlineData("a\"b'c", "LB 14: never around QU")]
    [InlineData("a\t÷b|÷c\u2013÷d\u00AD÷e", "LB 15: never before BA (tab, |, en dash, soft hyphen), break after")]
    [InlineData("a÷\u02C8b", "LB 15, LB 15b: never after BB, break before it")]
    [InlineData("a-÷b", "LB 15b: after HY")]
    [InlineData("a-5 ÷$-5", "LB 18: HY × NU and PR × HY, so a sign stays with its number")]
    [InlineData("a÷\u2014÷b÷\u2014\u2014÷c", "B2: break before and after an em dash, but not between two")]
    [InlineData("a\u2026÷b", "LB 16: never before an ellipsis")]
    [InlineData("a1b ÷\u4E00%", "LB 17: AL × NU, NU × AL, ID × PO")]
    [InlineData("$5 ÷5% ÷99", "LB 18: PR × NU, NU × PO, NU × NU")]
    [InlineData("\u4E00÷\u4E01÷\u4E02", "LB 20: between ideographs")]
    [InlineData("\u304B\u3063÷\u4E00\u3002÷\u4E01", "LB 15, LB 8: never before small kana (NS) or an ideographic full stop (CL)")]
    [InlineData("\u0E01\u0E02\u0E03", "LB 1: SA resolves to AL, so Thai has no breaks without a dictionary")]
    [InlineData("a\uD83D\uDE00b", "LB 1: a surrogate pair (SG) resolves to AL and is never split")]
    [InlineData("e\u0301÷\u4E00", "LB 6: CM takes the class of its base")]
    public void NextBreak_FollowsTheUnicode3PairTable(string marked, string rule)
    {
        StringBuilder text = new();
        List<string> expected = new();
        foreach (char c in marked)
        {
            if (c == '÷' || c == '¶')
            {
                expected.Add($"{text.Length}{(c == '¶' ? "R" : "")}");
            }
            else
            {
                text.Append(c);
            }
        }

        UnicodeLineBreaker breaker = new(text.ToString());
        List<string> actual = new();
        while (breaker.NextBreak(out LineBreakOpportunity lineBreak))
        {
            if (lineBreak.PositionWrap < text.Length)
            {
                actual.Add($"{lineBreak.PositionWrap}{(lineBreak.Required ? "R" : "")}");
            }
        }

        string.Join(" ", actual).ShouldBe(string.Join(" ", expected), rule);
    }
}
