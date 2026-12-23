using Gum.Converters;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using SkiaGum.Renderables;
using SkiaSharp;
using System;

#if FRB
namespace SkiaGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// Base class for Skia shape runtimes (Circle, RoundedRectangle, Arc, Polygon, ColoredCircle,
/// etc.). Holds the cross-cutting solid/gradient/stroke/dropshadow accessors that pass through
/// to the underlying <see cref="RenderableShapeBase"/>, and (since issue #2790) provides the
/// two-slot fill+stroke composition model for derived runtimes that want to draw both layers
/// of a shape simultaneously.
/// </summary>
/// <remarks>
/// <para><b>Two-slot composition recipe (issue #2790)</b></para>
/// <para>
/// A derived runtime opts in to two-slot composition so a single instance can render a filled
/// disk AND a stroked outline at the same time, matching the XNA-like backends' <c>_fill</c> +
/// <c>_stroke</c> model. The Skia renderable is single-slot (one <c>RenderableShapeBase</c>
/// chooses fill or stroke via <c>IsFilled</c>), so composition is built up at the runtime
/// layer by wiring two renderable instances:
/// </para>
/// <list type="number">
/// <item>
/// In the runtime's constructor, after <c>SetContainedObject(fillSlot)</c>, call
/// <see cref="SetStrokeRenderable"/> with a second renderable instance. The base wires it as
/// a child of the fill so the Skia renderer draws fill first, then stroke on top.
/// </item>
/// <item>
/// Override <see cref="GraphicalUiElement.Clone"/> on the derived runtime: call
/// <see cref="ReplaceStrokeRenderableForClone"/> on the clone with a fresh instance (its
/// <see cref="StrokeRenderable"/> field was shallow-copied via MemberwiseClone and still points
/// at the source's stroke). See
/// <c>CircleRuntime.Clone</c> (Skia branch) for the canonical example.
/// </item>
/// <item>
/// User-facing color routing is automatic: <see cref="FillColor"/> writes to the fill slot,
/// <see cref="StrokeColor"/> writes to the stroke slot. Either can be set to <c>null</c> to
/// hide that slot independently.
/// </item>
/// <item>
/// Stroke-flavored properties (<see cref="StrokeWidth"/>, <see cref="StrokeDashLength"/>,
/// <see cref="StrokeGapLength"/>) route to <see cref="StrokeTarget"/>, which prefers the
/// stroke slot when two-slot is engaged.
/// </item>
/// <item>
/// Gradient on a slot is silenced when the slot's color is <c>null</c> — see
/// <c>RefreshSlotGradients</c>. Without this gate <c>SKPaint.Shader</c> would draw a gradient
/// over the alpha-0 color anyway, defeating the "null = invisible" contract.
/// </item>
/// <item>
/// Dropshadow is live-routed each frame in <see cref="PreRender"/> via
/// <c>DropshadowTarget</c> (fill if FillColor is set, else stroke). Drawing the shadow on
/// both slots would visibly double up.
/// </item>
/// <item>
/// PreRender mirrors the runtime's <c>Width</c> / <c>Height</c> onto the stroke slot each
/// frame because the stroke is a plain renderable (not a layout-aware
/// <see cref="GraphicalUiElement"/>) and won't auto-track its parent's size.
/// </item>
/// </list>
/// <para>
/// Runtimes that don't opt in stay on the legacy single-slot model where fill and stroke
/// share one renderable's color + IsFilled toggle (last non-null setter wins). Most other
/// Skia shape runtimes (Arc, ColoredCircle, Line, LineGrid) are
/// still single-slot; opting them in is a per-runtime change following the recipe above.
/// </para>
/// <para>
/// The MG/XNA-like backends use a different mechanism — <c>RenderableRegistry</c> resolves
/// fill and stroke slots via factories at construction (see <c>AposShapeRuntime</c>) — but
/// the resulting runtime API surface is identical, by design.
/// </para>
/// </remarks>
public abstract class SkiaShapeRuntime : InteractiveGue, IShapeGradientProperties
{
    protected abstract RenderableShapeBase ContainedRenderable { get; }

    /// <summary>
    /// Optional second renderable used to draw the stroke when a runtime opts into the two-slot
    /// fill+stroke composition model (issue #2790). When non-null, <see cref="ContainedRenderable"/>
    /// acts as the fill slot and this instance — added as a child of the fill so the renderer
    /// draws fill before stroke — acts as the stroke slot. When null, the runtime stays on the
    /// legacy single-slot model: stroke and fill share the contained renderable's color + IsFilled
    /// toggle, last non-null setter wins.
    /// </summary>
    protected RenderableShapeBase? StrokeRenderable { get; private set; }

