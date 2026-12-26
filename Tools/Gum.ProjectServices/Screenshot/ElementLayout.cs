using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Where an element and its instances ended up after layout, as <c>gumcli layout</c> reports it. Positions are measured
/// from the canvas's top left corner.
/// </summary>
/// <param name="Element">The element's name.</param>
/// <param name="CanvasWidth">The width of the canvas the element was laid out in.</param>
/// <param name="CanvasHeight">The height of the canvas the element was laid out in.</param>
/// <param name="Bounds">The element's own rectangle, which for a Screen is the canvas.</param>
/// <param name="Instances">The element's instances in order, inherited ones included.</param>
/// <param name="TextProblems">The texts that do not fit as drawn, those inside component instances included.</param>
public record ElementLayout(string Element, float CanvasWidth, float CanvasHeight, LayoutRectangle Bounds,
    IReadOnlyList<InstanceLayout> Instances, IReadOnlyList<TextProblem> TextProblems)
{
    /// <summary>
    /// Reads the layout of <paramref name="element"/>, which must already be laid out.
    /// </summary>
    /// <param name="elementName">The element's name.</param>
    /// <param name="element">The element.</param>
    /// <param name="getPolygonPoints">The points of an object that draws a polygon, or null for any other object.</param>
    public static ElementLayout Read(string elementName, GraphicalUiElement element,
        Func<GraphicalUiElement, IReadOnlyList<Vector2>?> getPolygonPoints)
    {
        LayoutRectangle GetBounds(GraphicalUiElement item) => LayoutRectangle.Of(item, getPolygonPoints(item));
        LayoutRectangle canvas = new LayoutRectangle(0, 0, GraphicalUiElement.CanvasWidth, GraphicalUiElement.CanvasHeight);
        List<InstanceLayout> instances = new List<InstanceLayout>();
        foreach (GraphicalUiElement item in element.ContainedElements)
        {
            if (item.Tag is not InstanceSave instance)
            {
                continue;
            }
            // Layout skips an invisible object, so it has no meaningful rectangle.
            LayoutRectangle? rectangle = item.AbsoluteVisible ? GetBounds(item) : null;
            GraphicalUiElement? parent = item.Parent as GraphicalUiElement;
            LayoutRectangle? parentRectangle = parent == null ? null : GetBounds(parent);
            instances.Add(new InstanceLayout(instance.Name, instance.BaseType,
                parent == null || parent == element ? null : GetPath(parent, element),
                rectangle, rectangle?.GetOverflow(canvas),
                parentRectangle == null || parentRectangle == canvas ? null : rectangle?.GetOverflow(parentRectangle)));
        }
        return new ElementLayout(elementName, canvas.Width, canvas.Height, GetBounds(element), instances,
            TextFit.Find(elementName, element, GetBounds));
    }

    // A parent inside a component instance, such as a list's inner panel, is named through that instance: List.InnerPanel.
    internal static string GetPath(GraphicalUiElement parent, GraphicalUiElement root)
    {
        string path = parent.Name ?? "";
        for (GraphicalUiElement? owner = parent.ElementGueContainingThis; owner != null && owner != root; owner = owner.ElementGueContainingThis)
        {
            path = $"{owner.Name}.{path}";
        }
        return path;
    }
}

/// <summary>
/// Where one instance ended up after layout.
/// </summary>
/// <param name="Name">The instance's name.</param>
/// <param name="Type">The instance's base type.</param>
/// <param name="Parent">The instance it is in, or null when it is directly in the element.</param>
/// <param name="Bounds">The instance's rectangle, or null when it or a parent of it is not visible.</param>
/// <param name="OutsideCanvas">How far the instance reaches past each edge of the canvas, or null when it doesn't.</param>
/// <param name="OutsideParent">How far the instance reaches past each edge of its parent, or null when it doesn't. A parent
/// that is exactly the canvas is left to <paramref name="OutsideCanvas"/>.</param>
public record InstanceLayout(string Name, string Type, string? Parent, LayoutRectangle? Bounds,
    LayoutOverflow? OutsideCanvas, LayoutOverflow? OutsideParent);

/// <summary>
/// How far a rectangle reaches past each edge of another one. An edge it stays within is 0.
/// </summary>
public record LayoutOverflow(float Left, float Top, float Right, float Bottom);

/// <summary>
/// A rectangle on the canvas, rounded to hundredths of a pixel. A rotated object's is the box around it.
/// </summary>
public record LayoutRectangle(float X, float Y, float Width, float Height)
{
    /// <summary>
    /// The rectangle <paramref name="element"/> covers. Layout gives a polygon a size that has nothing to do with its
    /// <paramref name="polygonPoints"/>, so those decide.
    /// </summary>
    public static LayoutRectangle Of(GraphicalUiElement element, IReadOnlyList<Vector2>? polygonPoints) =>
        Around(element, polygonPoints ?? GetCorners(new Vector2(0, 0), new Vector2(element.AbsoluteWidth, element.AbsoluteHeight)));

    /// <summary>
    /// The rectangle something of <paramref name="size"/> covers when <paramref name="element"/> draws it at
    /// <paramref name="offset"/> from its own top left corner, and rotated as it is.
    /// </summary>
    internal static LayoutRectangle Of(GraphicalUiElement element, Vector2 offset, Vector2 size) =>
        Around(element, GetCorners(offset, size));

    private static Vector2[] GetCorners(Vector2 offset, Vector2 size) =>
        new[] { offset, offset + new Vector2(size.X, 0), offset + new Vector2(0, size.Y), offset + size };

    // The box around points that are relative to the element's top left corner, or an empty one there without points.
    private static LayoutRectangle Around(GraphicalUiElement element, IReadOnlyList<Vector2> points)
    {
        // Gum rotates around the top left corner, which is what the absolute position is.
        Matrix4x4 rotation = element.GetAbsoluteRotationMatrix();
        Vector2 topLeft = new Vector2(element.AbsoluteLeft, element.AbsoluteTop);
        List<Vector2> corners = points.Select(point => topLeft + Vector2.Transform(point, rotation))
            .DefaultIfEmpty(topLeft).ToList();

        float left = Round(corners.Min(corner => corner.X));
        float top = Round(corners.Min(corner => corner.Y));
        return new LayoutRectangle(left, top,
            Round(corners.Max(corner => corner.X) - left), Round(corners.Max(corner => corner.Y) - top));
    }

    /// <summary>How far this reaches past each edge of <paramref name="outer"/>, or null when it is inside.</summary>
    public LayoutOverflow? GetOverflow(LayoutRectangle outer)
    {
        LayoutOverflow overflow = new LayoutOverflow(
            Past(outer.X - X), Past(outer.Y - Y),
            Past(X + Width - outer.X - outer.Width), Past(Y + Height - outer.Y - outer.Height));
        return overflow == new LayoutOverflow(0, 0, 0, 0) ? null : overflow;
    }

    // Each rounded side can be off by half a hundredth, so a hundredth or two is not an overflow.
    private static float Past(float distance) => distance > 0.05f ? Round(distance) : 0;

    private static float Round(float value) => MathF.Round(value, 2);
}
