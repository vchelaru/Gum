using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// Issue #8793: the embedded default font's pages are baked into the V3 sprite sheet
/// (Tools/BakeV3FontSheet), so text and V3 frames share one texture. The bake copies the original pages
/// pixel for pixel and only moves glyph coordinates, so text must render exactly as it did from the
/// original pages (MonoGameGum/Content/Font18Arial*, copied to V3SheetBakeInputs/).
/// </summary>
[Collection(SharedGame.CollectionName)]
public class EmbeddedDefaultFontOnSheetTests : BaseTestClass
{
    private const int Width = 420;
    private const int Height = 200;

    private static readonly XnaColor Backdrop = new XnaColor((byte)70, (byte)70, (byte)90, (byte)255);

    [Theory]
    [InlineData("Font18Arial")]
    [InlineData("Font18Arial_Bold")]
    [InlineData("Font18Arial_Italic")]
    [InlineData("Font18Arial_Italic_Bold")]
    public void EmbeddedDefaultFont_DrawsFromTheV3Sheet_WithTheOriginalPagesGlyphPixels(string fontName)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        GraphicsDevice device = game.GraphicsDevice;

        BitmapFont embedded = (BitmapFont)LoaderManager.Self.GetDisposable($"EmbeddedResource.MonoGameGum.Content.{fontName}.fnt")!;
        embedded.Textures.Length.ShouldBe(1);
        embedded.Texture.ShouldBeSameAs(Styling.ActiveStyle.SpriteSheet);

        string originalDirectory = Path.Combine(AppContext.BaseDirectory, "V3SheetBakeInputs");
        string originalFnt = File.ReadAllText(Path.Combine(originalDirectory, fontName + ".fnt"));
        using Stream pageStream = File.OpenRead(Path.Combine(originalDirectory, fontName + "_0.png"));
        using Texture2D originalPage = Texture2D.FromStream(device, pageStream);
        BitmapFont original = new(originalPage, originalFnt);

        string everyGlyph = EveryGlyphInLines(originalFnt);
        XnaColor[] fromSheet = Render(device, everyGlyph, embedded);
        XnaColor[] fromOriginalPage = Render(device, everyGlyph, original);

        fromSheet.Count(pixel => pixel != Backdrop).ShouldBeGreaterThan(1000);
        int differing = Enumerable.Range(0, fromSheet.Length).Count(i => fromSheet[i] != fromOriginalPage[i]);
        differing.ShouldBe(0);
    }

    [Fact]
    public void EmbeddedV3Sheet_OutsideTheFontCells_MatchesTheTemplateSheet()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        GraphicsDevice device = game.GraphicsDevice;

        XnaColor[] embedded = ReadPixels(device, typeof(RenderingLibrary.Graphics.Text).Assembly.GetManifestResourceStream("MonoGameGum.Content.UISpriteSheet.png")!, out int width);
        XnaColor[] template = ReadPixels(device, File.OpenRead(Path.Combine(AppContext.BaseDirectory, "V3SheetBakeInputs", "UISpriteSheet.png")), out int templateWidth);
        templateWidth.ShouldBe(width);
        embedded.Length.ShouldBe(template.Length);

        // The font pages sit in the column x 768-1023, y 0-767 (Tools/BakeV3FontSheet). A template change outside that
        // area needs the bake rerun; one inside it needs another column.
        int differing = Enumerable.Range(0, embedded.Length)
            .Count(i => !(i % width >= 768 && i / width < 768) && embedded[i] != template[i]);
        differing.ShouldBe(0, "Rerun: dotnet run --file Tools/BakeV3FontSheet/BakeV3FontSheet.cs");
    }

    private static XnaColor[] ReadPixels(GraphicsDevice device, Stream stream, out int width)
    {
        using (stream)
        {
            using Texture2D texture = Texture2D.FromStream(device, stream);
            XnaColor[] pixels = new XnaColor[texture.Width * texture.Height];
            texture.GetData(pixels);
            width = texture.Width;
            return pixels;
        }
    }

    private static string EveryGlyphInLines(string fnt)
    {
        char[] glyphs = Regex.Matches(fnt, @"^char id=(\d+)", RegexOptions.Multiline)
            .Select(match => (char)int.Parse(match.Groups[1].Value))
            .Where(glyph => !char.IsWhiteSpace(glyph))
            .ToArray();
        StringBuilder text = new();
        for (int i = 0; i < glyphs.Length; i++)
        {
            if (i > 0 && i % 24 == 0)
            {
                text.Append('\n');
            }
            text.Append(glyphs[i]);
        }
        return text.ToString();
    }

    private static XnaColor[] Render(GraphicsDevice device, string text, BitmapFont font)
    {
        SystemManagers managers = SystemManagers.Default;
        ContainerRuntime root = new();
        root.Width = Width;
        root.Height = Height;
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest opaque solid fill.
        root.AddChild(new ColoredRectangleRuntime { Width = Width, Height = Height, Color = Backdrop });
#pragma warning restore CS0618
        TextRuntime textRuntime = new();
        textRuntime.X = 4;
        textRuntime.Y = 4;
        textRuntime.Width = Width - 8;
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Color = XnaColor.White;
        textRuntime.Typeface = font;
        textRuntime.Text = text;
        root.AddChild(textRuntime);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D target = new(device, Width, Height, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        device.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[Width * Height];
        target.GetData(pixels);
        root.RemoveFromManagers();
        return pixels;
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public MinimalGame() : base(Width, Height)
        {
        }

        protected override void OnInitialize() => global::Gum.GumService.Default.Initialize(Game, global::Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (global::Gum.GumService.Default.IsInitialized)
            {
                global::Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