    /// <summary>
    /// Clears the cached stroke-slot reference, intended for derived <see cref="GraphicalUiElement.Clone"/>
    /// overrides. After cloning, the new instance's <see cref="StrokeRenderable"/> still points at
    /// the source's stroke (MemberwiseClone shallow-copies fields); the clone is then responsible
    /// for re-registering its own stroke via <see cref="SetStrokeRenderable"/>.
    /// </summary>
    protected void ClearStrokeRenderable() => StrokeRenderable = null;

    /// <summary>
    /// Renderable that stroke-flavored properties (StrokeWidth, StrokeDashLength, StrokeGapLength)
    /// route to. Resolves to <see cref="StrokeRenderable"/> when two-slot composition is engaged,
    /// otherwise to <see cref="ContainedRenderable"/> so single-slot runtimes keep their existing
    /// behavior.
    /// </summary>
    protected RenderableShapeBase StrokeTarget => StrokeRenderable ?? ContainedRenderable;

    /// <summary>
    /// Opts this runtime into two-slot fill+stroke composition (issue #2790) by registering a
    /// dedicated stroke renderable alongside the existing contained fill renderable. Must be
    /// called after <see cref="GraphicalUiElement.SetContainedObject"/> so that the fill slot
    /// exists to parent the stroke under. The stroke is forced to <c>IsFilled = false</c> and
    /// becomes a child of the fill — the renderer draws parent before children, so the visual
    /// order is fill under stroke under user-added children.
    /// </summary>
    protected void SetStrokeRenderable(RenderableShapeBase strokeRenderable)
    {
        StrokeRenderable = strokeRenderable;
        strokeRenderable.IsFilled = false;
        strokeRenderable.IsPairedStroke = true;
        strokeRenderable.Blend = ContainedRenderable.Blend;
        // Setting Parent walks the RenderableShapeBase setter which appends to fill's Children
        // collection, so the Skia Renderer's hierarchy walk reaches it after the fill draws.
        strokeRenderable.Parent = ContainedRenderable;
    }

    /// <summary>
    /// Gives a clone its own stroke slot, for derived <see cref="GraphicalUiElement.Clone"/> overrides. The
    /// clone's <see cref="StrokeRenderable"/> still points at the source's stroke (MemberwiseClone copies the
    /// field), so this drops it, registers <paramref name="strokeRenderable"/> under the clone's fill, and
    /// pushes the clone's <see cref="StrokeColor"/> into it.
    /// </summary>
    protected void ReplaceStrokeRenderableForClone(RenderableShapeBase strokeRenderable)
    {
        ClearStrokeRenderable();
        SetStrokeRenderable(strokeRenderable);
        StrokeColor = StrokeColor;
    }

    /// <summary>
    /// Applies <see cref="UseGradient"/> to the ACTIVE body slot only: the fill when a fill is
    /// present, the stroke only when there is no fill. Issue #4029 follow-up — corrects the prior
    /// #2790/#2956 contract, which applied the gradient to both slots whenever both were "active"
    /// (fill lit up AND StrokeWidth > 0). On Skia that put the identical gradient on the stroke
    /// too, making it visually indistinguishable from the fill underneath at the boundary — no
    /// visible outline, even though the user never asked for a gradient stroke. The corrected
    /// contract mirrors <c>LineCircle.WillRenderStroke</c> / <c>LineRectangle.WillRenderStroke</c>
    /// on raylib: a fill's gradient never hides an independently-colored stroke, which keeps
    /// rendering as a plain solid ring on top of the gradient.
    /// </summary>
    void RefreshSlotGradients()
    {
        if (StrokeRenderable != null)
        {
            // Two-slot: gated so a gradient lights up only the active body slot (issue #2790,
            // #2938: fill activity is IsFilled, stroke activity is StrokeWidth > 0), and only the
            // fill when both are active (issue #4029 -- see remarks above).
            ContainedRenderable.UseGradient = _useGradient && _isFilled;
            StrokeRenderable.UseGradient = _useGradient && StrokeWidth > 0 && !_isFilled;
        }
        else
        {
            // Single-slot: the contained renderable IS the active slot regardless of whether
            // the user routed through the legacy Color setter, FillColor, or StrokeColor.
            // Gating here on FillColor / IsFilled silently suppressed gradients on every
            // single-slot shape used via the legacy Color API (Arc, RoundedRectangle, Polygon,
            // ColoredCircle, Line, LineGrid) — that was a regression from #2790; this branch
            // restores the pre-#2790 pass-through.
            ContainedRenderable.UseGradient = _useGradient;
        }
    }

