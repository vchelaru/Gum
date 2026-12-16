using System;
using System.Collections.Generic;
using System.Numerics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;

namespace Gum.Wireframe;

/// <inheritdoc cref="IPreciseHitTester"/>
public class PreciseHitTester : IPreciseHitTester
{
    public bool HasCursorOver(GraphicalUiElement element, float x, float y)
    {
        GetClipBounds(element, out float clipLeft, out float clipTop, out float clipRight, out float clipBottom);
        if (x < clipLeft || x > clipRight || y < clipTop || y > clipBottom)
        {
            return false;
        }

        if (element.GetOutlinePolygon() is LinePolygon linePolygon)
        {
            return linePolygon.IsPointInside(x, y);
        }

        return element.HasCursorOver(x, y);
    }

    public bool IntersectsRectangle(GraphicalUiElement element, float left, float top, float right, float bottom)
    {
        // Only the part of the element inside its ancestors' clip can be selected, so test against
        // the marquee cut down to that clip.
        GetClipBounds(element, out float clipLeft, out float clipTop, out float clipRight, out float clipBottom);
        left = MathF.Max(left, clipLeft);
        top = MathF.Max(top, clipTop);
        right = MathF.Min(right, clipRight);
        bottom = MathF.Min(bottom, clipBottom);
        if (left > right || top > bottom)
        {
            return false;
        }

        if (element.GetOutlinePolygon() is LinePolygon linePolygon)
        {
            return linePolygon.IntersectsRectangle(left, top, right, bottom);
        }

        float rotation = element.GetAbsoluteRotation();
        if (rotation != 0)
        {
            return RotatedBoxIntersectsRectangle(element, rotation, left, top, right, bottom);
        }

        return !(element.GetAbsoluteRight() < left ||
                 element.GetAbsoluteLeft() > right ||
                 element.GetAbsoluteBottom() < top ||
                 element.GetAbsoluteTop() > bottom);
    }

    // The world-space region the element can draw in: the intersection of the bounds of every
    // ClipsChildren ancestor. Like the renderer's scissor, each clip is the ancestor's unrotated box.
    // An element the render walk skips under a ClipMode.Bounds clipper gets an empty region.
    private static void GetClipBounds(GraphicalUiElement element, out float left, out float top, out float right, out float bottom)
    {
        left = float.NegativeInfinity;
        top = float.NegativeInfinity;
        right = float.PositiveInfinity;
        bottom = float.PositiveInfinity;

        List<IRenderableIpso> path = new List<IRenderableIpso>();
        for (IRenderableIpso? node = element; node != null; node = node.Parent)
        {
            path.Add(node);
        }

        // Walk root to element, as HierarchicalOrderer.AppendRenderables does.
        bool insideBoundsClip = false;
        for (int i = path.Count - 1; i >= 0; i--)
        {
            IRenderableIpso node = path[i];
            if (insideBoundsClip)
            {
                BoundsClipResult result = CameraScissorExtensions.GetBoundsClipResult(
                    ToRectangle(node.GetAbsoluteLeft(), node.GetAbsoluteTop(), node.GetAbsoluteRight(), node.GetAbsoluteBottom()),
                    ToRectangle(left, top, right, bottom));
                if (result == BoundsClipResult.Skip || (result == BoundsClipResult.WalkChildrenOnly && i == 0))
                {
                    left = top = float.PositiveInfinity;
                    right = bottom = float.NegativeInfinity;
                    return;
                }
            }

            if (i > 0 && node.ClipsChildren)
            {
                left = MathF.Max(left, node.GetAbsoluteLeft());
                top = MathF.Max(top, node.GetAbsoluteTop());
                right = MathF.Min(right, node.GetAbsoluteRight());
                bottom = MathF.Min(bottom, node.GetAbsoluteBottom());
                // A scissor clipper inside a Bounds clip cuts its own children instead.
                insideBoundsClip = CameraScissorExtensions.ClipsByBounds(node);
            }
        }

        // A render target bakes its children into a texture sized to its own bounds, so it crops
        // them too. A turned one crops to its rotated box, which this axis-aligned region cannot
        // express, so it is left out rather than cutting away visible content.
        for (int i = 1; i < path.Count; i++)
        {
            IRenderableIpso node = path[i];
            if (node.IsRenderTarget && !node.IsRenderTargetTurned())
            {
                left = MathF.Max(left, node.GetAbsoluteLeft());
                top = MathF.Max(top, node.GetAbsoluteTop());
                right = MathF.Min(right, node.GetAbsoluteRight());
                bottom = MathF.Min(bottom, node.GetAbsoluteBottom());
            }
        }
    }

    private static System.Drawing.Rectangle ToRectangle(float left, float top, float right, float bottom)
    {
        int roundedLeft = (int)MathF.Round(left);
        int roundedTop = (int)MathF.Round(top);
        return new System.Drawing.Rectangle(roundedLeft, roundedTop,
            (int)MathF.Round(right) - roundedLeft, (int)MathF.Round(bottom) - roundedTop);
    }

    // Separating-axis test between the element's rotated box (rotated about its top-left, the
    // same convention as HasCursorOver) and the axis-aligned rectangle.
    private static bool RotatedBoxIntersectsRectangle(GraphicalUiElement element, float rotationDegrees, float left, float top, float right, float bottom)
    {
        float radians = -rotationDegrees * MathF.PI / 180f;
        Vector2 across = new Vector2(MathF.Cos(radians), MathF.Sin(radians));
        Vector2 down = new Vector2(-across.Y, across.X);

        Vector2 origin = new Vector2(element.GetAbsoluteX(), element.GetAbsoluteY());
        Vector2 widthStep = across * element.Width;
        Vector2 heightStep = down * element.Height;
        Span<Vector2> boxCorners = stackalloc Vector2[]
        {
            origin,
            origin + widthStep,
            origin + widthStep + heightStep,
            origin + heightStep,
        };
        Span<Vector2> rectangleCorners = stackalloc Vector2[]
        {
            new Vector2(left, top),
            new Vector2(right, top),
            new Vector2(right, bottom),
            new Vector2(left, bottom),
        };
        Span<Vector2> axes = stackalloc Vector2[]
        {
            Vector2.UnitX,
            Vector2.UnitY,
            across,
            down,
        };

        foreach (Vector2 axis in axes)
        {
            GetProjectedRange(boxCorners, axis, out float boxMin, out float boxMax);
            GetProjectedRange(rectangleCorners, axis, out float rectangleMin, out float rectangleMax);
            if (boxMax < rectangleMin || rectangleMax < boxMin)
            {
                return false;
            }
        }

        return true;
    }

    private static void GetProjectedRange(ReadOnlySpan<Vector2> points, Vector2 axis, out float min, out float max)
    {
        min = float.MaxValue;
        max = float.MinValue;
        foreach (Vector2 point in points)
        {
            float projected = Vector2.Dot(point, axis);
            min = MathF.Min(min, projected);
            max = MathF.Max(max, projected);
        }
    }
}
