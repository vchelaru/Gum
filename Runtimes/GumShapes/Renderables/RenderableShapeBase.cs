﻿using Apos.Shapes;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Color = Microsoft.Xna.Framework.Color;

namespace Gum.Renderables;

// Issue #2768 two-slot model: the role contracts (IFilledCircleRenderable,
// IStrokedCircleRenderable, IFilledRectangleRenderable, IStrokedRectangleRenderable) are
// implemented on the concrete shape classes (Circle, RoundedRectangle) directly, not the
// shared base. The base no longer participates in any renderable-registry contract — only
// the concrete shape classes do.
public abstract class RenderableShapeBase : RenderableBase, Gum.GueDeriving.IBlendedRenderable, global::RenderingLibrary.Graphics.IStencilRenderable, Gum.GueDeriving.IPreRenderOwnedRenderable,
    global::RenderingLibrary.Graphics.IRedrawFingerprintRenderable, Gum.GueDeriving.IShapeValues
{
    protected ShapeRenderer ShapeRenderer => ShapeRenderer.Self;


    // this is the default in Skia renderables so use that here:
    public Color Color { get; set; } = Color.Red;

    /// <summary>
    /// When <c>true</c> (the default) the shape's edge is rendered with 1 px of anti-aliasing.
    /// When <c>false</c> the AA radius is dropped to 0 and the edge rasterizes crisply — useful
    /// for retro / pixel-art themes (Win95 dotted focus rect, hairlines, marching ants) where
    /// AA bloom widens a nominal 1 px stroke and erodes 1 px dash/gap patterns. Mirrored on the
    /// runtime as <c>AposShapeRuntime.IsAntialiased</c>; the runtime pushes its value here in
    /// PreRender each frame.
    /// </summary>
    public bool IsAntialiased { get; set; } = true;

    /// <summary>
    /// Fraction (0 to 1) of the stroke color's alpha that is drawn. The runtime pushes a value below 1
    /// in PreRender for a stroke thinner than the 1 px anti-aliasing hairline, so the hairline has the
    /// authored width as coverage, as Skia's fractional stroke does (issue #7350). Applied to the stroke
    /// color only (<see cref="GetStrokePaint"/>, <c>Line</c>), never to the fill or a shadow pass.
    /// </summary>
    public float StrokeAlphaScale { get; set; } = 1f;

    /// <summary>A color with its alpha multiplied by the alpha its Container ancestors pass down (<see cref="ContainerAlpha"/>).</summary>
    protected static Color ApplyContainerAlpha(Color color) =>
        ContainerAlpha.Current >= 1f ? color : new Color(color.R, color.G, color.B, (byte)ContainerAlpha.Apply(color.A));

    /// <summary>The color with its alpha multiplied by <see cref="StrokeAlphaScale"/> and the Container ancestors' alpha.</summary>
    protected Color ScaleStrokeAlpha(Color color) => ApplyContainerAlpha(ScaleStrokeAlphaOnly(color));

    // StrokeAlphaScale alone: GetGradient already applied the Container alpha to gradient stops.
    private Color ScaleStrokeAlphaOnly(Color color)
    {
        return StrokeAlphaScale >= 1f
            ? color
            : new Color(color.R, color.G, color.B, (byte)Math.Round(color.A * Math.Max(0f, StrokeAlphaScale)));
    }

    /// <summary>The gradient with both stop colors' alpha multiplied by <see cref="StrokeAlphaScale"/>.</summary>
    protected Gradient ScaleStrokeAlpha(Gradient gradient)
    {
        gradient.AC = ScaleStrokeAlphaOnly(gradient.AC);
        gradient.BC = ScaleStrokeAlphaOnly(gradient.BC);
        return gradient;
    }
    public int Alpha
    {
        get => Color.A;
        set
        {
            this.Color = new Color(this.Color.R, this.Color.G, this.Color.B, (byte)value);
        }
    }

    public int Blue
    {
        get => Color.B;
        set
        {
            this.Color = new Color(this.Color.R, this.Color.G, (byte)value, this.Color.A);
        }
    }

    public int Green
    {
        get => Color.G;
        set
        {
            this.Color = new Color(this.Color.R, (byte)value, this.Color.B, this.Color.A);
        }
    }

    public int Red
    {
        get => Color.R;
        set
        {
            this.Color = new Color((byte)value, this.Color.G, this.Color.B, this.Color.A);
        }
    }

    #region Blend

    /// <summary>
    /// Issue #2937 — the blend mode used when this shape is drawn. Mirrors the Blend variable
    /// surfaced on plain Circle/Rectangle (PR #2933) and the other shape runtimes. Default
    /// <see cref="Gum.RenderingLibrary.Blend.Normal"/> preserves Apos.Shapes' historical
    /// AlphaBlend rendering — see <see cref="GetEffectiveXnaBlendState"/>. The blend is NOT part
    /// of <see cref="BatchKey"/> (that names the rendering tech, not internal state); instead the
    /// shared <see cref="ShapeRenderer"/> re-opens the ShapeBatch with this blend when a shape
    /// draws with one different from the batch's current blend — see <c>ShapeRenderer.EnsureBlend</c>.
    /// </summary>
    public Gum.RenderingLibrary.Blend Blend { get; set; } = Gum.RenderingLibrary.Blend.Normal;

    /// <summary>
    /// Resolves <see cref="Blend"/> to the XNA <see cref="Microsoft.Xna.Framework.Graphics.BlendState"/>
    /// handed to Apos.Shapes' <c>ShapeBatch.Begin</c> in <see cref="StartBatch"/>. Returns
    /// <c>null</c> for <see cref="Gum.RenderingLibrary.Blend.Normal"/> so <c>Begin</c> keeps its
    /// own <c>AlphaBlend</c> default — the blend every Apos shape has rendered with since before
    /// this property existed — leaving existing content visually unchanged. Only an explicitly
    /// non-Normal blend (Additive, etc.) overrides it.
    /// </summary>
    public Microsoft.Xna.Framework.Graphics.BlendState? GetEffectiveXnaBlendState() =>
        GetEffectiveXnaBlendState(isBakingRenderTarget: false);

    /// <summary>
    /// Same as <see cref="GetEffectiveXnaBlendState()"/>, but resolves the blend for a render-target
    /// bake when <paramref name="isBakingRenderTarget"/> is true (#5672). Internal use: called by
    /// <see cref="ShapeRenderer"/>. A separate overload (not an optional parameter) keeps the
    /// parameterless signature binary compatible (#5679).
    /// </summary>
    public Microsoft.Xna.Framework.Graphics.BlendState? GetEffectiveXnaBlendState(bool isBakingRenderTarget)
    {
        if (Blend == Gum.RenderingLibrary.Blend.Normal)
        {
            return null;
        }

        // Apos.Shapes writes premultiplied color (Normal keeps its AlphaBlend default), so Subtract takes
        // the premultiplied variant; the straight one would weight the color by alpha twice (#8263).
        Gum.BlendState gumBlendState = Gum.RenderingLibrary.BlendExtensions.ToBlendState(Blend,
            isUsingPremultipliedAlpha: Blend == Gum.RenderingLibrary.Blend.Subtract);

        // #5671/#5673/#5682 — the alpha-only blends must keep the premultiplied baked texture
        // consistent. Sprites get this swap in Renderer.AdjustRenderStates; shapes resolve their
        // own blend here, so they apply the same swap. Only these blends are routed: others keep
        // their existing shape behavior.
        if (isBakingRenderTarget
            && (Blend == Gum.RenderingLibrary.Blend.SubtractAlpha
                || Blend == Gum.RenderingLibrary.Blend.ReplaceAlpha
                || Blend == Gum.RenderingLibrary.Blend.MinAlpha))
        {
            gumBlendState = global::RenderingLibrary.Graphics.Renderer.AdjustBlendStateForRenderTargetBake(
                gumBlendState, isBakingRenderTarget: true);
        }

        return gumBlendState.ToXNA();
    }

    #endregion

    #region Gradient

    private bool _useGradient;
    public bool UseGradient
    {
        get => _useGradient;
        set
        {
            _useGradient = value;
        }
    }

    private GradientType _gradientType;
    public GradientType GradientType
    {
        get => _gradientType;
        set
        {
            _gradientType = value;
        }
    }

    private int _alpha1 = 255;
    public int Alpha1
    {
        get => _alpha1;
        set
        {
            _alpha1 = value;
        }
    }
    private int _red1;
    public int Red1
    {
        get => _red1; set
        {
            _red1 = value;
        }
    }
    private int _green1;
    public int Green1
    {
        get => _green1;
        set
        {
            _green1 = value;
        }
    }
    private int _blue1;
    public int Blue1
    {
        get => _blue1;
        set
        {
            _blue1 = value;
        }
    }

    private int _alpha2 = 255;
    public int Alpha2
    {
        get => _alpha2;
        set
        {
            _alpha2 = value;
        }
    }
    private int _red2;
    public int Red2
    {
        get => _red2;
        set
        {
            _red2 = value;
        }
    }
    private int _green2;
    public int Green2
    {
        get => _green2;
        set
        {
            _green2 = value;
        }
    }
    private int _blue2;
    public int Blue2
    {
        get => _blue2;
        set
        {
            _blue2 = value;
        }
    }

    private float _gradientX1;
    public float GradientX1
    {
        get => _gradientX1;
        set
        {
            _gradientX1 = value;
        }
    }
    private GeneralUnitType _gradientX1Units;
    public GeneralUnitType GradientX1Units
    {
        get => _gradientX1Units;
        set
        {
            _gradientX1Units = value;
        }
    }
    private float _gradientY1;
    public float GradientY1
    {
        get => _gradientY1;
        set
        {
            _gradientY1 = value;
        }
    }
    private GeneralUnitType _gradientY1Units;
    public GeneralUnitType GradientY1Units
    {
        get => _gradientY1Units;
        set
        {
            _gradientY1Units = value;
        }
    }

    private float _gradientX2;
    public float GradientX2
    {
        get => _gradientX2;
        set
        {
            _gradientX2 = value;
        }
    }

    private GeneralUnitType _gradientX2Units;
    public GeneralUnitType GradientX2Units
    {
        get => _gradientX2Units;
        set
        {
            _gradientX2Units = value;
        }
    }

    private float _gradientY2;
    public float GradientY2
    {
        get => _gradientY2;
        set
        {
            _gradientY2 = value;
        }
    }
    private GeneralUnitType _gradientY2Units;
    public GeneralUnitType GradientY2Units
    {
        get => _gradientY2Units;
        set
        {
            _gradientY2Units = value;
        }
    }


    private float _gradientInnerRadius;
    public float GradientInnerRadius
    {
        get => _gradientInnerRadius;
        set
        {
            _gradientInnerRadius = value;
        }
    }
    private DimensionUnitType _gradientInnerRadiusUnits;
    public DimensionUnitType GradientInnerRadiusUnits
    {
        get => _gradientInnerRadiusUnits;
        set
        {
            _gradientInnerRadiusUnits = value;
        }
    }

    private float _gradientOuterRadius;
    public float GradientOuterRadius
    {
        get => _gradientOuterRadius;
        set
        {
            _gradientOuterRadius = value;
        }
    }
    private DimensionUnitType _gradientOuterRadiusUnits;
    public DimensionUnitType GradientOuterRadiusUnits
    {
        get => _gradientOuterRadiusUnits;
        set
        {
            _gradientOuterRadiusUnits = value;
        }
    }

    #endregion

    #region Dropshadow

    Color _dropshadowColor;

    public Color DropshadowColor
    {
        get => _dropshadowColor;
        set
        {
            _dropshadowColor = value;
        }
    }

    /// <summary>
    /// Issue #2851 — the dropshadow color actually emitted by <see cref="Circle"/> and
    /// <see cref="RoundedRectangle"/>, with its alpha multiplied by the body's
    /// <see cref="Color"/> alpha. Matches SkiaGum (and therefore the Gum tool/viewport),
    /// where the shadow is an image filter on the same paint that draws the body, so reducing
    /// the shape's alpha fades the shadow with it. Without this scaling, an Apos.Shapes
    /// shape fading to transparent would leave an opaque shadow ghost behind.
    /// </summary>
    public Color EffectiveDropshadowColor =>
        new Color(
            _dropshadowColor.R,
            _dropshadowColor.G,
            _dropshadowColor.B,
            (byte)ContainerAlpha.Apply(_dropshadowColor.A * Color.A / 255));

    public int DropshadowAlpha
    {
        get => DropshadowColor.A;
        set
        {
            this.DropshadowColor = new Color(this.DropshadowColor.R, this.DropshadowColor.G, this.DropshadowColor.B, (byte)value);
        }
    }

    public int DropshadowBlue
    {
        get => DropshadowColor.B;
        set
        {
            this.DropshadowColor = new Color(this.DropshadowColor.R, this.DropshadowColor.G, (byte)value, this.DropshadowColor.A);
        }
    }

    public int DropshadowGreen
    {
        get => DropshadowColor.G;
        set
        {
            this.DropshadowColor = new Color(this.DropshadowColor.R, (byte)value, this.DropshadowColor.B, this.DropshadowColor.A);
        }
    }

    public int DropshadowRed
    {
        get => DropshadowColor.R;
        set
        {
            this.DropshadowColor = new Color((byte)value, this.DropshadowColor.G, this.DropshadowColor.B, this.DropshadowColor.A);
        }
    }

    private bool _hasDropshadow;

    public bool HasDropshadow
    {
        get => _hasDropshadow;
        set
        {
            _hasDropshadow = value;
        }
    }

    private float _dropshadowOffsetX;

    public float DropshadowOffsetX
    {
        get => _dropshadowOffsetX;
        set
        {
            _dropshadowOffsetX = value;
        }
    }

    private float _dropshadowOffsetY;

    public float DropshadowOffsetY
    {
        get => _dropshadowOffsetY;
        set
        {
            _dropshadowOffsetY = value;
        }
    }

    private float _dropshadowBlurX;

    /// <summary>
    /// Horizontal blur radius of the dropshadow, in pixels: how far the shadow visibly extends,
    /// not the Gaussian sigma. 0 is a hard edge.
    /// </summary>
    /// <remarks>Apos approximates the visible falloff using the shape primitive's
    /// <c>antiAliasSize</c> parameter — no true Gaussian, but the user-set value still
    /// represents how many pixels the shadow visibly extends.</remarks>
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set
        {
            // Issue #2977 — blur is a radius; a negative value is meaningless and used to make
            // the shadow vanish (a negative aaSize, which Apos.Shapes won't draw). Clamp here so
            // negative blur behaves identically to 0 for every consumer (Circle fill/stroke,
            // RoundedRectangle, Arc, gradient offsets).
            _dropshadowBlurX = System.Math.Max(0f, value);
        }
    }

    private float _dropshadowBlurY;

    /// <inheritdoc cref="DropshadowBlurX"/>
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set
        {
            _dropshadowBlurY = System.Math.Max(0f, value);
        }
    }

    #endregion

    bool _isFilled = true;
    public bool IsFilled
    {
        get => _isFilled;
        set
        {
            _isFilled = value;
        }
    }

    float _strokeWidth = 2;
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            _strokeWidth = value;
        }
    }

    float _strokeDashLength;
    /// <summary>
    /// Length of each dash segment in pixels when using a dashed stroke.
    /// A value of 0 (the default) produces a solid stroke.
    /// </summary>
    public float StrokeDashLength
    {
        get => _strokeDashLength;
        set
        {
            _strokeDashLength = value;
        }
    }

    float _strokeGapLength;
    /// <summary>
    /// Length of each gap between dashes in pixels when using a dashed stroke.
    /// Ignored when <see cref="StrokeDashLength"/> is 0.
    /// </summary>
    public float StrokeGapLength
    {
        get => _strokeGapLength;
        set
        {
            _strokeGapLength = value;
        }
    }

    /// <summary>
    /// Whether this shape's current configuration would produce any visible pixels. Filled
    /// shapes always render (even with alpha-zero color — the layout is the source of truth,
    /// not visibility). Stroke-only shapes (<see cref="IsFilled"/> == <c>false</c>) need a
    /// positive <see cref="StrokeWidth"/>; with stroke width = 0 the Apos.Shapes shader would
    /// still paint a one-pixel AA fringe in the stroke color, producing a hairline ring the
    /// user thought they had disabled. <see cref="Circle.Render"/>,
    /// <see cref="RoundedRectangle.Render"/>, and <see cref="Arc.Render"/> early-return on
    /// <c>!HasVisibleOutput</c> so neither the body nor the shadow draws in that case.
    /// </summary>
    public bool HasVisibleOutput => IsFilled || StrokeWidth > 0;

    /// <summary>
    /// True when a fill-or-stroke shape draws no pixels: nothing to fill or stroke, a hidden paired
    /// stroke, or a fully transparent color under the normal blend with no gradient and no shadow
    /// (a CircleRuntime with IsFilled false keeps a transparent fill slot). An alpha-only blend
    /// changes pixels even when transparent, so it never counts.
    /// </summary>
    protected bool DrawsNoPixels =>
        !HasVisibleOutput
        || IsHiddenPairedStroke
        || (Color.A == 0 && Blend == Gum.RenderingLibrary.Blend.Normal && !ShouldPaintGradient(null) && !HasDropshadow);

    /// <summary>
    /// How far past the layout box the body draws. A rectangle, circle or arc is inset to its box,
    /// so only a pixel of anti-aliasing reaches past it.
    /// </summary>
    protected virtual float DrawnOutsetPastBox => 1;

    /// <summary>
    /// The layout box grown by <see cref="DrawnOutsetPastBox"/>, joined with the drop shadow: the
    /// box moved by the shadow offset and grown by the blur, which reaches that far past the edge.
    /// </summary>
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        this.GetLocalLayoutBounds(out float boxLeft, out float boxTop, out float boxRight, out float boxBottom);
        float outset = DrawnOutsetPastBox;
        left = boxLeft - outset;
        top = boxTop - outset;
        right = boxRight + outset;
        bottom = boxBottom + outset;

        if (HasDropshadow)
        {
            float shadowOutset = outset + System.Math.Max(System.Math.Abs(DropshadowBlurX), System.Math.Abs(DropshadowBlurY));
            left = System.Math.Min(left, boxLeft + DropshadowOffsetX - shadowOutset);
            top = System.Math.Min(top, boxTop + DropshadowOffsetY - shadowOutset);
            right = System.Math.Max(right, boxRight + DropshadowOffsetX + shadowOutset);
            bottom = System.Math.Max(bottom, boxBottom + DropshadowOffsetY + shadowOutset);
        }
        return true;
    }

    /// <summary>
    /// Returns the (effectiveRadius_world, effectiveAaSize_screenPx, alphaScale) trio to hand
    /// to Apos.Shapes' <c>DrawCircle</c> for a shadow centered on a circular shape of nominal
    /// radius <paramref name="hostRadius"/>. Anchors the smoothstep falloff so α = 0.5 sits
    /// exactly at <paramref name="hostRadius"/> and α = 0 sits at <c>hostRadius + DropshadowBlurX</c> (issue #7292: blur is how far the shadow visibly extends)
    /// — matching CSS <c>box-shadow</c> / Figma / Photoshop convention where the original
    /// disk edge is the 50% line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Apos's AA falloff is <c>3t² − 2t³</c> (smoothstep), confirmed empirically. Because
    /// smoothstep is symmetric (smoothstep(0.5) = 0.5), in the standard case (B ≤ R) we can
    /// just pass <c>rDisk = R − B, aaSize = 2B</c> and the 50% line lands at R for free.
    /// </para>
    /// <para>
    /// When <c>DropshadowBlurX</c> exceeds hostRadius, the inner ramp edge would be at a
    /// negative radius — which Apos clamps to 0, sliding the entire ramp outward and making
    /// the 50% line drift far past R (giving the "way too big" shadow that #2950 reports).
    /// In that case the helper truncates the inner ramp at <c>rDisk = 0</c>, widens aaSize
    /// to <c>R + B</c> so the outer edge still sits where the desired curve says, and
    /// returns an <c>alphaScale</c> &lt; 1. The cost is that the center
    /// of the shadow is no longer 100% opaque — which is *correct*: a circle whose blur
    /// extends beyond its diameter genuinely should not have a solid black center.
    /// </para>
    /// <para>
    /// Issue #2955 — that <c>alphaScale</c> also carries an energy-preservation factor
    /// <c>(2R/B)²</c> for the <c>B &gt; 2R</c> case. Without it the anchored curve saturates the
    /// center at ~0.5 as blur grows (a screen-filling 50% gray); the factor instead lets the
    /// shadow fade toward a faint glow the way a true Gaussian (CSS box-shadow / Skia) does. It is
    /// exactly 1 at <c>B = 2R</c>, so the moderate-blur branch is unaffected and continuous.
    /// </para>
    /// <para>
    /// <paramref name="cameraZoom"/> is folded into <c>effectiveAaSize</c> (which is returned
    /// in screen pixels, since Apos's <c>aaSize</c> argument is screen-space) so the visible
    /// halo holds a constant *world* extent under zoom. Mirrors <see cref="GetShadowAntiAliasSize"/>.
    /// </para>
    /// </remarks>
    public (float effectiveRadius, int effectiveAaSize, float alphaScale)
        ComputeShadowDrawGeometry(float hostRadius, float cameraZoom)
    {
        float blur = _dropshadowBlurX;
        if (blur <= 0f)
        {
            return (hostRadius, 0, 1f);
        }
        // Issue #7292 — the ramp is centered on the host edge and reaches `blur` px each side,
        // so its total width is 2 * blur and the shadow visibly extends `blur` px outward (what
        // raylib and Skia draw, and what DropshadowBlurX documents). It used to be `blur` wide,
        // which reached only blur / 2.
        if (blur <= hostRadius)
        {
            // Standard case: ramp fits inside the host disk. Hand Apos the symmetric
            // geometry directly; smoothstep's symmetry around t=0.5 places α=0.5 at R for us.
            return (
                hostRadius - blur,
                MathFunctions.RoundToInt(2f * blur * cameraZoom),
                1f);
        }
        // blur > R: truncate inner edge to rDisk = 0, widen aaSize to R + B, and scale
        // base alpha so smoothstep(0,1, R/(R + B)) lands the curve at α = 0.5 at r = R.
        // anchorAlpha = 0.5 / (1 - smoothstep(R / aaSizeWorld)).
        float aaSizeWorld = hostRadius + blur;
        float t = hostRadius / aaSizeWorld;
        float smoothstep = 3f * t * t - 2f * t * t * t;
        float anchorAlpha = 0.5f / (1f - smoothstep);
        // Issue #2955 — energy preservation, only once the blur outgrows the shape's DIAMETER
        // (a Gaussian of visible radius B only thins a disk's peak alpha when 2R < B; this is
        // also what keeps a blur-32 glow on a 40-px-tall button at full edge alpha). anchorAlpha
        // alone saturates the center at 0.5 as B → ∞ (a screen-filling 50% gray); a true
        // Gaussian instead spreads the disk's fixed area-mass over an ever-larger region, so
        // peak alpha falls as ~(2R/B)². The factor is exactly 1 at B = 2R and continuous there.
        float energyScale = blur > 2f * hostRadius ? 2f * hostRadius / blur : 1f;
        energyScale *= energyScale;
        float alphaScale = anchorAlpha * energyScale;
        return (
            0f,
            MathFunctions.RoundToInt(aaSizeWorld * cameraZoom),
            alphaScale);
    }

    /// <summary>
    /// World-anchored shadow halo size, scaled by the current camera zoom and rounded to the
    /// nearest int for the Apos.Shapes <c>aaSize</c> parameter. Apos consumes <c>aaSize</c> in
    /// screen-pixel space (its shader uses <c>fwidth</c>-style pixel-derivative AA), so a raw
    /// <see cref="DropshadowBlurX"/> would render as a fixed screen-pixel count regardless of
    /// zoom — making the shadow halo shrink and shift relative to its host as the camera zooms
    /// in. Multiplying by zoom keeps the halo a constant <em>world</em> extent, matching the
    /// rest of Gum's wireframe.
    /// </summary>
    /// <remarks>
    /// Issue #7292 — a filled shape's ramp is centered on its edge and spans <c>2 * blur</c>. A
    /// stroke-only shape whose stroke is thinner than that spans <c>blur + StrokeWidth / 2</c>
    /// (the ring collapses to its centerline, see <see cref="ComputeStrokeShadowDrawRadius"/>),
    /// so either way the shadow ends <c>blur</c> px past the body's outer edge.
    /// </remarks>
    public int GetShadowAntiAliasSize(float cameraZoom)
    {
        float ramp = 2f * _dropshadowBlurX;
        if (!IsFilled && StrokeWidth < ramp)
        {
            ramp = _dropshadowBlurX + StrokeWidth / 2f;
        }
        return MathFunctions.RoundToInt(ramp * cameraZoom);
    }

    /// <summary>
    /// Issue #2950 — when a stroke-only shape's dropshadow blur exceeds its stroke width, the
    /// naive <c>lineThickness = StrokeWidth - DropshadowBlurX</c> goes ≤ 0 and the Apos.Shapes
    /// shader refuses to draw, making the shadow disappear. Fix: clamp lineThickness to a small
    /// positive epsilon so Apos still draws, and scale the shadow's starting alpha by
    /// <c>StrokeWidth / DropshadowBlurX</c> so the visible band reads as the tail of the alpha
    /// ramp — "start at a smaller alpha and advance to 0" — instead of vanishing. Filled mode,
    /// blur = 0, and stroke &gt; blur all leave the values unchanged (existing behavior).
    /// </summary>
    /// <param name="baseColor">The pre-multiplied dropshadow color (typically
    /// <see cref="EffectiveDropshadowColor"/>) that would otherwise be passed to the Apos draw
    /// call before the stroke/blur fade is applied.</param>
    public (float effectiveStrokeWidth, Color effectiveColor) ComputeStrokeShadowDrawParameters(Color baseColor)
    {
        float effectiveStrokeWidth = StrokeWidth - 2f * _dropshadowBlurX;
        if (!IsFilled && effectiveStrokeWidth <= 0 && _dropshadowBlurX > 0)
        {
            float alphaScale = ComputeThinRingShadowAlphaScale(StrokeWidth, _dropshadowBlurX);
            baseColor = new Color(
                baseColor.R,
                baseColor.G,
                baseColor.B,
                (byte)(baseColor.A * alphaScale));
            // Apos.Shapes treats lineThickness <= 0 as "don't draw." Push a small positive
            // epsilon so the AA band still renders. The visible falloff is driven by aaSize
            // (= DropshadowBlurX), not by this value.
            effectiveStrokeWidth = 0.01f;
        }
        return (effectiveStrokeWidth, baseColor);
    }

    /// <summary>
    /// Issue #7297 — starting alpha for the shadow of a ring thinner than <c>2 * blur</c>. SkiaGum
    /// blurs the ring with a Gaussian of sigma <see cref="Gum.Wireframe.DropshadowBlur.GetSigma"/>, so
    /// the pixel center 0.5 px outside a ring of visible width <c>W</c> has alpha
    /// <c>Phi((W + 0.5) / sigma) - Phi(0.5 / sigma)</c>. Apos draws the shadow as a ~0-width ring
    /// whose alpha falls along <c>1 - smoothstep(d / ramp)</c> with <c>d</c> the distance from the ring
    /// centerline and <c>ramp</c> the half-width <c>blur + W / 2</c> (<see cref="GetShadowAntiAliasSize"/>).
    /// At the edge pixel <c>d = W / 2 + 0.5</c>, so only that fraction of the starting alpha is left;
    /// dividing by it makes the edge alpha equal Skia's (measured within about 15% from stroke 2 to
    /// 24, blur 8 to 56). It replaces <c>S / (2 * blur)</c>, which left a thin ring 2.3 to 3.1 times
    /// fainter than Skia. The tail beyond the edge still differs because Apos's ramp is not a Gaussian.
    /// </summary>
    /// <remarks>
    /// <paramref name="strokeWidth"/> is the renderable's StrokeWidth. Apos adds about one pixel of
    /// anti-aliasing to it (the runtime pushes the user's width minus one, see
    /// <c>ShapeStrokePreRenderMath</c>), so the visible ring is <c>strokeWidth + 1</c> wide.
    /// </remarks>
    private static float ComputeThinRingShadowAlphaScale(float strokeWidth, float blur)
    {
        if (strokeWidth <= 0f)
        {
            // A hidden stroke (width 0) casts no shadow.
            return 0f;
        }

        // Apos's anti-aliasing fringe, in pixels.
        const float AposAntiAliasFringe = 1f;
        // The pixel center just outside the ring's outer edge, in pixels.
        const float PixelCenter = 0.5f;
        float visibleWidth = strokeWidth + AposAntiAliasFringe;

        float sigma = Gum.Wireframe.DropshadowBlur.GetSigma(blur);
        float skiaEdgeAlpha =
            StandardNormalCdf((visibleWidth + PixelCenter) / sigma) - StandardNormalCdf(PixelCenter / sigma);

        float edgeDistance = visibleWidth / 2f + PixelCenter;
        float ramp = blur + visibleWidth / 2f;
        float t = Microsoft.Xna.Framework.MathHelper.Clamp(edgeDistance / ramp, 0f, 1f);
        float retained = 1f - (3f * t * t - 2f * t * t * t);
        // Keeps the division finite right at stroke = 2 * blur, where the result clamps to 1 anyway.
        retained = System.Math.Max(retained, 0.2f);

        return Microsoft.Xna.Framework.MathHelper.Clamp(skiaEdgeAlpha / retained, 0f, 1f);
    }

    // Abramowitz and Stegun 7.1.26 erf approximation (error below 1.5e-7).
    private static float StandardNormalCdf(float z)
    {
        float x = System.Math.Abs(z) / 1.4142135f;
        float t = 1f / (1f + 0.3275911f * x);
        float poly = ((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f;
        float erf = 1f - poly * t * (float)System.Math.Exp(-x * x);
        return z >= 0f ? 0.5f * (1f + erf) : 0.5f * (1f - erf);
    }

    /// <summary>
    /// Issue #2977 — shadow ring radius for a stroke-only shape. The filled-disk anchor model in
    /// <see cref="ComputeShadowDrawGeometry"/> pulls the radius inward by <c>blur</c>, which is
    /// correct for a solid disk but wrong for a ring: once blur exceeds the stroke width,
    /// <see cref="ComputeStrokeShadowDrawParameters"/> clamps the effective shadow stroke width to
    /// a ~0 epsilon, so the ring centerline collapses to <c>hostRadius - blur</c> and marches
    /// inward as blur grows — the shape visibly contracts. Instead anchor the shadow ring's
    /// centerline at the body stroke's centerline (<c>hostRadius - StrokeWidth/2</c>) regardless of
    /// blur; only the AA halo (aaSize) grows. Solve
    /// <c>shadowRadius - effectiveShadowStrokeWidth/2 = hostRadius - StrokeWidth/2</c> for the outer
    /// radius Apos.Shapes' <c>DrawCircle</c> expects. For <c>2 * blur &lt; StrokeWidth</c> this reduces
    /// to <c>hostRadius - blur</c>, leaving the common small-blur case unchanged.
    /// </summary>
    public float ComputeStrokeShadowDrawRadius(float hostRadius, float effectiveShadowStrokeWidth)
    {
        return hostRadius - StrokeWidth / 2f + effectiveShadowStrokeWidth / 2f;
    }

    /// <summary>
    /// Issue #2956 / #2998 — gates whether this renderable's gradient pass should actually draw.
    /// <see cref="UseGradient"/> is a *pattern* flag, not a *visibility* flag: a gradient with two
    /// fully-transparent stops must NOT paint (it would draw nothing useful and, on Apos, the
    /// gradient draw otherwise produces visible output). Visibility is decided by the gradient's
    /// OWN alpha — at least one of <see cref="Alpha1"/> / <see cref="Alpha2"/> must be &gt; 0.
    ///
    /// This deliberately does NOT key off the slot's solid <see cref="Color"/>. The two-slot
    /// RectangleRuntime / CircleRuntime default their solid fill to transparent (#2938 stroke-only
    /// default), and a gradient fill is configured purely via UseGradient + Color1/Color2, never
    /// the solid color — so gating on <c>Color.A</c> (the original #2956 gate) suppressed legitimate
    /// gradient fills whose solid color was simply left at the transparent default (Forest Glade
    /// buttons / list rows). The gradient stops carry their own alpha, which is the correct and
    /// only signal for whether the gradient is meant to show.
    ///
    /// <paramref name="forcedColor"/> is the per-call dropshadow override every render path already
    /// short-circuits on — when set, the slot is painting the shadow, not the gradient, so the gate
    /// must return false.
    /// </summary>
    public bool ShouldPaintGradient(Color? forcedColor)
    {
        return UseGradient && forcedColor == null && (Alpha1 > 0 || Alpha2 > 0);
    }

    /// <summary>
    /// Invoked by <see cref="PreRender()"/> each frame. The wrapping <see cref="MonoGameGum.GueDeriving.AposShapeRuntime"/>
    /// hooks this so it can resolve unit-bearing properties (notably StrokeWidth with ScreenPixel units,
    /// which depends on the current camera zoom) into the renderable's plain pixel values just before drawing.
    ///
    /// This indirection exists because the renderer adds the *renderable* (this object) to the layer, not
    /// the runtime that wraps it - so the runtime's PreRender override is never reached by the renderer's
    /// PreRender walk. Without this callback, runtime-level properties like StrokeWidth never propagate to
    /// the renderable and the renderable keeps its default values.
    /// The argument is the managers of the renderer drawing this shape, or null when the caller has none.
    /// </summary>
    internal Action<global::RenderingLibrary.ISystemManagers?>? OnPreRender;

    // The runtime whose PreRender runs while this shape is its contained object, set by the runtime when
    // the shape becomes its contained object (construction and Clone). PreRender checks it is still the
    // contained object, because a replaced slot keeps its owner and the renderer's walk reaches both
    // slots of a two-slot runtime, which would run the runtime twice a frame. A field rather than a
    // closure so building a shape runtime allocates no delegates.
    internal Gum.Wireframe.GraphicalUiElement? PreRenderOwner;

    Gum.Wireframe.GraphicalUiElement? Gum.GueDeriving.IPreRenderOwnedRenderable.PreRenderOwner
    {
        get => PreRenderOwner;
        set => PreRenderOwner = value;
    }

    public override void PreRender() => PreRenderCore(drawingManagers: null);

    public override void PreRender(global::RenderingLibrary.ISystemManagers managers) => PreRenderCore(managers);

    void PreRenderCore(global::RenderingLibrary.ISystemManagers? drawingManagers)
    {
        OnPreRender?.Invoke(drawingManagers);
        Gum.GueDeriving.PreRenderOwnership.PreRenderOwnerOf(this, drawingManagers);
    }

    protected Gradient GetGradient(float absoluteLeft, float absoluteTop, float rotationRadians = 0f)
    {
        var firstColor = ApplyContainerAlpha(new Microsoft.Xna.Framework.Color(
                (byte)Red1, (byte)Green1, (byte)Blue1, (byte)Alpha1));
        var secondColor = ApplyContainerAlpha(new Microsoft.Xna.Framework.Color(
            (byte)Red2, (byte)Green2, (byte)Blue2, (byte)Alpha2));

        var effectiveGradientX1 = absoluteLeft + ResolveGradientPosition(GradientX1, GradientX1Units, Width);
        var effectiveGradientY1 = absoluteTop + ResolveGradientPosition(GradientY1, GradientY1Units, Height);

        // The gradient is object-space-anchored: endpoints are computed in unrotated
        // bounding-box coordinates above, then rotated around the GUE rotation pivot
        // (absoluteLeft, absoluteTop) so the gradient travels with the shape as it
        // rotates. Apos.Shapes interprets the endpoints in world coords (IsLocal=false,
        // the default) and does NOT itself rotate the gradient with the shape's rotation
        // parameter, so the rotation has to be applied here before construction.
        var pivot = new Vector2(absoluteLeft, absoluteTop);

        if(_gradientType == GradientType.Linear)
        {
            var effectiveGradientX2 = absoluteLeft + ResolveGradientPosition(GradientX2, GradientX2Units, Width);
            var effectiveGradientY2 = absoluteTop + ResolveGradientPosition(GradientY2, GradientY2Units, Height);

            var pointA = RotateAround(new Vector2(effectiveGradientX1, effectiveGradientY1), pivot, rotationRadians);
            var pointB = RotateAround(new Vector2(effectiveGradientX2, effectiveGradientY2), pivot, rotationRadians);

            if (pointA == pointB)
            {
                // Apos paints the start color for a zero length gradient; Skia clamps to the end color.
                firstColor = secondColor;
            }

            return new Gradient(pointA, firstColor, pointB, secondColor);
        }
        else
        {
            var effectiveOuterRadius = ResolveGradientOuterRadius(_gradientOuterRadius, _gradientOuterRadiusUnits, Width);
            var effectiveInnerRadius = ResolveRadius(_gradientInnerRadius, _gradientInnerRadiusUnits, Width);

            var effectiveGradientX2 = effectiveGradientX1 + effectiveOuterRadius;
            var effectiveGradientY2 = effectiveGradientY1;

            var pointA = RotateAround(new Vector2(effectiveGradientX1, effectiveGradientY1), pivot, rotationRadians);
            var pointB = RotateAround(new Vector2(effectiveGradientX2, effectiveGradientY2), pivot, rotationRadians);

            return new Gradient(pointA,
                firstColor,
                pointB,
                secondColor,
                s:Gradient.Shape.Radial,
                aOffset:effectiveInnerRadius);
        }
    }

    /// <summary>
    /// A gradient point's offset, in pixels, from the shape's unrotated left (or top) edge for a
    /// GradientX1/X2 (or Y1/Y2) <paramref name="value"/> in <paramref name="units"/>, where
    /// <paramref name="size"/> is the shape's Width (or Height). Public so the tool's canvas guides place
    /// the points where the runtime paints them.
    /// </summary>
    public static float ResolveGradientPosition(float value, GeneralUnitType units, float size)
    {
        switch (units)
        {
            case GeneralUnitType.PixelsFromMiddle:
                return value + size / 2.0f;
            case GeneralUnitType.PixelsFromLarge:
                return value + size;
            case GeneralUnitType.Percentage:
                return size * value / 100;
            default:
                return value;
        }
    }

    /// <summary>
    /// The radial gradient's outer radius in pixels: <see cref="ResolveRadius"/>, except that an unset or
    /// negative result is 100 pixels (the same fallback as Skia).
    /// </summary>
    public static float ResolveGradientOuterRadius(float value, DimensionUnitType units, float width)
    {
        float radius = ResolveRadius(value, units, width);
        return radius <= 0 ? 100 : radius;
    }

    /// <summary>A gradient radius in pixels for <paramref name="value"/> in <paramref name="units"/>.</summary>
    public static float ResolveRadius(float value, DimensionUnitType units, float width)
    {
        switch (units)
        {
            case DimensionUnitType.Absolute:
                return value;
            case DimensionUnitType.PercentageOfParent:
                return width * value / 100f;
            case DimensionUnitType.RelativeToParent:
                return width + value;
            default:
                return value;
        }
    }

    /// <summary>
    /// The pixel-center alignment offset, in WORLD units, applied to a shape's edge before an
    /// antialiased Apos draw so the AA gradient samples crisply against the SCREEN pixel grid
    /// (Apos.Shapes issue #12). The raw value is half a SCREEN pixel; like the AA halo (#2936)
    /// it must be divided by <paramref name="cameraZoom"/> so it holds a constant on-screen size.
    /// Applied in world units without this division, the inset grows as the camera zooms in,
    /// pulling fills and strokes visibly inward — a filled shape no longer reaches the edge of an
    /// equally-sized NineSlice/sprite. Returns 0 when antialiasing is off (<paramref name="antiAliasSize"/> == 0).
    /// </summary>
    public static float GetAntiAliasWorldOffset(int antiAliasSize, float cameraZoom)
    {
        if (antiAliasSize == 0 || cameraZoom <= 0f)
        {
            return 0f;
        }
        return 0.5f / cameraZoom;
    }

    /// <summary>
    /// The half thickness to give Apos' <c>DrawRing</c>/<c>DrawArc</c> for a stroke of
    /// <paramref name="strokeWidth"/>. Apos draws those bands wider than asked, by the anti-aliasing ramp
    /// (<see cref="GetAntiAliasWorldOffset"/> on each side), while <c>DrawCircle</c> does not. Taking the offset
    /// off the half thickness makes an arc cover the same pixels as a stroked Circle (#6254). Never returns 0,
    /// because Apos draws nothing for a zero thickness.
    /// </summary>
    protected static float GetRingHalfThickness(float strokeWidth, int antiAliasSize, float cameraZoom) =>
        System.Math.Max(0.005f, (strokeWidth / 2f) - GetAntiAliasWorldOffset(antiAliasSize, cameraZoom));

    /// <summary>
    /// The dashes of a stroke, for its body and its shadow. DashSnap.Off keeps a fixed period from a fixed
    /// start, with the last dash clipped wherever it lands, so saved projects keep their look.
    /// </summary>
    /// <remarks>
    /// Issue #9963: a blurred shadow's ramp grows each dash by <paramref name="antiAliasSize"/> pixels at both
    /// ends, which filled the gaps. Each dash is shortened by one ramp and moved half a ramp along the contour,
    /// so half the alpha lands on the dash's own ends. A short dash also gets a lower alpha in
    /// <paramref name="shadowColor"/>.
    /// </remarks>
    /// <param name="blurredCap">The dash ends of a blurred shadow.</param>
    /// <param name="startInset">How far the drawn contour starts after the stroke's own start.</param>
    protected DashStyle GetDashStyle(int antiAliasSize, float cameraZoom, ref Color? shadowColor,
        DashCap blurredCap = DashCap.Butt, float startInset = 0)
    {
        if (shadowColor == null || _dropshadowBlurX <= 0)
        {
            return new DashStyle(StrokeDashLength, StrokeGapLength, cap: DashCap.Butt, snap: DashSnap.Off);
        }

        // Apos needs a length above 0 for a flat dash.
        const float MinDashLength = 0.01f;
        float period = StrokeDashLength + StrokeGapLength;
        float ramp = antiAliasSize / cameraZoom;
        float length = System.Math.Max(MinDashLength, StrokeDashLength - ramp);

        float alphaScale = ComputeDashShadowAlphaScale(StrokeDashLength, StrokeGapLength, _dropshadowBlurX);
        Color color = shadowColor.Value;
        shadowColor = new Color(color.R, color.G, color.B, (byte)(color.A * alphaScale));
        return new DashStyle(length, period - length, (((StrokeDashLength - length) / 2f) - startInset) / period,
            blurredCap, DashSnap.Off);
    }

    /// <summary>
    /// The alpha at the middle of a dash after Skia's blur, the Gaussian <see cref="ComputeThinRingShadowAlphaScale"/>
    /// also matches: 1 for a long dash, less for a short one, but never below the dashes' share of the contour,
    /// which is what a wide blur evens them out to.
    /// </summary>
    internal static float ComputeDashShadowAlphaScale(float dashLength, float gapLength, float blur)
    {
        float singleDash = (2f * StandardNormalCdf(dashLength / 2f / Gum.Wireframe.DropshadowBlur.GetSigma(blur))) - 1f;
        return System.Math.Max(singleDash, dashLength / (dashLength + gapLength));
    }

    /// <summary>
    /// True for the alpha-only blends whose bounds mask marks the stencil buffer (#5689), so the
    /// render target this shape bakes into must have one (#5696).
    /// </summary>
    public bool RequiresStencilBuffer =>
        Blend == Gum.RenderingLibrary.Blend.MinAlpha || Blend == Gum.RenderingLibrary.Blend.ReplaceAlpha;

    /// <summary>
    /// True for the stroke slot of a Rectangle or Circle runtime, the child of that runtime's fill slot (set by
    /// the slot factories in <c>AposShapeRuntime</c>). The two slots are one shape, so an alpha-only
    /// <see cref="Blend"/> gives them one bounds mask (#6246), opened by the fill slot and closed by this one.
    /// </summary>
    internal bool IsPairedStroke { get; set; }

    // The slot drawn right after this fill slot, when it will draw into this slot's mask. Children[0] is the
    // stroke slot the runtime adds at construction; a shape a user adds under a standalone shape is not marked.
    private bool HasPairedStrokeDrawnNext =>
        !IsPairedStroke
        && _children.Count > 0
        && _children[0] is RenderableShapeBase { IsPairedStroke: true, Visible: true, HasVisibleOutput: true, IsHiddenPairedStroke: false } stroke
        && stroke.Blend == Blend;

    /// <summary>
    /// True for a paired stroke slot under an alpha-only blend that is fully transparent: it draws nothing, as it
    /// would not on Skia, where a transparent ring changes nothing. Without this its own mask would erase the fill.
    /// </summary>
    protected bool IsHiddenPairedStroke =>
        IsPairedStroke && RequiresStencilBuffer && Color.A == 0 && !ShouldPaintGradient(null) && !HasDropshadow;

    /// <summary>
    /// Issue #5689 — call from <c>Render</c> after <c>ShapeRenderer.EnsureBlend</c>, before any draw,
    /// so an alpha-only <see cref="Blend"/> (MinAlpha, ReplaceAlpha) applies to the shape's whole
    /// bounding rectangle and not just the pixels the shape itself draws, and to nothing outside it
    /// (#6235). Returns a scope to dispose after the shape's last draw (<c>using</c>); a no-op for other blends.
    /// </summary>
    /// <remarks>
    /// A Rectangle or Circle is two slots, a fill slot then its stroke slot (#6246). Apos.Shapes writes zero
    /// alpha around each shape it draws, and under an alpha-only blend that wipes what an earlier draw left, so
    /// two slots drawing separately erase each other. Instead the fill slot opens the mask and the stroke slot
    /// joins it, closes it, and draws the whole shape in one call (its ring around the fill slot's fill, see
    /// <see cref="GetStrokePaint"/>), while the fill slot draws no body.
    /// </remarks>
    protected AlphaBoundsMaskScope BeginAlphaBoundsMask(float absoluteLeft, float absoluteTop, float width, float height, float rotationRadians)
    {
        if (!RequiresStencilBuffer)
        {
            return default;
        }

        RenderableShapeBase? joinedFill = IsPairedStroke && Parent is RenderableShapeBase fill && ShapeRenderer.IsAlphaBoundsMaskOpenFor(fill)
            ? fill
            : null;
        if (joinedFill == null)
        {
            Vector2 size = new(width, height);
            ShapeRenderer.BeginAlphaBoundsMask(
                this, AdjustPositionForCenterRotation(new Vector2(absoluteLeft, absoluteTop), size, rotationRadians), size, rotationRadians);
        }
        bool strokeDrawsBody = HasPairedStrokeDrawnNext && ShapeRenderer.IsAlphaBoundsMaskOpenFor(this);
        return new AlphaBoundsMaskScope(this, joinedFill, strokeDrawsBody);
    }

    /// <summary>
    /// Ends the bounds mask opened by <see cref="BeginAlphaBoundsMask"/>, unless a paired stroke slot closes it.
    /// </summary>
    protected readonly ref struct AlphaBoundsMaskScope
    {
        private readonly RenderableShapeBase? _shape;

        internal AlphaBoundsMaskScope(RenderableShapeBase shape, RenderableShapeBase? mergedFill, bool bodyDrawnByPairedStroke)
        {
            _shape = shape;
            MergedFill = mergedFill;
            BodyDrawnByPairedStroke = bodyDrawnByPairedStroke;
        }

        /// <summary>For a stroke slot that joined its fill slot's mask: the fill slot, whose fill the stroke slot draws.</summary>
        public RenderableShapeBase? MergedFill { get; }

        /// <summary>For a fill slot: true when its stroke slot draws the fill too, so the body is skipped.</summary>
        public bool BodyDrawnByPairedStroke { get; }

        public void Dispose()
        {
            if (_shape != null && !_shape.HasPairedStrokeDrawnNext)
            {
                _shape.ShapeRenderer.EndAlphaBoundsMask();
            }
        }
    }

    /// <summary>The Apos.Shapes colors for one stroke-style draw: an interior and a border, solid or gradient.</summary>
    protected readonly struct StrokePaint
    {
        public bool UseGradient { get; init; }
        public Color InteriorColor { get; init; }
        public Color BorderColor { get; init; }
        public Gradient InteriorGradient { get; init; }
        public Gradient BorderGradient { get; init; }
    }

    /// <summary>
    /// The colors for a stroke-style draw (<see cref="IsFilled"/> false). The interior is transparent, so only
    /// the ring shows, or, for the stroke slot that draws its fill slot's fill (<paramref name="mergedFill"/>,
    /// see <see cref="BeginAlphaBoundsMask"/>), that fill. A shadow pass (<paramref name="forcedColor"/>) never
    /// takes the fill.
    /// </summary>
    protected StrokePaint GetStrokePaint(float absoluteLeft, float absoluteTop, float rotationRadians, Color? forcedColor, RenderableShapeBase? mergedFill)
    {
        RenderableShapeBase? fill = forcedColor == null ? mergedFill : null;
        // A shadow pass (forcedColor) keeps its own color; the authored stroke's thin-width alpha is not its.
        Color border = forcedColor ?? ScaleStrokeAlpha(Color);
        Color interior = fill != null ? ApplyContainerAlpha(fill.Color) : new Color(border.R, border.G, border.B, (byte)0);
        bool borderIsGradient = ShouldPaintGradient(forcedColor);
        bool interiorIsGradient = fill != null && fill.ShouldPaintGradient(null);

        if (!borderIsGradient && !interiorIsGradient)
        {
            return new StrokePaint { InteriorColor = interior, BorderColor = border };
        }

        Gradient borderGradient = borderIsGradient
            ? ScaleStrokeAlpha(GetGradient(absoluteLeft, absoluteTop, rotationRadians))
            : SolidGradient(border);
        Gradient interiorGradient;
        if (fill != null)
        {
            interiorGradient = interiorIsGradient
                ? fill.GetGradient(absoluteLeft, absoluteTop, rotationRadians)
                : SolidGradient(interior);
        }
        else
        {
            interiorGradient = borderGradient;
            interiorGradient.AC = new Color((int)borderGradient.AC.R, borderGradient.AC.G, borderGradient.AC.B, 0);
            interiorGradient.BC = new Color((int)borderGradient.BC.R, borderGradient.BC.G, borderGradient.BC.B, 0);
        }
        return new StrokePaint { UseGradient = true, InteriorGradient = interiorGradient, BorderGradient = borderGradient };
    }

    private static Gradient SolidGradient(Color color) => new Gradient(Vector2.Zero, color, Vector2.UnitX, color);

    /// <summary>
    /// Adjusts a top-left position so that Apos.Shapes' center-based rotation
    /// produces the same result as rotating around the top-left corner.
    /// </summary>
    protected static Vector2 AdjustPositionForCenterRotation(Vector2 topLeft, Vector2 size, float rotationRadians)
    {
        if (rotationRadians == 0)
        {
            return topLeft;
        }

        var halfW = size.X / 2.0f;
        var halfH = size.Y / 2.0f;

        // Center relative to top-left (unrotated)
        var cx = halfW;
        var cy = halfH;

        // Rotate center around origin (top-left corner)
        var cos = (float)System.Math.Cos(rotationRadians);
        var sin = (float)System.Math.Sin(rotationRadians);
        var rotatedCx = cx * cos - cy * sin;
        var rotatedCy = cx * sin + cy * cos;

        // New top-left = original top-left + rotated center - half size
        return new Vector2(
            topLeft.X + rotatedCx - halfW,
            topLeft.Y + rotatedCy - halfH);
    }

    /// <summary>
    /// Compute the absolute center of a shape whose top-left is at <paramref name="absoluteLeft"/>,
    /// <paramref name="absoluteTop"/>, taking rotation around the top-left origin into account
    /// (Gum's default rotation pivot). Issue #2925 — used by <see cref="Circle.Render"/> and
    /// <see cref="Arc.Render"/>; <see cref="RoundedRectangle"/> handles its own rotation via
    /// <c>ShapeBatch.DrawRectangle</c>'s rotation parameter and does not call this.
    /// </summary>
    /// <param name="absoluteLeft">The shape's absolute left edge.</param>
    /// <param name="absoluteTop">The shape's absolute top edge.</param>
    /// <param name="width">The shape's width.</param>
    /// <param name="height">The shape's height.</param>
    /// <param name="rotationRadians">Already negated to match the rendering convention
    /// (negative of the GUE's degrees-based Rotation).</param>
    public static Vector2 GetRotatedCenter(float absoluteLeft, float absoluteTop, float width, float height, float rotationRadians)
    {
        if (rotationRadians == 0)
        {
            return new Vector2(absoluteLeft + width / 2.0f, absoluteTop + height / 2.0f);
        }

        var halfW = width / 2.0f;
        var halfH = height / 2.0f;
        var cos = (float)System.Math.Cos(rotationRadians);
        var sin = (float)System.Math.Sin(rotationRadians);
        return new Vector2(
            absoluteLeft + halfW * cos - halfH * sin,
            absoluteTop + halfW * sin + halfH * cos);
    }

    /// <summary>
    /// The drop shadow's offset on screen: it turns with the shape, as on Skia and as Text's does (#9953).
    /// </summary>
    protected Vector2 GetRotatedDropshadowOffset(float rotationRadians) =>
        RotateAround(new Vector2(DropshadowOffsetX, DropshadowOffsetY), Vector2.Zero, rotationRadians);

    /// <summary>
    /// Rotates <paramref name="point"/> around <paramref name="pivot"/> by
    /// <paramref name="rotationRadians"/>. Shared math used by the dashed-stroke perimeter
    /// walk (RoundedRectangle) and by <see cref="GetGradient"/> when rotating gradient
    /// endpoints so the gradient stays anchored to object-local space instead of the
    /// unrotated bounding box.
    /// </summary>
    public static Vector2 RotateAround(Vector2 point, Vector2 pivot, float rotationRadians)
    {
        if (rotationRadians == 0f)
        {
            return point;
        }
        var cos = (float)System.Math.Cos(rotationRadians);
        var sin = (float)System.Math.Sin(rotationRadians);
        var dx = point.X - pivot.X;
        var dy = point.Y - pivot.Y;
        return new Vector2(
            pivot.X + dx * cos - dy * sin,
            pivot.Y + dx * sin + dy * cos);
    }

    public override string BatchKey => "Apos.Shapes";

    public override object? BatchSortKey => null;

    public override void StartBatch(ISystemManagers systemManagers)
    {
        var sb = ShapeRenderer.ShapeBatch;
        if(sb == null)
        {
            throw new InvalidOperationException(
                "Shapes are not set up. The Gum.Shapes package sets them up in GumService.Initialize. A game without GumService, " +
                "or one that references Gum's source, calls ShapeRenderer.Self.Initialize(graphicsDevice, contentManager). " +
                "For more information see documentation: https://docs.flatredball.com/gum/code/standard-visuals/shapes-apos.shapes#monogame");
        }

        var managers = systemManagers as SystemManagers;
        GetBatchViewAndRasterizer(managers, sb, out Matrix? view, out RasterizerState? rasterizerState);

        // Issue #2937 — open the batch with this shape's blend and remember the begin
        // parameters so EnsureBlend (called from each shape's Render) can re-open the batch
        // with a different blend mid-run without changing BatchKey. This mirrors how
        // SpriteBatchStack re-Begins SpriteBatch on a blend/scissor change while keeping one
        // logical batch. GetEffectiveXnaBlendState returns null for Normal, so Begin keeps its
        // AlphaBlend default (the historical behavior).
        ShapeRenderer.BeginBatch(view, rasterizerState, this, managers?.Renderer?.RenderStateChangeStatistics, managers?.Renderer?.IsBakingRenderTarget ?? false);
    }

    public override void EndBatch(ISystemManagers systemManagers)
    {
        ShapeRenderer.EndBatch();
    }

    /// <summary>
    /// The view and rasterizer a ShapeBatch opens with so it lines up with the sprites around it.
    /// </summary>
    internal static void GetBatchViewAndRasterizer(SystemManagers? managers, ShapeBatch sb, out Matrix? view, out RasterizerState? rasterizerState)
    {
        // Match the view matrix that the active SpriteBatch is using so shapes scale with
        // camera zoom and any matrix passed to GumBatch.Begin. Without this, ShapeBatch
        // always renders in raw screen pixels while sprites/text track the canvas.
        var spriteRenderer = managers?.Renderer?.SpriteRenderer;
        view = spriteRenderer?.CurrentTransformMatrix;

        // Match the SpriteBatch's scissor state so shapes honor the same ClipsChildren
        // region as their sprite/text siblings. Without this, shape bodies of controls
        // placed inside a clipped container (ScrollViewer's ClipContainer, ListBox, etc.)
        // bleed past the clip region. Apos.Shapes' ShapeBatch.Begin only honors the
        // GraphicsDevice's scissor rect when its rasterizerState parameter also has
        // ScissorTestEnable=true - passing the rect alone is ignored.
        var scissor = spriteRenderer?.CurrentScissorRectangle;
        rasterizerState = null;
        if (scissor.HasValue && spriteRenderer != null)
        {
            sb.GraphicsDevice.ScissorRectangle = scissor.Value.ToXNA();
            rasterizerState = spriteRenderer.ScissorTestRasterizerState;
        }
    }

    #region Redraw fingerprint (#9119)

    private ulong _unknownShapeCounter;

    ulong global::RenderingLibrary.Graphics.IRedrawFingerprintRenderable.MixRedrawFingerprint(ulong hash, IRenderableIpso drawnAs)
    {
        hash = RedrawFingerprint.Mix(hash, (int)(uint)Color.PackedValue);
        hash = RedrawFingerprint.Mix(hash, (int)Blend);
        hash = RedrawFingerprint.Mix(hash, UseGradient);
        if (UseGradient)
        {
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, (int)GradientType), Alpha1 | (Red1 << 8) | (Green1 << 16) | (Blue1 << 24));
            hash = RedrawFingerprint.Mix(hash, Alpha2 | (Red2 << 8) | (Green2 << 16) | (Blue2 << 24));
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, GradientX1), GradientY1), GradientX2), GradientY2);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, (int)GradientX1Units), (int)GradientY1Units), (int)GradientX2Units), (int)GradientY2Units);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, GradientInnerRadius), GradientOuterRadius);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, (int)GradientInnerRadiusUnits), (int)GradientOuterRadiusUnits);
        }
        hash = RedrawFingerprint.Mix(hash, HasDropshadow);
        if (HasDropshadow)
        {
            hash = RedrawFingerprint.Mix(hash, (int)(uint)DropshadowColor.PackedValue);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, DropshadowOffsetX), DropshadowOffsetY);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, DropshadowBlurX), DropshadowBlurY);
        }
        hash = RedrawFingerprint.Mix(hash, IsFilled);
        // Read from the runtime when there is one: a draw at another zoom resolves this shape's own stroke values
        // again, after the fingerprint is read, and that would ask for one more redraw.
        if ((drawnAs as Gum.GueDeriving.CoreShapeRuntime ?? PreRenderOwner as Gum.GueDeriving.CoreShapeRuntime) is { } owner && ReferenceEquals(owner.RenderableComponent, this))
        {
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, owner.StrokeWidth), (int)owner.StrokeWidthUnits);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, owner.StrokeDashLength), owner.StrokeGapLength);
            hash = RedrawFingerprint.Mix(hash, owner.IsAntialiased);
        }
        else
        {
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, StrokeWidth), StrokeAlphaScale);
            hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, StrokeDashLength), StrokeGapLength);
            hash = RedrawFingerprint.Mix(hash, IsAntialiased);
        }
        return MixOwnRedrawFingerprint(hash);
    }

    /// <summary>
    /// Folds in the values only this shape type draws with. A shape that does not override it counts as changed
    /// every frame, so it is never shown stale.
    /// </summary>
    protected virtual ulong MixOwnRedrawFingerprint(ulong hash) => RedrawFingerprint.Mix(hash, ++_unknownShapeCounter);

    #endregion
}