    // Issue #3009 — in two-slot mode (Circle/Rectangle) the gradient START stop is the slot's own
    // solid body color: the fill slot mirrors FillColor, the stroke slot mirrors StrokeColor into
    // its Red1/Green1/Blue1/Alpha1. This removes the solid↔gradient color jump when toggling
    // UseGradient (the start already equals the color the shape was showing) and converges the
    // dropshadow alpha onto the gradient start. Legacy single-slot shapes (Arc, RoundedRectangle,
    // ColoredCircle, Polygon, ...) are NOT two-slot, so they keep their explicit standalone Color1
    // (set through the base Color1 / Red1.. members) and this is a no-op for them.
    void SyncGradientStartToBody()
    {
        if (StrokeRenderable == null)
        {
            return;
        }
        ContainedRenderable.Red1 = _fillColor.Red;
        ContainedRenderable.Green1 = _fillColor.Green;
        ContainedRenderable.Blue1 = _fillColor.Blue;
        ContainedRenderable.Alpha1 = _fillColor.Alpha;

        StrokeRenderable.Red1 = _strokeColor.Red;
        StrokeRenderable.Green1 = _strokeColor.Green;
        StrokeRenderable.Blue1 = _strokeColor.Blue;
        StrokeRenderable.Alpha1 = _strokeColor.Alpha;
    }

    #region Solid colors

    public virtual int Alpha
    {
        get => BodyColor.Alpha;
        set
        {
            SetBodyColors(_fillColor.WithAlpha((byte)value), _strokeColor.WithAlpha((byte)value));
            NotifyPropertyChanged();
        }
    }

    public virtual int Blue
    {
        get => BodyColor.Blue;
        set
        {
            SetBodyColors(_fillColor.WithBlue((byte)value), _strokeColor.WithBlue((byte)value));
            NotifyPropertyChanged();
        }
    }

    public virtual int Green
    {
        get => BodyColor.Green;
        set
        {
            SetBodyColors(_fillColor.WithGreen((byte)value), _strokeColor.WithGreen((byte)value));
            NotifyPropertyChanged();
        }
    }

