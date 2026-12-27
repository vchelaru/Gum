using Gum.Wireframe;
using RenderingLibrary;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SkiaGum.Renderables;

public class RoundedRectangle : RenderableShapeBase, IClipPath, ICloneable
{
    public float CornerRadius { get; set; }

    public float? CustomRadiusTopLeft { get; set; } = null;
    public float? CustomRadiusTopRight { get; set; } = null;
    public float? CustomRadiusBottomRight { get; set; } = null;
    public float? CustomRadiusBottomLeft { get; set; } = null;

    /// <summary>
    /// Pixels to inset each side of the rendered fill (rectangle analog of
    /// <see cref="Circle.FillRadiusInset"/>, issue #2834). Pushed by
    /// <see cref="Gum.GueDeriving.RectangleRuntime.PreRender"/> when the stroke slot is visible
    /// alongside the fill -- pulling the fill's outer edge inside the stroke's inner edge so the
    /// stroke's own antialiased outer boundary blends against the true background instead of the
    /// fill color sitting right behind it. Applied at render time only; Width/Height stay
    /// layout-owned. Ignored when <see cref="RenderableShapeBase.IsFilled"/> is false -- only the
    /// fill instance honors the inset.
    /// </summary>
    public float FillInset { get; set; }

    /// <summary>
    /// The fill of the rectangle this one is the outline of, or null when it is not an outline slot. Its corner radii
    /// are those of the outline's outer edge, while this instance's are those of the outline's middle, where Skia
    /// strokes. Set by <see cref="Gum.GueDeriving.RectangleRuntime.PreRender"/>.
    /// </summary>
    internal RoundedRectangle? OutlinedFill { get; set; }

    public RoundedRectangle()
    {
        CornerRadius = 5;
        Color = SKColors.White;
    }

    public SKPath GetClipPath()
    {
        using var builder = new SKPathBuilder();

        var absoluteX = this.GetAbsoluteX();
        var absoluteY = this.GetAbsoluteY();
        var boundingRect = new SKRect(absoluteX, absoluteY, absoluteX + this.Width, absoluteY + this.Height);

        builder.AddRoundRect(boundingRect, CornerRadius, CornerRadius);

        return builder.Detach();
    }

    /// <inheritdoc cref="RenderableShapeBase.Clone"/>
    public new RoundedRectangle Clone() => (RoundedRectangle)base.Clone();

    protected override bool BlendsWholeBounds => true;

    protected override bool DrawsBlurredShadow => true;

    protected override bool IsFillInset => IsFilled && FillInset > 0f;

    public override void DrawBound(SKRect boundingRect, SKCanvas canvas, float absoluteRotation)
    {
        var paint = GetCachedPaint(boundingRect, absoluteRotation);
        SKPaint? shadowPaint = BeginShadow(canvas, paint);
        if (shadowPaint != null)
        {
            DrawRectangle(canvas, boundingRect, 0f, shadowPaint);
            EndShadow(canvas, paint);
        }
        DrawRectangle(canvas, GetFillInsetRect(boundingRect), IsFilled ? FillInset : 0f, paint);
    }

    private void DrawRectangle(SKCanvas canvas, SKRect rect, float radiusInset, SKPaint paint)
    {
        if (HasCornerRoundedOnlyOutside && GetOutline(rect, paint) is { } outline)
        {
            DrawStrokeAsFill(canvas, outline, paint);
            return;
        }

        if (CustomRadiusBottomLeft == null && CustomRadiusBottomRight == null && CustomRadiusTopLeft == null && CustomRadiusTopRight == null)
        {
            float radius = System.Math.Max(0f, CornerRadius - radiusInset);
            canvas.DrawRoundRect(rect, radius, radius, paint);
        }
        else
        {
            using SKPath path = BuildCustomCornerPath(rect, radiusInset);
            canvas.DrawPath(path, paint);
        }
    }

    /// <summary>
    /// Issue #9966: true when the outline is at least twice as wide as the radius of one of its rounded corners. The
    /// middle of the outline then has a sharp corner, so Skia's stroke is square on the outside too.
    /// </summary>
    private bool HasCornerRoundedOnlyOutside
    {
        get
        {
            if (IsFilled || OutlinedFill is not { } fill)
            {
                return false;
            }
            return IsRoundedOnlyOutside(fill.CustomRadiusTopLeft ?? fill.CornerRadius)
                || IsRoundedOnlyOutside(fill.CustomRadiusTopRight ?? fill.CornerRadius)
                || IsRoundedOnlyOutside(fill.CustomRadiusBottomRight ?? fill.CornerRadius)
                || IsRoundedOnlyOutside(fill.CustomRadiusBottomLeft ?? fill.CornerRadius);
        }
    }

    private bool IsRoundedOnlyOutside(float outerRadius) => outerRadius > 0f && outerRadius <= StrokeWidth / 2f;

    (SKRect, float, float, float, float, float?, float?, float?, float?) _cachedOutlineKey;

