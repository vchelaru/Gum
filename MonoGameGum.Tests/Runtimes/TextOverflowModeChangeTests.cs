using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Changing TextOverflowVerticalMode after the text is set gives the same lines and height as setting it first.
/// Linked into RaylibGum.Tests so both runtimes run the same cases.
/// </summary>
public class TextOverflowModeChangeTests : BaseTestClass
{
    [Theory]
    [InlineData("a\nb\nc\nd", null, false, new[] { "a\n", "b\n" })]
    [InlineData("a\nb\nc\nd", null, true, new[] { "a\n", "b..." })]
    [InlineData("[Color=Red]a\nb[/Color]\nc\nd", null, true, new[] { "a\n", "b..." })]
    [InlineData("a\nb\nc\nd", 3, false, new[] { "a\n", "b\n" })]
    public void TextOverflowVerticalMode_ChangedAfterText_RewrapsTheLines(string text, int? maxNumberOfLines, bool ellipsis, string[] expectedLines)
    {
        TextRuntime runtime = new();
        IFormsText core = (IFormsText)runtime.RenderableComponent!;
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 200;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = core.LineHeightInPixels * 2;
        runtime.MaxNumberOfLines = maxNumberOfLines;
        runtime.IsTruncatingWithEllipsisOnLastLine = ellipsis;
        runtime.Text = text;
        string[] uncutLines = core.WrappedText.ToArray();
        float uncutHeight = core.WrappedTextHeight;

        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;

        core.WrappedText.ShouldBe(expectedLines);
        core.WrappedTextHeight.ShouldBe(core.LineHeightInPixels * expectedLines.Length);

        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.SpillOver;

        core.WrappedText.ShouldBe(uncutLines);
        core.WrappedTextHeight.ShouldBe(uncutHeight);
    }
}
