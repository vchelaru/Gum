using Gum.Wireframe;
using System;

#if RAYLIB
using Gum.DataTypes;
using Gum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Color = Raylib_cs.Color;
using ColorExtensions = RaylibGum.Helpers.ColorExtensions;
#elif SKIA
using SkiaGum.Renderables;
using SkiaSharp;
using RenderingLibrary.Graphics;
using ContainedArcType = SkiaGum.Renderables.Arc;
#else
using Gum.Renderables;
using RenderingLibrary.Graphics;
using ContainedArcType = Gum.GueDeriving.IArcRenderable;
#endif

#if FRB
#if SKIA
namespace SkiaGum.GueDeriving;
#else
namespace MonoGameGum.GueDeriving;
#endif
#else
namespace Gum.GueDeriving;
#endif

#if RAYLIB
/// <summary>
/// Raylib branch of <c>ArcRuntime</c>. Wraps the <see cref="LineArc"/> renderable added in
/// issue #2866 and exposes the cross-backend arc surface (StartAngle, SweepAngle, Thickness,
/// IsEndRounded, dashed strokes, dropshadow) so cross-platform sample code reads the same
/// against Skia, Apos.Shapes, and raylib. Single-slot composition — arcs have no fill mode on
/// any backend (sealed in PR #2891).
/// </summary>
/// <remarks>
/// Issue #3454 — gradients are now exposed on raylib (<see cref="UseGradient"/>), matching the
/// Skia/Apos branch. Per the #3009 model the gradient START is the arc's primary
/// <see cref="Color"/> (synced into the renderable's <c>Color1</c> in <see cref="PreRender"/>);
/// <see cref="Color2"/> is the standalone second stop. <see cref="StrokeColor"/> remains the
/// explicit stroke-color slot for the solid (non-gradient) path.
/// </remarks>
public class ArcRuntime : GraphicalUiElement, IShapeGradientProperties
{
    LineArc containedLineArc = null!;
    LineArc ContainedLineArc
    {
        get
        {
            if (containedLineArc == null)
            {
                containedLineArc = (LineArc)this.RenderableComponent!;
            }
            return containedLineArc;
        }
    }

