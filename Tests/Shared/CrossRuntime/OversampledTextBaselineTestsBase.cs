using Gum.Converters;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace GumCrossRuntimeTests;

/// <summary>
/// Issue #9642: <see cref="TextRuntime.UseFontOversampling"/> does not move what a text's baseline places,
/// nor the caret, selection, click and scroll of a multi-line <see cref="TextBox"/>. Each runtime's
/// test project derives a class that supplies the real font creator, and names its test base class
/// <c>CrossRuntimeTestBase</c> with a global using alias.
/// </summary>
public abstract class OversampledTextBaselineTestsBase : CrossRuntimeTestBase
{
    private const float Tolerance = 0.001f;
    private const float PositionTolerance = 0.01f;
    private const int LineCount = 6;
    private const int LineLength = 4; // "abc" and its line break
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static readonly string RaylibFonts = Path.Combine(RepoRoot, "Tests", "RaylibGum.Tests", "Content", "Fonts");
    private static readonly string OpenSans = Path.Combine(RaylibFonts, "OpenSans-Regular.ttf");

    private static readonly string[] Fonts =
    {
        Path.Combine(RepoRoot, "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf"),
        OpenSans,
        Path.Combine(RaylibFonts, "Orbitron-Black.ttf"),
    };

    private static readonly int[] FontSizes = { 9, 12, 16, 20 };
    private static readonly float[] Zooms = { 1.25f, 2.5f, 3f };

    /// <summary>Runs <paramref name="test"/> with Gum initialized, a real font creator and oversampling on.</summary>
    protected abstract void WithFontCreator(Action test);

    [Theory]
    [InlineData(1f)]
    [InlineData(0.75f)]
    [InlineData(2f)]
    public void TextBaselineOrigin_WhileOversampled_KeepsTheTextInPlace(float fontScale)
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            TextRuntime text = CreateText(font, size, fontScale);
            ContainerRuntime parent = new() { HeightUnits = DimensionUnitType.RelativeToChildren, Height = 0 };
            parent.AddChild(text);
            (float, float, float) normal = Measure();

            text.RegenerateOversampledFont(zoom).ShouldBeTrue(because);
            text.X += 1;

            ShouldMatch(Measure(), normal, because);

