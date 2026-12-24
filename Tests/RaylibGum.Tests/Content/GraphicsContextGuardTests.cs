using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly bool _savedGrowth = TextRuntime.UseAutomaticFontGrowth;

    public override void Dispose()
    {
        TextRuntime.UseAutomaticFontGrowth = _savedGrowth;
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
            string achxPath = WriteAnimation(directory);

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

    [Fact]
    public void SameSpriteAndNineSlice_SourceFileAfterFailure_LoadOnMainThread()
    {
        string directory = Directory.CreateTempSubdirectory("GumRaylibContext").FullName;
        try
        {
            string achxPath = WriteAnimation(directory);
            SpriteRuntime sprite = new();
            SpriteRuntime animatedSprite = new();
            NineSliceRuntime nineSlice = new();
            NineSliceRuntime animatedNineSlice = new();

            FailOnThreadThenRun(() => sprite.SourceFileName = PngPath);
            FailOnThreadThenRun(() => animatedSprite.SourceFileName = achxPath);
            LoaderManager.Self.CacheTextures = false;
            LoaderManager.Self.CacheTextures = true;
            FailOnThreadThenRun(() => nineSlice.SourceFileName = PngPath);
            FailOnThreadThenRun(() => animatedNineSlice.SourceFileName = achxPath);

            sprite.Texture!.Value.Id.ShouldBeGreaterThan(0u);
            animatedSprite.AnimationChains!.Single().Single().Texture!.Value.Id.ShouldBeGreaterThan(0u);
            nineSlice.Texture!.Value.Id.ShouldBeGreaterThan(0u);
            Gum.Renderables.NineSlice animated = (Gum.Renderables.NineSlice)animatedNineSlice.RenderableComponent!;
            animated.AnimationChains!.Single().Single().Texture!.Value.Id.ShouldBeGreaterThan(0u);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Font")]
    [InlineData("FontSize")]
    [InlineData("CustomFontFile")]
    public void SameText_FontPropertyAfterFailure_LoadsOnMainThread(string property)
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = property switch
        {
            "Font" => new TextRuntime { FontSize = 33 },
            "FontSize" => new TextRuntime { FontSize = 31, Font = TtfPath },
            _ => new TextRuntime { FontSize = 33, UseCustomFont = true },
        };

        FailOnThreadThenRun(() =>
        {
            switch (property)
            {
                case "Font": text.Font = TtfPath; break;
                case "FontSize": text.FontSize = 33; break;
                default: text.CustomFontFile = TtfPath; break;
            }
        });

        RenderableOf(text).Font.BaseSize.ShouldBe(33);
    }

    // The font exists already, made by another text, and lacks the character this text shows.
    [Fact]
    public void SameText_FontSizeWhoseGrowthFailed_GrowsOnMainThread()
    {
        TextRuntime text = MakeGrowingText(DimensionUnitType.Absolute);
        text.Text = Dash;
        TextRuntime other = new() { FontSize = 36, Font = TtfPath, Text = "a" };

        FailOnThreadThenRun(() => text.FontSize = 36);

        ShouldShow(text, Dash);
        RenderableOf(text).Font.BaseSize.ShouldBe(36);
    }

    [Theory]
    [InlineData(Dash, DimensionUnitType.Absolute)]
    [InlineData(Dash, DimensionUnitType.RelativeToChildren)]
    [InlineData("[Color=Red]" + Dash + "[/Color]", DimensionUnitType.Absolute)]
    [InlineData("[Color=Red]" + Dash + "[/Color]", DimensionUnitType.RelativeToChildren)]
    public void SameText_GrowthAfterFailure_GrowsOnMainThread(string value, DimensionUnitType widthUnits)
    {
        TextRuntime text = MakeGrowingText(widthUnits);

        FailOnThreadThenRun(() => text.Text = value);

        ShouldShow(text, Dash);
    }

    [Fact]
    public void SameText_PlainAfterTaggedFailure_GrowsOnMainThread()
    {
        TextRuntime text = MakeGrowingText(DimensionUnitType.Absolute);
        RunOnThread(() => text.Text = "[Color=Red]" + Dash + "[/Color]").ShouldBeOfType<MissingGraphicsContextException>();

        text.Text = Dash;

        ShouldShow(text, Dash);
    }

    // Every setter that wraps skips a value it already has, so each has to notice the wrap that failed.
    [Theory]
    [InlineData(nameof(Gum.Renderables.Text.RawText))]
    [InlineData(nameof(Gum.Renderables.Text.Width))]
    [InlineData(nameof(Gum.Renderables.Text.Height))]
    [InlineData(nameof(Gum.Renderables.Text.FontScale))]
    [InlineData(nameof(Gum.Renderables.Text.LineHeightMultiplier))]
    public void SameRenderable_SetterAfterFailedWrap_WrapsAgain(string property)
    {
        Gum.Renderables.Text text = new() { RawText = "a", TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine };
        text.Height = 500;
        bool isFailing = true;
        int wraps = 0;
        text.OnGlyphGrowthCheck = () =>
        {
            if (isFailing)
            {
                throw new MissingGraphicsContextException("test");
            }
            wraps++;
        };

        Should.Throw<MissingGraphicsContextException>(() => Set(text, property));
        isFailing = false;
        Set(text, property);
        Set(text, property);

        wraps.ShouldBe(1, "the retry wraps once and the next equal value does not");
    }

    [Fact]
    public void SameText_BbCodeFontRunAfterFailure_LoadsOnMainThread()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = new() { FontSize = 31, Font = TtfPath };

        FailOnThreadThenRun(() => text.Text = "a [FontSize=37]b[/FontSize]");

        ShouldHaveFontRun(text, 37);
    }

    [Fact]
    public void SameText_IsBbCodeEnabledAfterFailure_LoadsTheRunOnMainThread()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = new() { FontSize = 31, Font = TtfPath, IsBbCodeEnabled = false };
        text.Text = "a [FontSize=38]b[/FontSize]";

        FailOnThreadThenRun(() => text.IsBbCodeEnabled = true);

        RenderableOf(text).RawText.ShouldBe("a b");
        ShouldHaveFontRun(text, 38);
    }

    // A suspended text loads its font when it resumes or is laid out, and that load has to stay due.
    [Theory]
    [InlineData("ResumeLayout")]
    [InlineData("ResumeLayoutRecursive")]
    [InlineData("UpdateLayout")]
    public void SameText_DeferredFontAfterFailure_LoadsOnMainThread(string trigger)
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime text = new() { FontSize = 31 };
        bool isGlobal = trigger == "UpdateLayout";
        if (isGlobal)
        {
            GraphicalUiElement.IsAllLayoutSuspended = true;
        }
        else
        {
            text.SuspendLayout();
        }
        text.Font = TtfPath;
        text.FontSize = 39;
        if (isGlobal)
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }

        FailOnThreadThenRun(() =>
        {
            if (isGlobal)
            {
                text.UpdateLayout();
            }
            else
            {
                text.ResumeLayout(recursive: trigger == "ResumeLayoutRecursive");
            }
        });

        RenderableOf(text).Font.BaseSize.ShouldBe(39);
        text.IsFontDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task LoadAfterAwait_WithoutUseSingleThreadedAsync_Throws_AndWithIt_Loads()
    {
        SynchronizationContext? saved = SynchronizationContext.Current;
        Task without;
        Task with;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            without = LoadAfterAwait();

            Gum.GumService service = Gum.GumService.Default.UseSingleThreadedAsync();
            SynchronizationContext.SetSynchronizationContext(service.SynchronizationContext);
            with = LoadAfterAwait();
            DateTime end = DateTime.UtcNow.AddSeconds(10);
            while ((!with.IsCompleted || !without.IsCompleted) && DateTime.UtcNow < end)
            {
                service.Update(0);
                Thread.Sleep(5);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(saved);
        }

        with.IsCompleted.ShouldBeTrue();
        without.IsCompleted.ShouldBeTrue();
        await with;
        await Should.ThrowAsync<MissingGraphicsContextException>(without);
    }

    private static async Task LoadAfterAwait()
    {
        await Task.Delay(30);
        LoaderManager.Self.LoadContent<Texture2D>(PngPath).Id.ShouldBeGreaterThan(0u);
    }

    [Fact]
    public unsafe void LoadContent_ThreadWithSharedContextOnWindows_Loads()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The shared context is created with WGL, which only Windows has.");

        IntPtr mainContext = wglGetCurrentContext();
        IntPtr mainDc = wglGetCurrentDC();
        mainContext.ShouldNotBe(IntPtr.Zero);

        // Never shown: a window without WS_VISIBLE, only there because WGL needs a device context.
        IntPtr window = CreateWindowExW(0, "STATIC", "shared", 0, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        window.ShouldNotBe(IntPtr.Zero);
        IntPtr dc = GetDC(window);
        IntPtr sharedContext = IntPtr.Zero;
        try
        {
            const int descriptorSize = 40;
            byte* descriptor = stackalloc byte[descriptorSize];
            int format = GetPixelFormat(mainDc);
            DescribePixelFormat(mainDc, format, descriptorSize, descriptor).ShouldNotBe(0);
            SetPixelFormat(dc, format, descriptor).ShouldBeTrue();

            IntPtr createAddress = wglGetProcAddress("wglCreateContextAttribsARB");
            createAddress.ShouldNotBe(IntPtr.Zero);
            delegate* unmanaged<IntPtr, IntPtr, int*, IntPtr> createContext =
                (delegate* unmanaged<IntPtr, IntPtr, int*, IntPtr>)createAddress;
            // Major version 3, minor version 3, core profile, as raylib asks for.
            int* attributes = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 };
            sharedContext = createContext(dc, mainContext, attributes);
            sharedContext.ShouldNotBe(IntPtr.Zero);

            Texture2D texture = default;
            Font font = default;
            Exception? exception = RunOnThread(() =>
            {
                GraphicsContextGuard.HasCurrentContext().ShouldBe(false);
                wglMakeCurrent(dc, sharedContext).ShouldBeTrue();
                try
                {
                    GraphicsContextGuard.HasCurrentContext().ShouldBe(true);
                    texture = LoaderManager.Self.LoadContent<Texture2D>(PngPath);
                    font = LoaderManager.Self.LoadContent<Font>(TtfPath);
                    glFinishWindows();
                }
                finally
                {
                    wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                }
                GraphicsContextGuard.HasCurrentContext().ShouldBe(false);
            });

            exception.ShouldBeNull();
            font.Texture.Id.ShouldBeGreaterThan(0u);
            texture.Id.ShouldBeGreaterThan(0u);
            HasVisiblePixel(texture).ShouldBeTrue("the main thread must see the pixels the loading thread uploaded");
        }
        finally
        {
            if (sharedContext != IntPtr.Zero)
            {
                wglDeleteContext(sharedContext);
            }
            ReleaseDC(window, dc);
            DestroyWindow(window);
        }
    }

    // U+2014 is in the font file and outside the default ranges.
    private const string Dash = "\u2014";

    private static TextRuntime MakeGrowingText(DimensionUnitType widthUnits)
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        return new TextRuntime { FontSize = 34, Font = TtfPath, WidthUnits = widthUnits, Width = 200, Text = "a" };
    }

    private static void Set(Gum.Renderables.Text text, string property)
    {
        switch (property)
        {
            case nameof(text.RawText): text.RawText = "b"; break;
            case nameof(text.Width): text.Width = 123; break;
            case nameof(text.Height): text.Height = 456; break;
            case nameof(text.FontScale): text.FontScale = 2; break;
            case nameof(text.LineHeightMultiplier): text.LineHeightMultiplier = 2; break;
            default: throw new ArgumentException(property);
        }
    }

    private static Gum.Renderables.Text RenderableOf(TextRuntime text) => (Gum.Renderables.Text)text.RenderableComponent!;

    private static void ShouldShow(TextRuntime text, string expected)
    {
        RenderableOf(text).WrappedText.ShouldBe(new[] { expected });
        RenderableOf(text).Font.HasCharacter(expected[0]).ShouldBeTrue();
    }

    private static void ShouldHaveFontRun(TextRuntime text, int size)
    {
        RenderableOf(text).InlineVariables.Select(variable => variable.Value).OfType<Font>()
            .ShouldContain(font => font.BaseSize == size && font.Texture.Id > 0);
    }

    // The same change on the same object, first where it has to fail and then where it has to work.
    private static void FailOnThreadThenRun(Action change)
    {
        RunOnThread(change).ShouldBeOfType<MissingGraphicsContextException>();
        change();
    }

    private static string WriteAnimation(string directory)
    {
        File.Copy(PngPath, Path.Combine(directory, "frame.png"));
        string achxPath = Path.Combine(directory, "a.achx");
        File.WriteAllText(achxPath,
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><AnimationChainArraySave><FileRelativeTextures>true</FileRelativeTextures>" +
            "<CoordinateType>UV</CoordinateType><AnimationChain><Name>Walk</Name><Frame><TextureName>frame.png</TextureName>" +
            "<FrameLength>0.1</FrameLength><RightCoordinate>1</RightCoordinate><BottomCoordinate>1</BottomCoordinate></Frame>" +
            "</AnimationChain></AnimationChainArraySave>");
        return achxPath;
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

    [DllImport("opengl32")]
    private static extern IntPtr wglGetCurrentContext();

    [DllImport("opengl32")]
    private static extern IntPtr wglGetCurrentDC();

    [DllImport("opengl32", CharSet = CharSet.Ansi)]
    private static extern IntPtr wglGetProcAddress(string name);

    [DllImport("opengl32")]
    private static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);

    [DllImport("opengl32")]
    private static extern bool wglDeleteContext(IntPtr context);

    [DllImport("opengl32", EntryPoint = "glFinish")]
    private static extern void glFinishWindows();

    [DllImport("gdi32")]
    private static extern int GetPixelFormat(IntPtr dc);

    [DllImport("gdi32")]
    private static extern unsafe int DescribePixelFormat(IntPtr dc, int format, uint size, byte* descriptor);

    [DllImport("gdi32")]
    private static extern unsafe bool SetPixelFormat(IntPtr dc, int format, byte* descriptor);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(int exStyle, string className, string name, int style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("user32")]
    private static extern bool DestroyWindow(IntPtr window);
}