    public virtual int Red
    {
        get => BodyColor.Red;
        set
        {
            SetBodyColors(_fillColor.WithRed((byte)value), _strokeColor.WithRed((byte)value));
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Obsolete: use <see cref="FillColor"/> or <see cref="StrokeColor"/>. Legacy member that
    /// writes the contained renderable's color slot directly without distinguishing fill from
    /// stroke. The new fill/stroke split (issue #2785) matches the surface of
    /// <c>CircleRuntime</c> on the XNA-likes and is the going-forward API.
    /// </summary>
    [Obsolete("Use FillColor or StrokeColor instead. See issue #2785; full fill+stroke composition arrives in #2790.")]
    public SKColor Color
    {
        get => SolidColor;
        set
        {
            SolidColor = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The color behind the obsolete <see cref="Color"/>: the contained renderable's color slot.
    /// A runtime whose <see cref="Color"/> means something narrower (PolygonRuntime: the outline)
    /// overrides this so every reference reads and writes the same color.
    /// </summary>
    protected virtual SKColor SolidColor
    {
        get => BodyColor;
        set => SetBodyColors(value, value);
    }

    // The colors live in _fillColor and _strokeColor; the renderables only show them. A single-slot shape
    // shows one at a time, as an outline once StrokeColor or IsFilled = false is assigned (#9531).
    bool _showsStrokeColor;

    // What the single-color members (Color, Red..Alpha) read.
    SKColor BodyColor => StrokeRenderable == null && _showsStrokeColor ? _strokeColor : _fillColor;

    // The single-color members color the shape whether it is filled or outlined, as on MonoGame, so on a
    // single-slot shape they write both colors. A separate stroke slot keeps its own color.
    void SetBodyColors(SKColor fill, SKColor stroke)
    {
        _fillColor = fill;
        if (StrokeRenderable == null)
        {
            _strokeColor = stroke;
        }
        PushBodyColor();
    }

    void PushBodyColor() =>
        ContainedRenderable.Color = StrokeRenderable != null && !_isFilled ? SKColor.Empty : BodyColor;

    // Starts as the contained renderable's own color; see OnContainedObjectSet.
    SKColor _fillColor;

    /// <summary>
    /// Color of the filled disk/shape. Non-nullable since issue #2938 — use <see cref="IsFilled"/>
    /// to hide the fill rather than nulling the color. When <see cref="IsFilled"/> is <c>true</c>
    /// (the default) the fill slot renders with this color; when <c>false</c> the fill slot's
    /// alpha is forced to 0 while the backing color round-trips so toggling <see cref="IsFilled"/>
    /// back on restores the previously-set color. Defaults to the shape's own starting color.
    /// </summary>
    /// <remarks>
    /// When the runtime opts into two-slot composition (issue #2790) via
    /// <see cref="SetStrokeRenderable"/>, <see cref="FillColor"/> writes only to the dedicated
    /// fill slot and renders simultaneously with <see cref="StrokeColor"/>. When the runtime
    /// stays on the legacy single-slot model, fill and stroke share the contained renderable's
    /// color + IsFilled toggle.
    /// </remarks>
    public SKColor FillColor
    {
        get => _fillColor;
        set
        {
            _fillColor = value;
            PushFillColorToSlot();
            RefreshSlotGradients();
            NotifyPropertyChanged();
            ReportLegacyColorChannels();
        }
    }

    /// <summary>
    /// The legacy channels (Red..Alpha, Red1..Alpha1) read the contained renderable, which FillColor and
    /// StrokeColor write (single-slot model, the fill slot, the gradient start that follows the body color),
    /// so their references re-read after either is assigned. A reference whose value did not change is
    /// left as it was.
    /// </summary>
    void ReportLegacyColorChannels()
    {
        foreach (string channel in LegacyColorChannels)
        {
            ReportTypedPropertyChanged(channel);
        }
    }

    static readonly string[] LegacyColorChannels =
        { "Red", "Green", "Blue", "Alpha", "Red1", "Green1", "Blue1", "Alpha1" };

    /// <summary>Red channel of <see cref="FillColor"/>.</summary>
    public int FillRed
    {
        get => _fillColor.Red;
        set
        {
            FillColor = new SKColor((byte)value, _fillColor.Green, _fillColor.Blue, _fillColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Green channel of <see cref="FillColor"/>.</summary>
    public int FillGreen
    {
        get => _fillColor.Green;
        set
        {
            FillColor = new SKColor(_fillColor.Red, (byte)value, _fillColor.Blue, _fillColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Blue channel of <see cref="FillColor"/>.</summary>
    public int FillBlue
    {
        get => _fillColor.Blue;
        set
        {
            FillColor = new SKColor(_fillColor.Red, _fillColor.Green, (byte)value, _fillColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Alpha channel of <see cref="FillColor"/>.</summary>
    public int FillAlpha
    {
        get => _fillColor.Alpha;
        set
        {
            FillColor = new SKColor(_fillColor.Red, _fillColor.Green, _fillColor.Blue, (byte)value);
            RaisePropertyChangedEvent();
        }
    }

    void PushFillColorToSlot()
    {
        if (StrokeRenderable != null)
        {
            // Two-slot: fill slot is locked to IsFilled = true; IsFilled = false alpha-0s the
            // fill slot while leaving the stroke slot untouched.
            ContainedRenderable.IsFilled = true;
        }
        else
        {
            // Single-slot legacy model: fill and stroke share the contained renderable.
            ContainedRenderable.IsFilled = _isFilled;
            _showsStrokeColor = !_isFilled;
        }
        PushBodyColor();
        // Issue #3009 — keep each slot's gradient start in lockstep with its body color (two-slot only).
        SyncGradientStartToBody();
    }

    SKColor _strokeColor = SKColors.White;

    bool _hasStartingColor;

    /// <summary>
    /// Color of the stroked outline. Non-nullable since issue #2938 — use <see cref="StrokeWidth"/>
    /// set to 0 to hide the stroke rather than nulling the color. In two-slot mode the stroke
    /// slot always renders this color; visibility is gated by <see cref="StrokeWidth"/> at draw
    /// time.
    /// </summary>
    /// <remarks>
    /// When the runtime opts into two-slot composition (issue #2790) via
    /// <see cref="SetStrokeRenderable"/>, <see cref="StrokeColor"/> writes only to the dedicated
    /// stroke slot and renders simultaneously with <see cref="FillColor"/>. When the runtime
    /// stays on the legacy single-slot model, fill and stroke share the contained renderable's
    /// color + IsFilled toggle.
    /// </remarks>
    public SKColor StrokeColor
    {
        get => _strokeColor;
        set
        {
            _strokeColor = value;
            if (StrokeRenderable != null)
            {
                StrokeRenderable.Color = value;
            }
            else
            {
                ContainedRenderable.IsFilled = false;
                _showsStrokeColor = true;
                PushBodyColor();
            }
            // Issue #3009 — keep the stroke slot's gradient start in lockstep with StrokeColor (two-slot only).
            SyncGradientStartToBody();
            RefreshSlotGradients();
            NotifyPropertyChanged();
            ReportLegacyColorChannels();
        }
    }

    /// <summary>Red channel of <see cref="StrokeColor"/>.</summary>
    public int StrokeRed
    {
        get => _strokeColor.Red;
        set
        {
            StrokeColor = new SKColor((byte)value, _strokeColor.Green, _strokeColor.Blue, _strokeColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Green channel of <see cref="StrokeColor"/>.</summary>
    public int StrokeGreen
    {
        get => _strokeColor.Green;
        set
        {
            StrokeColor = new SKColor(_strokeColor.Red, (byte)value, _strokeColor.Blue, _strokeColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Blue channel of <see cref="StrokeColor"/>.</summary>
    public int StrokeBlue
    {
        get => _strokeColor.Blue;
        set
        {
            StrokeColor = new SKColor(_strokeColor.Red, _strokeColor.Green, (byte)value, _strokeColor.Alpha);
            RaisePropertyChangedEvent();
        }
    }

    /// <summary>Alpha channel of <see cref="StrokeColor"/>.</summary>
    public int StrokeAlpha
    {
        get => _strokeColor.Alpha;
        set
        {
            StrokeColor = new SKColor(_strokeColor.Red, _strokeColor.Green, _strokeColor.Blue, (byte)value);
            RaisePropertyChangedEvent();
        }
    }
    #endregion

    #region Gradient Colors

    // Issue #2790 — gradient props mirror to BOTH slots (fill + stroke) when two-slot is engaged
    // so a single UseGradient toggle applies the gradient wherever the user has lit up a color.
    // The "active slot" gating lives in RefreshSlotGradients (driven by FillColor / StrokeColor
    // null-ness), not here — letting users set gradient endpoints up front before deciding which
    // slots will render.

    void ApplyToBothSlots(Action<RenderableShapeBase> apply)
    {
        apply(ContainedRenderable);
        if (StrokeRenderable != null) apply(StrokeRenderable);
    }

    public int Blue1
    {
        get => ContainedRenderable.Blue1;
        set
        {
            ApplyToBothSlots(r => r.Blue1 = value);
            NotifyPropertyChanged();
        }
    }

    public int Green1
    {
        get => ContainedRenderable.Green1;
        set
        {
            ApplyToBothSlots(r => r.Green1 = value);
            NotifyPropertyChanged();
        }
    }

    public int Red1
    {
        get => ContainedRenderable.Red1;
        set
        {
            ApplyToBothSlots(r => r.Red1 = value);
            NotifyPropertyChanged();
        }
    }

    public int Alpha1
    {
        get => ContainedRenderable.Alpha1;
        set
        {
            ApplyToBothSlots(r => r.Alpha1 = value);
            NotifyPropertyChanged();
        }
    }

    public SKColor Color1
    {
        get => new SKColor((byte)Red1, (byte)Green1, (byte)Blue1, (byte)Alpha1);
        set
        {
            Red1 = value.Red;
            Green1 = value.Green;
            Blue1 = value.Blue;
            Alpha1 = value.Alpha;
            NotifyPropertyChanged();
        }
    }


    public int Blue2
    {
        get => ContainedRenderable.Blue2;
        set
        {
            ApplyToBothSlots(r => r.Blue2 = value);
            NotifyPropertyChanged();
        }
    }

    public int Green2
    {
        get => ContainedRenderable.Green2;
        set
        {
            ApplyToBothSlots(r => r.Green2 = value);
            NotifyPropertyChanged();
        }
    }

    public int Red2
    {
        get => ContainedRenderable.Red2;
        set
        {
            ApplyToBothSlots(r => r.Red2 = value);
            NotifyPropertyChanged();
        }
    }

    public int Alpha2
    {
        get => ContainedRenderable.Alpha2;
        set
        {
            ApplyToBothSlots(r => r.Alpha2 = value);
            NotifyPropertyChanged();
        }
    }

    public SKColor Color2
    {
        get => new SKColor((byte)Red2, (byte)Green2, (byte)Blue2, (byte)Alpha2);
        set
        {
            Red2 = value.Red;
            Green2 = value.Green;
            Blue2 = value.Blue;
            Alpha2 = value.Alpha;
            NotifyPropertyChanged();
        }
    }

    public float GradientX1
    {
        get => ContainedRenderable.GradientX1;
        set
        {
            ApplyToBothSlots(r => r.GradientX1 = value);
            NotifyPropertyChanged();
        }
    }
    public GeneralUnitType GradientX1Units
    {
        get => ContainedRenderable.GradientX1Units;
        set
        {
            ApplyToBothSlots(r => r.GradientX1Units = value);
            NotifyPropertyChanged();
        }
    }
    public float GradientY1
    {
        get => ContainedRenderable.GradientY1;
        set
        {
            ApplyToBothSlots(r => r.GradientY1 = value);
            NotifyPropertyChanged();
        }
    }
    public GeneralUnitType GradientY1Units
    {
        get => ContainedRenderable.GradientY1Units;
        set
        {
            ApplyToBothSlots(r => r.GradientY1Units = value);
            NotifyPropertyChanged();
        }
    }

    public float GradientX2
    {
        get => ContainedRenderable.GradientX2;
        set
        {
            ApplyToBothSlots(r => r.GradientX2 = value);
            NotifyPropertyChanged();
        }
    }
    public GeneralUnitType GradientX2Units
    {
        get => ContainedRenderable.GradientX2Units;
        set
        {
            ApplyToBothSlots(r => r.GradientX2Units = value);
            NotifyPropertyChanged();
        }
    }
    public float GradientY2
    {
        get => ContainedRenderable.GradientY2;
        set
        {
            ApplyToBothSlots(r => r.GradientY2 = value);
            NotifyPropertyChanged();
        }
    }
    public GeneralUnitType GradientY2Units
    {
        get => ContainedRenderable.GradientY2Units;
        set
        {
            ApplyToBothSlots(r => r.GradientY2Units = value);
            NotifyPropertyChanged();
        }
    }

    bool _useGradient;

    /// <summary>
    /// When <c>true</c>, the gradient color/coordinate properties drive rendering instead of
    /// <see cref="FillColor"/> / <see cref="StrokeColor"/>. Issue #2790: applies independently
    /// to whichever slots are active — a slot whose color (<see cref="FillColor"/> or
    /// <see cref="StrokeColor"/>) is <c>null</c> stays invisible regardless of this flag.
    /// </summary>
    public bool UseGradient
    {
        get => _useGradient;
        set
        {
            _useGradient = value;
            RefreshSlotGradients();
            NotifyPropertyChanged();
        }
    }

    public GradientType GradientType
    {
        get => ContainedRenderable.GradientType;
        set
        {
            ApplyToBothSlots(r => r.GradientType = value);
            NotifyPropertyChanged();
        }
    }

    public float GradientInnerRadius
    {
        get => ContainedRenderable.GradientInnerRadius;
        set
        {
            ApplyToBothSlots(r => r.GradientInnerRadius = value);
            NotifyPropertyChanged();
        }
    }

    public DimensionUnitType GradientInnerRadiusUnits
    {
        get => ContainedRenderable.GradientInnerRadiusUnits;
        set
        {
            ApplyToBothSlots(r => r.GradientInnerRadiusUnits = value);
            NotifyPropertyChanged();
        }
    }

    public float GradientOuterRadius
    {
        get => ContainedRenderable.GradientOuterRadius;
        set
        {
            ApplyToBothSlots(r => r.GradientOuterRadius = value);
            NotifyPropertyChanged();
        }
    }

    public DimensionUnitType GradientOuterRadiusUnits
    {
        get => ContainedRenderable.GradientOuterRadiusUnits;
        set
        {
            ApplyToBothSlots(r => r.GradientOuterRadiusUnits = value);
            NotifyPropertyChanged();
        }
    }



    #endregion

    #region Filled/Stroke

    bool _isFilled = true;

    /// <summary>
    /// Gates fill rendering. When <c>true</c> (the default since issue #2938) the fill slot is
    /// painted with <see cref="FillColor"/>; when <c>false</c> the fill slot's alpha is forced
    /// to 0 so only the stroke draws. A single-slot shape then draws its outline with
    /// <see cref="StrokeColor"/>. Mirrors the XNALIKE <c>CircleRuntime.IsFilled</c> gate.
    /// Stroke visibility is gated separately by <see cref="StrokeWidth"/> (0 hides stroke).
    /// </summary>
    public bool IsFilled
    {
        get => _isFilled;
        set
        {
            _isFilled = value;
            PushFillColorToSlot();
            RefreshSlotGradients();
            NotifyPropertyChanged();
        }
    }

    // This should NOT modify the contained renderable stroke width directly.
    // Rather it should be a value that does not affect the underlying object until
    // pre-render happens where the StrokeWidthUnits can be adjusted too:
    float _strokeWidth;
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            _strokeWidth = value;
            NotifyPropertyChanged();
        }
    }

    DimensionUnitType _strokeWidthUnits;
    public DimensionUnitType StrokeWidthUnits
    {
        get => _strokeWidthUnits;
        set
        {
            _strokeWidthUnits = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Pass-through to the contained renderable's anti-aliasing flag (issue #2798). Mirrors
    /// the property of the same name on the MonoGame <c>CircleRuntime</c>, which routes
    /// through <c>IAntialiasedRenderable</c>; on Skia the contained renderable is always
    /// AA-capable so the value pushes straight through. Issue #2790: when two-slot
    /// composition is engaged, the value is mirrored to the stroke slot too so a user can
    /// flip a dashed/dotted ring to crisp pixels (Win95-style) without the override silently
    /// not reaching the slot that's actually drawing the stroke.
    /// </summary>
    public bool IsAntialiased
    {
        get => ContainedRenderable.IsAntialiased;
        set
        {
            ContainedRenderable.IsAntialiased = value;
            if (StrokeRenderable != null) StrokeRenderable.IsAntialiased = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Blend mode of the shape (non-nullable; the renderable defaults to Normal). Mirrors the
    /// <c>Blend</c> property on the MonoGame <c>CircleRuntime</c> and <c>RectangleRuntime</c>. When two-slot
    /// composition is engaged the value goes to the stroke slot too, so the ring blends like the fill (#6246).
    /// </summary>
    public Gum.RenderingLibrary.Blend Blend
    {
        get => ContainedRenderable.Blend ?? Gum.RenderingLibrary.Blend.Normal;
        set
        {
            ApplyToBothSlots(r => r.Blend = value);
            NotifyPropertyChanged();
        }
    }

    public float StrokeDashLength
    {
        get => StrokeTarget.StrokeDashLength;
        set
        {
            StrokeTarget.StrokeDashLength = value;
            NotifyPropertyChanged();
        }
    }

    public float StrokeGapLength
    {
        get => StrokeTarget.StrokeGapLength;
        set
        {
            StrokeTarget.StrokeGapLength = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Dropshadow

    // Issue #2790 — dropshadow lives on backing fields and is pushed to a chosen slot in
    // PreRender so the shadow follows the user's intent: fill if FillColor is set (shadow
    // renders behind the disk and reads through any stroke on top), otherwise stroke (a
    // stroke-only ring still casts a shadow). Pushing to both would draw the shadow twice
    // and double up visibly. Single-slot legacy: the target is always ContainedRenderable.

    SKColor _dropshadowColor;

    public int DropshadowAlpha
    {
        get => _dropshadowColor.Alpha;
        set
        {
            _dropshadowColor = new SKColor(_dropshadowColor.Red, _dropshadowColor.Green, _dropshadowColor.Blue, (byte)value);
            NotifyPropertyChanged();
        }
    }

    public int DropshadowBlue
    {
        get => _dropshadowColor.Blue;
        set
        {
            _dropshadowColor = new SKColor(_dropshadowColor.Red, _dropshadowColor.Green, (byte)value, _dropshadowColor.Alpha);
            NotifyPropertyChanged();
        }
    }

    public int DropshadowGreen
    {
        get => _dropshadowColor.Green;
        set
        {
            _dropshadowColor = new SKColor(_dropshadowColor.Red, (byte)value, _dropshadowColor.Blue, _dropshadowColor.Alpha);
            NotifyPropertyChanged();
        }
    }

    public int DropshadowRed
    {
        get => _dropshadowColor.Red;
        set
        {
            _dropshadowColor = new SKColor((byte)value, _dropshadowColor.Green, _dropshadowColor.Blue, _dropshadowColor.Alpha);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Composite read/write for the dropshadow color, mirroring the same-named property on
    /// the MonoGame <c>AposShapeRuntime</c> so cross-backend sample code can set the
    /// dropshadow color in one assignment instead of four per-channel writes.
    /// </summary>
    public SKColor DropshadowColor
    {
        get => _dropshadowColor;
        set
        {
            _dropshadowColor = value;
            NotifyPropertyChanged();
        }
    }

    bool _hasDropshadow;
    public bool HasDropshadow
    {
        get => _hasDropshadow;
        set
        {
            _hasDropshadow = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowOffsetX;
    public float DropshadowOffsetX
    {
        get => _dropshadowOffsetX;
        set
        {
            _dropshadowOffsetX = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowOffsetY;
    public float DropshadowOffsetY
    {
        get => _dropshadowOffsetY;
        set
        {
            _dropshadowOffsetY = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowBlurX;
    /// <summary>
    /// Horizontal blur radius of the dropshadow, in pixels. This is the VISIBLE blur radius —
    /// roughly how far the soft falloff extends outward from the shape silhouette. A value of
    /// 0 produces a hard-edged shadow; larger values produce a softer, wider halo.
    /// </summary>
    /// <remarks>
    /// <para>Skia is the authoritative renderer for this property. The Skia paint code at
    /// <c>RenderableShapeBase.CreatePaint</c> (Runtimes/SkiaGum/Renderables/RenderableShapeBase.cs)
    /// passes <c>DropshadowBlur.GetSigma(DropshadowBlurX)</c> (0.4 times the blur) to <c>SKImageFilter.CreateDropShadow</c> as the
    /// Gaussian sigma. The sigma is chosen so the shadow reaches the user-set blur: measured outward
    /// from the shape edge, the alpha falls to about 0.4% at about <see cref="DropshadowBlurX"/> pixels.</para>
    /// <para>Other backends approximate the same visible extent without a true Gaussian shader.
    /// Treat the user-set value as "how far the shadow visibly bleeds," not as sigma: the sigma is
    /// 0.4 x the blur, so the visible reach is about 1.0 x the blur (about 2.5 x the sigma).</para>
    /// </remarks>
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set
        {
            _dropshadowBlurX = value;
            NotifyPropertyChanged();
        }
    }

    float _dropshadowBlurY;
    /// <inheritdoc cref="DropshadowBlurX"/>
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set
        {
            _dropshadowBlurY = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Renderable that receives the dropshadow each frame in <see cref="PreRender"/>. Prefer
    /// fill when FillColor is set (so the shadow renders underneath any stroke layered on top);
    /// otherwise fall back to stroke. Single-slot runtimes always pick the contained renderable.
    /// </summary>
    RenderableShapeBase DropshadowTarget =>
        StrokeRenderable == null || _isFilled
            ? ContainedRenderable
            : StrokeRenderable;

    void ApplyDropshadow()
    {
        RenderableShapeBase target = DropshadowTarget;
        target.HasDropshadow = _hasDropshadow;
        target.DropshadowColor = _dropshadowColor;
        target.DropshadowOffsetX = _dropshadowOffsetX;
        target.DropshadowOffsetY = _dropshadowOffsetY;
        target.DropshadowBlurX = _dropshadowBlurX;
        target.DropshadowBlurY = _dropshadowBlurY;

        // Clear shadow on the non-target slot so a target switch (e.g. user nulls FillColor)
        // doesn't leave a stale shadow rendering on the previous owner.
        if (StrokeRenderable != null)
        {
            RenderableShapeBase other = target == ContainedRenderable
                ? StrokeRenderable
                : ContainedRenderable;
            other.HasDropshadow = false;
        }
    }

    #endregion

    /// <summary>
    /// Passthrough to <see cref="GraphicalUiElement.SetContainedObject"/>. Exists so unified
    /// shape-runtime files (e.g. RoundedRectangleRuntime) can call the same method name as
    /// <c>AposShapeRuntime.SetContainedShape</c> (XNALIKE) without #if-gating the constructor.
    /// </summary>
    protected void SetContainedShape(RenderableShapeBase shape)
    {
        SetContainedObject(shape);
    }

    /// <summary>
    /// Binds the contained renderable's <see cref="RenderableShapeBase.OnPreRender"/> hook to this
    /// runtime's <c>PreRender(ISystemManagers)</c>, which runs <see cref="PreRender"/> with the
    /// drawing renderer's managers. A runtime added top-level via <c>AddToManagers</c>
    /// registers only its contained renderable on the Layer, so the render walk calls that
    /// renderable's <c>PreRender</c>, never this runtime's; the hook routes it back here so every
    /// derived override (corner radii, circle fill inset, arc gradient start) runs the same as
    /// when nested (issues #4367, #7975). Binding here covers every constructor and
    /// <see cref="GraphicalUiElement.Clone"/>, which assigns the cloned renderable through
    /// <see cref="GraphicalUiElement.SetContainedObject"/>.
    /// </summary>
    protected override void OnContainedObjectSet(IRenderable? containedObject)
    {
        if (containedObject is RenderableShapeBase shape)
        {
            shape.OnPreRender = PreRender;
            // The first renderable's own color is the starting color. A clone already copied its colors.
            if (!_hasStartingColor)
            {
                _hasStartingColor = true;
                _fillColor = shape.Color;
                _strokeColor = shape.Color;
            }
        }
    }

    /// <summary>
    /// The zoom that ScreenPixel units divide by during <see cref="PreRender"/>: the zoom of the
    /// camera from <see cref="GraphicalUiElement.GetPreRenderCamera"/>, or 1 when there is none.
    /// </summary>
    protected float GetPreRenderCameraZoom() => GetPreRenderCamera()?.Zoom ?? 1f;

    /// <summary>
    /// What corner radii in <paramref name="units"/> divide by during <see cref="PreRender"/>:
    /// <see cref="GetPreRenderCameraZoom"/> for ScreenPixel, otherwise 1.
    /// </summary>
    protected float GetCornerRadiusZoom(DimensionUnitType units) =>
        units == DimensionUnitType.ScreenPixel ? GetPreRenderCameraZoom() : 1f;

    /// <summary>
    /// Per-frame state shared by every Skia shape runtime: stroke width (resolving
    /// <c>StrokeWidthUnits.ScreenPixel</c>), the two-slot stroke Width/Height mirror and dropshadow
    /// routing.
    /// </summary>
    private void RefreshShapeState()
    {
        var strokeWidth = StrokeWidth;

        switch (StrokeWidthUnits)
        {
            case DimensionUnitType.Absolute:
                // do nothing
                break;
            case DimensionUnitType.ScreenPixel:
                strokeWidth /= GetPreRenderCameraZoom();
                break;
        }

        StrokeTarget.StrokeWidth = strokeWidth;

        // Two-slot composition (#2790): the stroke renderable is a plain child of the fill —
        // layout pushes Width/Height onto the fill (via SetContainedObject) but not through to
        // the stroke. Mirror the dimensions each frame so the stroke ring stays inscribed inside
        // the runtime's bounds (RenderableShapeBase.IsOffsetAppliedForStroke handles the
        // half-stroke inset inside the renderer).
        if (StrokeRenderable != null)
        {
            StrokeRenderable.Width = ContainedRenderable.Width;
            StrokeRenderable.Height = ContainedRenderable.Height;
        }

        ApplyDropshadow();
    }

    /// <summary>
    /// Pushes runtime-held state to the renderables each frame. Reached from the render walk
    /// directly when this runtime is nested, and through the contained renderable's
    /// <see cref="RenderableShapeBase.OnPreRender"/> hook when it is top-level (see
    /// <see cref="OnContainedObjectSet"/>). Does not call <c>base.PreRender()</c>: that only calls
    /// the contained renderable's <c>PreRender</c>, whose hook is this method, so it would recurse.
    /// </summary>
    public override void PreRender()
    {
        RefreshShapeState();
    }
}
