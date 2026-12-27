using Gum.Converters;
using Gum.DataTypes;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using SkiaSharp;
using System.Collections.ObjectModel;
using ToolsUtilitiesStandard.Helpers;
using Vector2 = System.Numerics.Vector2;
using Matrix = System.Numerics.Matrix4x4;
using Gum;
using System;

namespace SkiaGum.Renderables;

public class RenderableShapeBase : IRenderableIpso, IVisible, IDisposable, ICloneable
{
    /// <summary>
    /// Creates a copy for <see cref="Gum.Wireframe.GraphicalUiElement.Clone"/>. The copy has its
    /// own children collection, no parent, no <see cref="OnPreRender"/> hook, and builds its own
    /// paint on first draw. A derived shape
    /// that holds mutable reference state (such as a point list) overrides this to copy it.
    /// </summary>
    public virtual object Clone()
    {
        RenderableShapeBase clone = (RenderableShapeBase)MemberwiseClone();
        clone.mChildren = new();
        clone.mParent = null;
        // The copied paint reference belongs to the source, so drop it rather than dispose it.
        clone._cachedPaint = null;
        clone._shadowPaint = null;
        clone._shadowMaskFilter = null;
        clone._shadowOnlyFilter = null;
        clone.CachedOutline = null;
        clone._layerPaint = null;
        clone._paintToReuse = null;
        clone.NeedsUpdate = true;
        // The hook targets the source's runtime; the clone's runtime rebinds its own.
        clone.OnPreRender = null;
        return clone;
    }

    #region Fields/Properties

    SKColor _color = SKColors.Red;
    public SKColor Color
    {
        get => _color;
        set
        {
            if (_color != value)
            {
                _color = value;
                ClearCachedPaint();
            }
        }
    }

