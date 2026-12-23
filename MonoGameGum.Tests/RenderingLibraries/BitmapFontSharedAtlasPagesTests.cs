using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ToolsUtilities;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.RenderingLibraries;

// #9066: the tool can pack every generated font into one shared atlas whose pages are 4096 pixels,
// so a font's glyphs may span two pages and several .fnt files name the same page PNGs.
public class BitmapFontSharedAtlasPagesTests : BaseTestClass
{
    private static Texture2D MakeTexture(int width, int height)
    {
        Type type = typeof(Texture2D);
        Texture2D texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        return texture;
    }

    private static string TwoPageFnt(params (char character, int x, int page)[] glyphs)
    {
        StringBuilder builder = new();
        builder.AppendLine("info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
        builder.AppendLine("common lineHeight=10 base=8 scaleW=64 scaleH=64 pages=2 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
        builder.AppendLine("page id=0 file=\"Shared.png\"");
        builder.AppendLine("page id=1 file=\"Shared_1.png\"");
        builder.AppendLine($"chars count={glyphs.Length + 1}");
        builder.AppendLine("char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0 xadvance=7 page=0 chnl=15");
        foreach ((char character, int x, int page) in glyphs)
        {
            builder.AppendLine($"char id={(int)character} x={x} y=0 width=6 height=8 xoffset=0 yoffset=2 xadvance=7 page={page} chnl=15");
        }
        return builder.ToString();
    }

    [Fact]
    public void Draw_FontsSharingTwoPages_ShouldDrawEachGlyphFromItsOwnPageTexture()
    {
        string folder = $"SharedAtlas_{Guid.NewGuid():N}/";
        Dictionary<string, string> fntFiles = new()
        {
            [folder + "FontA.fnt"] = TwoPageFnt(('a', 6, 0), ('b', 12, 1)),
            [folder + "FontB.fnt"] = TwoPageFnt(('c', 18, 1)),
        };
        Texture2D page0 = MakeTexture(64, 64);
        Texture2D page1 = MakeTexture(64, 64);
        List<string> loadedPaths = new();
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(It.IsAny<string>())).Returns((string path) =>
        {
            loadedPaths.Add(path);
            return path.EndsWith("Shared_1.png") ? page1 : page0;
        });
        LoaderManager.Self.ContentLoader = loader.Object;
        LoaderManager.Self.CacheTextures = true;
        FileManager.CustomGetStreamFromFile = path =>
        {
            KeyValuePair<string, string> match = fntFiles.FirstOrDefault(pair =>
                path.EndsWith(System.IO.Path.GetFileName(pair.Key), StringComparison.OrdinalIgnoreCase));
            if (match.Key == null)
            {
                throw new System.IO.FileNotFoundException(path);
            }
            return new System.IO.MemoryStream(Encoding.UTF8.GetBytes(match.Value));
        };

        BitmapFont fontA = new BitmapFont(folder + "FontA.fnt", checkForShadowSibling: false);
        BitmapFont fontB = new BitmapFont(folder + "FontB.fnt", checkForShadowSibling: false);

        List<SpriteDrawCommand> commandsA = DrawText(fontA, "ab");
        List<SpriteDrawCommand> commandsB = DrawText(fontB, "c");

        commandsA.Count.ShouldBe(2);
        ReferenceEquals(commandsA[0].Texture, page0).ShouldBeTrue();
        commandsA[0].SourceRectangle!.Value.X.ShouldBe(6);
        ReferenceEquals(commandsA[1].Texture, page1).ShouldBeTrue();
        commandsA[1].SourceRectangle!.Value.X.ShouldBe(12);
        commandsB.Count.ShouldBe(1);
        ReferenceEquals(commandsB[0].Texture, page1).ShouldBeTrue();
        commandsB[0].SourceRectangle!.Value.X.ShouldBe(18);
        // Both fonts resolve the same two page paths; the real ContentLoader caches textures by that
        // full path, so the shared PNGs load once.
        loadedPaths.Distinct().Count().ShouldBe(2, string.Join("\n", loadedPaths));
    }

    // An in-memory font creator can bake several sizes into one texture that sprites also draw from.
    [Fact]
    public void SingleTextureConstructor_TwoFontsOnOneTexture_DrawFromTheirOwnRects()
    {
        Texture2D texture = MakeTexture(32, 32);

        BitmapFont fontA = new(texture, OnePageFnt('A', 6));
        BitmapFont fontB = new(texture, OnePageFnt('A', 18));

        SpriteDrawCommand commandA = DrawText(fontA, "A").ShouldHaveSingleItem();
        SpriteDrawCommand commandB = DrawText(fontB, "A").ShouldHaveSingleItem();
        ReferenceEquals(commandA.Texture, texture).ShouldBeTrue();
        ReferenceEquals(commandB.Texture, texture).ShouldBeTrue();
        commandA.SourceRectangle!.Value.X.ShouldBe(6);
        commandB.SourceRectangle!.Value.X.ShouldBe(18);
    }

    [Fact]
    public void Dispose_SingleTextureConstructor_LeavesTheTextureAlive()
    {
        Texture2D texture = MakeTexture(32, 32);
        BitmapFont fontA = new(texture, OnePageFnt('A', 6));
        BitmapFont fontB = new(texture, OnePageFnt('A', 18));

        fontA.Dispose();

        texture.IsDisposed.ShouldBeFalse();
        ReferenceEquals(DrawText(fontB, "A").ShouldHaveSingleItem().Texture, texture).ShouldBeTrue();
    }

    private static string OnePageFnt(char character, int x) =>
        "info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
        "common lineHeight=10 base=8 scaleW=32 scaleH=32 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
        "page id=0 file=\"Shared.png\"\nchars count=1\n" +
        $"char id={(int)character} x={x} y=0 width=6 height=8 xoffset=0 yoffset=2 xadvance=7 page=0 chnl=15\n";

    private static List<SpriteDrawCommand> DrawText(BitmapFont font, string value)
    {
        TextRuntime runtime = new();
        runtime.Width = 200;
        runtime.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont = font;
        runtime.Text = value;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        return SpriteSubmissions.Record(spriteRenderer, () => text.DrawCharacterByCharacterForTests(spriteRenderer))
            .Where(command => command.SourceRectangle!.Value.Width > 0)
            .ToList();
    }
}
