using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using KernSmith.Gum;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace RaylibGum.Tests.Runtimes;

// Issue #4330: Raylib parity for #4317/#4309 (MonoGame font oversampling). TextRuntime.RegenerateOversampledFont
// re-rasterizes a Raylib_cs.Font at a multiple of FontSize for crisper text under camera zoom, gated behind the
// global TextRuntime.UseFontOversampling toggle and requiring an IRaylibFontCreator (KernSmith). Uses the real
// KernSmithRaylibFontCreator (not a synthetic fake) so a pass here is strong evidence the visible demo works too --
// hand-crafting a fake Raylib_cs.Font (native Recs/Glyphs pointer arrays) is impractical from managed test code.
public class TextRuntimeFontOversamplingTests : BaseTestClass
{
    // Issue #4330 (manual-test finding, MonoGame side -- same bug mirrored here since Raylib's
    // TextRuntime constructor follows the identical pattern): the automatic per-frame trigger never
    // engaged in a real running game. Root cause: the constructor assigns the backing field directly
    // (_containedText = textRenderable) instead of going through the ContainedText PROPERTY, whose
    // lazy-init getter was the only place OnPreRender ever got wired. Every existing test called
    // RegenerateOversampledFont/UpdateAutomaticFontOversampling directly, never exercising the real
    // OnPreRender path, which is how this survived unnoticed on both platforms.
    [Fact]
    public void Constructor_WiresOnPreRenderForAutomaticOversampling_WithoutAnyExplicitOversamplingCall()
    {
        TextRuntime textRuntime = new();

        var text = (Text)textRuntime.RenderableComponent;

        text.OnPreRender.ShouldNotBeNull(
            "because the automatic per-frame oversampling trigger must be wired by construction, " +
            "not only as a side effect of manually calling RegenerateOversampledFont/UpdateAutomaticFontOversampling");
    }

    [Fact]
    public void RegenerateOversampledFont_WhenEnabledWithCreator_RegeneratesAtOversampledSizeAndLeavesFontScaleUntouched()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;

            bool result = textRuntime.RegenerateOversampledFont(2.5f);

