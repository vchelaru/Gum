using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// Issue #4309 end-to-end: reproduces the manual-test demo's exact scenario (a RelativeToChildren
/// TextRuntime, real KernSmith rasterization, real .ttf file, continuous scroll-wheel-style zooming)
/// headlessly, through the real IInMemoryFontCreator.TryCreateFont path -- not a synthetic fake --
/// so a pass here is strong evidence the visible demo is fixed too.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class TextRuntimeFontOversamplingRealFontTests : BaseTestClass
{
    private static readonly string TestFontPath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SkiaGum.Tests", "Assets", "Fonts", "TestFont.ttf"));

    private static readonly string LogPath = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "gum-4309-zoom-sequence-log.txt");

    [Fact]
    public void RegenerateOversampledFont_RealFont_ContinuousZoomSequence_MeasuredSizeNeverDriftsFromNative()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;

            TextRuntime adjusted = new();
            adjusted.UseCustomFont = true;
            adjusted.CustomFontFile = TestFontPath;
            adjusted.FontSize = 12;
            adjusted.WidthUnits = DimensionUnitType.RelativeToChildren;
            adjusted.HeightUnits = DimensionUnitType.RelativeToChildren;
            adjusted.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(adjusted);

            TextRuntime control = new();
            control.UseCustomFont = true;
            control.CustomFontFile = TestFontPath;
            control.FontSize = 12;
            control.WidthUnits = DimensionUnitType.RelativeToChildren;
            control.HeightUnits = DimensionUnitType.RelativeToChildren;
            control.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(control);

            Text adjustedText = (Text)adjusted.RenderableComponent;
            Text controlText = (Text)control.RenderableComponent;

            float nativeWidth = adjustedText.WrappedTextWidth;
            float nativeHeight = adjustedText.WrappedTextHeight;

            StringBuilder log = new();
            log.AppendLine($"native (zoom=1, before any RegenerateOversampledFont call): W={nativeWidth} H={nativeHeight}");
            log.AppendLine($"control's native measurement matches adjusted's: {controlText.WrappedTextWidth == nativeWidth}");

            List<string> failures = new();

            foreach (float zoom in BuildContinuousZoomSequence())
            {
                // The real per-frame render hook (issue #4317), not a direct RegenerateOversampledFont call.
                UpdateAtSettledZoom(adjusted, zoom);

                float width = adjustedText.WrappedTextWidth;
                float height = adjustedText.WrappedTextHeight;
                log.AppendLine($"zoom={zoom:0.000}: adjusted W={width} H={height}  |  control W={controlText.WrappedTextWidth} H={controlText.WrappedTextHeight}");

                if (System.MathF.Abs(width - nativeWidth) > 0.01f || System.MathF.Abs(height - nativeHeight) > 0.01f)
                {
                    failures.Add($"zoom={zoom:0.000}: adjusted W={width} (expected {nativeWidth}), H={height} (expected {nativeHeight})");
                }

                // The control (never oversampled) must ALSO always match its own native measurement --
                // proves the fix doesn't leak into/corrupt instances that never actually zoom.
                if (controlText.WrappedTextWidth != nativeWidth || controlText.WrappedTextHeight != nativeHeight)
                {
                    failures.Add($"zoom={zoom:0.000}: control drifted to W={controlText.WrappedTextWidth} H={controlText.WrappedTextHeight}");
                }
            }

            File.WriteAllText(LogPath, log.ToString());

            failures.ShouldBeEmpty(
                $"measured size drifted from the native {nativeWidth}x{nativeHeight} -- see {LogPath} for the full zoom trace:\n" +
                string.Join("\n", failures));
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4349: same continuous-zoom sweep as above, but against a plain system-installed font
    // family (no BmfcSave.FontFile) rather than an explicit .ttf -- the common case for a game that
    // just sets Font = "Arial".
    [Fact]
    public void RegenerateOversampledFont_SystemFontFamily_ContinuousZoomSequence_MeasuredSizeNeverDriftsFromNative()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 12;
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(textRuntime);

            Text text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.WrappedTextWidth;
            float nativeHeight = text.WrappedTextHeight;
            BitmapFont nativeFont = text.BitmapFont;

            // Guards a false pass: if KernSmith couldn't resolve "Arial" the display font would never
            // be swapped, and measurement would trivially never drift.
            textRuntime.RegenerateOversampledFont(4f).ShouldBeTrue();
            text.BitmapFont.ShouldNotBeSameAs(nativeFont);

            List<string> failures = new();

            foreach (float zoom in BuildContinuousZoomSequence())
            {
                UpdateAtSettledZoom(textRuntime, zoom);

                if (System.MathF.Abs(text.WrappedTextWidth - nativeWidth) > 0.01f ||
                    System.MathF.Abs(text.WrappedTextHeight - nativeHeight) > 0.01f)
                {
                    failures.Add($"zoom={zoom:0.000}: W={text.WrappedTextWidth} (expected {nativeWidth}), " +
                        $"H={text.WrappedTextHeight} (expected {nativeHeight})");
                }
            }

            failures.ShouldBeEmpty($"measured size drifted from the native {nativeWidth}x{nativeHeight}:\n" +
                string.Join("\n", failures));
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void RegenerateOversampledFont_RealFont_FontScale2AtNonRoundZoom_DrawsAtExactlyTheInverseRatio()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;

            TextRuntime textRuntime = new();
            textRuntime.UseCustomFont = true;
            textRuntime.CustomFontFile = TestFontPath;
            textRuntime.FontSize = 12;
            textRuntime.FontScale = 2f;
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(textRuntime);

            Text text = (Text)textRuntime.RenderableComponent;
            float pinnedWidth = text.WrappedTextWidth;

            textRuntime.UpdateAutomaticFontOversampling(2.93f);

            // Issues #6814 and #9195: the raster is FontSize * zoom with FontScale left out, so the atlas
            // draws at exactly FontScale/zoom: each atlas pixel covers FontScale screen pixels, never a fraction more.
            ((IText)text).FontScale.ShouldBe(2f / 2.93f, tolerance: 0.00001f);
            text.WrappedTextWidth.ShouldBe(pinnedWidth, tolerance: 0.01f,
                "because the layout box stays measured by the pinned native font");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void RegenerateOversampledFont_RealFont_UseFontOversamplingEnabledAfterFontResolved_NoOrderingLandmine()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            // Flag OFF while the font first resolves -- reproduces the exact ordering that broke the
            // demo (UseFontOversampling set AFTER BuildStackRow already ran FontSize/CustomFontFile).
            TextRuntime.UseFontOversampling = false;

            TextRuntime textRuntime = new();
            textRuntime.UseCustomFont = true;
            textRuntime.CustomFontFile = TestFontPath;
            textRuntime.FontSize = 12;
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(textRuntime);

            Text text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.WrappedTextWidth;
            float nativeHeight = text.WrappedTextHeight;

            TextRuntime.UseFontOversampling = true;
            bool result = textRuntime.RegenerateOversampledFont(1.127f);

            result.ShouldBeTrue();
            text.WrappedTextWidth.ShouldBe(nativeWidth, tolerance: 0.01f);
            text.WrappedTextHeight.ShouldBe(nativeHeight, tolerance: 0.01f);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4364: RegenerateOversampledFont never disposed the font it was replacing on every
    // re-rasterize during a continuous zoom gesture. BitmapFont is IDisposable and wraps a real,
    // GPU-backed Texture2D -- nothing else disposes the KernSmith-generated font once it's superseded.
    // Uses the real GraphicsDevice/Texture2D (not the RenderingLibrary-level fake) so a pass here is
    // strong evidence the real leak is fixed, not just the disposal-flag plumbing.
    [Fact]
    public void RegenerateOversampledFont_WhenReplacingAPreviouslyOversampledFont_DisposesTheSupersededFontsTexture()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;

            TextRuntime textRuntime = new();
            textRuntime.UseCustomFont = true;
            textRuntime.CustomFontFile = TestFontPath;
            textRuntime.FontSize = 12;
            textRuntime.Text = "Stack Ag 12pt";
            game.GumService.Root.Children.Add(textRuntime);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();
            Text text = (Text)textRuntime.RenderableComponent;
            Texture2D firstOversampledTexture = text.BitmapFont.Texture!;
            firstOversampledTexture.IsDisposed.ShouldBeFalse();

            // Mirrors a continuous zoom gesture re-rasterizing again at a different size.
            textRuntime.RegenerateOversampledFont(3.5f).ShouldBeTrue();

            firstOversampledTexture.IsDisposed.ShouldBeTrue(
                "because the superseded oversampled font isn't shared or cached anywhere else, so its " +
                "real GPU texture must be disposed when replaced or it leaks (issue #4364)");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #6814: texts with identical requests share one oversampled font (#6810), so moving one text
    // to another size must not dispose the font the other text still draws. The last text to leave
    // disposes it, keeping #4364's leak fix.
    [Fact]
    public void RegenerateOversampledFont_SharedFont_IsDisposedOnlyWhenTheLastTextLeavesIt()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;
            TextRuntime first = CreateTestFontText(game);
            TextRuntime second = CreateTestFontText(game);
            first.RegenerateOversampledFont(2.5f).ShouldBeTrue();
            second.RegenerateOversampledFont(2.5f).ShouldBeTrue();
            BitmapFont sharedFont = ((Text)second.RenderableComponent).BitmapFont!;

            first.RegenerateOversampledFont(3.5f).ShouldBeTrue();

            sharedFont.IsDisposed.ShouldBeFalse("because the second text still draws the shared font");

            second.RegenerateOversampledFont(3.5f).ShouldBeTrue();

            sharedFont.IsDisposed.ShouldBeTrue("because no text uses the font any more");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #9402: a text with no managers (created in code, drawn only through GumBatch) oversamples at
    // the zoom of the renderer drawing it, the same as text under Root.
    [Fact]
    public void GumBatchDraw_TextWithoutManagers_OversamplesAtTheDrawingRenderersZoom()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        Camera camera = game.GumService.SystemManagers.Renderer.Camera;
        float savedZoom = camera.Zoom;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;
            TextRuntime textRuntime = new();
            textRuntime.UseCustomFont = true;
            textRuntime.CustomFontFile = TestFontPath;
            textRuntime.FontSize = 12;
            textRuntime.Text = "Stack Ag 12pt";
            textRuntime.EffectiveManagers.ShouldBeNull();
            camera.Zoom = 2.5f;

            GumBatch batch = new(game.GumService.SystemManagers);
            batch.Begin();
            batch.Draw(textRuntime);
            batch.End();

            textRuntime.RenderableComponent.ShouldBeOfType<Text>().OversampleCompensationScale.ShouldBe(12f / 30f);
        }
        finally
        {
            camera.Zoom = savedZoom;
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private static TextRuntime CreateTestFontText(MinimalGame game)
    {
        TextRuntime textRuntime = new();
        textRuntime.UseCustomFont = true;
        textRuntime.CustomFontFile = TestFontPath;
        textRuntime.FontSize = 12;
        textRuntime.Text = "Stack Ag 12pt";
        game.GumService.Root.Children.Add(textRuntime);
        return textRuntime;
    }

    // Automatic oversampling rebuilds only once the zoom holds still, so each step is held past the
    // settle delay to rebuild at every zoom in the sequence.
    private static void UpdateAtSettledZoom(TextRuntime textRuntime, float zoom)
    {
        System.Func<System.DateTime> savedClock = TextRuntime.OversamplingClock;
        try
        {
            System.DateTime now = System.DateTime.UtcNow;
            TextRuntime.OversamplingClock = () => now;
            textRuntime.UpdateAutomaticFontOversampling(zoom);
            now += System.TimeSpan.FromSeconds(1);
            textRuntime.UpdateAutomaticFontOversampling(zoom);
        }
        finally
        {
            TextRuntime.OversamplingClock = savedClock;
        }
    }

    private static IEnumerable<float> BuildContinuousZoomSequence()
    {
        List<float> zooms = new();
        for (float z = 1f; z <= 8f; z += 0.037f)
        {
            zooms.Add(z);
        }
        for (float z = 8f; z >= 1f; z -= 0.061f)
        {
            zooms.Add(z);
        }
        return zooms;
    }

    /// <summary>
    /// Minimal Game host providing a live GraphicsDevice and an initialized GumService (real
    /// TextRuntimes need SystemManagers.Default wired up for the full font-property-resolution
    /// cascade -- KernSmithFontCreatorTests.cs's plain KernSmithFontCreator.TryCreateFont calls don't
    /// go through that cascade, so they don't need this). Uses a fresh GumService instance, not the
    /// static Default, since that singleton can only be initialized once per process.
    /// </summary>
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
