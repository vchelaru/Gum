using Gum.Wireframe;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.Numerics;

#if RAYLIB
using Gum.DataTypes;
using Gum.Renderables;
using RaylibGum.Helpers;
using Color = Raylib_cs.Color;
using ColorExtensions = RaylibGum.Helpers.ColorExtensions;
using ContainedPolygonType = Gum.Renderables.LinePolygon;
#elif SOKOL
using Gum.DataTypes;
using Gum.Renderables;
using Color = SokolGum.Color;
using ContainedPolygonType = Gum.Renderables.LinePolygon;
#elif SKIA
using Gum.DataTypes;
using SkiaGum.Renderables;
using SkiaSharp;
using Color = SkiaSharp.SKColor;
using ContainedPolygonType = SkiaGum.Renderables.Polygon;
#else
using global::RenderingLibrary.Graphics;
using global::RenderingLibrary.Math.Geometry;
using Color = Microsoft.Xna.Framework.Color;
using ColorExtensions = ToolsUtilitiesStandard.Helpers.ColorExtensions;
using ContainedPolygonType = global::RenderingLibrary.Math.Geometry.LinePolygon;
using Gum.DataTypes;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// A visual polygon element which can display any arbitrary convex or concave shape.
/// </summary>
/// <remarks>
/// Unified across MonoGame / Raylib / Skia in issue #2757. On Skia the runtime inherits
/// <c>SkiaShapeRuntime</c> so it picks up the shared fill / gradient / dropshadow API
/// surface; on MonoGame and Raylib the runtime inherits <see cref="InteractiveGue"/>
/// directly and exposes color properties inline against the contained <c>LinePolygon</c>.
/// </remarks>
#if SKIA
public class PolygonRuntime : SkiaShapeRuntime
#else
public class PolygonRuntime : InteractiveGue
#endif
{
    ContainedPolygonType? containedPolygon;
    ContainedPolygonType ContainedPolygon
    {
        get
        {
            if (containedPolygon == null)
            {
                containedPolygon = this.RenderableComponent as ContainedPolygonType
                    ?? throw new InvalidOperationException(
                        $"This {GetType().Name} has no {typeof(ContainedPolygonType).Name} renderable. It may have been created with fullInstantiation: false.");
            }
            return containedPolygon;
        }
    }

#if XNALIKE
    // Issue #8598 - resolved once at construction like CircleRuntime's fill slot. Null without the
    // MonoGameGumShapes package; then the outline is the contained object and nothing fills.
    IFilledPolygonRenderable? _fill;

    /// <summary>
    /// The <c>LinePolygon</c> that draws the outline and holds the points used for hit testing. It is
    /// the contained object unless the MonoGameGumShapes package supplies a fill, which then becomes
    /// the contained object with this outline as its first child so the outline draws on top.
    /// </summary>
    public ContainedPolygonType OutlinePolygon => ContainedPolygon;
#endif

#if XNALIKE || RAYLIB
    bool _isFilled;

    /// <summary>
    /// Whether the inside is painted with <see cref="FillColor"/>, under the outline. Defaults to
    /// <c>false</c>. Drawing a fill requires the MonoGameGumShapes (Apos.Shapes) package; without it
    /// only the outline draws on MonoGame, KNI and FNA.
    /// </summary>
    public bool IsFilled
    {
        get => _isFilled;
        set
        {
            _isFilled = value;
            PushFillColor();
            NotifyPropertyChanged();
        }
    }

    Color _fillColor = Color.White;

    /// <summary>
    /// Color of the inside while <see cref="IsFilled"/> is <c>true</c>. Defaults to opaque white, so
    /// setting <see cref="IsFilled"/> alone shows a white fill. The outline keeps <see cref="Color"/>.
    /// </summary>
    public Color FillColor
    {
        get => _fillColor;
        set
        {
            _fillColor = value;
            PushFillColor();
            NotifyPropertyChanged();
        }
    }

    /// <summary>Red channel of <see cref="FillColor"/>.</summary>
    public int FillRed
    {
        get => _fillColor.R;
        set => FillColor = new Color((byte)value, _fillColor.G, _fillColor.B, _fillColor.A);
    }

    /// <summary>Green channel of <see cref="FillColor"/>.</summary>
    public int FillGreen
    {
        get => _fillColor.G;
        set => FillColor = new Color(_fillColor.R, (byte)value, _fillColor.B, _fillColor.A);
    }

    /// <summary>Blue channel of <see cref="FillColor"/>.</summary>
    public int FillBlue
    {
        get => _fillColor.B;
        set => FillColor = new Color(_fillColor.R, _fillColor.G, (byte)value, _fillColor.A);
    }

    /// <summary>Alpha channel of <see cref="FillColor"/>.</summary>
    public int FillAlpha
    {
        get => _fillColor.A;
        set => FillColor = new Color(_fillColor.R, _fillColor.G, _fillColor.B, (byte)value);
    }

    void PushFillColor()
    {
#if XNALIKE
        if (_fill != null)
        {
            _fill.Color = _isFilled ? _fillColor : Color.Transparent;
        }
#else
        // The outline polygon draws the fill on raylib. Null before the renderable exists.
        if (containedPolygon != null)
        {
            containedPolygon.FillColor = _isFilled ? _fillColor : null;
        }
#endif
    }
#endif

#if XNALIKE

    void PushPointsToFill()
    {
        if (_fill == null)
        {
            return;
        }
        int count = ContainedPolygon.PointCount;
        var points = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            points[i] = ContainedPolygon.PointAt(i);
        }
        _fill.SetPoints(points);
    }
