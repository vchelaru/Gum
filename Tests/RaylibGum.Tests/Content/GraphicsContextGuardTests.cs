using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using ToolsUtilities;
using Xunit;

namespace RaylibGum.Tests.Content;

/// <summary>
/// Creating a texture or font on a thread without a current OpenGL context throws instead of caching an empty
/// one, a loading thread with a shared context works, and an unanswered system call changes nothing (#9823).
/// </summary>
public class GraphicsContextGuardTests : BaseTestClass
{
    private static readonly string FontCacheDirectory = Path.Combine(AppContext.BaseDirectory, "Content", "FontCache");
    private static readonly string PngPath = Path.Combine(FontCacheDirectory, "Font18Arial_0.png");
    private static readonly string FntPath = Path.Combine(FontCacheDirectory, "Font18ArialNoShadow.fnt");
    private static readonly string TtfPath = Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    private readonly IRaylibFontCreator? _savedFontCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedFontCreator;
        base.Dispose();
    }

    [Fact]
    public void HasCurrentContext_MainThreadAndPlainThread_TellsThemApart()
    {
        bool? onThread = null;
        RunOnThread(() => onThread = GraphicsContextGuard.HasCurrentContext()).ShouldBeNull();

        GraphicsContextGuard.HasCurrentContext().ShouldBe(true);
        onThread.ShouldBe(false);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ThrowIfNoContext_NoAnswerOrContextOrNoWindow_DoesNotThrow(bool isWindowReady, bool? hasContext)
    {
        Should.NotThrow(() => GraphicsContextGuard.ThrowIfNoContext("'a.png'", isWindowReady, hasContext));
    }

    [Fact]
    public void LoadContent_Texture_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillLoad()
    {
        Exception? exception = RunOnThread(() => LoaderManager.Self.LoadContent<Texture2D>(PngPath));

        ShouldNameFileAndFix(exception, "Font18Arial_0.png");
        LoaderManager.Self.LoadContent<Texture2D>(PngPath).Id.ShouldBeGreaterThan(0u);
    }

    [Fact]
    public void LoadContent_BitmapFont_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillLoad()
    {
        Exception? exception = RunOnThread(() => LoaderManager.Self.LoadContent<Font>(FntPath));

        ShouldNameFileAndFix(exception, "Font18ArialNoShadow.fnt");
        Font font = LoaderManager.Self.LoadContent<Font>(FntPath);
        font.BaseSize.ShouldBeGreaterThan(0);
        font.Texture.Id.ShouldBeGreaterThan(0u);
    }

    [Fact]
    public void LoadContent_TtfFont_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillLoad()
    {
        Exception? exception = RunOnThread(() => LoaderManager.Self.LoadContent<Font>(TtfPath));

        ShouldNameFileAndFix(exception, "Orbitron-Black.ttf");
        LoaderManager.Self.LoadContent<Font>(TtfPath).Texture.Id.ShouldBeGreaterThan(0u);
    }

    [Fact]
    public void TryLoadContent_Texture_ThreadWithoutContext_Throws()
    {
        Exception? exception = RunOnThread(() => LoaderManager.Self.TryLoadContent<Texture2D>(PngPath));

        ShouldNameFileAndFix(exception, "Font18Arial_0.png");
    }

    [Fact]
    public void LoadContent_MissingFile_ThreadWithoutContext_IsStillAMissingFile()
    {
        Exception? exception = RunOnThread(() => LoaderManager.Self.LoadContent<Texture2D>(PngPath + ".missing.png"));

        exception.ShouldBeAssignableTo<IOException>();
    }

    [Theory]
    [InlineData(MissingFileBehavior.ConsumeSilently)]
    [InlineData(MissingFileBehavior.ThrowException)]
    public void SourceFile_ThreadWithoutContext_ThrowsWhateverMissingFileBehaviorIs(MissingFileBehavior behavior)
    {
        GraphicalUiElement.MissingFileBehavior = behavior;
        string directory = Directory.CreateTempSubdirectory("GumRaylibContext").FullName;
        try
        {
            File.Copy(PngPath, Path.Combine(directory, "frame.png"));
            string achxPath = Path.Combine(directory, "a.achx");
            File.WriteAllText(achxPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><AnimationChainArraySave><FileRelativeTextures>true</FileRelativeTextures>" +
                "<CoordinateType>UV</CoordinateType><AnimationChain><Name>Walk</Name><Frame><TextureName>frame.png</TextureName>" +
                "<FrameLength>0.1</FrameLength><RightCoordinate>1</RightCoordinate><BottomCoordinate>1</BottomCoordinate></Frame>" +
                "</AnimationChain></AnimationChainArraySave>");

            SpriteRuntime sprite = new();
            NineSliceRuntime nineSlice = new();

            ShouldNameFileAndFix(RunOnThread(() => sprite.SourceFileName = PngPath), "Font18Arial_0.png");
            ShouldNameFileAndFix(RunOnThread(() => nineSlice.SourceFileName = PngPath), "Font18Arial_0.png");
            ShouldNameFileAndFix(RunOnThread(() => sprite.SourceFileName = achxPath), "frame.png");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TextFont_FromFontCreator_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillLoad()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = new() { FontSize = 31 };

        // The size is in the font creator's message only, not in the message of the loaders it falls back to.
        ShouldNameFileAndFix(RunOnThread(() => text.Font = TtfPath), "Orbitron-Black.ttf' at size 31");

        TextRuntime second = new() { FontSize = 31, Font = TtfPath };
        Font font = ((Gum.Renderables.Text)second.RenderableComponent!).Font;
        font.BaseSize.ShouldBe(31);
        font.Texture.Id.ShouldBeGreaterThan(0u);
    }

    [Fact]
    public void BbCodeFontSizeRun_FromFontCreator_ThreadWithoutContext_Throws()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = new() { FontSize = 31, Font = TtfPath };

        ShouldNameFileAndFix(RunOnThread(() => text.Text = "a [FontSize=37]b[/FontSize]"), "Orbitron-Black.ttf");
    }

    [Fact]
    public void AutomaticFontGrowth_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillGrow()
    {
        KernSmithRaylibFontCreator creator = new();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        BmfcSave bmfcSave = new()
        {
            FontName = "Orbitron-Black",
            FontFile = TtfPath,
            FontSize = 24,
            UseSmoothing = true,
            Ranges = "65",
        };
        Font font = creator.TryCreateFont(bmfcSave)!.Value;

        ShouldNameFileAndFix(RunOnThread(() => creator.TryAddGlyphs(ref font, bmfcSave, "B")), "Orbitron-Black.ttf");
        RunOnThread(() => creator.TryAddGlyphs(ref font, bmfcSave, "A")).ShouldBeNull("the font has the glyph already");
        RunOnThread(() => creator.TryAddGlyphs(ref font, bmfcSave, "\u4E2D")).ShouldBeNull("the font file lacks the glyph");

        creator.TryAddGlyphs(ref font, bmfcSave, "B").ShouldBeEmpty();
        font.HasCharacter('B').ShouldBeTrue();
    }

    [Fact]
    public void TextWithAutomaticFontGrowth_ThreadWithoutContext_Throws()
    {
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        try
        {
            TextRuntime.UseAutomaticFontGrowth = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            TextRuntime text = new() { FontSize = 31, Font = TtfPath };

            // U+2014 is in the font file and outside the default ranges.
            ShouldNameFileAndFix(RunOnThread(() => text.Text = "\u2014"), "Orbitron-Black.ttf");
        }
        finally
        {
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
        }
    }

    [Fact]
    public void OversampledFont_ThreadWithoutContext_ThrowsAndTheMainThreadCanStillCreateIt()
    {
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        bool savedOversampling = TextRuntime.UseFontOversampling;
        try
        {
            TextRuntime.UseAutomaticFontGrowth = true;
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            TextRuntime grown = new() { FontSize = 31, Font = TtfPath, Text = "\u2014" };
            TextRuntime plain = new() { FontSize = 31, Font = TtfPath, Text = "a" };

            ShouldNameFileAndFix(RunOnThread(() => plain.RegenerateOversampledFont(2)), "Orbitron-Black.ttf' at size 62");
            plain.RegenerateOversampledFont(2).ShouldBeTrue();

            // The oversampled font exists now, so only the grown character is left to add to it.
            ShouldNameFileAndFix(RunOnThread(() => grown.RegenerateOversampledFont(2)), "Orbitron-Black.ttf' at size 62");
        }
        finally
        {
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            TextRuntime.UseFontOversampling = savedOversampling;
        }
    }

    [Fact]
    public void PixelDataTexture_ThreadWithoutContext_ThrowsAndIsNotCached()
    {
        byte[] rgba = new byte[2 * 2 * 4];
        SpriteRuntime sprite = new();
        const string cacheKey = "GraphicsContextGuardTests.Pixels";

        ShouldNameFileAndFix(RunOnThread(() =>
            GraphicalUiElement.ApplyCachedTextureFromPixelData!(sprite, cacheKey, rgba, 2, 2)), "2x2 texture");

        LoaderManager.Self.CachedDisposables.ContainsKey(cacheKey).ShouldBeFalse();
    }

    [Fact]
    public void EmbeddedTexture_ThreadWithoutContext_Throws()
    {
        ShouldNameFileAndFix(
            RunOnThread(() => SystemManagers.Default.LoadEmbeddedTexture2d("UISpriteSheet.png")), "UISpriteSheet.png");
    }

    [Fact]
    public void LoadContent_ThreadWithSharedContext_Loads()
    {
        // raylib and its native library offer no call that makes a shared context, so the test uses CGL.
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The shared context is created with CGL, which only macOS has.");

        IntPtr mainContext = CGLGetCurrentContext();
        CGLCreateContext(CGLGetPixelFormat(mainContext), mainContext, out IntPtr sharedContext).ShouldBe(0);
        try
        {
            Texture2D texture = default;
            Font font = default;
            Exception? exception = RunOnThread(() =>
            {
                CGLSetCurrentContext(sharedContext).ShouldBe(0);
                try
                {
                    texture = LoaderManager.Self.LoadContent<Texture2D>(PngPath);
                    font = LoaderManager.Self.LoadContent<Font>(TtfPath);
                    glFinish();
                }
                finally
                {
                    CGLSetCurrentContext(IntPtr.Zero);
                }
            });

            exception.ShouldBeNull();
            font.Texture.Id.ShouldBeGreaterThan(0u);
            texture.Id.ShouldBeGreaterThan(0u);
            HasVisiblePixel(texture).ShouldBeTrue("the main thread must see the pixels the loading thread uploaded");
        }
        finally
        {
            CGLDestroyContext(sharedContext);
        }
    }

    private static unsafe bool HasVisiblePixel(Texture2D texture)
    {
        Image image = Raylib.LoadImageFromTexture(texture);
        try
        {
            Raylib.ImageFormat(ref image, PixelFormat.UncompressedR8G8B8A8);
            byte* pixels = (byte*)image.Data;
            for (int i = 3; i < image.Width * image.Height * 4; i += 4)
            {
                if (pixels[i] > 0)
                {
                    return true;
                }
            }
            return false;
        }
        finally
        {
            Raylib.UnloadImage(image);
        }
    }

    private static void ShouldNameFileAndFix(Exception? exception, string content)
    {
        exception.ShouldBeOfType<MissingGraphicsContextException>();
        exception.Message.ShouldContain(content);
        exception.Message.ShouldContain("UseSingleThreadedAsync()");
    }

    // Returns what the action threw. A new thread never has a current OpenGL context.
    private static Exception? RunOnThread(Action action)
    {
        Exception? thrown = null;
        Thread thread = new(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                thrown = exception;
            }
        })
        { IsBackground = true };
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30)).ShouldBeTrue("the thread did not finish");
        return thrown;
    }

    private const string OpenGl = "/System/Library/Frameworks/OpenGL.framework/OpenGL";

    [DllImport(OpenGl)]
    private static extern IntPtr CGLGetCurrentContext();

    [DllImport(OpenGl)]
    private static extern IntPtr CGLGetPixelFormat(IntPtr context);

    [DllImport(OpenGl)]
    private static extern int CGLCreateContext(IntPtr pixelFormat, IntPtr share, out IntPtr context);

    [DllImport(OpenGl)]
    private static extern int CGLSetCurrentContext(IntPtr context);

    [DllImport(OpenGl)]
    private static extern int CGLDestroyContext(IntPtr context);

    [DllImport(OpenGl)]
    private static extern void glFinish();
}