    public int Alpha
    {
        get => Color.Alpha;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, this.Color.Blue, (byte)value);
        }
    }

    public int Blue
    {
        get => Color.Blue;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, (byte)value, this.Color.Alpha);
        }
    }

    public int Green
    {
        get => Color.Green;
        set
        {
            this.Color = new SKColor(this.Color.Red, (byte)value, this.Color.Blue, this.Color.Alpha);
        }
    }

    public int Red
    {
        get => Color.Red;
        set
        {
            this.Color = new SKColor((byte)value, this.Color.Green, this.Color.Blue, this.Color.Alpha);
        }
    }

    Vector2 Position;
    internal protected IRenderableIpso? mParent;

    public IRenderableIpso? Parent
    {
        get { return mParent; }
        set
        {
            if (mParent != value)
            {
                if (mParent != null)
                {
                    mParent.Children.Remove(this);
                }
                mParent = value;
                if (mParent != null)
                {
                    mParent.Children.Add(this);
                }
            }
        }
    }

    internal protected ObservableCollectionNoReset<IRenderableIpso> mChildren;
    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren; }
    }

    public float X
    {
        get => Position.X;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            Position.X = value;
        }
    }

    public float Y
    {
        get { return Position.Y; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            Position.Y = value;
        }
    }

    public float Z
    {
        get;
        set;
    }

    float _width;
    public float Width
    {
        get => _width;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            var changed = _width != value;
            _width = value;
            if(changed)
            {
                NeedsUpdate = true;
                if(UseGradient)
                {
                    ClearCachedPaint();
                }
            }
        }
    }

    float _height;
    public float Height
    {
        get => _height;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            var changed = _height != value;
            _height = value;
            if(changed)
            {
                NeedsUpdate = true;
                if(UseGradient)
                {
                    ClearCachedPaint();
                }
            }
        }
    }
    public string? Name
    {
        get;
        set;
    }
    float _rotationValue;
    public float Rotation
    {
        get { return _rotationValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Rotation");
            _rotationValue = value;
        }
    }

    public bool Wrap => false;

    public bool CanRenderAt0Dimension { get; protected set; } = false;
    public bool IsOffsetAppliedForStroke { get; set; } = true;

    /// <summary>
    /// Whether the texture generated from this shape needs to be regenerated.
    /// Set to true whenever a visual property changes.
    /// </summary>
    public bool NeedsUpdate { get; set; } = true;

    /// <summary>
    /// Extra pixels needed on each horizontal side to accommodate effects like dropshadow.
    /// </summary>
    public virtual float XSizeSpillover => HasDropshadow ? DropshadowBlurX + Math.Abs(DropshadowOffsetX) : 0;

    /// <summary>
    /// Extra pixels needed on each vertical side to accommodate effects like dropshadow.
    /// </summary>
    public virtual float YSizeSpillover => HasDropshadow ? DropshadowBlurY + Math.Abs(DropshadowOffsetY) : 0;

    /// <summary>
    /// Whether the color should be applied as a multiplier during sprite rendering.
    /// False for shapes that bake color into their paint.
    /// </summary>
    public virtual bool ShouldApplyColorOnSpriteRender => false;

    /// <summary>
    /// How <see cref="Color"/> combines with a textured renderable (<c>Sprite</c>,
    /// <c>NineSlice</c>). Modulate (the default) multiplies by it, ColorTextureAlpha uses the
    /// texture only as an alpha mask, and Add adds it on top. Shapes that bake color into their paint ignore it.
    /// </summary>
    public ColorOperation ColorOperation { get; set; } = ColorOperation.Modulate;


    private bool _useGradient;
    public bool UseGradient
    {
        get => _useGradient;
        set
        {
            if (_useGradient != value)
            {
                _useGradient = value;
                ClearCachedPaint();
            }
        }
    }

    private GradientType _gradientType;
    public GradientType GradientType
    {
        get => _gradientType; 
        set
        {
            if (_gradientType != value)
            {
                _gradientType = value;
                ClearCachedPaint();
            }
        }
    }

    private int _alpha1;
    public int Alpha1
    {
        get => _alpha1; 
        set
        {
            if (_alpha1 != value)
            {
                _alpha1 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _red1;
    public int Red1
    {
        get => _red1; set
        {
            if (_red1 != value)
            {
                _red1 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _green1;
    public int Green1
    {
        get => _green1;
        set
        {
            if (_green1 != value)
            {
                _green1 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _blue1;
    public int Blue1
    {
        get => _blue1;
        set
        {
            if (_blue1 != value)
            {
                _blue1 = value;
                ClearCachedPaint();
            }
        }
    }

    private int _alpha2;
    public int Alpha2
    {
        get => _alpha2;
        set
        {
            if (_alpha2 != value)
            {
                _alpha2 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _red2;
    public int Red2
    {
        get => _red2;
        set
        {
            if (_red2 != value)
            {
                _red2 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _green2;
    public int Green2
    {
        get => _green2;
        set
        {
            if (_green2 != value)
            {
                _green2 = value;
                ClearCachedPaint();
            }
        }
    }
    private int _blue2;
    public int Blue2
    {
        get => _blue2;
        set
        {
            if (_blue2 != value)
            {
                _blue2 = value;
                ClearCachedPaint();
            }
        }
    }

    private float _gradientX1;
    public float GradientX1
    {
        get => _gradientX1;
        set
        {
            if (_gradientX1 != value)
            {
                _gradientX1 = value;
                ClearCachedPaint();
            }
        }
    }
    private GeneralUnitType _gradientX1Units;
    public GeneralUnitType GradientX1Units
    {
        get => _gradientX1Units;
        set
        {
            if (_gradientX1Units != value)
            {
                _gradientX1Units = value;
                ClearCachedPaint();
            }
        }
    }
    private float _gradientY1;
    public float GradientY1
    {
        get => _gradientY1;
        set
        {
            if (_gradientY1 != value)
            {
                _gradientY1 = value;
                ClearCachedPaint();
            }
        }
    }
    private GeneralUnitType _gradientY1Units;
    public GeneralUnitType GradientY1Units
    {
        get => _gradientY1Units;
        set
        {
            if (_gradientY1Units != value)
            {
                _gradientY1Units = value;
                ClearCachedPaint();
            }
        }
    }

    private float _gradientX2;
    public float GradientX2
    {
        get => _gradientX2;
        set
        {
            if (_gradientX2 != value)
            {
                _gradientX2 = value;
                ClearCachedPaint();
            }
        }
    }

    private GeneralUnitType _gradientX2Units;
    public GeneralUnitType GradientX2Units
    {
        get => _gradientX2Units;
        set
        {
            if (_gradientX2Units != value)
            {
                _gradientX2Units = value;
                ClearCachedPaint();
            }
        }
    }

    private float _gradientY2;
    public float GradientY2
    {
        get => _gradientY2;
        set
        {
            if (_gradientY2 != value)
            {
                _gradientY2 = value;
                ClearCachedPaint();
            }
        }
    }
    private GeneralUnitType _gradientY2Units;
    public GeneralUnitType GradientY2Units
    {
        get => _gradientY2Units;
        set
        {
            if (_gradientY2Units != value)
            {
                _gradientY2Units = value;
                ClearCachedPaint();
            }
        }
    }


    private float _gradientInnerRadius;
    public float GradientInnerRadius
    {
        get => _gradientInnerRadius;
        set
        {
            if (_gradientInnerRadius != value)
            {
                _gradientInnerRadius = value;
                ClearCachedPaint();
            }
        }
    }
    private DimensionUnitType _gradientInnerRadiusUnits;
    public DimensionUnitType GradientInnerRadiusUnits
    {
        get => _gradientInnerRadiusUnits;
        set
        {
            if (_gradientInnerRadiusUnits != value)
            {
                _gradientInnerRadiusUnits = value;
                ClearCachedPaint();
            }
        }
    }

    private float _gradientOuterRadius;
    public float GradientOuterRadius
    {
        get => _gradientOuterRadius;
        set
        {
            if (_gradientOuterRadius != value)
            {
                _gradientOuterRadius = value;
                ClearCachedPaint();
            }
        }
    }
    private DimensionUnitType _gradientOuterRadiusUnits;
    public DimensionUnitType GradientOuterRadiusUnits
    {
        get => _gradientOuterRadiusUnits;
        set
        {
            if (_gradientOuterRadiusUnits != value)
            {
                _gradientOuterRadiusUnits = value;
                ClearCachedPaint();
            }
        }
    }

    bool _isDimmed;
    public bool IsDimmed
    {
        get => _isDimmed;
        set
        {
            if (_isDimmed != value)
            {
                _isDimmed = value;
                ClearCachedPaint();
            }
        }
    }


    bool _isFilled = true;
    /// <summary>
    /// Virtual so shape-specific renderables can clamp it. <see cref="Arc"/> overrides this to
    /// always return false because Skia's <c>SKPath.AddArc</c> autocloses with a chord (a
    /// circular-segment shape nobody wants) when filled.
    /// </summary>
    public virtual bool IsFilled
    {
        get => _isFilled;
        set
        {
            if (_isFilled != value)
            {
                _isFilled = value;
                ClearCachedPaint();
            }
        }
    }

    bool _isAntialiased = true;
    /// <summary>
    /// When <c>true</c> (the default) edges are rendered with Skia's <c>SKPaint.IsAntialias</c>
    /// on, producing smooth edges. When <c>false</c> the paint is created without anti-aliasing
    /// for crisp / pixel-art rasterization (issue #2798). Surfaced on
    /// <see cref="Gum.GueDeriving.SkiaShapeRuntime"/> so that <c>CircleRuntime</c> etc. expose
    /// the same <c>IsAntialiased</c> property as their Apos.Shapes counterparts on MonoGame.
    /// </summary>
    public bool IsAntialiased
    {
        get => _isAntialiased;
        set
        {
            if (_isAntialiased != value)
            {
                if (_isAntialiased != value)
                {
                    _isAntialiased = value;
                    ClearCachedPaint();
                }
            }
        }
    }

    float _strokeWidth = 2;
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            if(value != _strokeWidth)
            {
#if FULL_DIAGNOSTICS
                if(float.IsPositiveInfinity(value))
                {
                    throw new ArgumentException("StrokeWidth cannot be set to PositiveInfinity");
                }
#endif
                if (_strokeWidth != value)
                {
                    _strokeWidth = value;
                    ClearCachedPaint();
                }
            }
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
            if (value != _strokeDashLength)
            {
                if (_strokeDashLength != value)
                {
                    _strokeDashLength = value;
                    ClearCachedPaint();
                }
            }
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
            if (value != _strokeGapLength)
            {
                if (_strokeGapLength != value)
                {
                    _strokeGapLength = value;
                    ClearCachedPaint();
                }
            }
        }
    }

    #region Dropshadow

    SKColor _dropshadowColor;

    public SKColor DropshadowColor
    {
        get => _dropshadowColor;
        set
        {
            if (_dropshadowColor != value)
            {
                _dropshadowColor = value;
                ClearCachedPaint();
            }
        }
    }

    public int DropshadowAlpha
    {
        get => DropshadowColor.Alpha;
        set
        {
            this.DropshadowColor = new SKColor(this.DropshadowColor.Red, this.DropshadowColor.Green, this.DropshadowColor.Blue, (byte)value);
        }
    }

    public int DropshadowBlue
    {
        get => DropshadowColor.Blue;
        set
        {
            this.DropshadowColor = new SKColor(this.DropshadowColor.Red, this.DropshadowColor.Green, (byte)value, this.DropshadowColor.Alpha);
        }
    }

    public int DropshadowGreen
    {
        get => DropshadowColor.Green;
        set
        {
            this.DropshadowColor = new SKColor(this.DropshadowColor.Red, (byte)value, this.DropshadowColor.Blue, this.DropshadowColor.Alpha);
        }
    }

    public int DropshadowRed
    {
        get => DropshadowColor.Red;
        set
        {
            this.DropshadowColor = new SKColor((byte)value, this.DropshadowColor.Green, this.DropshadowColor.Blue, this.DropshadowColor.Alpha);
        }
    }

    private bool _hasDropshadow;

    public bool HasDropshadow
    {
        get => _hasDropshadow;
        set
        {
            if (_hasDropshadow != value)
            {
                _hasDropshadow = value;
                ClearCachedPaint();
            }
        }
    }

    private float _dropshadowOffsetX;

    public float DropshadowOffsetX
    {
        get => _dropshadowOffsetX;
        set
        {
            if (_dropshadowOffsetX != value)
            {
                _dropshadowOffsetX = value;
                ClearCachedPaint();
            }
        }
    }

    private float _dropshadowOffsetY;

    public float DropshadowOffsetY
    {
        get => _dropshadowOffsetY;
        set
        {
            if (_dropshadowOffsetY != value)
            {
                _dropshadowOffsetY = value;
                ClearCachedPaint();
            }
        }
    }

    private float _dropshadowBlurX;

    /// <summary>
    /// Horizontal visible blur radius of the dropshadow, in pixels. Passed to
    /// <c>SKImageFilter.CreateDropShadow</c> as a sigma of 0.4 times this value (<c>DropshadowBlur.GetSigma</c>).
    /// </summary>
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set
        {
            if (_dropshadowBlurX != value)
            {
                _dropshadowBlurX = value;
                ClearCachedPaint();
            }
        }
    }

    private float _dropshadowBlurY;

    /// <summary>
    /// Vertical visible blur radius of the dropshadow, in pixels. See <see cref="DropshadowBlurX"/>.
    /// </summary>
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set
        {
            if (_dropshadowBlurY != value)
            {
                _dropshadowBlurY = value;
                ClearCachedPaint();
            }
        }
    }

    #endregion


    public bool FlipHorizontal
    {
        get;
        set;
    }

    public bool FlipVertical
    {
        get;
        set;
    }

    public object? Tag { get; set; }

#endregion

    public RenderableShapeBase()
    {
        Width = 32;
        Height = 32; 
        Alpha = 255;
        Alpha1 = 255;
        Alpha2 = 255;
        this.Visible = true;
        mChildren = new ();

    }

    public bool IsRenderTarget => false;

    /// <summary>
    /// Optional callback invoked at the end of <see cref="PreRender"/>, wired by the owning
    /// GraphicalUiElement runtime (see <c>SkiaShapeRuntime.OnContainedObjectSet</c>) so the runtime's
    /// <c>PreRender()</c> override (stroke width, corner radii, fill inset, gradient start)
    /// still runs even when this renderable is a
    /// TOP-LEVEL <see cref="RenderingLibrary.Graphics.Layer"/> member added via
    /// <c>GraphicalUiElement.AddToManagers</c>. In that case only this raw renderable (the fill
    /// slot, <c>mContainedObjectAsIpso</c>) is registered on the Layer -- the GUE wrapper's own
    /// <c>PreRender()</c> override is otherwise unreachable, since the render walk only calls
    /// <c>.PreRender()</c> on whatever object is actually a Layer/Children member (issue #4367
    /// follow-up). Mirrors the XNALIKE <c>RenderableShapeBase</c> / <c>AposShapeRuntime</c>
    /// <c>OnPreRender</c> hook (see the gum-monogame-rendering skill).
    /// The argument is the managers of the renderer drawing this shape, or null when the caller has none.
    /// </summary>
    internal Action<ISystemManagers?>? OnPreRender;

    public void PreRender() => OnPreRender?.Invoke(null);

    public void PreRender(ISystemManagers managers) => OnPreRender?.Invoke(managers);

#if SKIA
    /// <summary>
    /// The renderer's draw-call statistics while <see cref="Render"/> runs, null otherwise. A subclass
    /// that overrides <see cref="RecordsOwnDrawCalls"/> records each SKCanvas draw call into it.
    /// </summary>
    private protected RenderStateChangeStatistics? DrawStatistics { get; private set; }

    /// <summary>
    /// False (the default) counts one draw call per <see cref="DrawBound"/>. True when
    /// <see cref="DrawBound"/> issues a varying number of draws and records each in
    /// <see cref="DrawStatistics"/> itself.
    /// </summary>
    private protected virtual bool RecordsOwnDrawCalls => false;

    /// <summary>
    /// The renderer's sprite batch while <see cref="Render"/> runs, null otherwise. Sprites add to it; a draw
    /// that does not go through it must flush it first.
    /// </summary>
    private protected SpriteAtlasBatch? AtlasBatch { get; private set; }

    /// <summary>
    /// The renderer's NineSlice batch while <see cref="Render"/> runs, null otherwise. NineSlices add to it; a draw that
    /// does not go through it must flush it first.
    /// </summary>
    private protected NineSliceVertexBatch? VertexBatch { get; private set; }

    /// <summary>The SVG export being drawn while <see cref="Render"/> runs, null otherwise. Image draws go to it instead of the canvas.</summary>
    private protected SvgRecorder? SvgRecorder { get; private set; }

    /// <summary>The tint <see cref="ApplyTextureTint"/> puts on the paint, for a draw that goes to <see cref="SvgRecorder"/>.</summary>
    private protected SvgTint GetSvgTint() => new SvgTint(ColorOperation, Color);

    private void DrawBoundCounted(RenderableShapeBase shape, SKRect boundingRect, SKCanvas canvas)
    {
        RenderStateChangeStatistics? statistics = DrawStatistics;
        RenderStateChangeStatistics? previous = shape.DrawStatistics;
        shape.DrawStatistics = statistics;
        try
        {
            shape.DrawBound(boundingRect, canvas, shape.GetAbsoluteRotation());
        }
        finally
        {
            shape.DrawStatistics = previous;
        }
        if (!shape.RecordsOwnDrawCalls)
        {
            statistics?.RecordDrawCall();
        }
    }
#endif

    public void Render(ISystemManagers managers)
    {
#if SKIA
        var systemManagers = (SystemManagers)managers;
        var canvas = systemManagers.Canvas;
        DrawStatistics = systemManagers.RenderStatisticsIfInitialized;
        AtlasBatch = systemManagers.ActiveSpriteBatch;
        VertexBatch = systemManagers.ActiveNineSliceBatch;
        SvgRecorder = systemManagers.SvgRecorderFor(canvas);
        // The SVG canvas ignores a paint's blend and blur, and drops a shape whose paint has an image filter.
        // The shadow of an inset fill gets its own group, in BeginShadow.
        bool isShadowInGroup = HasDropshadow && !IsFillInset;
        bool needsSvgGroup = SvgRecorder != null && (isShadowInGroup || Blend == Gum.RenderingLibrary.Blend.Additive);
        try
        {
            if (needsSvgGroup)
            {
                // The shape turns the canvas only when it draws, and its shadow's offset turns with it.
                SKPoint offset = SKMatrix.CreateRotationDegrees(-this.GetAbsoluteRotation()).MapVector(DropshadowOffsetX, DropshadowOffsetY);
                SvgShadow shadow = new SvgShadow(offset.X, offset.Y,
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY), DropshadowColor);
                SvgRecorder!.BeginShadowGroup(isShadowInGroup ? shadow : null, Blend == Gum.RenderingLibrary.Blend.Additive);
            }
            RenderToCanvas(canvas);
            if (needsSvgGroup)
            {
                SvgRecorder!.EndGroup();
            }
        }
        finally
        {
            SvgRecorder = null;
            DrawStatistics = null;
            AtlasBatch = null;
            VertexBatch = null;
        }
#endif
    }

#if SKIA
    private void RenderToCanvas(SKCanvas canvas)
    {

        // Issue #3671 (Dark Pro / Forest Glade ListBoxItem regression) -- a stroke-only renderable
        // (IsFilled == false, the two-slot fill+stroke composition's dedicated stroke object) with
        // StrokeWidth <= 0 must not draw at all. SkiaSharp's SKPaint.StrokeWidth = 0 means "hairline"
        // (always a visible 1-device-pixel line), not "no stroke" -- unlike Apos.Shapes/raylib, which
        // treat 0 as invisible. Skipping the draw here is what SkiaShapeRuntime.IsFilled's own doc
        // comment already claims ("Stroke visibility is gated separately by StrokeWidth (0 hides
        // stroke)"), so this makes the code match the documented contract.
        // The stroke slot of a fill slot that draws it into its own layer (#6246) has nothing left to draw.
        if (IsPairedStroke && Parent is RenderableShapeBase fill && fill.PairedStrokeInLayer == this)
        {
            return;
        }

        ReplacesPaintBelow = false;

        if (CanRender)
        {
            var absoluteX = this.GetAbsoluteX();
            var absoluteY = this.GetAbsoluteY();
            var boundingRect = new SKRect(absoluteX, absoluteY, absoluteX + this.Width, absoluteY + this.Height);

            var rotation = this.GetAbsoluteRotation();
            var applyRotation = rotation != 0;
            if (applyRotation)
            {
                var oldX = boundingRect.Left;
                var oldY = boundingRect.Top;

                canvas.Save();

                boundingRect.Left = 0;
                boundingRect.Right -= oldX;
                boundingRect.Top = 0;
                boundingRect.Bottom -= oldY;

                canvas.Translate(oldX, oldY);
                canvas.RotateDegrees(-rotation);
            }

            SKRect blendBounds = boundingRect;
            boundingRect = GetStrokeAdjustedBounds(boundingRect);

            if (UsesBoundsLayer)
            {
                // The layer's clip must not reach sprites queued before this shape.
                AtlasBatch?.Flush();
                VertexBatch?.Flush();
                // See BlendsWholeBounds: draw the shape normally into a layer clipped to the bounds,
                // then composite that layer with the blend. A fill slot draws its stroke slot into the
                // same layer, so the pair blends as one shape (#6246).
                SKPaint layerPaint = _layerPaint ??= new SKPaint();
                layerPaint.Reset();
                layerPaint.ApplyBlend(Blend!.Value);
                canvas.Save();
                canvas.ClipRect(blendBounds);
                canvas.SaveLayer(layerPaint);
                DrawBoundCounted(this, boundingRect, canvas);
                RenderableShapeBase? pairedStroke = PairedStrokeInLayer;
                // A fully transparent ring draws nothing (replacing the fill with it would erase the ring zone).
                if (pairedStroke != null && !pairedStroke.IsTransparentStroke)
                {
                    pairedStroke.ReplacesPaintBelow = true;
                    DrawBoundCounted(pairedStroke, pairedStroke.GetStrokeAdjustedBounds(blendBounds), canvas);
                }
                canvas.Restore();
                canvas.Restore();
                // Restoring the layer composites it onto the canvas, one more draw.
                DrawStatistics?.RecordDrawCall();
            }
            else
            {
                DrawBoundCounted(this, boundingRect, canvas);
            }

            if (applyRotation)
            {
                canvas.Restore();
            }
        }
    }
#endif

    private bool CanRender =>
        Visible &&
            ((Width > 0 && Height > 0) || CanRenderAt0Dimension) &&
            (IsFilled || StrokeWidth > 0);

    // If this is stroke-only, then the stroke is centered around the bounds we pass in, so the bounds
    // move "in" by half of the stroke width.
    private bool IsTransparentStroke => Color.Alpha == 0 && !UseGradient && !HasDropshadow;

    private bool _replacesPaintBelow;

    // Set by the fill slot while it draws this stroke slot into its blend layer: the ring replaces the fill under
    // it, as one shape with a ring where it is stroked, instead of compositing over it (#6246). The fill slot overlaps
    // the ring by a pixel to hide the antialiasing seam, so a translucent ring would otherwise show the fill there.
    private bool ReplacesPaintBelow
    {
        get => _replacesPaintBelow;
        set
        {
            if (_replacesPaintBelow != value)
            {
                if (_replacesPaintBelow != value)
                {
                    _replacesPaintBelow = value;
                    ClearCachedPaint();
                }
            }
        }
    }

    /// <summary>
    /// The shape of an outline that Skia's stroke alone can't draw, kept between draws. It is here so that
    /// <see cref="Clone"/> and <see cref="Dispose"/> handle it.
    /// </summary>
    private protected SKPath? CachedOutline;

    /// <summary>
    /// Draws a stroke whose shape is already in <paramref name="strokePath"/> (from <c>SKPaint.GetFillPath</c>, with
    /// the dashes cut into it), with the color, gradient and shadow of <paramref name="strokePaint"/>.
    /// </summary>
    protected static void DrawStrokeAsFill(SKCanvas canvas, SKPath strokePath, SKPaint strokePaint)
    {
        SKPathEffect? pathEffect = strokePaint.PathEffect;
        strokePaint.Style = SKPaintStyle.Fill;
        strokePaint.PathEffect = null;
        canvas.DrawPath(strokePath, strokePaint);
        strokePaint.Style = SKPaintStyle.Stroke;
        strokePaint.PathEffect = pathEffect;
    }

    private float StrokeBoundsInset => IsFilled == false && IsOffsetAppliedForStroke ? StrokeWidth / 2.0f : 0f;

    private SKRect GetStrokeAdjustedBounds(SKRect bounds)
    {
        float inset = StrokeBoundsInset;
        bounds.Left += inset;
        bounds.Top += inset;
        bounds.Right -= inset;
        bounds.Bottom -= inset;
        return bounds;
    }

    /// <summary>
    /// True for the stroke slot of a Rectangle or Circle runtime, the child of that runtime's fill slot (set by
    /// <c>SkiaShapeRuntime.SetStrokeRenderable</c>). The two slots are one shape, so a whole-bounds blend
    /// composites them as one layer (#6246).
    /// </summary>
    internal bool IsPairedStroke { get; set; }

    // The stroke slot this fill slot draws into its own blend layer: Children[0] is the stroke slot the runtime
    // adds at construction. Null when the blend does not use a layer or the stroke slot would not draw.
    private RenderableShapeBase? PairedStrokeInLayer =>
        UsesBoundsLayer && !IsPairedStroke
        && mChildren.Count > 0 && mChildren[0] is RenderableShapeBase { IsPairedStroke: true, CanRender: true } stroke
            ? stroke
            : null;

    public BlendState BlendState => BlendState.AlphaBlend;

    /// <summary>
    /// The Gum blend mode applied when constructing the SKPaint used to draw this renderable.
    /// Defaults to Normal (SrcOver / standard alpha blending), as on a project-loaded shape; null draws the same.
    /// <c>ReplaceAlpha</c> has no <see cref="SKBlendMode"/>, so it is applied as a custom
    /// <see cref="SKBlender"/>; see <see cref="BlendToSkBlendModeExtensions"/>.
    /// </summary>
    public Gum.RenderingLibrary.Blend? Blend
    {
        get => _blend;
        set
        {
            if (value != _blend)
            {
                _blend = value;
                ClearCachedPaint();
            }
        }
    }

    private Gum.RenderingLibrary.Blend? _blend = Gum.RenderingLibrary.Blend.Normal;

    /// <summary>
    /// Whether <c>ReplaceAlpha</c> and <c>MinAlpha</c> act on the shape's whole bounds, so pixels
    /// inside the bounds that the shape leaves transparent still write alpha 0. True for the shapes
    /// MonoGame's Apos.Shapes path masks the same way (#5689): circle, rounded rectangle and arc.
    /// Sprites and nine-slices draw their whole bounds already; a line or polygon changes only the
    /// pixels it draws.
    /// </summary>
    protected virtual bool BlendsWholeBounds => false;

    private bool UsesBoundsLayer =>
        BlendsWholeBounds
        && (Blend == Gum.RenderingLibrary.Blend.ReplaceAlpha || Blend == Gum.RenderingLibrary.Blend.MinAlpha);

    public bool ClipsChildren { get; set; }

    SKRect _lastBoundingRect;

    SKPaint? _cachedPaint;
    bool _isCachedPaintStale;

    // Reused by the whole-bounds blend layer so a ReplaceAlpha/MinAlpha shape allocates no paint per draw.
    SKPaint? _layerPaint;

    // The paint object to rebuild in place. Set by GetCachedPaint around its GetPaint call so the base
    // GetPaint (which every override calls first) reuses it instead of allocating a new one.
    SKPaint? _paintToReuse;

    /// <summary>
    /// Marks the paint as out of date. The next draw rebuilds it, reusing the same <see cref="SKPaint"/>
    /// object so an animated property does not allocate a paint every frame.
    /// </summary>
    protected void ClearCachedPaint()
    {
        _isCachedPaintStale = true;
        NeedsUpdate = true;
    }

    // An SVG export gives the shape's group the shadow (see Render), so its paints carry none.
#if SKIA
    private bool HasSvgShadow => SvgRecorder != null && HasDropshadow;
#else
    private bool HasSvgShadow => false;
#endif

    // The dropshadow of a shape that opts in is a second draw of the same geometry with a blur mask filter,
    // offset by the dropshadow offset, instead of an image filter on the shape's paint. The image filter makes
    // Skia render each shape into an offscreen layer and blur that, which costs about 0.12 ms of GPU time per
    // shape; the mask filter blurs the geometry directly (an analytic blur for rounded rectangles) for about
    // a twentieth of that, with the same pixels to within one level.
    SKPaint? _shadowPaint;
    SKMaskFilter? _shadowMaskFilter;
    float _shadowMaskSigma;

    /// <summary>
    /// True for a shape whose <see cref="DrawBound"/> draws its shadow with <see cref="BeginShadow"/>
    /// before its own draw. Shapes that do not
    /// stay on the image filter.
    /// </summary>
    protected virtual bool DrawsBlurredShadow => false;

    /// <summary>
    /// True for a fill drawn smaller than the shape, up to the inner edge of its outline (#2834). Its shadow is
    /// still the whole shape's, so <see cref="DrawBound"/> draws it on its own with <see cref="BeginShadow"/> (#9962).
    /// </summary>
    protected virtual bool IsFillInset => false;

    // Draws only the shadow of what the paint draws. Set for an inset fill whose shadow is not a blurred draw.
    SKImageFilter? _shadowOnlyFilter;

    // The mask filter takes one sigma and ignores a gradient's per-stop alpha, so a gradient whose stops differ in alpha keeps the image filter; stops that share one alpha give a uniform silhouette alpha, like a solid fill (#8192). So does a Replace (Src) blend: the image filter replaces the whole shadow-and-shape bounds, which a blurred draw does not (it replaces only where it has coverage), so that output stays as it was. A rotated shape keeps it
    // too: the image filter offsets the shadow in unrotated surface space, which the rotated canvas would not match. So does a shape
    // that crosses the edge of a clip (or lies outside it): rendered side by side, the two draws differ by up to 31 levels along
    // the cut rim. A shape inside its clips, whose blur may still cross
    // an edge, matches to the level of an unclipped one (#7945).
    private bool UsesBlurredShadowDraw
    {
        get
        {
            if (!DrawsBlurredShadow || !HasDropshadow || HasSvgShadow || (UseGradient && Alpha1 != Alpha2) || Blend == Gum.RenderingLibrary.Blend.Replace || this.GetAbsoluteRotation() != 0 || _replacesPaintBelow || !IsInsideEveryClip())
            {
                return false;
            }
            float sigmaX = global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX);
            float sigmaY = global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY);
            return sigmaX == sigmaY && sigmaX > 0 && float.IsFinite(sigmaX);
        }
    }

    // True when this shape's bounds lie inside the rectangle of every clipping ancestor (and of itself, which also
    // clips its own draw). Walks the parents itself: the extension that does this is not compiled into every project
    // that includes this file. Each clipper's rectangle is placed and turned as IRenderableIpsoExtensions.GetClipTransform
    // does.
    private bool IsInsideEveryClip()
    {
        float x = this.GetAbsoluteX();
        float y = this.GetAbsoluteY();
        IRenderableIpso? clipper = this;
        while (clipper != null)
        {
            if (clipper.ClipsChildren)
            {
                float rotation = clipper.GetAbsoluteRotation();
                SKMatrix toWorld = SKMatrix.CreateTranslation(clipper.GetAbsoluteX(), clipper.GetAbsoluteY())
                    .PreConcat(SKMatrix.CreateRotationDegrees(-rotation));
                if (!toWorld.TryInvert(out SKMatrix toLocal)
                    || !IsInside(toLocal.MapPoint(x, y), clipper)
                    || !IsInside(toLocal.MapPoint(x + Width, y), clipper)
                    || !IsInside(toLocal.MapPoint(x, y + Height), clipper)
                    || !IsInside(toLocal.MapPoint(x + Width, y + Height), clipper))
                {
                    return false;
                }
            }
            clipper = clipper.Parent;
        }
        return true;
    }

    private static bool IsInside(SKPoint pointInClipper, IRenderableIpso clipper) =>
        pointInClipper.X >= 0 && pointInClipper.Y >= 0 && pointInClipper.X <= clipper.Width && pointInClipper.Y <= clipper.Height;

    private void RefreshShadowPaint(SKPaint shapePaint)
    {
        _shadowOnlyFilter?.Dispose();
        _shadowOnlyFilter = null;
        if (!UsesBlurredShadowDraw)
        {
            if (IsFillInset && HasDropshadow && !HasSvgShadow)
            {
                _shadowOnlyFilter = SKImageFilter.CreateDropShadowOnly(
                    DropshadowOffsetX,
                    DropshadowOffsetY,
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY),
                    DropshadowColor);
            }
            _shadowPaint?.Dispose();
            _shadowPaint = null;
            _shadowMaskFilter?.Dispose();
            _shadowMaskFilter = null;
            return;
        }

        // Rebuilt in place from the few settings these shapes put on their paint (they do not override
        // GetPaint), so animating the offset or color allocates nothing. A shape that sets more on its
        // paint than this must copy it here too.
        SKPaint shadow = _shadowPaint ??= new SKPaint();
        shadow.Reset();
        shadow.Style = shapePaint.Style;
        shadow.StrokeWidth = shapePaint.StrokeWidth;
        shadow.IsAntialias = shapePaint.IsAntialias;
        if (!IsFilled && StrokeDashLength > 0 && StrokeGapLength > 0)
        {
            shadow.PathEffect = shapePaint.PathEffect;
        }
        // The image filter shadow takes its alpha from the shape's silhouette, so a translucent fill
        // gives a proportionally fainter shadow. A gradient's paint is forced opaque, so its silhouette alpha
        // is the stops' common alpha (UsesBlurredShadowDraw requires them equal).
        int silhouetteAlpha = UseGradient ? Alpha1 : shapePaint.Color.Alpha;
        byte alpha = (byte)Math.Round(DropshadowColor.Alpha * silhouetteAlpha / 255f);
        shadow.Color = DropshadowColor.WithAlpha(alpha);
        // The shadow blends like the shape. A whole-bounds blend is applied once to the layer around both draws.
        if (Blend.HasValue && !UsesBoundsLayer)
        {
            shadow.ApplyBlend(Blend.Value);
        }

        float sigma = global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX);
        if (_shadowMaskFilter == null || sigma != _shadowMaskSigma)
        {
            _shadowMaskFilter?.Dispose();
            _shadowMaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma);
            _shadowMaskSigma = sigma;
        }
        shadow.MaskFilter = _shadowMaskFilter;
    }

    /// <summary>
    /// The paint for the blurred shadow draw, or null when the shadow is not drawn this way (no dropshadow,
    /// or <see cref="DrawsBlurredShadow"/> is false). Call after <see cref="GetCachedPaint"/>.
    /// </summary>
    protected SKPaint? GetShadowPaint()
    {
        if (_shadowPaint != null)
        {
            ApplyContainerAlpha(_shadowPaint, ref _shadowPaintAlpha);
        }
        return _shadowPaint;
    }

    // The alpha each paint was built with, so the Container alpha scales it without compounding. -1 until read.
    int _cachedPaintAlpha = -1;
    int _shadowPaintAlpha = -1;

    // Sets the paint's alpha to its built alpha times ContainerAlpha.Current. GetCachedPaint resets builtAlpha to -1
    // when it rebuilds the paints.
    private static void ApplyContainerAlpha(SKPaint paint, ref int builtAlpha)
    {
        SKColor color = paint.Color;
        if (builtAlpha < 0)
        {
            builtAlpha = color.Alpha;
        }
        byte wanted = (byte)ContainerAlpha.Apply(builtAlpha);
        if (color.Alpha != wanted)
        {
            paint.Color = color.WithAlpha(wanted);
        }
    }

    /// <summary>
    /// The paint to draw the shape with, at its full size, for a shadow that is a draw of its own; null when there is
    /// no shadow or <paramref name="shapePaint"/> already draws it. Call after <see cref="GetCachedPaint"/>, and
    /// <see cref="EndShadow"/> after the draw unless this returned null.
    /// </summary>
    protected SKPaint? BeginShadow(SKCanvas canvas, SKPaint shapePaint)
    {
        if (GetShadowPaint() is { } shadowPaint)
        {
            canvas.Save();
            canvas.Translate(DropshadowOffsetX, DropshadowOffsetY);
            return shadowPaint;
        }
        if (_shadowOnlyFilter != null)
        {
            canvas.Save();
            shapePaint.ImageFilter = _shadowOnlyFilter;
            return shapePaint;
        }
#if SKIA
        if (HasSvgShadow && IsFillInset)
        {
            SvgRecorder!.BeginShadowGroup(new SvgShadow(DropshadowOffsetX, DropshadowOffsetY,
                global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY), DropshadowColor, IsShadowOnly: true), isAdditive: false);
            canvas.Save();
            return shapePaint;
        }
#endif
        return null;
    }

    /// <summary>Ends the shadow draw that <see cref="BeginShadow"/> started.</summary>
    protected void EndShadow(SKCanvas canvas, SKPaint shapePaint)
    {
        canvas.Restore();
        if (_shadowOnlyFilter != null)
        {
            shapePaint.ImageFilter = null;
        }
#if SKIA
        if (HasSvgShadow && IsFillInset)
        {
            SvgRecorder!.EndGroup();
        }
#endif
    }

    bool _lastIsFillInset;
    bool _lastUsedBlurredShadowDraw;
    bool _lastHadSvgShadow;
    float _lastAbsoluteRotation;
    protected SKPaint GetCachedPaint(SKRect boundingRect, float absoluteRotation)
    {
        // Which shadow draw applies (see UsesBlurredShadowDraw) follows the shape's rotation, its place in its
        // clips and its size, none of which touch a paint property, so a change of draw rebuilds the paint.
        bool usesBlurredShadowDraw = UsesBlurredShadowDraw;
        bool hasSvgShadow = HasSvgShadow;
        bool isFillInset = IsFillInset;
        if (usesBlurredShadowDraw != _lastUsedBlurredShadowDraw || hasSvgShadow != _lastHadSvgShadow || isFillInset != _lastIsFillInset)
        {
            _lastIsFillInset = isFillInset;
            _lastHadSvgShadow = hasSvgShadow;
            _lastUsedBlurredShadowDraw = usesBlurredShadowDraw;
            ClearCachedPaint();
        }
        // Only a gradient is built from the bounds and rotation, so a scrolling solid shape keeps its paint.
        bool boundsChanged = boundingRect != _lastBoundingRect || absoluteRotation != _lastAbsoluteRotation;
        _lastBoundingRect = boundingRect;
        _lastAbsoluteRotation = absoluteRotation;
        if (boundsChanged && UseGradient)
        {
            ClearCachedPaint();
        }
        if(_cachedPaint == null || _isCachedPaintStale)
        {
            _paintToReuse = _cachedPaint;
            _cachedPaint = GetPaint(boundingRect, absoluteRotation);
            _paintToReuse = null;
            RefreshShadowPaint(_cachedPaint);
            _cachedPaintAlpha = -1;
            _shadowPaintAlpha = -1;
            _isCachedPaintStale = false;
        }
        // The paint keeps its own alpha; the alpha Container ancestors pass down (ContainerAlpha) is applied per draw,
        // so a cached paint shared across fades rebuilds nothing. A batch reads the alpha when the draw is added.
        ApplyContainerAlpha(_cachedPaint, ref _cachedPaintAlpha);
        return _cachedPaint;
    }

    /// <summary>
    /// Tints a texture draw by <see cref="Color"/> through a color filter. Add adds Color's RGB in a
    /// single pass; otherwise Color is blended with <paramref name="tintBlendMode"/> (Modulate, or
    /// SrcIn for ColorTextureAlpha). The filter's tint is opaque because the paint's own alpha,
    /// which Skia applies to every image draw, already carries <see cref="Alpha"/>; an Alpha of 128
    /// draws at half opacity, as on MonoGame. Returns whether it set a filter; reading
    /// <see cref="SKPaint.ColorFilter"/> back instead allocates a managed wrapper on every call.
    /// </summary>
    protected bool ApplyTextureTint(SKPaint paint, SKBlendMode tintBlendMode, bool skipOpaqueWhite = false)
    {
        if (skipOpaqueWhite && ColorOperation != ColorOperation.Add && tintBlendMode == SKBlendMode.Modulate && Color.Alpha == 255
            && Color.Red == 255 && Color.Green == 255 && Color.Blue == 255)
        {
            // Opaque Modulate by white is the identity, but Skia still runs a color filter for it (about 0.0008 ms per
            // image draw). White is the default for every sprite and nine-slice.
            return false;
        }

        if (ColorOperation == ColorOperation.Add)
        {
            // The offset is added in unpremultiplied space and gets scaled by the pixel's own alpha
            // when Skia premultiplies for compositing, so it is masked by the drawn image's silhouette.
            float[] addMatrix =
            {
                1, 0, 0, 0, Color.Red / 255f,
                0, 1, 0, 0, Color.Green / 255f,
                0, 0, 1, 0, Color.Blue / 255f,
                0, 0, 0, 1, 0,
            };
            using SKColorFilter addFilter = SKColorFilter.CreateColorMatrix(addMatrix);
            paint.ColorFilter = addFilter;
        }
        else
        {
            using SKColorFilter blendFilter = SKColorFilter.CreateBlendMode(Color.WithAlpha(255), tintBlendMode);
            paint.ColorFilter = blendFilter;
        }
        return true;
    }

    /// <summary>
    /// Builds the paint for a draw. Overrides call this first and then adjust the paint it returns.
    /// When called from <see cref="GetCachedPaint"/> the returned paint is the previous one reset to
    /// defaults, so callers other than that must not keep it past the next draw.
    /// </summary>
    protected virtual SKPaint GetPaint(SKRect boundingRect, float absoluteRotation)
    {
        SKPaint paint = _paintToReuse ?? new SKPaint();
        if (_paintToReuse != null)
        {
            paint.Reset();
            _paintToReuse = null;
        }

        var effectiveColor = this.Color;
        if (IsDimmed)
        {
            const double dimmingMuliplier = .9;

            effectiveColor = new SKColor(
                (byte)(this.Color.Red * dimmingMuliplier),
                (byte)(this.Color.Green * dimmingMuliplier),
                (byte)(this.Color.Blue * dimmingMuliplier),
                this.Color.Alpha);
        }



        paint.Color = effectiveColor;
        paint.Style = IsFilled ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
        paint.StrokeWidth = StrokeWidth;
        paint.IsAntialias = _isAntialiased;

        // The paint keeps its own reference to a filter, shader or path effect, so the object made here
        // is released as soon as it is assigned instead of waiting for the finalizer.
        if (HasDropshadow && !UsesBlurredShadowDraw && !HasSvgShadow && !IsFillInset)
        {
            using SKImageFilter dropshadow = SKImageFilter.CreateDropShadow(
                        DropshadowOffsetX,
                        // See https://stackoverflow.com/questions/60456526/how-can-i-tell-the-amount-of-space-needed-for-a-skia-dropshadow
                        DropshadowOffsetY,
                        global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                        global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY),
                        DropshadowColor);
            paint.ImageFilter = dropshadow;
        }

        if (UseGradient)
        {
            ApplyGradientToPaint(boundingRect, paint, absoluteRotation);

            // Issue #2998 — gradient visibility comes from the stop alphas (Alpha1 / Alpha2), not
            // the solid fill color. SkiaSharp modulates a shader's output by SKPaint.Color.alpha,
            // so leaving the (transparent-by-default) solid fill alpha in place would suppress a
            // legitimate gradient. Force the paint opaque so the stops drive visibility — two
            // transparent stops still render nothing. Mirrors the Apos ShouldPaintGradient and
            // raylib ShouldPaintFillGradient gates, which also ignore the solid fill alpha.
            paint.Color = new SKColor(paint.Color.Red, paint.Color.Green, paint.Color.Blue, 255);
        }

        if (!IsFilled && StrokeDashLength > 0 && StrokeGapLength > 0)
        {
            using SKPathEffect dash = SKPathEffect.CreateDash(
                new[] { StrokeDashLength, StrokeGapLength }, phase: 0);
            paint.PathEffect = dash;
        }

        if (_replacesPaintBelow)
        {
            paint.BlendMode = SKBlendMode.Src;
        }

        // The whole-bounds blends are applied by Render, to a layer; see BlendsWholeBounds.
        if (Blend.HasValue && !UsesBoundsLayer)
        {
            paint.ApplyBlend(Blend.Value);
        }

        // If you add new paint properties here, don't forget to also add them to
        // FlatRedBall's RenderableSkiaObject.CreatePaint() in Engines/SkiaGum/Renderables/RenderableSkiaObject.cs
        return paint;
    }

    public virtual void DrawBound(SKRect boundingRect, SKCanvas canvas, float absoluteRotation)
    {

    }

    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent)
    {
        mParent = parent;
    }

    #region IVisible Implementation

    /// <inheritdoc/>
    public bool Visible
    {
        get;
        set;
    }

    /// <inheritdoc/>
    public bool AbsoluteVisible => ((IVisible)this).GetAbsoluteVisible();
    /// <inheritdoc/>
    IVisible? IVisible.Parent => ((IRenderableIpso)this).Parent as IVisible;

    public string BatchKey => string.Empty;
    public object? BatchSortKey => null;

    #endregion

    // Reused for every gradient this shape builds, so a gradient animated every frame allocates only the
    // shader. Skia copies the stops into the shader when it is created. Created on first use so shapes
    // without a gradient do not carry them.
    private SKColor[]? _gradientColors;
    private float[]? _gradientPositions;

    protected void ApplyGradientToPaint(SKRect boundingRect, SKPaint paint, float absoluteRotation)
    {
        _gradientColors ??= new SKColor[2];
        _gradientPositions ??= new float[2];
        _gradientColors[0] = new SKColor((byte)Red1, (byte)Green1, (byte)Blue1, (byte)Alpha1);
        _gradientColors[1] = new SKColor((byte)Red2, (byte)Green2, (byte)Blue2, (byte)Alpha2);

        var effectiveGradientX1 = GradientX1;
        switch (this.GradientX1Units)
        {
            case GeneralUnitType.PixelsFromMiddle:
                effectiveGradientX1 += Width / 2.0f;
                break;
            case GeneralUnitType.PixelsFromLarge:
                effectiveGradientX1 += Width;
                break;
            case GeneralUnitType.Percentage:
                effectiveGradientX1 = Width * GradientX1 / 100;
                break;
        }

        var effectiveGradientX2 = GradientX2;
        switch (this.GradientX2Units)
        {
            case GeneralUnitType.PixelsFromMiddle:
                effectiveGradientX2 += Width / 2.0f;
                break;
            case GeneralUnitType.PixelsFromLarge:
                effectiveGradientX2 += Width;
                break;
            case GeneralUnitType.Percentage:
                effectiveGradientX2 = Width * GradientX2 / 100;
                break;
        }

        var effectiveGradientY1 = GradientY1;
        switch (this.GradientY1Units)
        {
            case GeneralUnitType.PixelsFromMiddle:
                effectiveGradientY1 += Height / 2.0f;
                break;
            case GeneralUnitType.PixelsFromLarge:
                effectiveGradientY1 += Height;
                break;
            case GeneralUnitType.Percentage:
                effectiveGradientY1 = Height * GradientY1 / 100;
                break;
        }

        var effectiveGradientY2 = GradientY2;
        switch (this.GradientY2Units)
        {
            case GeneralUnitType.PixelsFromMiddle:
                effectiveGradientY2 += Height / 2.0f;
                break;
            case GeneralUnitType.PixelsFromLarge:
                effectiveGradientY2 += Height;
                break;
            case GeneralUnitType.Percentage:
                effectiveGradientY2 = Height * GradientY2 / 100;
                break;
        }

        var rectToUse = boundingRect;
        if (absoluteRotation != 0)
        {
            rectToUse = Unrotate(boundingRect, absoluteRotation);
        }
        else
        {
            // If we apply rotation, then the camera coordinates are adjusted such that the gradient coordiantes are relative to the object.
            // Otherwise, they are not so we need to offset:
            // boundingRect is pulled in by half the stroke width for a stroke-only shape; the gradient is placed from the shape's box.
            float strokeInset = StrokeBoundsInset;
            effectiveGradientX1 += rectToUse.Left - strokeInset;
            effectiveGradientY1 += rectToUse.Top - strokeInset;
            effectiveGradientX2 += rectToUse.Left - strokeInset;
            effectiveGradientY2 += rectToUse.Top - strokeInset;
        }

        if (GradientType == GradientType.Linear)
        {

            using SKShader linear = SKShader.CreateLinearGradient(
                new SKPoint(effectiveGradientX1, effectiveGradientY1), // left, top
                new SKPoint(effectiveGradientX2, effectiveGradientY2), // right, bottom
                _gradientColors,
                SetGradientPositions(0, 1),
                SKShaderTileMode.Clamp);
            paint.Shader = linear;
        }
        else if (GradientType == GradientType.Radial)
        {
            var effectiveOuterRadius = GradientOuterRadius;

            switch (GradientOuterRadiusUnits)
            {
                case Gum.DataTypes.DimensionUnitType.PercentageOfParent:
                    effectiveOuterRadius = Width * GradientOuterRadius / 100;
                    break;
                case Gum.DataTypes.DimensionUnitType.RelativeToParent:
                    effectiveOuterRadius = Width + GradientOuterRadius;
                    break;
            }

            if (effectiveOuterRadius <= 0)
            {
                effectiveOuterRadius = 100;
            }

            var effectiveInnerRadius = GradientInnerRadius;

            switch (GradientInnerRadiusUnits)
            {
#pragma warning disable CS0618 // obsolete types and members still load from older projects
                case Gum.DataTypes.DimensionUnitType.Percentage:
                    effectiveInnerRadius = Width * GradientInnerRadius / 100;
                    break;
                case Gum.DataTypes.DimensionUnitType.RelativeToContainer:
#pragma warning restore CS0618
                    effectiveInnerRadius = Width + GradientInnerRadius;
                    break;
            }

            var innerToOuterRatio = effectiveInnerRadius / effectiveOuterRadius;


            using SKShader radial = SKShader.CreateRadialGradient(
                new SKPoint(effectiveGradientX1, effectiveGradientY1), // center
                effectiveOuterRadius,
                _gradientColors,
                SetGradientPositions(innerToOuterRatio, 1),
                SKShaderTileMode.Clamp);
            paint.Shader = radial;
        }
    }

    float[] SetGradientPositions(float first, float second)
    {
        _gradientPositions![0] = first;
        _gradientPositions[1] = second;
        return _gradientPositions;
    }

    SKRect Unrotate(SKRect beforeRotation, float angleToUndoDegrees)
    {
        var pointBefore = new Vector2(beforeRotation.Left, beforeRotation.Top);

        var middleOffset = new Vector2(beforeRotation.Width / 2.0f, beforeRotation.Height / 2.0f);
        MathFunctions.RotateVector(ref middleOffset, MathHelper.ToRadians(-angleToUndoDegrees));

        var middle = pointBefore + middleOffset;

        // convert to a "positive-Y-is-up" system:
        pointBefore.Y *= -1;
        middle.Y *= -1;
        MathFunctions.RotatePointAroundPoint(middle, ref pointBefore, MathHelper.ToRadians(-angleToUndoDegrees));
        pointBefore.Y *= -1;

        return new SKRect(pointBefore.X, pointBefore.Y, pointBefore.X + beforeRotation.Width, pointBefore.Y + beforeRotation.Height);
    }

    /// <summary>
    /// Releases the cached paint and disposes disposable children. A derived renderable that owns
    /// native resources (such as an image it built from its texture) overrides this to release them.
    /// </summary>
    public virtual void Dispose()
    {
        _cachedPaint?.Dispose();
        _cachedPaint = null;
        _shadowMaskFilter?.Dispose();
        _shadowMaskFilter = null;
        _shadowOnlyFilter?.Dispose();
        _shadowOnlyFilter = null;
        _shadowPaint?.Dispose();
        _shadowPaint = null;
        _layerPaint?.Dispose();
        _layerPaint = null;
        CachedOutline?.Dispose();
        CachedOutline = null;
        ClearCachedPaint();

        if(this.Children != null)
        {
            foreach(var child in this.Children)
            {
                if (child is IDisposable disposableChild)
                {
                    disposableChild.Dispose();
                }
            }
        }
    }

    public void StartBatch(ISystemManagers systemManagers)
    {
    }

    public void EndBatch(ISystemManagers systemManagers)
    {
    }
}