            result.ShouldBeTrue();
            var text = (Text)textRuntime.RenderableComponent;
            text.Font.BaseSize.ShouldBe(50);
            text.FontScale.ShouldBe(1f, "because oversampling must compensate through the internal-only " +
                "OversampleCompensationScale, not by overwriting the public FontScale (issue #4317)");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #9215: the oversampled font must bake the project's ranges, as the native font does, or a
    // character outside the default ranges draws as '?' once zoom triggers oversampling.
    [Fact]
    public void RegenerateOversampledFont_WithProjectFontRanges_BakesTheProjectRanges()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        GumProjectSave? savedProject = Gum.Managers.ObjectFinder.Self.GumProjectSave;
        try
        {
            GumProjectSave project = new GumProjectSave();
            project.FontRanges = "32-126";
            project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Arial", Ranges = "32-126,256-383" });
            Gum.Managers.ObjectFinder.Self.GumProjectSave = project;

            var creator = new CapturingRaylibFontCreator(new KernSmithRaylibFontCreator());
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            creator.Captured.Clear();

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            BmfcSave oversampled = creator.Captured.ShouldHaveSingleItem();
            oversampled.FontSize.ShouldBe(50f);
            oversampled.Ranges.ShouldBe("32-126,256-383");
            oversampled.RangesAreFontSpecific.ShouldBeTrue();
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
            Gum.Managers.ObjectFinder.Self.GumProjectSave = savedProject;
        }
    }

    // Records every BmfcSave it is asked to bake, then delegates to the real creator.
    private sealed class CapturingRaylibFontCreator : IRaylibFontCreator
    {
        private readonly IRaylibFontCreator _inner;

        public CapturingRaylibFontCreator(IRaylibFontCreator inner)
        {
            _inner = inner;
        }

        public List<BmfcSave> Captured { get; } = new();

        public Raylib_cs.Font? TryCreateFont(BmfcSave bmfcSave)
        {
            Captured.Add(bmfcSave);
            return _inner.TryCreateFont(bmfcSave);
        }
    }

    [Fact]
    public void RegenerateOversampledFont_WhenOversamplingDisabled_DoesNotRegenerateFont()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = false;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            var text = (Text)textRuntime.RenderableComponent;
            int originalBaseSize = text.Font.BaseSize;

            bool result = textRuntime.RegenerateOversampledFont(2.5f);

            result.ShouldBeFalse();
            text.Font.BaseSize.ShouldBe(originalBaseSize);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void RegenerateOversampledFont_WhenNoInMemoryFontCreatorRegistered_DoesNotRegenerateFont()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;

            bool result = textRuntime.RegenerateOversampledFont(2.5f);

            result.ShouldBeFalse();
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #9195: the raster has no floor at FontSize. Text drawn below design size (zoom 0.625 is a
    // 720x1280 design in a 450x800 window) rasterizes at its real pixel size and draws 1:1, instead of
    // building at full FontSize and letting the camera shrink ragged glyphs. Reverses the floor of #6828.
    [Fact]
    public void UpdateAutomaticFontOversampling_WhenZoomBelowOne_RasterizesBelowFontSize()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 32;

            bool result = textRuntime.UpdateAutomaticFontOversampling(0.625f);

            result.ShouldBeTrue();
            var text = (Text)textRuntime.RenderableComponent;
            text.Font.BaseSize.ShouldBe(20);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4330 (manual-test finding): UpdateAutomaticFontOversampling early-returned when
    // UseFontOversampling was false, but never undid an ALREADY-oversampled font -- the checkbox on
    // the Zoom demo screen appeared to do nothing when unchecked. The flag is meant to be a live
    // on/off toggle, not a one-way ratchet.
    [Fact]
    public void UpdateAutomaticFontOversampling_WhenDisabledAfterOversamplingWasActive_RevertsToNativeFont()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.UpdateAutomaticFontOversampling(2.5f).ShouldBeTrue(); // raster = 50px
            var text = (Text)textRuntime.RenderableComponent;
            text.Font.BaseSize.ShouldBe(50);

            // Flag turned off, but the effective zoom (from the still-zoomed camera) is unchanged --
            // exactly what happens in a real game the frame after unchecking the box.
            TextRuntime.UseFontOversampling = false;
            textRuntime.UpdateAutomaticFontOversampling(2.5f);

            text.Font.BaseSize.ShouldBe(20,
                "because disabling oversampling must revert to the native font, not leave the last-oversampled raster stuck in place");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_WhenRasterPixelDeltaBelowOne_DoesNotRegenerateAgain()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        try
        {
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            TextRuntime.OversamplingClock = () => now;
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.UpdateAutomaticFontOversampling(2.5f).ShouldBeTrue(); // raster = 50px

            // 20 * 2.52 = 50.4 -- less than 1px away from the 50px already rasterized. The zoom settles
            // first, since nothing is rebuilt while it is still changing.
            textRuntime.UpdateAutomaticFontOversampling(2.52f);
            now += TimeSpan.FromSeconds(1);
            bool result = textRuntime.UpdateAutomaticFontOversampling(2.52f);

            result.ShouldBeFalse("because a settled zoom must not re-rasterize for imperceptible deltas");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
            TextRuntime.OversamplingClock = savedClock;
        }
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_WhenRasterPixelDeltaAtLeastOne_RegeneratesAgain()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        try
        {
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            TextRuntime.OversamplingClock = () => now;
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.UpdateAutomaticFontOversampling(2.5f).ShouldBeTrue(); // raster = 50px

            // 20 * 3.0 = 60 -- 10px past the 50px already rasterized. Rebuilt once the zoom settles.
            textRuntime.UpdateAutomaticFontOversampling(3.0f).ShouldBeFalse("because the zoom is still changing");
            now += TimeSpan.FromSeconds(1);
            bool result = textRuntime.UpdateAutomaticFontOversampling(3.0f);

            result.ShouldBeTrue();
            var text = (Text)textRuntime.RenderableComponent;
            text.Font.BaseSize.ShouldBe(60);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
            TextRuntime.OversamplingClock = savedClock;
        }
    }

    // Issue #9195 reverses #6816 / #6828: the raster is FontSize * zoom, and FontScale is left out.
    // FontSize decides how big glyphs are rasterized; FontScale is a cheap multiplier on top, so it
    // magnifies the atlas instead of rebuilding it. The drawn scale times the zoom (screen pixels per
    // atlas pixel) comes out at exactly FontScale.
    [Theory]
    [InlineData(1.5f, 2f, 40)]
    [InlineData(0.5f, 4f, 80)]
    public void UpdateAutomaticFontOversampling_IgnoresFontScale_RasterizesAtFontSizeTimesZoom(
        float fontScale, float zoom, int expectedRasterSize)
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.FontScale = fontScale;

            textRuntime.UpdateAutomaticFontOversampling(zoom).ShouldBeTrue();

            Text text = (Text)textRuntime.RenderableComponent!;
            text.Font.BaseSize.ShouldBe(expectedRasterSize);
            (text.FontScale * text.OversampleCompensationScale * zoom).ShouldBe(fontScale, tolerance: 0.0001f);
            text.FontScale.ShouldBe(fontScale);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #9195: animating FontScale must never rebuild the font. When FontScale was part of the raster
    // (#6816 / #6828), a scale-in popup regenerated almost every frame; FRB2's IGB4 sample on KNI web
    // stalled 15-20 ms per frame. Set FontSize to the animation's end size and animate FontScale.
    [Fact]
    public void UpdateAutomaticFontOversampling_WhenFontScaleAnimates_NeverRegenerates()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.FontScale = 0.1f;
            textRuntime.UpdateAutomaticFontOversampling(2f).ShouldBeTrue(); // raster = 40px, from the zoom only

            for (float fontScale = 0.1f; fontScale <= 1.5f; fontScale += 0.05f)
            {
                textRuntime.FontScale = fontScale;
                textRuntime.UpdateAutomaticFontOversampling(2f).ShouldBeFalse();
            }

            Text text = (Text)textRuntime.RenderableComponent!;
            text.Font.BaseSize.ShouldBe(40);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // The compensation scale changes the wrap, so it may only change when the zoom settles, never per frame.
    [Fact]
    public void UpdateAutomaticFontOversampling_WhileZoomingAndOnceSettled_DoesNotWrapPerFrame()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        try
        {
            DateTime now = DateTime.UtcNow;
            TextRuntime.OversamplingClock = () => now;
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            TextRuntime textRuntime = new() { Font = "Arial", FontSize = 20, Width = 100, WidthUnits = DimensionUnitType.Absolute, Text = "one two three four five six" };
            textRuntime.UpdateAutomaticFontOversampling(1f);
            Text text = (Text)textRuntime.RenderableComponent;
            int wrapCount = 0;
            Action? growthCheck = text.OnGlyphGrowthCheck;
            text.OnGlyphGrowthCheck = () => { wrapCount++; growthCheck?.Invoke(); };

            for (int frame = 1; frame <= 30; frame++)
            {
                now += TimeSpan.FromMilliseconds(16);
                textRuntime.UpdateAutomaticFontOversampling(1f + frame * .05f);
            }
            wrapCount.ShouldBe(0, "the zoom is still changing");

            now += TimeSpan.FromSeconds(5);
            textRuntime.UpdateAutomaticFontOversampling(2.5f).ShouldBeTrue();
            int wrapCountWhenSettled = wrapCount;
            wrapCountWhenSettled.ShouldBeGreaterThan(0);

            for (int frame = 0; frame < 30; frame++)
            {
                now += TimeSpan.FromMilliseconds(16);
                textRuntime.UpdateAutomaticFontOversampling(2.5f);
            }
            wrapCount.ShouldBe(wrapCountWhenSettled, "nothing changes once the zoom has settled");
        }
        finally
        {
            TextRuntime.OversamplingClock = savedClock;
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void FontSize_WhenChangedAfterOversampling_ResetsCompensationSoDrawnWidthMatchesNewNativeSize()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.Text = "AB";
            textRuntime.RegenerateOversampledFont(2.5f);

            // A plain FontSize change (not going through RegenerateOversampledFont) re-resolves the
            // font at its normal, un-oversampled size -- the OLD compensation ratio must not linger
            // and shrink/grow the new font incorrectly (issue #4317/#4330).
            textRuntime.FontSize = 30;

            var text = (Text)textRuntime.RenderableComponent;
            text.Font.BaseSize.ShouldBe(30, "because the plain FontSize setter re-resolves at native size, not the stale oversampled raster");
            text.WrappedTextWidth.ShouldBeGreaterThan(0);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void GetEffectiveZoom_WhenLayerOverridesZoom_UsesLayerZoomInsteadOfCamera()
    {
        var camera = new Camera { Zoom = 3f };
        var layer = new RenderingLibrary.Graphics.Layer { LayerCameraSettings = new RenderingLibrary.Graphics.LayerCameraSettings { Zoom = 5f } };

        TextRuntime.GetEffectiveZoom(layer, camera).ShouldBe(5f);
    }

    // Issue #4309's real fix, ported: reproduces a continuous pinch-zoom sequence against the REAL
    // KernSmith rasterizer (not a synthetic fake with hand-picked linear metrics) and asserts the
    // RelativeToChildren box's measured width never drifts from its native (zoom=1) measurement --
    // proving Text.MeasurementFont pinning actually holds up against real, non-linearly-hinted glyphs.
    [Fact]
    public void RegenerateOversampledFont_RealFont_ContinuousZoomSequence_MeasuredWidthDoesNotDriftFromNative()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 12;
            textRuntime.Text = "Stack Ag 12pt";

            var text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.WrappedTextWidth;
            float nativeHeight = text.WrappedTextHeight;

            List<string> failures = new();
            foreach (float zoom in BuildContinuousZoomSequence())
            {
                // Mirrors the real per-frame render hook (Text.OnPreRender / PreRender), not a
                // hand-picked direct call to RegenerateOversampledFont.
                textRuntime.UpdateAutomaticFontOversampling(zoom);

                float width = text.WrappedTextWidth;
                float height = text.WrappedTextHeight;
                if (System.MathF.Abs(width - nativeWidth) > 0.01f || System.MathF.Abs(height - nativeHeight) > 0.01f)
                {
                    failures.Add($"zoom={zoom:0.000}: W={width} (expected {nativeWidth}), H={height} (expected {nativeHeight})");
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

    // Issue #4365: ResolveRunFont (Runtimes/RaylibGum/Renderables/Text.cs) resolves an inline BBCode
    // run's draw size from the LIVE Font.BaseSize, which IS the oversampled raster once
    // RegenerateOversampledFont has swapped it in -- so a run with no [FontScale]/[FontSize] tag (any
    // OTHER tag, e.g. [Color], still routes through ResolveRunFont's default branch) must compose
    // OversampleCompensationScale the same way EffectiveFontScale/DrawPlainLine already do for plain
    // text, or its reported/drawn size balloons with the oversample raster ratio instead of staying
    // pinned to the native size.
    [Fact]
    public void RegenerateOversampledFont_BbCodeColorOnlyRun_WidthDoesNotDriftFromNative()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 12;
            textRuntime.Text = "[Color=Red]Stack[/Color] Ag 12pt";

            var text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.WrappedTextWidth;
            nativeWidth.ShouldBeGreaterThan(0);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            text.WrappedTextWidth.ShouldBe(nativeWidth, 0.5f,
                "because a Color-only inline run has no explicit scale and must report the same width " +
                "regardless of the raster the live Font happens to be oversampled to");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Companion to the Color-only case above: an explicit [FontScale=2] tag is an ABSOLUTE per-run
    // scale (ResolveRunFont's "case nameof(FontScale)" branch), not a Text-level FontScale, so it must
    // independently compose OversampleCompensationScale too.
    [Fact]
    public void RegenerateOversampledFont_BbCodeFontScaleTagRun_WidthDoesNotDriftFromNative()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 12;
            textRuntime.Text = "small [FontScale=2]BIG[/FontScale]";

            var text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.WrappedTextWidth;
            nativeWidth.ShouldBeGreaterThan(0);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            // Tolerance wider than the Color-only case: OversampleCompensationScale is derived from the
            // BASE (unscaled) text's measured width ratio (TextRuntime.RegenerateOversampledFont), which
            // is only an approximation of the [FontScale=2] run's own -- differently, non-linearly
            // hinted -- raster at 2x the base size (the same "not exact multiples" gap the
            // Text.MeasurementFont doc comment calls out for the plain-text path).
            text.WrappedTextWidth.ShouldBe(nativeWidth, 3f,
                "because an inline [FontScale=2] run's size is relative to the native FontSize and must " +
                "not also balloon with the oversample raster ratio");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4365 (manual-test finding): LineHeightInPixels is derived from the LIVE Font's raw baked
    // metrics (GetLineHeightAndDescender(_font, ...)), which balloon right along with the raster once
    // RegenerateOversampledFont swaps in the oversampled Font -- but the actual glyph DRAW size is
    // compensated back down (EffectiveFontScale). Left uncompensated, per-line vertical advance grows
    // with the oversample ratio while glyph size stays put, so multi-line text visibly spreads apart
    // under oversampling. Reaches the same code Render()'s plain (no-BBCode) per-line advance uses:
    // GetLineTopOffsets() computes a lineHeightFactor of exactly 1 for every line of a Text with zero
    // InlineVariables (GetLineLayoutScale's InlineVariables.Count == 0 branch), which is mathematically
    // identical to Render()'s "i * LineHeightInPixels * LineHeightMultiplier" path for a plain Text.
    [Fact]
    public void RegenerateOversampledFont_PlainMultiLineText_LineSpacingDoesNotDriftFromNative()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 12;
            textRuntime.Text = "Line one\nLine two\nLine three";

            var text = (Text)textRuntime.RenderableComponent;
            IReadOnlyList<float> nativeOffsets = text.GetLineTopOffsets();
            nativeOffsets.Count.ShouldBe(3);
            nativeOffsets[1].ShouldBeGreaterThan(0);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            IReadOnlyList<float> oversampledOffsets = text.GetLineTopOffsets();
            oversampledOffsets[1].ShouldBe(nativeOffsets[1], 0.5f,
                "because per-line vertical spacing must stay pinned to the native line height, not " +
                "balloon with the oversample raster ratio");
            oversampledOffsets[2].ShouldBe(nativeOffsets[2], 0.5f);
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4365 (manual-test finding): word-wrap for a line carrying inline BBCode runs
    // (MeasureString(string,int) -> MeasureStyledLine -> ResolveRunFont) measured against
    // the LIVE Font, so a word straddling the wrap width could land on a different line once
    // RegenerateOversampledFont swapped in the oversampled (differently, non-linearly hinted) raster --
    // wrapping visibly changed depending on whether oversampling was on. Plain lines don't have this
    // problem: MeasureString(string) already measures against the STABLE EffectiveMeasurementFont.
    [Fact]
    public void RegenerateOversampledFont_BbCodeText_WrappingDoesNotChangeFromNative()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.WidthUnits = DimensionUnitType.Absolute;
            textRuntime.Width = 150;
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 24;
            textRuntime.Text = "Plain run [Color=Yellow]Color run[/Color] [FontScale=2]2x run[/FontScale] more text to wrap";

            var text = (Text)textRuntime.RenderableComponent;
            List<string> nativeLines = new List<string>(text.WrappedText);
            nativeLines.Count.ShouldBeGreaterThan(1);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            List<string> oversampledLines = new List<string>(text.WrappedText);
            oversampledLines.ShouldBe(nativeLines,
                "because word-wrap for BBCode-styled runs must stay pinned to the stable native " +
                "measurement, not drift once the live Font is swapped to the oversampled raster");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4365 (manual-test finding): MeasureString(word, idx) for a word covered by an inline BBCode
    // run measured against the LIVE Font (ResolveRunFont's baseFont), which is a DIFFERENT, non-linearly
    // hinted raster once RegenerateOversampledFont swaps it in -- so the same word measures a few pixels
    // differently before/after oversampling even with compensation composed correctly, which is enough
    // to flip a word across a wrap boundary. Plain lines don't have this problem: MeasureString(string)
    // already measures against the STABLE EffectiveMeasurementFont, never the live one.
    [Fact]
    public void MeasureString_BbCodeWord_DoesNotDriftFromNative_WhenOversamplingActive()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 24;
            textRuntime.Text = "[Color=Yellow]Colored word here[/Color]";

            var text = (Text)textRuntime.RenderableComponent;
            float nativeWidth = text.MeasureString("Colored word here", 0);
            nativeWidth.ShouldBeGreaterThan(0);

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();

            text.MeasureString("Colored word here", 0).ShouldBe(nativeWidth,
                "because wrap-time measurement of a BBCode-styled word must stay pinned to the stable " +
                "native measurement, not drift once the live Font is swapped to the oversampled raster");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Issue #4364: RegenerateOversampledFont never disposed the font it was replacing on every
    // re-rasterize during a continuous zoom gesture. Raylib_cs.Font wraps a live GPU-resident atlas
    // texture (see IRaylibFontCreator/KernSmithRaylibFontCreator), and this path bypasses the shared
    // FontCache-keyed cache entirely -- generating a brand new one directly via TryCreateFont -- so
    // nothing else ever unloaded the superseded font.
    [Fact]
    public void RegenerateOversampledFont_WhenReplacingAPreviouslyOversampledFont_UnloadsTheSupersededFont()
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();

            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;
            textRuntime.Text = "AB";

            textRuntime.RegenerateOversampledFont(2.5f).ShouldBeTrue();
            var text = (Text)textRuntime.RenderableComponent;
            uint firstOversampledTextureId = text.Font.Texture.Id;
            // Every KernSmith-generated font is registered in RaylibFontMetricsRegistry (ContentLoader.
            // BuildFontFromFntText) and removed only when its owning ManagedFont is disposed -- the same
            // signal ContentLoaderTests uses to prove a font was actually unloaded.
            RaylibFontMetricsRegistry.IsRegistered(firstOversampledTextureId).ShouldBeTrue(
                "sanity check that the first oversampled font was actually created and registered");

            // Mirrors a continuous zoom gesture re-rasterizing again at a different size.
            textRuntime.RegenerateOversampledFont(3.0f).ShouldBeTrue();

            RaylibFontMetricsRegistry.IsRegistered(firstOversampledTextureId).ShouldBeFalse(
                "because the superseded oversampled font isn't cached or referenced anywhere else, so it " +
                "must be unloaded (via ManagedFont) when replaced or its GPU atlas texture leaks (issue #4364)");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private static IEnumerable<float> BuildContinuousZoomSequence()
    {
        List<float> zooms = new();
        for (float z = 1f; z <= 4f; z += 0.3f)
        {
            zooms.Add(z);
        }
        for (float z = 4f; z >= 1f; z -= 0.5f)
        {
            zooms.Add(z);
        }
        return zooms;
    }
}
