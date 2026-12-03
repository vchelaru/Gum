using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// Changing a Text's color or outline draws what a Text built with the new values draws, and keeps the laid-out
/// block and its cached blobs, since no glyph moves (#8738). Runs with their own BBCode color or outline keep them.
/// </summary>
public class TextColorChangeTests
{
    private static Text CreateText(string rawText)
    {
        Text text = new Text();
        text.FontSize = 18;
        text.Width = 200;
        text.Height = 100;
        text.X = 3.37f;
        text.Y = 5.61f;
        text.Color = SKColors.White;
        text.RawText = rawText;
        return text;
    }

    private static byte[] Render(Text text)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(220, 110));
        SystemManagers managers = new SystemManagers { Canvas = surface.Canvas };
        surface.Canvas.Clear(SKColors.Transparent);
        text.Render(managers);
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.Bytes;
    }

    private static void Apply(Text text, string change)
    {
        switch (change)
        {
            case "Color": text.Color = SKColors.Blue; break;
            case "Alpha": text.Alpha = 100; break;
            case "Red": text.Red = 40; break;
            case "OutlineOn": text.OutlineThickness = 2; break;
            case "OutlineColor": text.OutlineColor = SKColors.Green; break;
            case "OutlineOff": text.OutlineThickness = 0; break;
        }
    }

    [Theory]
    [InlineData("Hello world")]
    [InlineData("The quick brown fox jumps over the lazy dog and wraps over lines")]
    [InlineData("Base [Color=Red]red[/Color] base")]
    [InlineData("Base [Alpha=128]half[/Alpha] [Red=255]reddish[/Red] base")]
    [InlineData("Base [OutlineThickness=3]thick[/OutlineThickness] [OutlineThickness=0]none[/OutlineThickness] base")]
    [InlineData("Base [Color=White]same as base[/Color] [FontSize=30]big[/FontSize]")]
    public void Render_ColorAndOutlineChanges_MatchFresh(string rawText)
    {
        string[] changes = { "Color", "Alpha", "Red", "OutlineOn", "OutlineColor", "Color", "OutlineOff", "Alpha" };
        Text changed = CreateText(rawText);
        Render(changed);
        Render(changed);
        var applied = new List<string>();
        foreach (string change in changes)
        {
            Apply(changed, change);
            applied.Add(change);
            Text fresh = CreateText(rawText);
            foreach (string earlier in applied)
            {
                Apply(fresh, earlier);
            }
            string because = string.Join(",", applied);
            Render(changed).ShouldBe(Render(fresh), because);
            Render(changed).ShouldBe(Render(fresh), because + " drawn again");
        }
    }

    // A style kept from an earlier text, held by no block when the color changed, draws the new color when the
    // text comes back.
    [Fact]
    public void Render_ColorChangedWhileStyleUnused_StyleTakesNewColorWhenReused()
    {
        const string boldText = "Plain [IsBold=true]bold[/IsBold] [OutlineThickness=2]outlined[/OutlineThickness]";
        Text changed = CreateText(boldText);
        Render(changed);
        changed.RawText = "Plain";
        Render(changed);

        changed.Color = SKColors.Blue;
        changed.OutlineColor = SKColors.Green;
        changed.RawText = boldText;

        Text fresh = CreateText(boldText);
        fresh.Color = SKColors.Blue;
        fresh.OutlineColor = SKColors.Green;
        Render(changed).ShouldBe(Render(fresh));
    }

    [Theory]
    [InlineData("The quick brown fox jumps over the lazy dog")]
    [InlineData("Small [FontSize=30]big[/FontSize] text [Color=Red]red[/Color] that wraps over lines")]
    [InlineData("Hel[Custom=Spin8738]lo w[/Custom]orld, wrapped over lines")]
    public void Render_ColorChangeWhileRevealing_MatchesFresh(string rawText)
    {
        Text.Customizations["Spin8738"] = (index, block) => new LetterCustomization { RotationDegrees = 30, ScaleX = 1.5f };
        Text changed = CreateText(rawText);
        changed.MaxLettersToShow = 14;
        Render(changed);
        Render(changed);

        changed.Color = SKColors.Blue;
        changed.OutlineThickness = 1;

        Text fresh = CreateText(rawText);
        fresh.MaxLettersToShow = 14;
        fresh.Color = SKColors.Blue;
        fresh.OutlineThickness = 1;
        Render(changed).ShouldBe(Render(fresh));
        Render(changed).ShouldBe(Render(fresh), "drawn again");
    }

    // A [Custom] callback is handed the Text's color, so its letters follow a color change.
    [Fact]
    public void Render_ColorChangeWithCustomCallbackReadingColor_MatchesFresh()
    {
        Text.ContextCustomizations["HalfAlpha8738"] = (index, block, context) => new LetterCustomization
        {
            Color = System.Drawing.Color.FromArgb(context.Color!.Value.A / 2, context.Color.Value.R, context.Color.Value.G, context.Color.Value.B),
        };
        const string rawText = "Base [Custom=HalfAlpha8738]half[/Custom] base";
        Text changed = CreateText(rawText);
        Render(changed);
        Render(changed);

        changed.Color = SKColors.Blue;

        Text fresh = CreateText(rawText);
        fresh.Color = SKColors.Blue;
        Render(changed).ShouldBe(Render(fresh));
        Render(changed).ShouldBe(Render(fresh), "drawn again");
    }

    [Theory]
    [InlineData("Hello world", "Alpha")]
    [InlineData("The quick brown fox jumps over the lazy dog and wraps over lines", "Color")]
    [InlineData("Base [Color=Red]red[/Color] base", "Alpha")]
    [InlineData("Hello world", "OutlineOn")]
    [InlineData("Hello world", "OutlineColor")]
    public void Render_ColorOrOutlineChange_KeepsLayoutAndBlobs(string rawText, string change)
    {
        Text text = CreateText(rawText);
        text.OutlineThickness = change == "OutlineColor" ? 1 : 0;
        Render(text);
        Render(text);
        Topten.RichTextKit.TextBlock before = text.GetCachedTextBlock();

        Apply(text, change);
        Render(text);

        text.GetCachedTextBlock().ShouldBeSameAs(before);
        text.IsDrawingDirectBlobs.ShouldBeTrue();
    }
}