    // The part of the stroke (dashed like the paint) that lies inside the outer rounded edge. Null if Skia cannot
    // intersect the two, in which case the plain stroke draws.
    private SKPath? GetOutline(SKRect strokeRect, SKPaint paint)
    {
        RoundedRectangle fill = OutlinedFill!;
        (SKRect, float, float, float, float, float?, float?, float?, float?) key = (strokeRect, StrokeWidth, StrokeDashLength,
            StrokeGapLength, fill.CornerRadius, fill.CustomRadiusTopLeft, fill.CustomRadiusTopRight,
            fill.CustomRadiusBottomRight, fill.CustomRadiusBottomLeft);
        if (CachedOutline == null || _cachedOutlineKey != key)
        {
            CachedOutline?.Dispose();
            SKRect outerRect = strokeRect;
            outerRect.Inflate(StrokeWidth / 2f, StrokeWidth / 2f);
            using SKPath outerEdge = fill.BuildCustomCornerPath(outerRect);
            using SKPath middle = BuildCustomCornerPath(strokeRect);
            using SKPath stroke = paint.GetFillPath(middle);
            CachedOutline = stroke.Op(outerEdge, SKPathOp.Intersect);
            _cachedOutlineKey = key;
        }
        return CachedOutline;
    }

    /// <summary>
    /// Shrinks <paramref name="boundingRect"/> by <see cref="FillInset"/> on each side when this
    /// is the fill instance (<see cref="RenderableShapeBase.IsFilled"/>) and an inset is set.
    /// Extracted from <see cref="DrawBound"/> so the rect math is testable without an
    /// <see cref="SKCanvas"/>.
    /// </summary>
    internal SKRect GetFillInsetRect(SKRect boundingRect)
    {
        if (!IsFilled || FillInset <= 0f)
        {
            return boundingRect;
        }

        return new SKRect(
            boundingRect.Left + FillInset,
            boundingRect.Top + FillInset,
            System.Math.Max(boundingRect.Left + FillInset, boundingRect.Right - FillInset),
            System.Math.Max(boundingRect.Top + FillInset, boundingRect.Bottom - FillInset));
    }

    /// <summary>
    /// Builds the per-corner-radius outline path used when at least one
    /// <c>CustomRadius*</c> override is set. Extracted from <see cref="DrawBound"/> so the
    /// geometry is testable without an <see cref="SKCanvas"/> (path bounds can be asserted
    /// directly via <see cref="SKPath.Bounds"/>).
    /// </summary>
    /// <remarks>
    /// Issue #4030 follow-up — unlike <see cref="SKCanvas.DrawRoundRect(SKRect, float, float, SKPaint)"/>
    /// (which clamps its radii to fit the rect internally), the manual <see cref="SKPath.ArcTo(SKRect, float, float, bool)"/>
    /// construction here does not. A per-corner radius larger than half the bounding rect's width
    /// or height produces an arc whose circle is bigger than the corner it's cut into, so the path
    /// bulges past the rect's edge -- most visible on the stroke slot, whose bounding rect is
    /// shrunk by half the stroke width (<see cref="RenderableShapeBase.IsOffsetAppliedForStroke"/>)
    /// while the corner radius pushed onto it stays the fill's un-shrunk value. Each corner radius
    /// is clamped to half the smaller of the rect's width/height so no arc can ever extend past the
    /// rect on any side.
    /// </remarks>
    internal SKPath BuildCustomCornerPath(SKRect boundingRect, float additionalRadiusInset = 0f)
    {
        float maxRadius = System.Math.Max(0f, System.Math.Min(boundingRect.Width, boundingRect.Height) / 2f);

        float topLeft = System.Math.Min(System.Math.Max(0f, (CustomRadiusTopLeft ?? CornerRadius) - additionalRadiusInset), maxRadius);
        float topRight = System.Math.Min(System.Math.Max(0f, (CustomRadiusTopRight ?? CornerRadius) - additionalRadiusInset), maxRadius);
        float bottomLeft = System.Math.Min(System.Math.Max(0f, (CustomRadiusBottomLeft ?? CornerRadius) - additionalRadiusInset), maxRadius);
        float bottomRight = System.Math.Min(System.Math.Max(0f, (CustomRadiusBottomRight ?? CornerRadius) - additionalRadiusInset), maxRadius);

        using var builder = new SKPathBuilder();
        builder.MoveTo(boundingRect.Left + topLeft, boundingRect.Top);
        builder.LineTo(boundingRect.Right - topRight, boundingRect.Top);
        builder.ArcTo(SKRect.Create(boundingRect.Right - topRight * 2, boundingRect.Top, topRight * 2, topRight * 2), 270, 90, false);

        builder.LineTo(boundingRect.Right, boundingRect.Bottom - bottomRight);
        builder.ArcTo(SKRect.Create(boundingRect.Right - bottomRight * 2, boundingRect.Bottom - bottomRight * 2, bottomRight * 2, bottomRight * 2), 0, 90, false);

        builder.LineTo(boundingRect.Left + bottomLeft, boundingRect.Bottom);
        builder.ArcTo(SKRect.Create(boundingRect.Left, boundingRect.Bottom - bottomLeft * 2, bottomLeft * 2, bottomLeft * 2), 90, 90, false);

        builder.LineTo(boundingRect.Left, boundingRect.Top + topLeft);
        builder.ArcTo(SKRect.Create(boundingRect.Left, boundingRect.Top, topLeft * 2, topLeft * 2), 180, 90, false);

        builder.Close();
        return builder.Detach();
    }
}
