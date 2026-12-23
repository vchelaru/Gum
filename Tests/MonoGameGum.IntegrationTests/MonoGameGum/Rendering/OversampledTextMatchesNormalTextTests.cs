using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using DrawingColor = System.Drawing.Color;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9525: <see cref="TextRuntime.UseFontOversampling"/> only makes zoomed text sharper. Each test draws one text
/// with the setting off and on, with real fonts, and compares where every letter lands on the screen.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class OversampledTextMatchesNormalTextTests : BaseTestClass
{
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static readonly string FontPath = Path.Combine(RepoRoot, "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf");
    private static readonly string OtherFontPath = Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    private static readonly string CustomFontPath = Path.Combine(AppContext.BaseDirectory, "V3SheetBakeInputs", "Font18Arial.fnt");

    private static readonly DrawingColor ShadowColor = DrawingColor.FromArgb(255, 200, 0, 0);

    private static readonly Dictionary<string, Action<TextRuntime>> Scenarios = new()
    {
        ["MultiLine"] = text => text.Text = "HxfT EnmHi\nxnHT\nHEF xnm\nHHHHxx",
        ["Wrapped"] = text => { Wrap(text); text.Text = "The quick brown fox jumps over the lazy dog, then naps."; },
        ["Centered"] = text => { Wrap(text); text.HorizontalAlignment = HorizontalAlignment.Center; text.Text = "The quick brown fox jumps over the lazy dog, then naps."; },
        ["Right"] = text => { Wrap(text); text.HorizontalAlignment = HorizontalAlignment.Right; text.Text = "The quick brown fox jumps over the lazy dog, then naps."; },
        ["VerticalCenter"] = text => { text.HeightUnits = DimensionUnitType.Absolute; text.Height = 71; text.VerticalAlignment = VerticalAlignment.Center; text.Text = "HxfT\nEnmHi"; },
        ["VerticalBottom"] = text => { text.HeightUnits = DimensionUnitType.Absolute; text.Height = 71; text.VerticalAlignment = VerticalAlignment.Bottom; text.Text = "HxfT\nEnmHi"; },
        ["LineHeight1.5"] = text => { text.LineHeightMultiplier = 1.5f; text.Text = "HxfT EnmHi\nxnHT\nHEF"; },
        ["LineHeightTagged"] = text => { text.LineHeightMultiplier = 1.5f; text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nxnHT\nHEF"; },
        ["MaxLettersTagged"] = text => { text.Text = "HxfT [FontSize=30]EnmHi\nxnHT[/FontSize]"; text.MaxLettersToShow = 13; },
        ["Ellipsis"] = text => { Wrap(text); text.HeightUnits = DimensionUnitType.Absolute; text.Height = 45; text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine; text.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter; text.Text = "The quick brown fox jumps over the lazy dog, then naps."; },
        ["No dot ellipsis"] = text => { Wrap(text); text.HeightUnits = DimensionUnitType.Absolute; text.Height = 45; text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine; text.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter; text.Text = "The quick brown fox jumps over the lazy dog, then naps"; },
        ["EllipsisTagged"] = text => { Wrap(text); text.HeightUnits = DimensionUnitType.Absolute; text.Height = 65; text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine; text.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter; text.Text = "The [FontSize=28]quick brown fox jumps over the[/FontSize] lazy dog, then naps."; },
        ["LetterSpacing"] = text => { text.LetterSpacing = 3; text.Text = "HxfT [FontSize=30]EnmHi[/FontSize] xx"; },
        ["Color run"] = text => text.Text = "HxfT [Color=Red]Enm[/Color]Hi\nHx",
        ["FontScale run"] = text => text.Text = "HxfT [FontScale=2]Enm[/FontScale]Hi\nHx",
        ["FontSize run"] = text => text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nHx",
        ["Small run"] = text => text.Text = "HxfT [FontSize=12]Enm[/FontSize]Hi\nHx",
        ["Bold run"] = text => text.Text = "HxfT [IsBold=true]Enm[/IsBold]Hi\nHx",
        ["Font run"] = text => text.Text = $"HxfT [Font={OtherFontPath.Replace('\\', '/')}]Enm[/Font]Hi\nHx",
        ["Outline run"] = text => text.Text = "HxfT [OutlineThickness=2]Enm[/OutlineThickness]Hi\nHx",
        ["Centered runs"] = text => { Wrap(text); text.HorizontalAlignment = HorizontalAlignment.Center; text.Text = "The [FontSize=28]quick brown[/FontSize] fox [Color=Red]jumps[/Color] over the lazy dog, then naps."; },
        ["Right runs"] = text => { Wrap(text); text.HorizontalAlignment = HorizontalAlignment.Right; text.Text = "The [FontSize=28]quick brown[/FontSize] fox [Color=Red]jumps[/Color] over the lazy dog, then naps."; },
        ["Shadow"] = text => { Shadow(text); text.Text = "HxfT EnmHi\nxnHT"; },
        ["Shadow run"] = text => { Shadow(text); text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nHx"; },
        ["Outline"] = text => { text.OutlineThickness = 2; text.Text = "HxfT EnmHi\nxnHT"; },
        ["Outline centered"] = text => { Wrap(text); text.OutlineThickness = 2; text.HorizontalAlignment = HorizontalAlignment.Center; text.Text = "The quick brown fox jumps over the lazy dog"; },
        ["FontScale 2"] = text => { text.FontScale = 2; text.Text = "HxfT EnmHi\nxnHT"; },
        ["FontScale 2 runs"] = text => { text.FontScale = 2; text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nHx"; },
        ["FontScale 0.8 outline"] = text => { Shadow(text); text.FontScale = 0.8f; text.OutlineThickness = 2; text.Text = "HxfT EnmHi\nxnHT"; },
        ["FontScale 0.8 runs"] = text => { Wrap(text); text.FontScale = 0.8f; text.HorizontalAlignment = HorizontalAlignment.Center; text.LineHeightMultiplier = 1.3f; text.Text = "The [FontSize=28]quick brown[/FontSize] fox [FontScale=0.6]jumps[/FontScale] over the lazy dog, then naps."; },
        ["FontScale 0.8 ellipsis"] = text => { Scenarios!["EllipsisTagged"](text); text.FontScale = 0.8f; },
        ["Rotated 90"] = text => { Shadow(text); text.Rotation = 90; text.X = 60; text.Y = 160; text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nHx"; },
        ["Rotated 30"] = text => { Shadow(text); text.Rotation = 30; text.Y = 90; text.Text = "HxfT [FontSize=30]Enm[/FontSize]Hi\nHx"; },
        ["Glyph"] = text => text.Text = "Hx [FontSize=30][Glyph=0x42][/FontSize][Glyph=0x2022]xH",
        ["Custom letters"] = text => { Text.Customizations["OversampleTurn"] = (index, block) => new LetterCustomization { ScaleX = 1.5f, ScaleY = 1.5f, RotationDegrees = 20, XOffset = 2, YOffset = 3 }; text.Text = "HxfT [FontSize=30][Custom=OversampleTurn]Enm[/Custom][/FontSize]Hi\n[Custom=OversampleTurn]Hx[/Custom]"; },
    };

    public static TheoryData<string> ScenarioNames => new(Scenarios.Keys);

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public void UseFontOversampling_LeavesEveryLetterWhereTheNormalFontDrawsIt(string scenario)
    {
        foreach (float zoom in new[] { 1.5f, 3f })
        {
            Drawing normal = Draw(Scenarios[scenario], zoom, oversampling: false);
            Drawing oversampled = Draw(Scenarios[scenario], zoom, oversampling: true);

            ShouldMatch(oversampled, normal, $"{scenario} at zoom {zoom}");
        }
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(3f)]
    public void UseFontOversampling_DrawsOnTheNormalFontsBaselineOneAtlasPixelPerScreenPixel(float zoom)
    {
        Action<TextRuntime> setUp = text => text.Text = $"HTE [FontSize=30]HTE[/FontSize] [Font={OtherFontPath.Replace('\\', '/')}]HTE[/Font] HTE";

        Drawing normal = Draw(setUp, zoom, oversampling: false);
        Drawing oversampled = Draw(setUp, zoom, oversampling: true);

        oversampled.Letters.Select(letter => letter.Bottom).ShouldBe(normal.Letters.Select(letter => letter.Bottom), tolerance: 0.01f);
        oversampled.Letters.ShouldAllBe(letter => MathF.Abs(letter.TexelScale - 1) < 0.001f);
    }

    [Theory]
    [InlineData("Custom .fnt")]
    [InlineData("No Font")]
    public void UseFontOversampling_FontWithNoLargerSize_DrawsExactlyAsWithoutIt(string font)
    {
        Action<TextRuntime> setUp = text =>
        {
            text.Font = font == "No Font" ? null : "Times New Roman";
            text.FontSize = 30;
            text.UseCustomFont = font != "No Font";
            text.CustomFontFile = CustomFontPath;
            text.Text = "HxfT EnmHi\nxnHT";
        };

        Drawing normal = Draw(setUp, 3f, oversampling: false);
        Drawing oversampled = Draw(setUp, 3f, oversampling: true);

        oversampled.Size.ShouldBe(normal.Size);
        oversampled.Letters.Select(letter => (letter.Left, letter.Top, letter.Right, letter.Bottom))
            .ShouldBe(normal.Letters.Select(letter => (letter.Left, letter.Top, letter.Right, letter.Bottom)));
    }

    // Setting off, only the scale changes across a FontScale of 1, so matching it means nothing else moved either.
    [Theory]
    [InlineData("FontSize run")]
    [InlineData("Shadow")]
    [InlineData("Outline")]
    [InlineData("MultiLine")]
    [InlineData("Custom .fnt")]
    [InlineData("No Font")]
    public void UseFontOversampling_FontScaleCrossingOne_MovesLettersOnlyByTheScale(string scenario)
    {
        Action<TextRuntime> setUp = scenario switch
        {
            "Custom .fnt" => text => { text.Font = "Times New Roman"; text.UseCustomFont = true; text.CustomFontFile = CustomFontPath; text.Text = "HxfT\nxnHT"; },
            "No Font" => text => { text.Font = null; text.FontSize = 30; text.Text = "HxfT\nxnHT"; },
            _ => Scenarios[scenario],
        };
        foreach ((float from, float to) in new[] { (1.1f, 0.9f), (0.9f, 1.1f), (1f, 0.99f), (0.99f, 1f) })
        {
            Drawing normal = Draw(setUp, 3f, oversampling: false, fontScales: (from, to));
            Drawing oversampled = Draw(setUp, 3f, oversampling: true, fontScales: (from, to));

            ShouldMatch(oversampled, normal, $"{scenario} from FontScale {from} to {to}");
        }
    }

    // Rounding the text's top and the letter's offset apart lands up to a whole pixel away.
    [Theory]
    [InlineData("HTE\nHTE\nHTE\nHTE\nHTE\nHTE")]
    [InlineData("HTE [Color=Red]HTE[/Color]\nHTE\nHTE")]
    public void UseFontOversampling_BetweenScreenPixels_DrawsEachBaselineOnItsNearestRow(string value)
    {
        const float zoom = 1.5f;
        for (float y = 11; y < 13; y += 0.3f)
        {
            float baseline = 0;
            float lineHeight = 0;
            Drawing oversampled = Draw(text =>
            {
                text.Y = y;
                text.Text = value;
                BitmapFont normalFont = ((Text)text.RenderableComponent!).BitmapFont!;
                baseline = normalFont.BaselineY;
                lineHeight = normalFont.LineHeightInPixels;
            }, zoom, oversampling: true);

            List<Letter> letters = oversampled.Letters;
            int line = 0;
            for (int i = 0; i < letters.Count; i++)
            {
                line += i > 0 && letters[i].Left < letters[i - 1].Left ? 1 : 0;
                letters[i].Bottom.ShouldBe((y + line * lineHeight + baseline) * zoom, tolerance: 0.55f, $"letter {i} at Y {y}");
            }
        }
    }

    [Theory]
    [InlineData("clipped")]
    [InlineData("render target")]
    [InlineData("zoomed while shown")]
    public void UseFontOversampling_InAContainerOrAfterAZoomChange_LeavesEveryLetterInPlace(string kind)
    {
        Drawing normal = DrawKind(oversampling: false);
        Drawing oversampled = DrawKind(oversampling: true);

        ShouldMatch(oversampled, normal, kind);
        oversampled.Letters.ShouldAllBe(letter => MathF.Abs(letter.TexelScale - 1) < 0.001f);

        Drawing DrawKind(bool oversampling)
        {
            ContainerRuntime? container = kind == "zoomed while shown" ? null : new ContainerRuntime
            {
                X = 5,
                Y = 7,
                Width = 90,
                Height = 40,
                ClipsChildren = kind == "clipped",
                IsRenderTarget = kind == "render target",
            };
            return Draw(Scenarios["Shadow run"], 3f, oversampling, container, firstZoom: container == null ? 1f : null);
        }
    }

    // Each letter within what hinting at another size moves it: its sides a few screen pixels, since every letter's
    // advance is rounded, and its bottom one, with one more for a rounded outline or a scale that puts glyphs between pixels.
    private static void ShouldMatch(Drawing oversampled, Drawing normal, string because)
    {
        oversampled.Size.ShouldBe(normal.Size, because);
        oversampled.Lines.ShouldBe(normal.Lines, because);
        oversampled.Letters.Count.ShouldBe(normal.Letters.Count, because);
        oversampled.Shadows.Count.ShouldBe(normal.Shadows.Count, because);
        float sideTolerance = because.Contains("FontScale 2") ? 8.1f : 5.1f;
        float bottomTolerance = because.Contains("Outline") || because.Contains("FontScale 0.8") ? 2.1f : because.Contains("Rotated") ? 4.1f : 1.7f;
        foreach ((Letter actual, Letter expected) in oversampled.Letters.Zip(normal.Letters).Concat(oversampled.Shadows.Zip(normal.Shadows)))
        {
            actual.Left.ShouldBe(expected.Left, sideTolerance, because);
            actual.Bottom.ShouldBe(expected.Bottom, bottomTolerance, because);
            float expectedHeight = expected.Bottom - expected.Top;
            // The two pixels are for the outline around a space, which is only a few pixels tall.
            (actual.Bottom - actual.Top).ShouldBe(expectedHeight, tolerance: MathF.Max(2.1f, expectedHeight * 0.13f), because);
        }
        if (normal.Shadows.Count == normal.Letters.Count)
        {
            (float x, float y) = GetShadowOffset(oversampled);
            (float normalX, float normalY) = GetShadowOffset(normal);
            x.ShouldBe(normalX, tolerance: 0.5f, because);
            y.ShouldBe(normalY, tolerance: 0.5f, because);
        }
    }

    private static (float X, float Y) GetShadowOffset(Drawing drawing) =>
        (drawing.Shadows.Zip(drawing.Letters, (shadow, letter) => (shadow.Left + shadow.Right - letter.Left - letter.Right) / 2).Average(),
        drawing.Shadows.Zip(drawing.Letters, (shadow, letter) => (shadow.Top + shadow.Bottom - letter.Top - letter.Bottom) / 2).Average());

    private static void Wrap(TextRuntime text)
    {
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = 151;
    }

    private static void Shadow(TextRuntime text)
    {
        text.HasDropshadow = true;
        text.DropshadowColor = new XnaColor(200, 0, 0, 255);
        text.DropshadowOffsetX = 4;
        text.DropshadowOffsetY = 6;
        text.DropshadowBlur = 2;
    }

    /// <summary>A letter's image on the screen, in screen pixels, and how many of them one atlas pixel covers.</summary>
    private readonly record struct Letter(float Left, float Top, float Right, float Bottom, float TexelScale, Texture2D Texture);

    private sealed record Drawing(List<Letter> Letters, List<Letter> Shadows, string[] Lines, (float Width, float Height) Size, List<SpriteDrawCommand> Commands);

    private static Drawing Draw(Action<TextRuntime> setUp, float zoom, bool oversampling, ContainerRuntime? container = null, float? firstZoom = null, (float From, float To)? fontScales = null)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        SystemManagers managers = SystemManagers.Default;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        TextRuntime text = new();
        List<SpriteDrawCommand> commands = new();
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = oversampling;
            managers.Renderer.Camera.Zoom = firstZoom ?? zoom;
            text.Font = FontPath;
            text.FontSize = 18;
            text.WidthUnits = DimensionUnitType.RelativeToChildren;
            text.HeightUnits = DimensionUnitType.RelativeToChildren;
            text.X = 11;
            text.Y = 11;
            setUp(text);
            text.FontScale = fontScales?.From ?? text.FontScale;
            GraphicalUiElement root = (GraphicalUiElement?)container ?? text;
            container?.AddChild(text);
            root.AddToManagers(managers, null);
            // The first draw makes the fonts.
            managers.Renderer.Draw(managers);
            if (fontScales != null)
            {
                text.FontScale = fontScales.Value.To;
                managers.Renderer.Draw(managers);
                DateTime later = DateTime.UtcNow.AddMinutes(1);
                TextRuntime.OversamplingClock = () => later;
                managers.Renderer.Draw(managers);
            }
            if (firstZoom != null)
            {
                // The font follows a zoom once that has held still.
                managers.Renderer.Camera.Zoom = zoom;
                managers.Renderer.Draw(managers);
                DateTime later = DateTime.UtcNow.AddMinutes(1);
                TextRuntime.OversamplingClock = () => later;
                managers.Renderer.Draw(managers);
            }
            managers.Renderer.SpriteRenderer.DrawCommandObserver = commands.Add;
            managers.Renderer.Draw(managers);

            Text contained = (Text)text.RenderableComponent!;
            return new Drawing(Letters(isShadow: false), Letters(isShadow: true), contained.WrappedText.ToArray(), (text.GetAbsoluteWidth(), text.GetAbsoluteHeight()), commands);
        }
        finally
        {
            managers.Renderer.SpriteRenderer.DrawCommandObserver = null;
            ((GraphicalUiElement?)container ?? text).RemoveFromManagers();
            TextRuntime.OversamplingClock = savedClock;
            managers.Renderer.Camera.Zoom = 1f;
            TextRuntime.UseFontOversamplingFromCode = null;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }

        List<Letter> Letters(bool isShadow) => commands
            .Where(command => command.SourceRectangle is { Width: > 0, Height: > 0 } && command.Color.ToArgb() == ShadowColor.ToArgb() == isShadow)
            .Select(command => new Letter(command.Position.X * zoom, command.Position.Y * zoom,
                (command.Position.X + command.SourceRectangle!.Value.Width * command.Scale.X) * zoom,
                (command.Position.Y + command.SourceRectangle.Value.Height * command.Scale.Y) * zoom,
                command.Scale.X * zoom, command.Texture)).ToList();
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() => Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
