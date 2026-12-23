using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// Issue #9559: the fonts made for one zoom level share a texture, apart from the game's fonts. It is freed when no text
/// uses any of them any more, and never while something can still draw with it.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class OversampledFontLifetimeTests : BaseTestClass
{
    private static readonly string FontPath = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf");

    private readonly MinimalGame _game;
    private readonly SystemManagers _managers;
    private readonly KernSmithFontCreator _creator;
    private readonly IInMemoryFontCreator? _savedCreator;
    private readonly Func<DateTime> _savedClock;
    private DateTime _now;
    private double _activityTime;

    public OversampledFontLifetimeTests()
    {
        _game = new MinimalGame();
        _game.RunOneFrame();
        _managers = SystemManagers.Default;
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        _savedClock = TextRuntime.OversamplingClock;
        _creator = new KernSmithFontCreator(_game.GraphicsDevice);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _creator;
        _now = DateTime.UtcNow;
        TextRuntime.OversamplingClock = () => _now;
        TextRuntime.UseFontOversampling = true;
        _managers.Renderer.Camera.Zoom = 3;
    }

    public override void Dispose()
    {
        _managers.Renderer.Camera.Zoom = 1;
        TextRuntime.OversamplingClock = _savedClock;
        TextRuntime.UseFontOversamplingFromCode = null;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        _game.Dispose();
        base.Dispose();
    }

    [Fact]
    public void ZoomedText_FontsAndShadowsShareATexture_ApartFromNormalFonts()
    {
        TextRuntime text = CreateText("Ab [FontSize=30]cd[/FontSize]");
        text.HasDropshadow = true;
        text.AddToRoot();

        Draw();

        Text renderable = GetText(text);
        InlineVariable run = renderable.InlineVariables.First(variable => variable.OversampledFont != null);
        BitmapFont runFont = (BitmapFont)run.OversampledFont!;
        Texture2D shared = _creator.AtlasPages.Single();
        renderable.MeasurementFont!.Texture.ShouldBeSameAs(shared);
        ((BitmapFont)run.Value).Texture.ShouldBeSameAs(shared);
        renderable.BitmapFont!.Texture.ShouldNotBeSameAs(shared);
        runFont.ShouldNotBeSameAs(renderable.BitmapFont);
        runFont.Texture.ShouldBeSameAs(renderable.BitmapFont.Texture, "because one texture lets both draw in one batch");
        renderable.BitmapFont.ShadowFont!.Texture.ShouldBeSameAs(renderable.BitmapFont.Texture);
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("parent removed")]
    [InlineData("screen removed")]
    [InlineData("hidden")]
    [InlineData("parent hidden")]
    public void TextNoLongerShown_FreesItsFonts_AndIsSharpOnItsFirstDrawWhenShownAgain(string how)
    {
        ContainerRuntime screen = new();
        ContainerRuntime parent = new();
        TextRuntime text = CreateText("Ab [FontSize=30]cd[/FontSize]");
        screen.AddChild(parent);
        parent.AddChild(text);
        SetShown(true);
        Draw();
        Text renderable = GetText(text);
        Texture2D texture = renderable.BitmapFont!.Texture!;
        Texture2D runTexture = ((BitmapFont)renderable.InlineVariables.First(variable => variable.OversampledFont != null).OversampledFont!).Texture!;
        float width = text.GetAbsoluteWidth();

        SetShown(false);
        Wait(seconds: 2);

        texture.IsDisposed.ShouldBeTrue();
        runTexture.IsDisposed.ShouldBeTrue();
        renderable.BitmapFont!.Texture!.IsDisposed.ShouldBeFalse();
        renderable.OversampleCompensationScale.ShouldBe(1);
        text.GetAbsoluteWidth().ShouldBe(width);

        SetShown(true);
        Draw();

        renderable.OversampleCompensationScale.ShouldBe(1 / 3f, tolerance: 0.001f);
        renderable.BitmapFont.Texture.IsDisposed.ShouldBeFalse();
        text.GetAbsoluteWidth().ShouldBe(width);

        void SetShown(bool isShown)
        {
            switch (how)
            {
                case "removed":
                    text.Parent = isShown ? parent : null;
                    screen.Parent = global::Gum.GumService.Default.Root;
                    break;
                case "parent removed":
                    screen.Parent = isShown ? global::Gum.GumService.Default.Root : null;
                    break;
                case "screen removed" when isShown:
                    screen.AddToManagers(_managers, null);
                    break;
                case "screen removed":
                    screen.RemoveFromManagers();
                    break;
                case "hidden":
                    screen.Parent = global::Gum.GumService.Default.Root;
                    text.Visible = isShown;
                    break;
                case "parent hidden":
                    screen.Parent = global::Gum.GumService.Default.Root;
                    parent.Visible = isShown;
                    break;
            }
        }
    }

    [Fact]
    public void DroppedText_FreesItsFontWithoutBeingUpdatedAgain()
    {
        WeakReference<Texture2D> texture = DrawAndDropText();
        Texture2D held = texture.TryGetTarget(out Texture2D? target) ? target : throw new InvalidOperationException();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Wait(seconds: 2);

        held.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void ScreenSwap_KeepsTheFontTheNextScreenUses()
    {
        TextRuntime first = CreateText("Abcd");
        first.AddToRoot();
        Draw();
        BitmapFont font = GetText(first).BitmapFont!;

        first.RemoveFromRoot();
        Draw();
        TextRuntime second = CreateText("Abcd");
        second.AddToRoot();
        Draw();
        Wait(seconds: 2);

        GetText(second).BitmapFont.ShouldBeSameAs(font);
        font.IsDisposed.ShouldBeFalse();
        GetText(first).BitmapFont.ShouldNotBeSameAs(font);
    }

    // Draw on demand, a paused game, or a text in a render target that is not baked again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShownTextThatIsNotDrawnForAWhile_KeepsItsFont(bool isInManualRenderTarget)
    {
        TextRuntime text = CreateText("Abcd");
        ContainerRuntime container = new() { Width = 100, Height = 40, IsRenderTarget = isInManualRenderTarget };
        if (isInManualRenderTarget)
        {
            container.RenderTargetRefreshMode = RenderTargetRefreshMode.Manual;
        }
        container.AddChild(text);
        container.AddToRoot();
        Draw();
        BitmapFont font = GetText(text).BitmapFont!;

        for (int i = 0; i < 5; i++)
        {
            Wait(seconds: 1);
            if (isInManualRenderTarget)
            {
                Draw();
            }
        }

        GetText(text).BitmapFont.ShouldBeSameAs(font);
        font.IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void FontSizeChange_FreesTheOldZoomFont()
    {
        TextRuntime text = CreateText("Abcd");
        text.AddToRoot();
        Draw();
        Texture2D old = GetText(text).BitmapFont!.Texture!;

        text.FontSize = 25;
        Draw();

        old.IsDisposed.ShouldBeTrue();
        GetText(text).BitmapFont!.Texture!.IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void Clone_DoesNotFreeTheFontItsSourceStillUses()
    {
        TextRuntime source = CreateText("Ab [FontSize=30]cd[/FontSize]");
        source.AddToRoot();
        Draw();
        Text sourceText = GetText(source);
        BitmapFont font = sourceText.BitmapFont!;

        TextRuntime clone = (TextRuntime)source.Clone();
        GetText(clone).BitmapFont.ShouldBeSameAs(sourceText.MeasurementFont, "because only the source holds the larger font");
        clone.AddToRoot();
        Draw();
        GetText(clone).BitmapFont.ShouldBeSameAs(font);
        clone.RemoveFromRoot();
        Wait(seconds: 2);

        font.IsDisposed.ShouldBeFalse();
        sourceText.BitmapFont.ShouldBeSameAs(font);
        sourceText.InlineVariables.ShouldContain(variable => variable.OversampledFont != null);
    }

    // GumBatch queues a text's letters when it is drawn, and sends them to the graphics device at End.
    [Fact]
    public void FontReplacedInsideABatch_IsFreedOnlyOnceTheBatchHasDrawn()
    {
        XnaColor[] expected = DrawBatch(changeFont: false, out _);

        XnaColor[] actual = DrawBatch(changeFont: true, out Texture2D texture);

        texture.IsDisposed.ShouldBeTrue();
        expected.Count(color => color == XnaColor.White).ShouldBeGreaterThan(50);
        actual.ShouldBe(expected);

        XnaColor[] DrawBatch(bool changeFont, out Texture2D zoomTexture)
        {
            TextRuntime text = CreateText("HHHH");
            using RenderTarget2D target = new(_game.GraphicsDevice, 300, 100);
            _game.GraphicsDevice.SetRenderTarget(target);
            _game.GraphicsDevice.Clear(XnaColor.Black);
            GumBatch batch = new(_managers);
            batch.Begin();
            batch.Draw(text);
            zoomTexture = GetText(text).BitmapFont!.Texture!;
            if (changeFont)
            {
                text.FontSize = 25;
                zoomTexture.IsDisposed.ShouldBeFalse("because the batch has not drawn the letters yet");
            }
            batch.End();
            _game.GraphicsDevice.SetRenderTarget(null);
            XnaColor[] pixels = new XnaColor[300 * 100];
            target.GetData(pixels);
            text.FontSize = 25;
            return pixels;
        }
    }

    [Fact]
    public void PageGrownInsideABatch_IsFreedOnlyOnceTheBatchHasDrawn()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime text = CreateText("H");
        GumBatch batch = new(_managers);
        batch.Begin();
        batch.Draw(text);
        Texture2D page = GetText(text).BitmapFont!.Texture!;

        text.Text = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        GetText(text).BitmapFont!.Texture.ShouldNotBeSameAs(page, "because the added letters must not fit the first page");
        page.IsDisposed.ShouldBeFalse("because the batch has not drawn the first text yet");
        batch.End();
        page.IsDisposed.ShouldBeTrue();
    }

    // The added font makes the level's texture grow, which replaces it under the first text.
    [Fact]
    public void FontAddedToALevelInUse_LeavesTheOtherTextsDrawingTheSame()
    {
        TextRuntime first = CreateText("HHHH");
        TextRuntime second = CreateText("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");
        second.FontSize = 40;
        second.Y = 1000;
        XnaColor[] expected = DrawToPixels(batch => batch.Draw(first));
        Texture2D before = GetText(first).BitmapFont!.Texture!;

        XnaColor[] queuedBeforeGrowth = DrawToPixels(batch =>
        {
            batch.Draw(first);
            batch.Draw(second);
            before.IsDisposed.ShouldBeFalse("because the batch has not drawn the first text yet");
        });
        XnaColor[] drawnAfterGrowth = DrawToPixels(batch => batch.Draw(first));

        GetText(first).BitmapFont!.Texture.ShouldNotBeSameAs(before, "because the texture must have grown");
        GetText(second).BitmapFont!.Texture.ShouldBeSameAs(GetText(first).BitmapFont!.Texture);
        before.IsDisposed.ShouldBeTrue();
        expected.Count(color => color == XnaColor.White).ShouldBeGreaterThan(50);
        queuedBeforeGrowth.ShouldBe(expected);
        drawnAfterGrowth.ShouldBe(expected);

        XnaColor[] DrawToPixels(Action<GumBatch> draw)
        {
            using RenderTarget2D target = new(_game.GraphicsDevice, 300, 100);
            _game.GraphicsDevice.SetRenderTarget(target);
            _game.GraphicsDevice.Clear(XnaColor.Black);
            GumBatch batch = new(_managers);
            batch.Begin();
            draw(batch);
            batch.End();
            _game.GraphicsDevice.SetRenderTarget(null);
            XnaColor[] pixels = new XnaColor[300 * 100];
            target.GetData(pixels);
            return pixels;
        }
    }

    [Fact]
    public void LayersAtDifferentZooms_UseDifferentTextures_FreedSeparately()
    {
        TextRuntime near = AddOnLayer(zoom: 4, out Layer nearLayer);
        TextRuntime far = AddOnLayer(zoom: 2, out Layer farLayer);
        try
        {
            Draw();
            Texture2D nearTexture = GetText(near).BitmapFont!.Texture!;
            Texture2D farTexture = GetText(far).BitmapFont!.Texture!;
            nearTexture.ShouldNotBeSameAs(farTexture);

            near.RemoveFromManagers();
            Wait(seconds: 2);

            nearTexture.IsDisposed.ShouldBeTrue();
            farTexture.IsDisposed.ShouldBeFalse();
            GetText(far).BitmapFont!.Texture.ShouldBeSameAs(farTexture);
        }
        finally
        {
            far.RemoveFromManagers();
            _managers.Renderer.RemoveLayer(nearLayer);
            _managers.Renderer.RemoveLayer(farLayer);
        }

        TextRuntime AddOnLayer(float zoom, out Layer layer)
        {
            layer = _managers.Renderer.AddLayer();
            layer.LayerCameraSettings = new LayerCameraSettings { Zoom = zoom };
            TextRuntime text = CreateText("Abcd");
            text.AddToManagers(_managers, layer);
            return text;
        }
    }

    [Fact]
    public void FullLevel_AddsAPage_AndFreesEveryPageTogether()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(_game.GraphicsDevice,
            new KernSmith.IncrementalAtlas(256, 256, KernSmith.AdditionOverflowPolicy.GrowThenNewPage));
        TextRuntime first = CreateText("ABCDEFGH");
        TextRuntime second = CreateText("ABCDEFGHIJKLMNOPQRS");
        second.FontSize = 24;
        first.AddToRoot();
        second.AddToRoot();

        Draw();

        Texture2D[] pages = GetText(first).BitmapFont!.Textures.ToArray()!;
        pages.Length.ShouldBeGreaterThan(1);
        GetText(second).BitmapFont!.Textures.ShouldBe(pages);

        first.RemoveFromRoot();
        Wait(seconds: 2);
        pages.ShouldAllBe(page => !page.IsDisposed);

        second.RemoveFromRoot();
        Wait(seconds: 2);
        pages.ShouldAllBe(page => page.IsDisposed);
    }

    [Fact]
    public void LastFontOfALevel_ReleasedInsideABatch_FreesTheTextureOnceTheBatchHasDrawn()
    {
        TextRuntime first = CreateText("Abcd");
        TextRuntime second = CreateText("Abcd");
        second.FontSize = 30;
        GumBatch batch = new(_managers);
        batch.Begin();
        batch.Draw(first);
        batch.Draw(second);
        batch.End();
        Texture2D texture = GetText(first).BitmapFont!.Texture!;

        first.FontSize = 25;
        texture.IsDisposed.ShouldBeFalse("because the second text's font is in it");

        batch.Begin();
        batch.Draw(second);
        second.FontSize = 25;
        texture.IsDisposed.ShouldBeFalse("because the batch has not drawn the second text yet");
        batch.End();
        texture.IsDisposed.ShouldBeTrue();
    }

    // Otherwise hiding and showing a text would fill the texture for as long as another text stays on its level.
    [Fact]
    public void FontMadeAgainInALevelInUse_ReusesItsGlyphs()
    {
        TextRuntime staying = CreateText("Abcd");
        TextRuntime text = CreateText("Abcd");
        text.FontSize = 30;
        staying.AddToRoot();
        text.AddToRoot();
        Draw();
        BitmapFont font = GetText(text).BitmapFont!;
        text.Visible = false;
        Wait(seconds: 2);
        font.IsDisposed.ShouldBeTrue();

        text.Visible = true;
        Draw();

        BitmapFont again = GetText(text).BitmapFont!;
        again.ShouldNotBeSameAs(font);
        again.Texture.ShouldBeSameAs(font.Texture);
        again.Characters['A'].TULeft.ShouldBe(font.Characters['A'].TULeft);
        again.Characters['A'].TVTop.ShouldBe(font.Characters['A'].TVTop);
    }

    private static Text GetText(TextRuntime text) => (Text)text.RenderableComponent!;

    private static TextRuntime CreateText(string text) => new()
    {
        Font = FontPath,
        FontSize = 20,
        Text = text,
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference<Texture2D> DrawAndDropText()
    {
        TextRuntime text = CreateText("Abcd");
        GumBatch batch = new(_managers);
        batch.Begin();
        batch.Draw(text);
        batch.End();
        return new WeakReference<Texture2D>(GetText(text).BitmapFont!.Texture!);
    }

    private void Draw() => _managers.Renderer.Draw(_managers);

    // Update runs every frame, also when a game that draws on demand has nothing to draw.
    private void Wait(double seconds)
    {
        for (double elapsed = 0; elapsed < seconds; elapsed += 0.1)
        {
            _now += TimeSpan.FromSeconds(0.1);
            _activityTime += 0.1;
            _managers.Activity(_activityTime);
        }
    }

    private sealed class MinimalGame : SharedGameLease
    {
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
