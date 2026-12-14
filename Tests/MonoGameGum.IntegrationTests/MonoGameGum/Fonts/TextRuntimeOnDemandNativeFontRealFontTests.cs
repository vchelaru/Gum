using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// While oversampling, the native font is baked with only the glyphs its texts show and grown on demand.
/// Through the real KernSmithFontCreator, a text laid out against that font must wrap and size exactly as
/// against a fully baked one, including after its text changes to characters not baked yet.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class TextRuntimeOnDemandNativeFontRealFontTests : BaseTestClass
{
    private static readonly string OrbitronPath = Path.Combine(
        AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    [Fact]
    public void OnDemandNativeFont_RealFont_LaysOutExactlyLikeAFullyBakedFont()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        const string firstText = "Mahjong Solitaire: AV To Wa.";
        const string secondText = "Quick brown fox, jumps over 1234 lazy dogs! Été";

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedOversampling = TextRuntime.UseFontOversampling;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        try
        {
            TextRuntime.UseAutomaticFontGrowth = false;

            // A copy of the font per scenario, so the two never share a cached BitmapFont.
            string fullyBakedPath = CopyFont("OnDemandFullyBaked.ttf");
            string onDemandPath = CopyFont("OnDemandBaked.ttf");

            TextRuntime.UseFontOversampling = false;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime fullyBaked = CreateWrappingText(fullyBakedPath, firstText);
            game.GumService.Root.Children.Add(fullyBaked);
            (List<string> Lines, float Width, float Height) fullyBakedFirst = Measure(fullyBaked);
            fullyBaked.Text = secondText;
            (List<string> Lines, float Width, float Height) fullyBakedSecond = Measure(fullyBaked);

            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime onDemand = CreateWrappingText(onDemandPath, firstText);
            game.GumService.Root.Children.Add(onDemand);
            BitmapFont onDemandFont = ((Text)onDemand.RenderableComponent).BitmapFont;
            onDemandFont.HasCharacter('Q').ShouldBeFalse("because the native font must bake only the glyphs its text shows");
            (List<string> Lines, float Width, float Height) onDemandFirst = Measure(onDemand);
            onDemand.RegenerateOversampledFont(2).ShouldBeTrue();
            onDemand.Text = secondText;
            (List<string> Lines, float Width, float Height) onDemandSecond = Measure(onDemand);

            // The drawn (oversampled) font is baked on demand too; each glyph it grew must match the same
            // glyph in a fully baked font at the same raster size.
            BitmapFont drawnFont = ((Text)onDemand.RenderableComponent).BitmapFont;
            BmfcSave fullBmfc = new() { FontFile = onDemandPath, FontName = "OnDemandBaked", FontSize = 62, Ranges = BmfcSave.GetEffectiveDefaultRanges() };
            BitmapFont fullDrawnFont = new KernSmithFontCreator(game.GraphicsDevice).TryCreateFont(fullBmfc)!;
            foreach (char c in secondText)
            {
                drawnFont.HasCharacter(c).ShouldBeTrue($"because the drawn font must grow '{c}', which the text shows");
                BitmapCharacterInfo grown = drawnFont.GetCharacterInfo(c)!;
                BitmapCharacterInfo full = fullDrawnFont.GetCharacterInfo(c)!;
                grown.XAdvance.ShouldBe(full.XAdvance, $"advance of '{c}'");
                grown.XOffsetInPixels.ShouldBe(full.XOffsetInPixels, $"x offset of '{c}'");
                (grown.PixelRight - grown.PixelLeft).ShouldBe(full.PixelRight - full.PixelLeft, $"width of '{c}'");
                grown.DistanceFromTopOfLine.ShouldBe(full.DistanceFromTopOfLine, $"y offset of '{c}'");
            }

            onDemandFirst.Lines.ShouldBe(fullyBakedFirst.Lines);
            onDemandFirst.Width.ShouldBe(fullyBakedFirst.Width);
            onDemandFirst.Height.ShouldBe(fullyBakedFirst.Height);
            onDemandSecond.Lines.ShouldBe(fullyBakedSecond.Lines);
            onDemandSecond.Width.ShouldBe(fullyBakedSecond.Width);
            onDemandSecond.Height.ShouldBe(fullyBakedSecond.Height);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private static string CopyFont(string fileName)
    {
        string path = Path.Combine(Path.GetTempPath(), "gum-on-demand-font-tests", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(OrbitronPath, path, overwrite: true);
        return path;
    }

    private static TextRuntime CreateWrappingText(string fontPath, string text)
    {
        TextRuntime textRuntime = new();
        textRuntime.UseCustomFont = true;
        textRuntime.CustomFontFile = fontPath;
        textRuntime.FontSize = 31;
        textRuntime.Width = 260;
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Text = text;
        return textRuntime;
    }

    private static (List<string> Lines, float Width, float Height) Measure(TextRuntime textRuntime)
    {
        Text text = (Text)textRuntime.RenderableComponent;
        return (new List<string>(text.WrappedText), text.WrappedTextWidth, text.WrappedTextHeight);
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public Gum.GumService GumService { get; } = new Gum.GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