            (float, float, float) Measure() => (text.AbsoluteTop, text.AbsoluteY, parent.GetAbsoluteHeight());
        });
    }

    [Fact]
    public void PixelsFromBaseline_WhileParentTextIsOversampled_KeepsTheChildInPlace()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            TextRuntime text = CreateText(font, size, fontScale: 1);
            text.YOrigin = VerticalAlignment.Top;
            ContainerRuntime child = new() { Width = 4, Height = 4, YUnits = GeneralUnitType.PixelsFromBaseline };
            text.AddChild(child);
            float normal = child.AbsoluteTop;

            text.RegenerateOversampledFont(zoom).ShouldBeTrue(because);
            child.X += 1;

            child.AbsoluteTop.ShouldBe(normal, Tolerance, because);
        });
    }

    [Fact]
    public void TextBaselineOrigin_FontChangedWhileOversampled_UsesTheNewFontsBaseline()
    {
        WithFontCreator(() =>
        {
            TextRuntime expected = CreateText(OpenSans, 20, fontScale: 1);
            TextRuntime text = CreateText(Fonts[0], 9, fontScale: 1);
            text.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            text.Font = OpenSans;
            text.FontSize = 20;
            text.AbsoluteTop.ShouldBe(expected.AbsoluteTop, Tolerance);

            text.RegenerateOversampledFont(2.5f).ShouldBeTrue();
            text.AbsoluteTop.ShouldBe(expected.AbsoluteTop, Tolerance);
        });
    }

    [Fact]
    public void Caret_InRotatedBaselineTextWhileOversampled_SitsWhereItDoesInTopOriginText()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
            GetCaretOffset(font, size, zoom, VerticalAlignment.TextBaseline)
                .ShouldBe(GetCaretOffset(font, size, zoom, VerticalAlignment.Top), 0.01f, because));
    }

    // Turned by 90 degrees a line is a column, so X is the caret's place across the lines.
    private static float GetCaretOffset(string font, int size, float zoom, VerticalAlignment yOrigin)
    {
        TextBox textBox = new() { AcceptsReturn = true, Width = 300, Height = 200 };
        TextBoxBaseVisual visual = (TextBoxBaseVisual)textBox.Visual;
        TextRuntime text = (TextRuntime)visual.TextInstance;
        text.Font = font;
        text.FontSize = size;
        text.YOrigin = yOrigin;
        text.Rotation = -90;
        textBox.Text = "abc\ndef";
        textBox.IsFocused = true;
        text.RegenerateOversampledFont(zoom).ShouldBeTrue();
        textBox.CaretIndex = 0;
        textBox.CaretIndex = "abc\n".Length;
        return ((IRenderableIpso)visual.CaretInstance.RenderableComponent!).GetAbsoluteX()
            - ((IRenderableIpso)text.RenderableComponent!).GetAbsoluteX();
    }

    [Fact]
    public void Caret_WhileOversampled_SitsOnItsLine()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            TextBox normal = CreateTextBox(font, size, zoom: null);
            TextBox oversampled = CreateTextBox(font, size, zoom);

            for (int line = 0; line < LineCount; line++)
            {
                normal.CaretIndex = line * LineLength;
                oversampled.CaretIndex = line * LineLength;
                GetCenterY(GetVisual(oversampled).CaretInstance)
                    .ShouldBe(GetCenterY(GetVisual(normal).CaretInstance), PositionTolerance, $"{because}, line {line}");
            }
        });
    }

    [Fact]
    public void Click_WhileOversampled_PicksTheLineUnderIt()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            TextBox normal = CreateTextBox(font, size, zoom: null);
            TextRuntime normalText = (TextRuntime)GetVisual(normal).TextInstance;
            TextRuntime oversampledText = (TextRuntime)GetVisual(CreateTextBox(font, size, zoom)).TextInstance;
            IFormsText normalRenderable = (IFormsText)normalText.RenderableComponent!;
            float x = normalText.AbsoluteLeft;

            for (int line = 0; line < LineCount; line++)
            {
                float lineTop = normalText.AbsoluteTop + normalRenderable.GetDrawnLineTop(line);
                float lineBottom = normalText.AbsoluteTop + normalRenderable.GetDrawnLineTop(line + 1);
                oversampledText.GetCharacterIndexAtPosition(x, lineTop + 0.5f).ShouldBe(line * LineLength, $"{because}, top of line {line}");
                oversampledText.GetCharacterIndexAtPosition(x, lineBottom - 0.5f).ShouldBe(line * LineLength, $"{because}, bottom of line {line}");
            }
        });
    }

    [Fact]
    public void ScrollToCaret_WhileOversampled_ScrollsAsFarAsTheNormalFont()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            TextBox normal = CreateTextBox(font, size, zoom: null, height: 50);
            TextBox oversampled = CreateTextBox(font, size, zoom, height: 50);

            normal.CaretIndex = (LineCount - 1) * LineLength;
            oversampled.CaretIndex = (LineCount - 1) * LineLength;

            float normalY = GetVisual(normal).TextInstance.Y;
            normalY.ShouldBeLessThan(0, because);
            GetVisual(oversampled).TextInstance.Y.ShouldBe(normalY, PositionTolerance, because);
        });
    }

    [Fact]
    public void Selection_AcrossLinesWhileOversampled_CoversEachLine()
    {
        ForEachFontAndZoom((font, size, zoom, because) =>
        {
            float[] expected = GetSelectionCenters(CreateTextBox(font, size, zoom: null));
            float[] actual = GetSelectionCenters(CreateTextBox(font, size, zoom));

            expected.Length.ShouldBe(LineCount, because);
            actual.Length.ShouldBe(LineCount, because);
            for (int line = 0; line < LineCount; line++)
            {
                actual[line].ShouldBe(expected[line], PositionTolerance, $"{because}, line {line}");
            }
        });
    }

    private static TextBox CreateTextBox(string font, int size, float? zoom, float height = 400)
    {
        TextBox textBox = new() { AcceptsReturn = true, Width = 300, Height = height };
        TextRuntime text = (TextRuntime)GetVisual(textBox).TextInstance;
        text.Font = font;
        text.FontSize = size;
        textBox.Text = string.Join("\n", Enumerable.Repeat("abc", LineCount));
        textBox.IsFocused = true;
        if (zoom.HasValue)
        {
            text.RegenerateOversampledFont(zoom.Value).ShouldBeTrue();
        }
        textBox.CaretIndex = 0;
        return textBox;
    }

    private static TextBoxBaseVisual GetVisual(TextBox textBox) => (TextBoxBaseVisual)textBox.Visual;

    private static float GetCenterY(GraphicalUiElement visual) => visual.AbsoluteTop + visual.AbsoluteHeight / 2;

    private static float[] GetSelectionCenters(TextBox textBox)
    {
        textBox.SelectionStart = 0;
        textBox.SelectionLength = LineCount * LineLength - 1;
        return GetVisual(textBox).ClipContainer.Children
            .Where(child => child.Name == "SelectionInstance" && child.Visible)
            .Select(GetCenterY)
            .OrderBy(center => center)
            .ToArray();
    }

    private void ForEachFontAndZoom(Action<string, int, float, string> check) => WithFontCreator(() =>
    {
        foreach (string font in Fonts)
        {
            foreach (int size in FontSizes)
            {
                foreach (float zoom in Zooms)
                {
                    check(font, size, zoom, $"{Path.GetFileName(font)} {size} at zoom {zoom}");
                }
            }
        }
    });

    private static TextRuntime CreateText(string font, int size, float fontScale) => new()
    {
        Font = font,
        FontSize = size,
        FontScale = fontScale,
        WidthUnits = DimensionUnitType.RelativeToChildren,
        HeightUnits = DimensionUnitType.RelativeToChildren,
        Y = 60,
        YOrigin = VerticalAlignment.TextBaseline,
        Text = "Baseline\n[FontSize=14]gap[/FontSize]",
    };

    private static void ShouldMatch((float Top, float Y, float ParentHeight) actual, (float Top, float Y, float ParentHeight) expected, string because)
    {
        actual.Top.ShouldBe(expected.Top, Tolerance, because);
        actual.Y.ShouldBe(expected.Y, Tolerance, because);
        actual.ParentHeight.ShouldBe(expected.ParentHeight, Tolerance, because);
    }
}