#endif

#if SKIA
    /// <summary>
    /// Routes <see cref="SkiaShapeRuntime"/>'s solid/gradient/stroke/dropshadow accessors
    /// to the contained <see cref="Polygon"/>, which is the fill slot and holds the points.
    /// </summary>
    protected override RenderableShapeBase ContainedRenderable => ContainedPolygon;

    // The outline is SkiaShapeRuntime's stroke slot (#8598), so the fill draws under it as on MonoGame.
    // It draws the fill's points: shared each frame, so every way of changing them reaches it.
    void SyncStrokeShape()
    {
        if (StrokeRenderable is ContainedPolygonType stroke)
        {
            stroke.Points = ContainedPolygon.Points;
            stroke.IsClosed = ContainedPolygon.IsClosed;
            stroke.PointXUnits = ContainedPolygon.PointXUnits;
            stroke.PointYUnits = ContainedPolygon.PointYUnits;
        }
    }

    /// <inheritdoc/>
    public override void PreRender()
    {
        base.PreRender();
        SyncStrokeShape();
    }

    // A polygon's color is its outline on every backend, so these override SkiaShapeRuntime's
    // fill/stroke-agnostic slot with StrokeColor.

    /// <summary>
    /// The red component of the polygon color (<see cref="SkiaShapeRuntime.StrokeColor"/>). Ranges from 0 to 255.
    /// </summary>
    public override int Red
    {
        get => StrokeColor.Red;
        set
        {
            StrokeColor = StrokeColor.WithRed((byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The green component of the polygon color (<see cref="SkiaShapeRuntime.StrokeColor"/>). Ranges from 0 to 255.
    /// </summary>
    public override int Green
    {
        get => StrokeColor.Green;
        set
        {
            StrokeColor = StrokeColor.WithGreen((byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The blue component of the polygon color (<see cref="SkiaShapeRuntime.StrokeColor"/>). Ranges from 0 to 255.
    /// </summary>
    public override int Blue
    {
        get => StrokeColor.Blue;
        set
        {
            StrokeColor = StrokeColor.WithBlue((byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The alpha (opacity) component of the polygon color (<see cref="SkiaShapeRuntime.StrokeColor"/>).
    /// Ranges from 0 (fully transparent) to 255 (fully opaque).
    /// </summary>
    public override int Alpha
    {
        get => StrokeColor.Alpha;
        set
        {
            StrokeColor = StrokeColor.WithAlpha((byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the color used to render the polygon outline. Same value as
    /// <see cref="SkiaShapeRuntime.StrokeColor"/>.
    /// </summary>
    // Declared new rather than overridden so it is not obsolete like SkiaShapeRuntime.Color; both
    // reach the outline through SolidColor.
    public new SKColor Color
    {
        get => SolidColor;
        set
        {
            SolidColor = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc/>
    protected override SKColor SolidColor
    {
        get => StrokeColor;
        set => StrokeColor = value;
    }
#endif

#if !SKIA
    /// <summary>
    /// The red component of the polygon color. Ranges from 0 to 255.
    /// </summary>
    public int Red
    {
        get => ContainedPolygon.Color.R;
        set
        {
            ContainedPolygon.Color = ColorExtensions.WithRed(ContainedPolygon.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The green component of the polygon color. Ranges from 0 to 255.
    /// </summary>
    public int Green
    {
        get => ContainedPolygon.Color.G;
        set
        {
            ContainedPolygon.Color = ColorExtensions.WithGreen(ContainedPolygon.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The blue component of the polygon color. Ranges from 0 to 255.
    /// </summary>
    public int Blue
    {
        get => ContainedPolygon.Color.B;
        set
        {
            ContainedPolygon.Color = ColorExtensions.WithBlue(ContainedPolygon.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The alpha (opacity) component of the polygon color. Ranges from 0 (fully transparent) to 255 (fully opaque).
    /// </summary>
    public int Alpha
    {
        get => ContainedPolygon.Color.A;
        set
        {
            ContainedPolygon.Color = ColorExtensions.WithAlpha(ContainedPolygon.Color, (byte)value);
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the color used to render the polygon. This includes color and alpha (opacity) components.
    /// </summary>
    public Color Color
    {
        get => ContainedPolygon.Color.ToUserColor();
        set
        {
            ContainedPolygon.Color = value.ToContainerColor();
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Obsolete: renamed to <see cref="StrokeWidth"/> in #2757 for cross-backend naming
    /// parity with <see cref="CircleRuntime"/> and <see cref="RectangleRuntime"/>. Functional
    /// behavior is identical (still writes the contained <c>LinePolygon</c>'s pixel width),
    /// but <see cref="LineWidth"/> bypasses <see cref="StrokeWidthUnits"/> so ScreenPixel
    /// scaling against the camera zoom does not engage.
    /// </summary>
    [Obsolete("Renamed to StrokeWidth in #2757 for cross-backend naming parity. Functional behavior is unchanged; switch to StrokeWidth to also pick up StrokeWidthUnits scaling.")]
    public float LineWidth
    {
        get => ContainedPolygon.LinePixelWidth;
        set
        {
            ContainedPolygon.LinePixelWidth = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Obsolete: superseded in #2757 by the <see cref="StrokeDashLength"/> /
    /// <see cref="StrokeGapLength"/> pair for cross-backend naming parity with
    /// <see cref="CircleRuntime"/> and <see cref="RectangleRuntime"/>. The MG/Raylib
    /// <c>LinePolygon</c> renderable only exposes a binary dotted toggle (a fixed-pattern
    /// texture), so user-set dash/gap lengths cannot drive per-segment rendering on these
    /// backends — assigning either of the new properties to a positive value engages the
    /// same binary dot pattern that this property used to control.
    /// </summary>
    [Obsolete("Renamed to StrokeDashLength + StrokeGapLength in #2757 for cross-backend parity with CircleRuntime/RectangleRuntime. raylib (post-#2757) and Skia honor the lengths verbatim via a perimeter walk / SKPathEffect.CreateDash; MG still falls back to its fixed-pattern dotted texture (LinePolygon has no per-segment dash control). Set both new properties to non-zero values to engage dashing on any backend.")]
    public bool IsDotted
    {
        get => ContainedPolygon.IsDotted;
        set
        {
            ContainedPolygon.IsDotted = value;
            NotifyPropertyChanged();
        }
    }

    float _strokeDashLength;

    /// <summary>
    /// Length of each dash segment, in pixels. Dashing engages when both this and
    /// <see cref="StrokeGapLength"/> are greater than zero. On MG/Raylib the backing
    /// <c>LinePolygon</c> only supports a fixed-pattern dotted texture, so the lengths drive
    /// a binary on/off rather than true per-segment dashing; on Skia the lengths flow through
    /// <c>SkiaShapeRuntime</c> to <c>SKPathEffect.CreateDash</c> verbatim.
    /// </summary>
    public float StrokeDashLength
    {
        get => _strokeDashLength;
        set
        {
            _strokeDashLength = value;
            ApplyDashState();
            NotifyPropertyChanged();
        }
    }

    float _strokeGapLength;

    /// <summary>
    /// Length of the gap between dash segments, in pixels. See <see cref="StrokeDashLength"/>
    /// for the engage condition and per-backend fidelity notes.
    /// </summary>
    public float StrokeGapLength
    {
        get => _strokeGapLength;
        set
        {
            _strokeGapLength = value;
            ApplyDashState();
            NotifyPropertyChanged();
        }
    }

    // Drives the contained LinePolygon's dash state from the unified dash/gap pair. On MG the
    // renderable only exposes a binary IsDotted toggle (fixed-pattern texture), so dashing
    // engages when both lengths are positive — same engage rule as Skia's RenderableShapeBase
    // (`dash > 0 && gap > 0` guard on SKPathEffect.CreateDash). On raylib the renderable
    // honors the actual lengths via a perimeter walk (#2757), so push them through directly.
    void ApplyDashState()
    {
        ContainedPolygon.IsDotted = _strokeDashLength > 0 && _strokeGapLength > 0;
#if RAYLIB
        ContainedPolygon.StrokeDashLength = _strokeDashLength;
        ContainedPolygon.StrokeGapLength = _strokeGapLength;
#endif
    }

    float _strokeWidth = 1;

    /// <inheritdoc cref="CircleRuntime.StrokeWidth"/>
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            _strokeWidth = value;
#if XNALIKE
            PushStrokeWidth();
#endif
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
#if XNALIKE
            PushStrokeWidth();
#endif
            NotifyPropertyChanged();
        }
    }

#if RAYLIB
    Color? _strokeColor;

    /// <summary>
    /// Explicit stroke-pass color. When <c>null</c> the renderable falls back to
    /// <see cref="Color"/>. Mirrors the cross-backend API exposed by
    /// <see cref="CircleRuntime"/> and <see cref="RectangleRuntime"/> (#2757) so the shared
    /// PolygonsScreen sample sets <c>polygon.StrokeColor = ...</c> uniformly.
    /// </summary>
    public Color? StrokeColor
    {
        get => _strokeColor;
        set
        {
            _strokeColor = value;
            ContainedPolygon.StrokeColor = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// When <c>true</c>, draws an extra segment from the last point back to the first so the
    /// polygon outline closes. Default <c>true</c> (matches Skia's <c>Polygon.IsClosed</c>);
    /// set <c>false</c> for open polylines.
    /// </summary>
    public bool IsClosed
    {
        get => ContainedPolygon.IsClosed;
        set
        {
            ContainedPolygon.IsClosed = value;
            NotifyPropertyChanged();
        }
    }
#endif

    /// <summary>
    /// Pushes the stroke width to the contained <c>LinePolygon</c> each frame, resolving
    /// <see cref="StrokeWidthUnits"/> against the current camera zoom so a ScreenPixel
    /// stroke holds its on-screen pixel width regardless of zoom.
    /// </summary>
    public override void PreRender() => PushStrokeWidth();

    // On XNA-likes the setters call this too: IsRedrawNeeded compares what the outline holds before PreRender runs.
    void PushStrokeWidth()
    {
        if (RenderableComponent == null)
        {
            // Created with fullInstantiation: false.
            return;
        }

        float strokeWidth = _strokeWidth;
        if (_strokeWidthUnits == DimensionUnitType.ScreenPixel)
        {
            var camera = GetPreRenderCamera();
            if (camera != null)
            {
                strokeWidth /= camera.Zoom;
            }
        }
        // Issue #3183 — raylib shape strokes get NO AA compensation: the geometric width handed to
        // the primitive IS the visible width (raylib's MSAA only smooths edges, it adds no width),
        // so pushing StrokeWidth straight through matches the MonoGame line primitive. See
        // RectangleRuntime.PreRender for the full rationale, including why the #3179 attempt to
        // subtract a ~1px Apos-style AA contribution made thin strokes vanish.
        ContainedPolygon.LinePixelWidth = strokeWidth;
    }
#endif

#if SKIA
    /// <summary>
    /// When <c>true</c>, the polygon path is closed (a line is drawn from the last point
    /// back to the first). When <c>false</c>, the path renders as an open polyline.
    /// Skia-only — MonoGame/Raylib <c>LinePolygon</c> always closes when the caller's
    /// point list repeats the first point at the end.
    /// </summary>
    public bool IsClosed
    {
        get => ContainedPolygon.IsClosed;
        // Pre-unification bug (#2757): the old SkiaGum PolygonRuntime.IsClosed setter
        // wrote `false` literally instead of `value`. Fixed on convergence.
        set => ContainedPolygon.IsClosed = value;
    }

    /// <summary>
    /// Direct access to the contained <see cref="Polygon"/>'s SKPoint list. Skia-only —
    /// the cross-backend API is <see cref="SetPoints(ICollection{Vector2})"/>.
    /// </summary>
    public List<SKPoint> Points
    {
        get => ContainedPolygon.Points;
        set => ContainedPolygon.Points = value;
    }

    /// <summary>
    /// Unit of measurement for point X coordinates: PixelsFromSmall, PixelsFromLarge, PixelsFromMiddle or Percentage
    /// of the polygon's size. Any other unit is reported once per element and unit through
    /// <c>CustomSetPropertyOnRenderable.PropertyAssignmentError</c>, and the current unit is kept. Skia-only.
    /// </summary>
    public Gum.Converters.GeneralUnitType PointXUnits
    {
        get => ContainedPolygon.PointXUnits;
        set => SetPointUnits(value, nameof(PointXUnits));
    }

    /// <summary>
    /// Unit of measurement for point Y coordinates: PixelsFromSmall, PixelsFromLarge, PixelsFromMiddle or Percentage
    /// of the polygon's size. Any other unit is reported once per element and unit through
    /// <c>CustomSetPropertyOnRenderable.PropertyAssignmentError</c>, and the current unit is kept. Skia-only.
    /// </summary>
    public Gum.Converters.GeneralUnitType PointYUnits
    {
        get => ContainedPolygon.PointYUnits;
        set => SetPointUnits(value, nameof(PointYUnits));
    }

    void SetPointUnits(Gum.Converters.GeneralUnitType value, string propertyName)
    {
        bool isX = propertyName == nameof(PointXUnits);
        if (Polygon.IsSupportedPointUnit(value))
        {
            if (isX)
            {
                ContainedPolygon.PointXUnits = value;
            }
            else
            {
                ContainedPolygon.PointYUnits = value;
            }
        }
        else if (GumRuntime.ElementSaveExtensions.IsFirstReport(this, value.ToString(), propertyName))
        {
            Gum.Converters.GeneralUnitType current = isX ? ContainedPolygon.PointXUnits : ContainedPolygon.PointYUnits;
            SkiaGum.CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
                $"Polygon {Name} cannot use {propertyName} {value}; it keeps {current}.");
        }
    }
#endif

    /// <inheritdoc/>
    /// <remarks>
    /// Resets the cached <c>containedPolygon</c> reference so the clone re-resolves against
    /// its own <c>RenderableComponent</c> on next access. <c>MemberwiseClone</c> shallow-copies
    /// the field, leaving it pointing at the source's renderable; the base <see cref="GraphicalUiElement.Clone"/>
    /// then deep-clones the renderable (via <see cref="System.ICloneable"/>) and stores it as
    /// the clone's contained object, so the cached field is the only stale link to drop.
    /// </remarks>
    /// <remarks>
    /// With a fill slot (XNA-likes with MonoGameGumShapes) the contained object is the fill, whose
    /// copy has no children, so the clone gets a copy of this outline parented to its fill.
    /// </remarks>
    public override GraphicalUiElement Clone()
    {
        var toReturn = (PolygonRuntime)base.Clone();
        toReturn.containedPolygon = null;
#if XNALIKE
        if (_fill != null)
        {
            var fill = (IFilledPolygonRenderable)toReturn.RenderableComponent!;
            var outline = ContainedPolygon.Clone();
            outline.Parent = (IRenderableIpso)fill;
            toReturn._fill = fill;
            toReturn.containedPolygon = outline;
        }
#elif SKIA
        toReturn.ReplaceStrokeRenderableForClone(new ContainedPolygonType());
#endif
        return toReturn;
    }

#if XNALIKE
    // The contained slot runs this runtime's PreRender, including the slot a clone gets (#8653).
    protected override void OnContainedObjectSet(IRenderable? containedObject) =>
        PreRenderOwnership.Assign(containedObject, this);
#endif

    public PolygonRuntime(bool fullInstantiation = true, SystemManagers? systemManagers = null)
    {
        if (fullInstantiation)
        {
#if SKIA
            var polygon = new ContainedPolygonType();
            SetContainedObject(polygon);
            containedPolygon = polygon;
            SetStrokeRenderable(new ContainedPolygonType());

            // Same fill defaults as MonoGame and CircleRuntime: off, white once turned on.
            FillColor = SKColors.White;
            IsFilled = false;

            // Defaults match the pre-unification SkiaGum PolygonRuntime: white outline,
            // 1 px screen-pixel stroke. Width / Height = 1 ensures the
            // renderer's bounding rect is non-empty so the polygon actually draws even
            // before the user sets a size (the bounding rect is only used to translate
            // and Percentage-scale points; PixelsFromSmall points render at face value).
            StrokeColor = SKColors.White;
            StrokeWidth = 1;
            StrokeWidthUnits = DimensionUnitType.ScreenPixel;
            Width = 1;
            Height = 1;
#else
            var polygon = new ContainedPolygonType(systemManagers ?? SystemManagers.Default);
#if XNALIKE
            // The fill, when there is one, is the contained object and the outline its first child:
            // the renderer draws a parent before its children, so the outline stays on top.
            _fill = RenderableRegistry.Create<IFilledPolygonRenderable>(this);
            if (_fill is IRenderableIpso fillIpso)
            {
                SetContainedObject(_fill);
                polygon.Parent = fillIpso;
            }
            else
            {
                _fill = null;
                SetContainedObject(polygon);
            }
            PushFillColor();
#else
            SetContainedObject(polygon);
#endif
            containedPolygon = polygon;

            polygon.Color = ColorExtensions.White;

            SetPoints(new Vector2[]
            {
                new Vector2(0, 0),
                new Vector2(0, 32),
                new Vector2(32, 32),
                new Vector2(32, 0),
                new Vector2(0, 0),
            });
#endif
        }
    }

    /// <summary>
    /// The number of points in the polygon.
    /// </summary>
    public int PointCount => ContainedPolygon.PointCount;

    /// <summary>
    /// Returns a copy of the point at the argument index, relative to the polygon's origin.
    /// Does not allocate; use <see cref="SetPointAt"/> to change a point.
    /// </summary>
    /// <param name="index">The 0-based index, less than <see cref="PointCount"/>.</param>
    public Vector2 GetPointAt(int index) => ContainedPolygon.PointAt(index);

    public void SetPoints(ICollection<Vector2> points)
    {
        ContainedPolygon.SetPoints(points);
        OnPointsChanged();
    }

    public void InsertPointAt(Vector2 point, int index)
    {
        ContainedPolygon.InsertPointAt(point, index);
        OnPointsChanged();
    }

    public void RemovePointAtIndex(int index)
    {
        ContainedPolygon.RemovePointAtIndex(index);
        OnPointsChanged();
    }

    public void SetPointAt(Vector2 point, int index)
    {
        ContainedPolygon.SetPointAt(point, index);
        OnPointsChanged();
    }

    void OnPointsChanged()
    {
#if XNALIKE
        PushPointsToFill();
#endif
    }

    public override bool IsPointInside(float worldX, float worldY) =>
        ContainedPolygon.IsPointInside(worldX, worldY);

    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    [Obsolete("Use the AddToRoot extension method instead (e.g. myPolygon.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);
}
