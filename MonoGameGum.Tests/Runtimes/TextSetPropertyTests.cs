using Gum.GueDeriving;
using System.Collections.Generic;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Pins the string-property-dispatch path (SetProperty -> CustomSetPropertyOnRenderable ->
// TrySetPropertyOnText) for the Text properties that go through the runtime when the element is a
// TextRuntime and straight to the renderable otherwise. The renderable path is the one FRB always
// takes, and the one a Text root with a non-Label Forms behavior takes (#8713).
public class TextSetPropertyTests : BaseTestClass
{
    // TextRuntime's getters read the renderable, so the values alone can't tell the runtime branch from
    // the renderable branch. PropertyChanged can: the runtime setters raise it, the renderable doesn't.
    // Alpha/Red/Green/Blue raise no PropertyChanged (they only report to variable references), so for
    // those four this test pins the value but not which branch wrote it.
    [Fact]
    public void SetProperty_OnTextRuntime_ShouldForwardToTextRuntime()
    {
        TextRuntime sut = new();
        List<string?> changed = new();
        sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        sut.SetProperty("FontScale", 2f);
        sut.SetProperty("LineHeightMultiplier", 1.5f);
        sut.SetProperty("LetterSpacing", 3f);
        sut.SetProperty("Alpha", 10);
        sut.SetProperty("Red", 20);
        sut.SetProperty("Green", 30);
        sut.SetProperty("Blue", 40);
        sut.SetProperty("HorizontalAlignment", HorizontalAlignment.Right);
        sut.SetProperty("VerticalAlignment", VerticalAlignment.Bottom);
        sut.SetProperty("MaxLettersToShow", (int?)5);
        sut.SetProperty("MaxNumberOfLines", (int?)2);
        sut.SetProperty("TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter);

        sut.FontScale.ShouldBe(2f);
        sut.LineHeightMultiplier.ShouldBe(1.5f);
        sut.LetterSpacing.ShouldBe(3f);
        sut.Alpha.ShouldBe(10);
        sut.Red.ShouldBe(20);
        sut.Green.ShouldBe(30);
        sut.Blue.ShouldBe(40);
        sut.HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        sut.VerticalAlignment.ShouldBe(VerticalAlignment.Bottom);
        sut.MaxLettersToShow.ShouldBe(5);
        sut.MaxNumberOfLines.ShouldBe(2);
        sut.TextOverflowHorizontalMode.ShouldBe(TextOverflowHorizontalMode.EllipsisLetter);
        changed.ShouldBe(new[]
        {
            "FontScale", "LineHeightMultiplier", "LetterSpacing", "HorizontalAlignment", "VerticalAlignment",
            "MaxLettersToShow", "MaxNumberOfLines", "TextOverflowHorizontalMode",
        }, ignoreOrder: true);
    }

    // Font properties are stored on the runtime itself (the renderable has no such fields), so the
    // runtime value is what proves the write reached it.
    [Fact]
    public void SetProperty_FontProperties_OnTextRuntime_ShouldForwardToTextRuntime()
    {
        TextRuntime sut = new();

        sut.SetProperty("Font", "StubFontItextruntime");
        sut.SetProperty("FontSize", 31f);
        sut.SetProperty("OutlineThickness", 2);
        sut.SetProperty("IsItalic", true);
        sut.SetProperty("IsBold", true);
        sut.SetProperty("UseFontSmoothing", false);
        sut.SetProperty("UseCustomFont", true);
        sut.SetProperty("CustomFontFile", "Fonts/Itextruntime.fnt");

        sut.Font.ShouldBe("StubFontItextruntime");
        sut.FontSize.ShouldBe(31f);
        sut.OutlineThickness.ShouldBe(2);
        sut.IsItalic.ShouldBeTrue();
        sut.IsBold.ShouldBeTrue();
        sut.UseFontSmoothing.ShouldBeFalse();
        sut.UseCustomFont.ShouldBeTrue();
        sut.CustomFontFile.ShouldBe("Fonts/Itextruntime.fnt");
    }

    [Fact]
    public void SetProperty_OnPlainGraphicalUiElement_ShouldSetTextRenderable()
    {
        Text renderable = new(null, "hi");
        GraphicalUiElement sut = new(renderable);

        sut.SetProperty("FontScale", 2f);
        sut.SetProperty("LineHeightMultiplier", 1.5f);
        sut.SetProperty("LetterSpacing", 3f);
        sut.SetProperty("Alpha", 10);
        sut.SetProperty("Red", 20);
        sut.SetProperty("Green", 30);
        sut.SetProperty("Blue", 40);
        sut.SetProperty("HorizontalAlignment", HorizontalAlignment.Right);
        sut.SetProperty("VerticalAlignment", VerticalAlignment.Bottom);
        sut.SetProperty("MaxLettersToShow", (int?)5);
        sut.SetProperty("MaxNumberOfLines", (int?)2);
        sut.SetProperty("TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter);

        renderable.FontScale.ShouldBe(2f);
        renderable.LineHeightMultiplier.ShouldBe(1.5f);
        renderable.LetterSpacing.ShouldBe(3f);
        renderable.Alpha.ShouldBe(10);
        renderable.Red.ShouldBe(20);
        renderable.Green.ShouldBe(30);
        renderable.Blue.ShouldBe(40);
        renderable.HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        renderable.VerticalAlignment.ShouldBe(VerticalAlignment.Bottom);
        renderable.MaxLettersToShow.ShouldBe(5);
        renderable.MaxNumberOfLines.ShouldBe(2);
        renderable.IsTruncatingWithEllipsisOnLastLine.ShouldBeTrue();
    }
}
