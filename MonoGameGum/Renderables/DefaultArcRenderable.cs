#if XNALIKE
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Rectangle = System.Drawing.Rectangle;
using SpriteEffects = Microsoft.Xna.Framework.Graphics.SpriteEffects;
using Texture2D = Microsoft.Xna.Framework.Graphics.Texture2D;
using Vector2 = System.Numerics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace Gum.Renderables;

/// <summary>
/// Core-default <see cref="IArcRenderable"/> implementation. Draws the arc with the SpriteBatch, without
/// anti-aliasing and without the optional Gum.Shapes package.
/// </summary>
/// <remarks>
/// A sprite is a rectangle, so an arc made of one sprite per segment overlaps itself and shows darker
/// spokes when translucent. This fills the band one screen pixel row at a time instead, and each pixel is
/// covered once. Only the visible rows are calculated, and only when something that moves them changes.
/// <see cref="IsEndRounded"/> is stored but has no effect; the ends are always cut straight.
/// </remarks>
public class DefaultArcRenderable : InvisibleRenderable, IArcRenderable, IRedrawFingerprintRenderable,
    IPreRenderOwnedRenderable
{
    /// <summary>How far, in screen pixels, a straight segment may stray from the true curve.</summary>
    private const float FlatnessInPixels = 0.1f;

    /// <summary>Bounds the segment count of a nearly flat ellipse, whose ends turn almost instantly.</summary>
    private const int MaxSegments = 720;

    private readonly record struct RowSpan(int Row, int Left, int Right);

    private readonly record struct Geometry(float Left, float Top, float Width, float Height, float Rotation,
        float StartAngle, float SweepAngle, float StrokeWidth, float Zoom, int FirstVisibleRow, int EndVisibleRow);

    // In screen pixels, relative to the world origin.
    private List<RowSpan> _spans;
    private Vector2[] _outerPoints;
    private Vector2[] _innerPoints;
    private Geometry? _spansGeometry;

    /// <inheritdoc cref="DefaultStrokedCircleRenderable.RegisterRuntimeTypes"/>
#pragma warning disable CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    public static void RegisterRuntimeTypes()
    {
        RenderableRegistry.RegisterDefaultFactory<IArcRenderable>(
            () => new DefaultArcRenderable());
    }

    /// <summary>
    /// Creates a white quarter arc with a <see cref="StrokeWidth"/> of 10.
    /// </summary>
    public DefaultArcRenderable()
    {
        _spans = new List<RowSpan>();
        _outerPoints = Array.Empty<Vector2>();
        _innerPoints = Array.Empty<Vector2>();
        Color = XnaColor.White;
        SweepAngle = 90;
        StrokeWidth = 10;
    }

    /// <inheritdoc/>
    public XnaColor Color { get; set; }

    /// <inheritdoc/>
    public override int Alpha
    {
        get => Color.A;
        set => Color = new XnaColor(Color.R, Color.G, Color.B, (byte)value);
    }

    /// <inheritdoc/>
    public float StartAngle { get; set; }

    /// <inheritdoc/>
    public float SweepAngle { get; set; }

    /// <inheritdoc/>
    public float StrokeWidth { get; set; }

    /// <inheritdoc/>
    public bool IsEndRounded { get; set; }

    private GraphicalUiElement? _preRenderOwner;

    GraphicalUiElement? IPreRenderOwnedRenderable.PreRenderOwner
    {
        get => _preRenderOwner;
        set => _preRenderOwner = value;
    }

    /// <inheritdoc/>
    public override void PreRender() => PreRenderOwnership.PreRenderOwnerOf(this, drawingManagers: null);

    /// <inheritdoc/>
    public override void PreRender(ISystemManagers managers) => PreRenderOwnership.PreRenderOwnerOf(this, managers);

    /// <inheritdoc/>
    public override string BatchKey => SpriteBatchRenderableBase.SpriteBatchKey;

    /// <inheritdoc/>
    public override void StartBatch(ISystemManagers systemManagers) =>
        ((SystemManagers)systemManagers).Renderer.SpriteRenderer.BeginWithCurrentParametersIfEnded();

    /// <inheritdoc/>
    public override void EndBatch(ISystemManagers systemManagers) =>
        ((SystemManagers)systemManagers).Renderer.SpriteRenderer.End();

    /// <inheritdoc/>
    public override void Render(ISystemManagers managers)
    {
        if (Width <= 0 || Height <= 0 || StrokeWidth <= 0 || SweepAngle == 0)
        {
            return;
        }

        Renderer renderer = ((SystemManagers)managers).Renderer;
        float zoom = renderer.CurrentZoom;
        float absoluteTop = this.GetAbsoluteTop();
        (int firstVisibleRow, int endVisibleRow) = GetVisibleRows(renderer, absoluteTop, zoom);
        Geometry geometry = new Geometry(this.GetAbsoluteLeft(), absoluteTop, Width, Height,
            this.GetAbsoluteRotation(), StartAngle, SweepAngle, StrokeWidth, zoom, firstVisibleRow, endVisibleRow);
        if (_spansGeometry != geometry)
        {
            UpdateSpans(geometry);
            _spansGeometry = geometry;
        }

        Texture2D texture = renderer.SinglePixelTexture;
        Rectangle source = renderer.SinglePixelSourceRectangle ?? new Rectangle(0, 0, 1, 1);
        System.Drawing.Color color = ContainerAlpha.ApplyTo(XNAExtensions.ToSystemDrawing(Color));
        foreach (RowSpan span in _spans)
        {
            renderer.SpriteRenderer.Draw(texture,
                new Vector2(span.Left / zoom, span.Row / zoom),
                source,
                color,
                rotation: 0,
                origin: Vector2.Zero,
                scale: new Vector2((span.Right - span.Left) / zoom / source.Width, 1 / zoom / source.Height),
                SpriteEffects.None,
                depth: 0,
                objectRequestingChange: this);
        }
    }

    /// <summary>
    /// The rows of the arc's surroundings that can be seen. An arc that is fully visible gets the same rows
    /// wherever the camera is, so moving the camera does not recalculate it.
    /// </summary>
    private (int First, int End) GetVisibleRows(Renderer renderer, float absoluteTop, float zoom)
    {
        // However the box is turned about its top left corner, it stays within its diagonal of it.
        float reach = MathF.Sqrt(Width * Width + Height * Height);
        float top = absoluteTop - reach;
        float bottom = absoluteTop + reach;
        if (renderer.TryGetVisibleWorldSpanY(out float visibleTop, out float visibleBottom))
        {
            top = Math.Clamp(visibleTop, top, bottom);
            bottom = Math.Clamp(visibleBottom, top, bottom);
        }
        return ((int)MathF.Floor(top * zoom) - 1, (int)MathF.Ceiling(bottom * zoom) + 1);
    }

    private void UpdateSpans(in Geometry geometry)
    {
        _spans.Clear();
        int segmentCount = UpdateBandPoints(geometry);

        float top = float.PositiveInfinity;
        float bottom = float.NegativeInfinity;
        for (int i = 0; i <= segmentCount; i++)
        {
            top = MathF.Min(top, MathF.Min(_outerPoints[i].Y, _innerPoints[i].Y));
            bottom = MathF.Max(bottom, MathF.Max(_outerPoints[i].Y, _innerPoints[i].Y));
        }

        int endRow = Math.Min(FirstPixelAtOrAfter(bottom), geometry.EndVisibleRow);
        for (int row = Math.Max(FirstPixelAtOrAfter(top), geometry.FirstVisibleRow); row < endRow; row++)
        {
            int rowStart = _spans.Count;
            for (int i = 0; i < segmentCount; i++)
            {
                AddSegmentToRow(i, row, rowStart);
            }
        }
    }

    /// <summary>
    /// Fills the outer and inner edge points, in screen pixels, and returns how many segments they make.
    /// </summary>
    private int UpdateBandPoints(in Geometry geometry)
    {
        float width = geometry.Width * geometry.Zoom;
        float height = geometry.Height * geometry.Zoom;
        // Under one pixel the band would fall between pixel centers and break into dots.
        float thickness = MathF.Min(MathF.Max(geometry.StrokeWidth * geometry.Zoom, 1), MathF.Min(width, height));
        float halfThickness = thickness / 2;

        // The middle of the band. The edges lie half the thickness to each side along its normal, so the
        // thickness is the same all the way around an ellipse.
        const float smallestRadius = 0.001f;
        float radiusX = MathF.Max(width / 2 - halfThickness, smallestRadius);
        float radiusY = MathF.Max(height / 2 - halfThickness, smallestRadius);

        float start = geometry.StartAngle * MathF.PI / 180;
        float sweep = Math.Clamp(geometry.SweepAngle, -360, 360) * MathF.PI / 180;
        int segmentCount = GetSegmentCount(MathF.Abs(sweep), radiusX, radiusY, halfThickness);
        if (_outerPoints.Length <= segmentCount)
        {
            _outerPoints = new Vector2[segmentCount + 1];
            _innerPoints = new Vector2[segmentCount + 1];
        }

        Matrix4x4 rotation = Matrix4x4.CreateRotationZ(-geometry.Rotation * MathF.PI / 180);
        Vector2 right = new Vector2(rotation.M11, rotation.M12);
        Vector2 down = new Vector2(rotation.M21, rotation.M22);
        Vector2 center = new Vector2(geometry.Left, geometry.Top) * geometry.Zoom
            + right * (width / 2) + down * (height / 2);

        for (int i = 0; i <= segmentCount; i++)
        {
            (float sine, float cosine) = MathF.SinCos(start + sweep * i / segmentCount);
            // Y is down on screen and up in the angles.
            Vector2 middle = new Vector2(radiusX * cosine, -radiusY * sine);
            Vector2 toOuter = Vector2.Normalize(new Vector2(radiusY * cosine, -radiusX * sine)) * halfThickness;
            Vector2 outer = middle + toOuter;
            Vector2 inner = middle - toOuter;
            _outerPoints[i] = center + right * outer.X + down * outer.Y;
            _innerPoints[i] = center + right * inner.X + down * inner.Y;
        }
        return segmentCount;
    }

    private static int GetSegmentCount(float sweep, float radiusX, float radiusY, float halfThickness)
    {
        float largestRadius = MathF.Max(radiusX, radiusY);
        // At the ends of an ellipse's long axis the normal turns faster than the angle by this ratio.
        float normalTurnRatio = largestRadius / MathF.Min(radiusX, radiusY);
        float step = MathF.Min(GetStepForRadius(largestRadius + halfThickness),
            GetStepForRadius(halfThickness) / normalTurnRatio);
        return Math.Clamp((int)MathF.Ceiling(sweep / step), 1, MaxSegments);
    }

    private static float GetStepForRadius(float radius) =>
        2 * MathF.Acos(MathF.Max(1 - FlatnessInPixels / radius, 0.7f));

    /// <summary>
    /// Adds the pixels whose centers segment <paramref name="segment"/> covers in <paramref name="row"/>,
    /// joined with the row's spans they touch or overlap.
    /// </summary>
    private void AddSegmentToRow(int segment, int row, int rowStart)
    {
        float y = row + 0.5f;
        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        // The edge two segments share is passed in the same order for both, so they meet at exactly the
        // same x and leave no gap.
        IncludeCrossing(_outerPoints[segment], _innerPoints[segment], y, ref left, ref right);
        IncludeCrossing(_outerPoints[segment + 1], _innerPoints[segment + 1], y, ref left, ref right);
        IncludeCrossing(_outerPoints[segment], _outerPoints[segment + 1], y, ref left, ref right);
        IncludeCrossing(_innerPoints[segment], _innerPoints[segment + 1], y, ref left, ref right);
        if (left > right)
        {
            return;
        }

        int leftPixel = FirstPixelAtOrAfter(left);
        int rightPixel = FirstPixelAtOrAfter(right);
        if (leftPixel >= rightPixel)
        {
            return;
        }

        for (int i = _spans.Count - 1; i >= rowStart; i--)
        {
            RowSpan existing = _spans[i];
            if (existing.Left <= rightPixel && leftPixel <= existing.Right)
            {
                leftPixel = Math.Min(leftPixel, existing.Left);
                rightPixel = Math.Max(rightPixel, existing.Right);
                _spans.RemoveAt(i);
            }
        }
        _spans.Add(new RowSpan(row, leftPixel, rightPixel));
    }

    private static void IncludeCrossing(Vector2 start, Vector2 end, float y, ref float left, ref float right)
    {
        if ((start.Y <= y) == (end.Y <= y))
        {
            return;
        }

        float x = start.X + (end.X - start.X) * (y - start.Y) / (end.Y - start.Y);
        left = MathF.Min(left, x);
        right = MathF.Max(right, x);
    }

    /// <summary>The first pixel whose center is at or past <paramref name="edge"/>.</summary>
    private static int FirstPixelAtOrAfter(float edge) => (int)MathF.Ceiling(edge - 0.5f);

    /// <inheritdoc/>
    public override InvisibleRenderable Clone()
    {
        DefaultArcRenderable clone = (DefaultArcRenderable)base.Clone();
        clone._spans = new List<RowSpan>();
        clone._outerPoints = Array.Empty<Vector2>();
        clone._innerPoints = Array.Empty<Vector2>();
        clone._spansGeometry = null;
        clone._preRenderOwner = null;
        return clone;
    }

    ulong IRedrawFingerprintRenderable.MixRedrawFingerprint(ulong hash, IRenderableIpso drawnAs)
    {
        hash = RedrawFingerprint.Mix(hash, (int)Color.PackedValue);
        hash = RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, StartAngle), SweepAngle);
        // The runtime's PreRender sets StrokeWidth during Draw, after the fingerprint is read.
        if (_preRenderOwner is CoreShapeRuntime owner && ReferenceEquals(owner.RenderableComponent, this))
        {
            return RedrawFingerprint.Mix(RedrawFingerprint.Mix(hash, owner.StrokeWidth), (int)owner.StrokeWidthUnits);
        }
        return RedrawFingerprint.Mix(hash, StrokeWidth);
    }
}
#endif
