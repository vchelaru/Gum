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

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// Issue #9559: each zoom level has its own font texture, so all texts at a settled zoom must use fonts of one level.
/// Neighboring texts in different levels would each cost a draw call.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class OversampledFontDrawCallTests : BaseTestClass
{
    private static readonly string FontPath = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf");

    private readonly MinimalGame _game;
    private readonly SystemManagers _managers;
    private readonly KernSmithFontCreator _creator;
    private readonly IInMemoryFontCreator? _savedCreator;
    private readonly Func<DateTime> _savedClock;
    private readonly ContainerRuntime _page;
    private DateTime _now;
    private double _activityTime;

    public OversampledFontDrawCallTests()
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
        _page = new ContainerRuntime { Width = 800, Height = 480 };
        _page.AddToRoot();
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

    [Theory]
    // 24 at 1x is the same size as 12 at 2x, and 18 at 2x as 12 at 3x.
    [InlineData(new[] { 12, 18, 24, 40 }, new[] { 1f, 2f, 1f })]
    [InlineData(new[] { 12, 18 }, new[] { 2f, 3f })]
    // Only the larger sizes change by a pixel.
    [InlineData(new[] { 14, 17, 23, 41 }, new[] { 2f, 2.05f })]
    [InlineData(new[] { 14, 60 }, new[] { 1f, 1.02f })]
    [InlineData(new[] { 14, 60 }, new[] { 1.02f, 1f })]
    // No size changes by a pixel, so a new text joins the level the others keep.
    [InlineData(new[] { 14, 17, 23, 41 }, new[] { 2f, 2.01f })]
    public void MixedSizes_DrawInOneCall_AlsoWithTextsAddedLater(int[] sizes, float[] zooms)
    {
        for (int i = 0; i < 40; i++)
        {
            _page.AddChild(CreateText(sizes[i % sizes.Length], i));
        }

        foreach (float zoom in zooms)
        {
            SettleAt(zoom);
            CountDrawCalls().ShouldBe(1, $"at zoom {zoom}");
        }

        for (int i = 0; i < 40; i += 3)
        {
            _page.Children![i].Parent = null;
            _page.Children.Insert(i, CreateText(sizes[i % sizes.Length], i));
        }
        SettleAt(zooms.Last());
        CountDrawCalls().ShouldBe(1, "with new texts");
    }

    [Fact]
    public void BackAtZoomOne_EveryTextUsesItsNormalFont()
    {
        TextRuntime text = CreateText(20, 0);
        text.Text = "Ab [FontSize=30]cd[/FontSize]";
        _page.AddChild(text);
        SettleAt(1);
        Text renderable = (Text)text.RenderableComponent!;
        BitmapFont normal = renderable.BitmapFont!;
        float width = text.GetAbsoluteWidth();
        SettleAt(2);
        Texture2D zoomTexture = renderable.BitmapFont!.Texture!;
        zoomTexture.ShouldNotBeSameAs(normal.Texture);

        SettleAt(1);

        renderable.BitmapFont.ShouldBeSameAs(normal);
        renderable.OversampleCompensationScale.ShouldBe(1);
        renderable.InlineVariables.ShouldAllBe(variable => variable.OversampledFont == null);
        text.GetAbsoluteWidth().ShouldBe(width);
        zoomTexture.IsDisposed.ShouldBeTrue();
    }

    // The text after the closing tag draws with the text's zoom font even though the run has none.
    [Fact]
    public void BackAtZoomOne_WithARunThatGotNoZoomFont_NoRunKeepsAFreedFont()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new CachingCreator(_creator, missingSize: 60);
        TextRuntime text = CreateText(20, 0);
        text.Text = "Ab [FontSize=30]cd[/FontSize] ef";
        _page.AddChild(text);
        SettleAt(2);
        Text renderable = (Text)text.RenderableComponent!;
        renderable.InlineVariables.ShouldContain(variable => variable.OversampledFont == renderable.BitmapFont);

        SettleAt(1);

        renderable.InlineVariables.ShouldAllBe(variable => variable.OversampledFont == null);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomZoomWalk_DrawsInOneCallAfterEverySettle(int seed)
    {
        Random random = new(seed);
        int[] sizes = { 12, 14, 17, 18, 24, 30, 36, 41 };
        for (int i = 0; i < 30; i++)
        {
            _page.AddChild(CreateText(sizes[random.Next(sizes.Length)], i));
        }
        float zoom = 1;
        List<string> steps = new();
        for (int step = 0; step < 40; step++)
        {
            zoom = random.Next(4) switch
            {
                0 => 1 + random.Next(9) * 0.25f,
                1 => 1,
                _ => System.Math.Clamp(zoom + (random.NextSingle() - 0.5f) * 0.12f, 0.5f, 3f),
            };
            // Mid-zoom changes make fonts at a zoom that is not the one it settles at.
            _managers.Renderer.Camera.Zoom = zoom * 1.01f;
            int index = random.Next(_page.Children!.Count);
            TextRuntime text = (TextRuntime)_page.Children[index];
            switch (random.Next(4))
            {
                case 0:
                    text.FontSize = sizes[random.Next(sizes.Length)];
                    break;
                case 1:
                    text.Visible = !text.Visible;
                    break;
                case 2:
                    text.Parent = null;
                    _page.Children.Insert(index, CreateText(sizes[random.Next(sizes.Length)], index));
                    break;
            }
            _managers.Renderer.Draw(_managers);
            Wait(random.Next(2) == 0 ? 0.1 : 1.5);
            SettleAt(zoom);
            steps.Add($"{zoom}: {CountDrawCalls()}");
        }

        steps.ShouldAllBe(step => step.EndsWith(": 1"));
    }

    [Fact]
    public void CreatorThatReturnsAFreedFontAgain_LeavesTheTextOnItsNormalFont_AndIsReported()
    {
        List<string> errors = new();
        Action<string> handler = errors.Add;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += handler;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new CachingCreator(_creator);
            TextRuntime text = CreateText(20, 0);
            _page.AddChild(text);
            SettleAt(2);
            Text renderable = (Text)text.RenderableComponent!;
            renderable.OversampleCompensationScale.ShouldBe(0.5f);
            text.Visible = false;
            Wait(2);

            text.Visible = true;
            SettleAt(2);

            renderable.BitmapFont!.Texture!.IsDisposed.ShouldBeFalse();
            renderable.OversampleCompensationScale.ShouldBe(1);
            errors.ShouldHaveSingleItem().ShouldContain("must return a new font each time");
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= handler;
        }
    }

    // The same cached font is one text's font for the zoom and the other's normal font.
    [Fact]
    public void CreatorThatReturnsATextsNormalFontForAZoom_KeepsItWhenTheZoomEnds()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new CachingCreator(_creator);
        TextRuntime large = CreateText(40, 0);
        TextRuntime small = CreateText(20, 1);
        _page.AddChild(large);
        _page.AddChild(small);
        SettleAt(2);

        SettleAt(1);

        ((Text)large.RenderableComponent!).BitmapFont!.IsDisposed.ShouldBeFalse();
    }

    private static TextRuntime CreateText(int size, int index) => new()
    {
        Font = FontPath,
        FontSize = size,
        Text = "Score 123",
        X = index % 10 * 15,
        Y = index / 10 * 10,
    };

    private int CountDrawCalls()
    {
        long start = _game.GraphicsDevice.Metrics.DrawCount;
        _managers.Renderer.Draw(_managers);
        return (int)(_game.GraphicsDevice.Metrics.DrawCount - start);
    }

    private void SettleAt(float zoom)
    {
        _managers.Renderer.Camera.Zoom = zoom;
        _managers.Renderer.Draw(_managers);
        Wait(0.3);
        // The first draw can move a text to the exact zoom after others were already prepared; they follow on the second.
        _managers.Renderer.Draw(_managers);
        _managers.Renderer.Draw(_managers);
    }

    private void Wait(double seconds)
    {
        for (double elapsed = 0; elapsed < seconds; elapsed += 0.1)
        {
            _now += TimeSpan.FromSeconds(0.1);
            _activityTime += 0.1;
            _managers.Activity(_activityTime);
        }
    }

    private sealed class CachingCreator : IInMemoryFontCreator
    {
        private readonly KernSmithFontCreator _inner;
        private readonly Dictionary<string, BitmapFont?> _fonts = new();

        private readonly float? _missingSize;

        public CachingCreator(KernSmithFontCreator inner, float? missingSize = null)
        {
            _inner = inner;
            _missingSize = missingSize;
        }

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            if (bmfcSave.FontSize == _missingSize)
            {
                return null;
            }
            if (!_fonts.TryGetValue(bmfcSave.FontCacheFileName, out BitmapFont? font))
            {
                font = _inner.TryCreateFont(bmfcSave);
                _fonts.Add(bmfcSave.FontCacheFileName, font);
            }
            return font;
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