    /// <inheritdoc cref="LineArc.StartAngle"/>
    public float StartAngle
    {
        get => ContainedLineArc.StartAngle;
        set
        {
            ContainedLineArc.StartAngle = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="LineArc.SweepAngle"/>
    public float SweepAngle
    {
        get => ContainedLineArc.SweepAngle;
        set
        {
            ContainedLineArc.SweepAngle = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="LineArc.IsEndRounded"/>
    /// <remarks>raylib has no native stroke-cap analog; <see cref="LineArc"/> synthesizes
    /// rounded caps with <c>DrawCircleSector</c> half-disks at each band endpoint (issue #2895)
    /// so this property is now visually live on raylib, on parity with Skia/Apos.</remarks>
    public bool IsEndRounded
    {
        get => ContainedLineArc.IsEndRounded;
        set
        {
            ContainedLineArc.IsEndRounded = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Legacy single-color slot. Routes to the renderable's <see cref="LineArc.Color"/>; used as
    /// the stroke color when <see cref="StrokeColor"/> is <c>null</c>. Matches the cross-backend
    /// "Color is the legacy slot, StrokeColor is the explicit modern slot" pattern that
    /// <see cref="CircleRuntime"/> and <see cref="RectangleRuntime"/> use on raylib.
    /// </summary>
    public Color Color
    {
        get => ContainedLineArc.Color;
        set
        {
            ContainedLineArc.Color = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="LineArc.StrokeColor"/>
    public Color? StrokeColor
    {
        get => ContainedLineArc.StrokeColor;
        set
        {
            ContainedLineArc.StrokeColor = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>Alpha channel of the legacy <see cref="Color"/> slot.</summary>
    public int Alpha
    {
        get => ContainedLineArc.Color.A;
        set
        {
            ContainedLineArc.Color = ColorExtensions.WithAlpha(ContainedLineArc.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Red channel of the legacy <see cref="Color"/> slot.</summary>
    public int Red
    {
        get => ContainedLineArc.Color.R;
        set
        {
            ContainedLineArc.Color = ColorExtensions.WithRed(ContainedLineArc.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Green channel of the legacy <see cref="Color"/> slot.</summary>
    public int Green
    {
        get => ContainedLineArc.Color.G;
        set
        {
            ContainedLineArc.Color = ColorExtensions.WithGreen(ContainedLineArc.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Blue channel of the legacy <see cref="Color"/> slot.</summary>
    public int Blue
    {
        get => ContainedLineArc.Color.B;
        set
        {
            ContainedLineArc.Color = ColorExtensions.WithBlue(ContainedLineArc.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    float _thickness;

    /// <summary>
    /// Width of the stroked band along the arc curve, in <see cref="StrokeWidthUnits"/>.
    /// <c>Thickness</c> is the canonical user-facing name on arcs and the variable the Gum
    /// tool persists in <c>.gumx</c>; see the Skia/Apos branch of this class for the full
    /// visual-progression docs (thin → fat → wedge at <c>Width/2</c>).
    /// </summary>
    public float Thickness
    {
        get => _thickness;
        set
        {
            _thickness = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Obsolete alias for <see cref="Thickness"/> on raylib too, matching the Skia/Apos branch.
    /// Same backing field; the obsolete marker is purely a steering hint toward the canonical
    /// user-facing name.
    /// </summary>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use Thickness instead — it's the canonical user-facing name for arc stroke weight and the variable name the Gum tool persists. StrokeWidth still works (same backing field) but new code should prefer Thickness. Will become an error in May 2027.")]
    public float StrokeWidth
    {
        get => _thickness;
        set
        {
            _thickness = value;
            NotifyPropertyChanged();
        }
    }

    DimensionUnitType _strokeWidthUnits;

    /// <inheritdoc cref="CircleRuntime.StrokeWidthUnits"/>
    public DimensionUnitType StrokeWidthUnits
    {
        get => _strokeWidthUnits;
        set
        {
            _strokeWidthUnits = value;
            NotifyPropertyChanged();
        }
    }

    float _strokeDashLength;

    /// <inheritdoc cref="LineArc.StrokeDashLength"/>
    public float StrokeDashLength
    {
        get => _strokeDashLength;
        set
        {
            _strokeDashLength = value;
            ContainedLineArc.StrokeDashLength = value;
            NotifyPropertyChanged();
        }
    }

    float _strokeGapLength;

    /// <inheritdoc cref="LineArc.StrokeGapLength"/>
    public float StrokeGapLength
    {
        get => _strokeGapLength;
        set
        {
            _strokeGapLength = value;
            ContainedLineArc.StrokeGapLength = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Blend mode (#7523), matching the raylib <c>CircleRuntime.Blend</c> and the Skia/Apos
    /// <c>ArcRuntime.Blend</c>: non-nullable, default <see cref="Gum.RenderingLibrary.Blend.Normal"/>.
    /// Normal maps to a null renderable blend so <see cref="LineArc"/> skips the blend wrap.
    /// </summary>
    public Gum.RenderingLibrary.Blend Blend
    {
        get => ContainedLineArc.Blend ?? Gum.RenderingLibrary.Blend.Normal;
        set
        {
            ContainedLineArc.Blend = value == Gum.RenderingLibrary.Blend.Normal ? null : value;
            NotifyPropertyChanged();
        }
    }

    bool _hasDropshadow;

    /// <inheritdoc cref="LineArc.HasDropshadow"/>
    public bool HasDropshadow
    {
        get => _hasDropshadow;
        set
        {
            _hasDropshadow = value;
            ContainedLineArc.HasDropshadow = value;
            NotifyPropertyChanged();
        }
    }

    Color _dropshadowColor = new Color((byte)0, (byte)0, (byte)0, (byte)255);

    /// <inheritdoc cref="LineArc.DropshadowColor"/>
    public Color DropshadowColor
    {
        get => _dropshadowColor;
        set
        {
            _dropshadowColor = value;
            ContainedLineArc.DropshadowColor = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>Alpha channel of <see cref="DropshadowColor"/>.</summary>
    public int DropshadowAlpha
    {
        get => _dropshadowColor.A;
        set => DropshadowColor = new Color(_dropshadowColor.R, _dropshadowColor.G, _dropshadowColor.B, (byte)value);
    }

    /// <summary>Red channel of <see cref="DropshadowColor"/>.</summary>
    public int DropshadowRed
    {
        get => _dropshadowColor.R;
        set => DropshadowColor = new Color((byte)value, _dropshadowColor.G, _dropshadowColor.B, _dropshadowColor.A);
    }

    /// <summary>Green channel of <see cref="DropshadowColor"/>.</summary>
    public int DropshadowGreen
    {
        get => _dropshadowColor.G;
        set => DropshadowColor = new Color(_dropshadowColor.R, (byte)value, _dropshadowColor.B, _dropshadowColor.A);
    }

    /// <summary>Blue channel of <see cref="DropshadowColor"/>.</summary>
    public int DropshadowBlue
    {
        get => _dropshadowColor.B;
        set => DropshadowColor = new Color(_dropshadowColor.R, _dropshadowColor.G, (byte)value, _dropshadowColor.A);
    }

    float _dropshadowOffsetX;
    /// <inheritdoc cref="LineArc.DropshadowOffsetX"/>
    public float DropshadowOffsetX
    {
        get => _dropshadowOffsetX;
        set
        {
            _dropshadowOffsetX = value;
            ContainedLineArc.DropshadowOffsetX = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowOffsetY;
    /// <inheritdoc cref="LineArc.DropshadowOffsetY"/>
    public float DropshadowOffsetY
    {
        get => _dropshadowOffsetY;
        set
        {
            _dropshadowOffsetY = value;
            ContainedLineArc.DropshadowOffsetY = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowBlurX;
    /// <summary>
    /// Deprecated on <c>ArcRuntime</c> — use <see cref="DropshadowBlur"/> (scalar). Kept
    /// functional for back-compat; the arc surface is moving to a single isotropic blur.
    /// </summary>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use DropshadowBlur (scalar). Per-axis blur is deprecated on ArcRuntime; the arc dropshadow blur is a single isotropic value. Will become an error in May 2027.")]
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set
        {
            _dropshadowBlurX = value;
            ContainedLineArc.DropshadowBlurX = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowBlurY;
    /// <inheritdoc cref="DropshadowBlurX"/>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use DropshadowBlur (scalar). Per-axis blur is deprecated on ArcRuntime; the arc dropshadow blur is a single isotropic value. Will become an error in May 2027.")]
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set
        {
            _dropshadowBlurY = value;
            ContainedLineArc.DropshadowBlurY = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Isotropic blur radius in pixels for the dropshadow. The user-facing arc surface mirrors
    /// industry convention (CSS <c>box-shadow</c>, Figma, Photoshop) where dropshadow blur is a
    /// single scalar (#2949). Pushes the value to both per-axis fields (deprecated on this
    /// surface) and the contained <see cref="LineArc"/>. Reading returns the X axis.
    /// </summary>
    public float DropshadowBlur
    {
        get => _dropshadowBlurX;
        set
        {
            _dropshadowBlurX = value;
            _dropshadowBlurY = value;
            ContainedLineArc.DropshadowBlurX = value;
            ContainedLineArc.DropshadowBlurY = value;
            NotifyPropertyChanged();
        }
    }

    // Issue #3454 — gradient surface, forwarded to the contained LineArc. The gradient START color
    // is not a standalone slot: per the #3009 model it mirrors the arc's primary Color, synced into
    // the renderable's Color1 in PreRender. Color2 below is the standalone second stop. The obsolete
    // Color1 shim is intentionally NOT widened to raylib (code-only API; narrower footprint wins).
    // Red1 / Green1 / Blue1 / Alpha1 below ARE present: they are Arc standard variables (#7302), so
    // a loaded .gumx sets them, and without a runtime property they fell to reflection on the
    // renderable and were lost. They alias the body color like the Skia/Apos branch.

    /// <summary>Alias of <see cref="Red"/>: the Arc standard's gradient start channel (the gradient start is the body color).</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public int Red1
    {
        get => Red;
        set => Red = value;
    }

    /// <summary>Alias of <see cref="Green"/>. See <see cref="Red1"/>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public int Green1
    {
        get => Green;
        set => Green = value;
    }

    /// <summary>Alias of <see cref="Blue"/>. See <see cref="Red1"/>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public int Blue1
    {
        get => Blue;
        set => Blue = value;
    }

    /// <summary>Alias of <see cref="Alpha"/>. See <see cref="Red1"/>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public int Alpha1
    {
        get => Alpha;
        set => Alpha = value;
    }

    /// <inheritdoc cref="LineArc.UseGradient"/>
    public bool UseGradient
    {
        get => ContainedLineArc.UseGradient;
        set
        {
            ContainedLineArc.UseGradient = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="LineArc.GradientType"/>
    public GradientType GradientType
    {
        get => ContainedLineArc.GradientType;
        set
        {
            ContainedLineArc.GradientType = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="LineArc.Color2"/>
    public Color Color2
    {
        get => ContainedLineArc.Color2;
        set
        {
            ContainedLineArc.Color2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>Red channel of the gradient's second stop, <see cref="Color2"/>.</summary>
    public int Red2
    {
        get => ContainedLineArc.Color2.R;
        set
        {
            ContainedLineArc.Color2 = ColorExtensions.WithRed(ContainedLineArc.Color2, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Green channel of the gradient's second stop, <see cref="Color2"/>.</summary>
    public int Green2
    {
        get => ContainedLineArc.Color2.G;
        set
        {
            ContainedLineArc.Color2 = ColorExtensions.WithGreen(ContainedLineArc.Color2, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Blue channel of the gradient's second stop, <see cref="Color2"/>.</summary>
    public int Blue2
    {
        get => ContainedLineArc.Color2.B;
        set
        {
            ContainedLineArc.Color2 = ColorExtensions.WithBlue(ContainedLineArc.Color2, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>Alpha channel of the gradient's second stop, <see cref="Color2"/>.</summary>
    public int Alpha2
    {
        get => ContainedLineArc.Color2.A;
        set
        {
            ContainedLineArc.Color2 = ColorExtensions.WithAlpha(ContainedLineArc.Color2, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientX1"/>
    public float GradientX1
    {
        get => ContainedLineArc.GradientX1;
        set
        {
            ContainedLineArc.GradientX1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientY1"/>
    public float GradientY1
    {
        get => ContainedLineArc.GradientY1;
        set
        {
            ContainedLineArc.GradientY1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientX2"/>
    public float GradientX2
    {
        get => ContainedLineArc.GradientX2;
        set
        {
            ContainedLineArc.GradientX2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientY2"/>
    public float GradientY2
    {
        get => ContainedLineArc.GradientY2;
        set
        {
            ContainedLineArc.GradientY2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientInnerRadius"/>
    public float GradientInnerRadius
    {
        get => ContainedLineArc.GradientInnerRadius;
        set
        {
            ContainedLineArc.GradientInnerRadius = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientOuterRadius"/>
    public float GradientOuterRadius
    {
        get => ContainedLineArc.GradientOuterRadius;
        set
        {
            ContainedLineArc.GradientOuterRadius = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientX1Units"/>
    public Gum.Converters.GeneralUnitType GradientX1Units
    {
        get => ContainedLineArc.GradientX1Units;
        set
        {
            ContainedLineArc.GradientX1Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientY1Units"/>
    public Gum.Converters.GeneralUnitType GradientY1Units
    {
        get => ContainedLineArc.GradientY1Units;
        set
        {
            ContainedLineArc.GradientY1Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientX2Units"/>
    public Gum.Converters.GeneralUnitType GradientX2Units
    {
        get => ContainedLineArc.GradientX2Units;
        set
        {
            ContainedLineArc.GradientX2Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientY2Units"/>
    public Gum.Converters.GeneralUnitType GradientY2Units
    {
        get => ContainedLineArc.GradientY2Units;
        set
        {
            ContainedLineArc.GradientY2Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientInnerRadiusUnits"/>
    public DimensionUnitType GradientInnerRadiusUnits
    {
        get => ContainedLineArc.GradientInnerRadiusUnits;
        set
        {
            ContainedLineArc.GradientInnerRadiusUnits = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="IShapeGradientProperties.GradientOuterRadiusUnits"/>
    public DimensionUnitType GradientOuterRadiusUnits
    {
        get => ContainedLineArc.GradientOuterRadiusUnits;
        set
        {
            ContainedLineArc.GradientOuterRadiusUnits = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Initializes a new raylib <c>ArcRuntime</c>. Constructor defaults mirror the Skia/Apos
    /// branch so cross-backend sample code starts from the same baseline (Width = Height = 100,
    /// SweepAngle = 90, Thickness = 10, Color = White, dropshadow off but pre-seeded with a
    /// 3 px Y offset/blur). Pass <c>fullInstantiation = false</c> only when constructing through
    /// deserialization.
    /// </summary>
    public ArcRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
            LineArc arc = new();
            SetContainedObject(arc);
            containedLineArc = arc;

            Width = 100;
            Height = 100;
            Thickness = 10;
            StartAngle = 0;
            SweepAngle = 90;

            // Issue #3454 — seed the gradient second stop + axis to match the Skia/Apos branch's
            // ctor so cross-backend sample code starts from the same baseline (yellow second stop,
            // axis running to the bottom-right corner of the default 100x100 bounds). The gradient
            // start follows the primary Color (White) via PreRender; UseGradient defaults off.
            Red2 = 255;
            Green2 = 255;
            Blue2 = 0;
            GradientX2 = 100;
            GradientY2 = 100;

            // Pre-seed dropshadow offset/blur so toggling HasDropshadow = true at runtime
            // produces a visible shadow without further setup — same default the Skia/Apos
            // branch lands via the SkiaShapeRuntime/AposShapeRuntime constructor. Blur is the tool's
            // authored default (isotropic 3, #7299).
            DropshadowOffsetX = 0;
            DropshadowOffsetY = 3;
            DropshadowBlur = 3;
        }
    }

    /// <summary>
    /// Pushes the stroke thickness to the contained <see cref="LineArc"/> each frame, resolving
    /// <see cref="StrokeWidthUnits"/> against the current camera zoom so a ScreenPixel-unit
    /// thickness holds its on-screen pixel width regardless of zoom. Mirrors the raylib
    /// <see cref="CircleRuntime.PreRender"/> pattern.
    /// </summary>
    public override void PreRender()
    {
        float thickness = _thickness;
        if (_strokeWidthUnits == DimensionUnitType.ScreenPixel)
        {
            var camera = GetPreRenderCamera();
            if (camera != null)
            {
                thickness /= camera.Zoom;
            }
        }
        // Issue #3183 — raylib shape strokes get NO AA compensation: the geometric width IS the
        // visible width (MSAA adds none). The arc band is a DrawRing filled annulus already at the
        // nominal Thickness, so the band width is pushed straight through. See
        // RectangleRuntime.PreRender for the full rationale.
        ContainedLineArc.Thickness = thickness;

        // Issue #3454 / #3009 — the gradient START is the arc's primary body Color, not a standalone
        // slot. Mirror it into the renderable's Color1 each frame so the start stop follows the body
        // regardless of how Color was set (state change, animation, .gumx load). Matches the Skia/Apos
        // branch's PreRender, which syncs ContainedArc.Red1/Green1/Blue1/Alpha1 from the body color.
        ContainedLineArc.Color1 = ContainedLineArc.Color;
    }

    /// <inheritdoc/>
    public override GraphicalUiElement Clone()
    {
        ArcRuntime toReturn = (ArcRuntime)base.Clone();
        // Drop the cached renderable reference so the clone re-resolves it against its own
        // RenderableComponent on next access. Same pattern as the Skia/Apos branch's Clone.
        toReturn.containedLineArc = null!;
        return toReturn;
    }
}
#else
/// <summary>
/// Runtime that draws a circular arc inscribed in its Width x Height bounds. Arcs are always
/// stroked — there is no fill mode. Use <see cref="Thickness"/> to control how thick the band
/// is; thickness ranges from "thin line tracing the curve" all the way up to "pie wedge filling
/// the bounds" (see the <see cref="Thickness"/> docs for the wedge configuration).
/// </summary>
/// <remarks>
/// On MonoGame, KNI and FNA the arc is a plain solid band without anti-aliasing. With the optional Gum.Shapes
/// package it also draws <see cref="IsEndRounded"/>, gradients, dropshadows, dashes and blends; without the
/// package those properties keep their values and draw nothing.
/// </remarks>
public class ArcRuntime
#if SKIA
    : SkiaShapeRuntime
#else
    : CoreShapeRuntime
#endif
{
    #region Contained Renderable
#if SKIA
    protected override RenderableShapeBase ContainedRenderable => ContainedArc;
#else
    ArcValues? _values;

    internal override IShapeValues ShapeValues =>
        ContainedArc as IShapeValues ?? (_values ??= new ArcValues(ContainedArc));

    /// <inheritdoc/>
    protected override void OnContainedObjectSet(IRenderable? containedObject) =>
        PreRenderOwnership.Assign(containedObject, this);
#endif

    ContainedArcType? _containedArc;
    ContainedArcType ContainedArc
    {
        get
        {
            _containedArc ??= this.RenderableComponent as ContainedArcType
                ?? throw new System.InvalidOperationException(
                    $"{nameof(ArcRuntime)} has no Arc renderable. Construct it with fullInstantiation: true or call SetContainedObject first.");
            return _containedArc;
        }
    }
    #endregion

    /// <summary>
    /// Width of the stroked band that traces the arc curve, in pixels. <c>Thickness</c> is the
    /// canonical user-facing name for this value on arcs — it's the variable name the Gum tool
    /// persists in <c>.gumx</c> projects and the one shown in the Variables grid. <see cref="StrokeWidth"/>
    /// is an alias for cross-shape code consumers and is marked obsolete on <c>ArcRuntime</c> to
    /// steer callers toward <c>Thickness</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Façade</b></para>
    /// <para>
    /// Routes to the same backing field as <see cref="StrokeWidth"/> on the base shape runtime.
    /// There is no second storage location; setting either name is byte-for-byte identical. The
    /// runtime holds the value (not the renderable) so <c>PreRender</c> can apply
    /// <c>StrokeWidthUnits</c> (e.g. ScreenPixel zoom scaling) each frame before pushing the
    /// resolved value to the renderable.
    /// </para>
    /// <para><b>Visual progression as Thickness grows</b></para>
    /// <para>
    /// Arcs render as a stroked band centered on a curve inscribed in the bounding box. The
    /// stroke is inset by half its width (<c>RenderableShapeBase.IsOffsetAppliedForStroke</c>),
    /// so the curve's radius shrinks as <c>Thickness</c> grows. For a square arc with
    /// <c>Width = Height = W</c>:
    /// </para>
    /// <list type="bullet">
    /// <item><b>Thin (e.g. Thickness = 2)</b>: a fine line tracing the curve. Use for outlined rings.</item>
    /// <item><b>Medium (e.g. Thickness = W / 8)</b>: the chunky band most progress-ring / dial UIs want.</item>
    /// <item><b>Thickness = W / 2</b>: the band's inner edge collapses to a point at center and
    /// the butt-end caps become radial edges — the arc renders as a true pie wedge (a circular
    /// sector) filling the bounding box. This is the supported path to a "filled wedge" arc.
    /// Set <see cref="IsEndRounded"/> = false (the default) for a clean wedge; rounded caps
    /// distort the wedge corners.</item>
    /// <item><b>Thickness &gt; W / 2</b>: undefined. The internal curve would have negative
    /// radius; Skia/Apos behavior in that regime is not specified. Clamp at <c>W / 2</c>.</item>
    /// </list>
    /// <para><b>Gradient interaction</b></para>
    /// <para>
    /// Setting <c>UseGradient</c> = true (after seeding gradient colors
    /// and endpoints) applies the gradient to the stroke band at any Thickness — including at
    /// <c>Thickness = W / 2</c>, which produces a gradient-filled pie wedge.
    /// </para>
    /// </remarks>
    public float Thickness
    {
        get => base.StrokeWidth;
        set
        {
            base.StrokeWidth = value;
            // Thickness is its own variable; the base StrokeWidth setter only reports StrokeWidth.
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Obsolete on <c>ArcRuntime</c> — use <see cref="Thickness"/>. Both properties route to the
    /// same backing field, so existing code using <c>StrokeWidth</c> still works; the obsolete
    /// marker exists to point new callers at the canonical user-facing name. The Gum tool
    /// persists this value as "Thickness" in <c>.gumx</c> projects and surfaces only that name
    /// in the Variables grid; <c>StrokeWidth</c> is a cross-shape technical alias inherited
    /// from the base shape runtime.
    /// </summary>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use Thickness instead — it's the canonical user-facing name for arc stroke weight and the variable name the Gum tool persists. StrokeWidth still works (same backing field) but new code should prefer Thickness. Will become an error in May 2027.")]
    public new float StrokeWidth
    {
        get => base.StrokeWidth;
        set => base.StrokeWidth = value;
    }

    /// <summary>
    /// Gets or sets the angle, in degrees, at which the arc begins. A value of 0 points to the right,
    /// and increasing values sweep counter-clockwise.
    /// </summary>
    public float StartAngle
    {
        get => ContainedArc.StartAngle;
        set
        {
            ContainedArc.StartAngle = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets how far the arc sweeps from <see cref="StartAngle"/>, in degrees. A value of
    /// 360 produces a full ring.
    /// </summary>
    public float SweepAngle
    {
        get => ContainedArc.SweepAngle;
        set
        {
            ContainedArc.SweepAngle = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether the ends of the arc are rounded. If true, the arc has rounded caps;
    /// if false, the ends are flat. Defaults to false on both backends as of issue #2728 - see
    /// <c>docs/gum-tool/upgrading/migrating-to-2026-may.md</c>. Existing Apos consumers who relied
    /// on the prior rounded default must set this to true explicitly.
    /// </summary>
    public bool IsEndRounded
    {
        get => ContainedArc.IsEndRounded;
        set
        {
            ContainedArc.IsEndRounded = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Isotropic blur radius in pixels for the dropshadow. The user-facing arc surface mirrors
    /// industry convention (CSS <c>box-shadow</c>, Figma, Photoshop) where blur is a single
    /// scalar (#2949); this pushes the value to both inherited per-axis fields. Skia natively
    /// supports per-axis blur, so the per-axis members remain functional but are deprecated on
    /// the arc surface (see below). Reading returns the X axis.
    /// </summary>
    public float DropshadowBlur
    {
        get => base.DropshadowBlurX;
        set
        {
            base.DropshadowBlurX = value;
            base.DropshadowBlurY = value;
            // DropshadowBlur is its own variable; the base per-axis setters report DropshadowBlurX/Y.
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Deprecated on <c>ArcRuntime</c> — use <see cref="DropshadowBlur"/> (scalar). Kept
    /// functional (forwards to the inherited per-axis blur) for back-compat; the arc surface is
    /// moving to a single isotropic blur. Per-axis blur stays as the real API on the legacy Skia
    /// shapes (<c>RoundedRectangleRuntime</c> / <c>ColoredCircleRuntime</c>).
    /// </summary>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use DropshadowBlur (scalar). Per-axis blur is deprecated on ArcRuntime; the arc dropshadow blur is a single isotropic value. Will become an error in May 2027.")]
    public new float DropshadowBlurX
    {
        get => base.DropshadowBlurX;
        set => base.DropshadowBlurX = value;
    }

    /// <inheritdoc cref="DropshadowBlurX"/>
    // Obsoleted November 2026; becomes a compile error (error: true) in May 2027; not removed. See #7526.
    [Obsolete("Use DropshadowBlur (scalar). Per-axis blur is deprecated on ArcRuntime; the arc dropshadow blur is a single isotropic value. Will become an error in May 2027.")]
    public new float DropshadowBlurY
    {
        get => base.DropshadowBlurY;
        set => base.DropshadowBlurY = value;
    }

    // Issue #3009 — Arc's gradient START stop is now its primary Color (the unified "gradient start
    // = body color" model that Circle/Rectangle adopt via SyncGradientStartToBody). The legacy
    // standalone gradient-start surface (Color1 / Red1 / Green1 / Blue1 / Alpha1) is kept only as
    // [Obsolete] back-compat shims that map onto the primary Color, so old code compiles and old
    // .gumx data — which set these channels independently — keeps loading (see
    // CustomSetPropertyOnRenderable and the migration loss-case analysis on issue #3009). The
    // obsoletes are slated for removal ~Nov 2026, after which Color1 leaves Arc entirely. The
    // renderable's gradient-start channels are kept in lockstep with the primary color in PreRender.

    /// <summary>Obsolete: Arc's gradient start is its primary <c>Color</c>; this maps onto Color for back-compat. See issue #3009.</summary>
    [Obsolete("Arc's gradient start is now its primary Color — set Color (or Red/Green/Blue/Alpha) instead. Color1 maps onto Color for backward compatibility and will be removed ~Nov 2026. See issue #3009.")]
#if SKIA
    public new SKColor Color1
    {
        get => new SKColor((byte)Red, (byte)Green, (byte)Blue, (byte)Alpha);
        set { Red = value.Red; Green = value.Green; Blue = value.Blue; Alpha = value.Alpha; }
    }
#else
    public new Microsoft.Xna.Framework.Color Color1
    {
        get => new Microsoft.Xna.Framework.Color(Red, Green, Blue, Alpha);
        set { Red = value.R; Green = value.G; Blue = value.B; Alpha = value.A; }
    }
#endif

    /// <inheritdoc cref="Color1"/>
    [Obsolete("Arc's gradient start is now its primary Color — set Color (or Red) instead. Red1 maps onto Color for backward compatibility and will be removed ~Nov 2026. See issue #3009.")]
    public new int Red1
    {
        get => Red;
        set
        {
            Red = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="Color1"/>
    [Obsolete("Arc's gradient start is now its primary Color — set Color (or Green) instead. Green1 maps onto Color for backward compatibility and will be removed ~Nov 2026. See issue #3009.")]
    public new int Green1
    {
        get => Green;
        set
        {
            Green = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="Color1"/>
    [Obsolete("Arc's gradient start is now its primary Color — set Color (or Blue) instead. Blue1 maps onto Color for backward compatibility and will be removed ~Nov 2026. See issue #3009.")]
    public new int Blue1
    {
        get => Blue;
        set
        {
            Blue = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="Color1"/>
    [Obsolete("Arc's gradient start is now its primary Color — set Color (or Alpha) instead. Alpha1 maps onto Color for backward compatibility and will be removed ~Nov 2026. See issue #3009.")]
    public new int Alpha1
    {
        get => Alpha;
        set
        {
            Alpha = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Red1/Green1/Blue1/Alpha1 are aliases of Red/Green/Blue/Alpha (see above), so a channel assigned in code,
    /// or a Color, also changes the alias a variable reference may read (#6410). The reverse direction is
    /// covered because the alias setters assign the channel.
    /// </summary>
    protected override void NotifyPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string propertyName = null!)
    {
        base.NotifyPropertyChanged(propertyName);
        switch (propertyName)
        {
            case "Red":
                base.NotifyPropertyChanged("Red1");
                break;
            case "Green":
                base.NotifyPropertyChanged("Green1");
                break;
            case "Blue":
                base.NotifyPropertyChanged("Blue1");
                break;
            case "Alpha":
                base.NotifyPropertyChanged("Alpha1");
                break;
            case "Color":
                base.NotifyPropertyChanged("Red1");
                base.NotifyPropertyChanged("Green1");
                base.NotifyPropertyChanged("Blue1");
                base.NotifyPropertyChanged("Alpha1");
                break;
        }
    }

    /// <inheritdoc/>
    public override void PreRender()
    {
        base.PreRender();
        // Issue #3009 — mirror the primary Color into the renderable's gradient-start channels each
        // frame so the gradient start follows the body color regardless of how it was set (legacy
        // Color1/Red1 shims, state changes, animation, or .gumx load via CustomSetPropertyOnRenderable).
#if SKIA
        Arc values = ContainedArc;
#else
        IShapeValues values = ShapeValues;
#endif
        values.Red1 = values.Red;
        values.Green1 = values.Green;
        values.Blue1 = values.Blue;
        values.Alpha1 = values.Alpha;
    }

    /// <summary>
    /// Initializes a new ArcRuntime. When <paramref name="fullInstantiation"/> is true (the
    /// default), the renderable that draws the arc is created and default values are applied
    /// (Width = Height = 100, StartAngle = 0, SweepAngle = 90, IsEndRounded = false,
    /// Thickness = 10, Color = White). Pass false only when the runtime is being constructed by
    /// deserialization, which sets up the renderable separately.
    /// </summary>
    public ArcRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
#if SKIA
            SetContainedObject(new Arc());
#pragma warning disable CS0618 // Color is obsolete; migration to FillColor/StrokeColor tracked in #2790 (depends on two-slot composition).
            this.Color = SKColors.White;
#pragma warning restore CS0618
#else
            SetContainedObject(RenderableRegistry.Create<IArcRenderable>(this) ?? new DefaultArcRenderable());
            this.Color = Microsoft.Xna.Framework.Color.White;
#endif

            Width = 100;
            Height = 100;

            // Seed the runtime auto-property so PreRender pushes the legacy Arc default (10) to
            // the renderable instead of overwriting it with 0. Thickness === StrokeWidth (same
            // backing field); using Thickness here matches the canonical user-facing name.
            Thickness = 10;

            // IsEndRounded intentionally left at the renderable's default of false. Locked in
            // unification (issue #2728) - this is a visible behavior change for Apos consumers
            // who relied on the previous rounded-caps default. See migration doc for details.

            StartAngle = 0;
            SweepAngle = 90;

            // Issue #3009 — the gradient start is the primary Color (White, set above) and is
            // synced into the renderable's start channels in PreRender, so the old explicit
            // Red1/Green1/Blue1 = 255 seed is no longer needed. Color2 (the second stop) remains
            // an independent standalone gradient color.
            Red2 = 255;
            Green2 = 255;
            Blue2 = 0;

            GradientX2 = 100;
            GradientY2 = 100;

            DropshadowAlpha = 255;
            DropshadowRed = 0;
            DropshadowGreen = 0;
            DropshadowBlue = 0;

            DropshadowOffsetX = 0;
            DropshadowOffsetY = 3;
            // The tool's authored default: isotropic blur 3 (#7299).
            DropshadowBlur = 3;
        }
    }

    public override GraphicalUiElement Clone()
    {
        var toReturn = (ArcRuntime)base.Clone();

        // Reset the cached renderable reference so the clone re-resolves it from its own
        // RenderableComponent rather than holding a reference to the source instance's renderable.
        toReturn._containedArc = null;
#if !SKIA
        toReturn._values = toReturn.RenderableComponent is IArcRenderable arc ? _values?.CloneFor(arc) : null;
#endif

        return toReturn;
    }
}
#endif
