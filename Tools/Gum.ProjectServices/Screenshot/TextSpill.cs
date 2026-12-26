using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// A text drawn past its own box, or one that is larger than its parent.
/// </summary>
/// <param name="Instance">The path of the text.</param>
/// <param name="OutsideBox">How far the text is drawn past each edge of its box, or null when it stays in it and is larger
/// than its parent.</param>
/// <param name="Parent">The path of its parent, or null when that is the canvas. Without <paramref name="OutsideBox"/> it can
/// be further up, past parents that grow with the text.</param>
/// <param name="OutsideParent">How far the text is drawn past each edge of its parent, or null when it stays in it.</param>
/// <param name="OutsideCanvas">How far the text is drawn past each edge of the canvas, or null when it stays in it.</param>
/// <param name="Over">What the text is drawn over outside its box.</param>
/// <param name="NeededWidth">The width the box, or without <paramref name="OutsideBox"/> the parent, needs, in whole pixels.
/// Null when it is wide enough.</param>
/// <param name="NeededHeight">The height it needs, or null when it is high enough.</param>
public record SpilledText(string Instance, LayoutOverflow? OutsideBox, string? Parent, LayoutOverflow? OutsideParent,
    LayoutOverflow? OutsideCanvas, IReadOnlyList<string> Over, float? NeededWidth, float? NeededHeight) : TextProblem(Instance)
{
    /// <summary>Whether the text only covers empty space of its parent, where it can be intended.</summary>
    public bool IsInFreeRoom => OutsideParent == null && OutsideCanvas == null && Over.Count == 0;
}

/// <summary>
/// Finds the texts of a laid out element that are drawn past their box or are larger than their parent, from the size the
/// text itself measured.
/// </summary>
internal class TextSpill
{
    private readonly string _elementName;
    private readonly GraphicalUiElement _element;
    private readonly Func<GraphicalUiElement, LayoutRectangle> _getBounds;
    private readonly LayoutRectangle _canvas;
    private readonly List<(string Path, GraphicalUiElement Item)> _drawn;

    public TextSpill(string elementName, GraphicalUiElement element, Func<GraphicalUiElement, LayoutRectangle> getBounds)
    {
        _elementName = elementName;
        _element = element;
        _getBounds = getBounds;
        _canvas = new LayoutRectangle(0, 0, GraphicalUiElement.CanvasWidth, GraphicalUiElement.CanvasHeight);
        _drawn = new List<(string, GraphicalUiElement)>();
        AddDrawn(element, pathPrefix: "");
    }

    /// <summary>
    /// How <paramref name="text"/>, which <paramref name="item"/> draws, spills, or null when it doesn't.
    /// </summary>
    public SpilledText? Find(string path, GraphicalUiElement item, IFormsText text)
    {
        if (IsTypedText(item))
        {
            return null;
        }
        LayoutRectangle box = _getBounds(item);
        LayoutRectangle drawn = GetDrawn(item, text);
        float spacing = GetLineSpacing(text);
        GraphicalUiElement parent = item.Parent as GraphicalUiElement ?? _element;
        LayoutRectangle? parentBounds = item == _element ? null : _getBounds(parent);
        bool isParentCanvas = parentBounds == _canvas;

        if (WithoutSpacing(drawn.GetOverflow(box), spacing) is { } outsideBox)
        {
            return new SpilledText(path, outsideBox, GetParentPath(parent, parentBounds),
                isParentCanvas || parentBounds == null ? null : OnSidesOf(outsideBox, WithoutSpacing(drawn.GetOverflow(parentBounds), spacing)),
                OnSidesOf(outsideBox, WithoutSpacing(drawn.GetOverflow(_canvas), spacing)),
                GetCovered(path, item, parent, box, drawn, spacing),
                outsideBox.Left + outsideBox.Right > 0 ? MathF.Ceiling(drawn.Width) : null,
                outsideBox.Top + outsideBox.Bottom > 0 ? MathF.Ceiling(drawn.Height) : null);
        }

        // A parent that grows with the text never is too small, so the next one up decides.
        GraphicalUiElement? limit = item == _element ? null : parent;
        bool isWidthOpen = true;
        bool isHeightOpen = true;
        while (limit != null)
        {
            if (FindLargerThan(limit, path, drawn, spacing, isWidthOpen, isHeightOpen) is { } larger)
            {
                return larger;
            }
            isWidthOpen &= GrowsWithChildren(limit.WidthUnits);
            isHeightOpen &= GrowsWithChildren(limit.HeightUnits);
            GraphicalUiElement? next = limit == _element ? null : limit.Parent as GraphicalUiElement ?? _element;
            // What grows inside a clipping parent scrolls there.
            limit = (isWidthOpen || isHeightOpen) && next?.ClipsChildren != true ? next : null;
        }
        return null;
    }

    private SpilledText? FindLargerThan(GraphicalUiElement parent, string path, LayoutRectangle drawn, float spacing,
        bool checkWidth, bool checkHeight)
    {
        LayoutRectangle bounds = _getBounds(parent);
        // A text that is smaller than its parent and reaches outside it was placed there.
        bool isWider = checkWidth && drawn.Width > bounds.Width;
        bool isHigher = checkHeight && drawn.Height > bounds.Height;
        if (drawn.GetOverflow(bounds) is not { } overflow
            || WithoutSpacing(new LayoutOverflow(
                isWider ? overflow.Left : 0, isHigher ? overflow.Top : 0,
                isWider ? overflow.Right : 0, isHigher ? overflow.Bottom : 0), spacing) is not { } outside)
        {
            return null;
        }
        bool isCanvas = bounds == _canvas;
        return new SpilledText(path, null, GetParentPath(parent, bounds), isCanvas ? null : outside, isCanvas ? outside : null,
            Array.Empty<string>(),
            outside.Left + outside.Right > 0 ? MathF.Ceiling(bounds.Width + overflow.Left + overflow.Right) : null,
            outside.Top + outside.Bottom > 0 ? MathF.Ceiling(bounds.Height + overflow.Top + overflow.Bottom) : null);
    }

    private string? GetParentPath(GraphicalUiElement parent, LayoutRectangle? bounds) =>
        bounds == _canvas ? null : parent == _element ? _elementName : ElementLayout.GetPath(parent, _element);

    private static bool GrowsWithChildren(DimensionUnitType units) =>
        units is DimensionUnitType.RelativeToChildren or DimensionUnitType.RelativeToMaxParentOrChildren;

    // Only what the text's own parent holds: anything else is behind or in front of the parent too.
    private List<string> GetCovered(string path, GraphicalUiElement item, GraphicalUiElement parent, LayoutRectangle box,
        LayoutRectangle drawn, float spacing)
    {
        int depth = path.Split('.').Length;
        return _drawn
            .Where(other => other.Item != item && (parent == _element || IsInside(other.Item, parent)) && !IsInside(other.Item, item))
            .Where(other =>
            {
                LayoutRectangle bounds = other.Item.RenderableComponent is IFormsText otherText
                    ? GetDrawn(other.Item, otherText) : _getBounds(other.Item);
                // What the box is already on, such as a background, is not covered by the spilling.
                return Overlaps(bounds, drawn, spacing) && !Overlaps(bounds, box, 0);
            })
            // A Button is named, not each of its parts.
            .Select(other => string.Join('.', other.Path.Split('.').Take(depth)))
            .Distinct()
            .ToList();
    }

    private void AddDrawn(GraphicalUiElement element, string pathPrefix)
    {
        foreach (GraphicalUiElement item in element.ContainedElements)
        {
            if (item.Tag is not InstanceSave instance)
            {
                continue;
            }
            // A Polygon can be nowhere near a text that is in the box around its points.
            if (item.AbsoluteVisible && !IsStandard(item, StandardElementTypes.Container) && !IsStandard(item, StandardElementTypes.Polygon))
            {
                _drawn.Add((pathPrefix + instance.Name, item));
            }
            AddDrawn(item, pathPrefix + instance.Name + ".");
        }
    }

    // What a player types scrolls inside its TextBox.
    private static bool IsTypedText(GraphicalUiElement item) =>
        item.Name == "TextInstance" && item.ElementGueContainingThis?.ElementSave?.Behaviors.Any(behavior => behavior.BehaviorName
            is StandardFormsBehaviorNames.TextBoxBehaviorName or StandardFormsBehaviorNames.PasswordBoxBehaviorName) == true;

    private static bool IsStandard(GraphicalUiElement item, StandardElementTypes type) =>
        item.Tag is InstanceSave instance && ObjectFinder.Self.GetRootStandardElementSave(instance)?.Name == type.ToString();

    private static bool IsInside(GraphicalUiElement item, GraphicalUiElement ancestor)
    {
        GraphicalUiElement? parent = item.Parent as GraphicalUiElement;
        while (parent != null && parent != ancestor)
        {
            parent = parent.Parent as GraphicalUiElement;
        }
        return parent != null;
    }

    private static LayoutRectangle GetDrawn(GraphicalUiElement item, IFormsText text)
    {
        // The text's own size, which can differ from the item's when that is 0.
        IPositionedSizedObject box = text;
        Vector2 size = new Vector2(text.WrappedTextWidth, text.WrappedTextHeight);
        return LayoutRectangle.Of(item, new Vector2(
            TextHitTesting.GetHorizontalAlignmentOffset(text.HorizontalAlignment, box.Width, size.X),
            TextHitTesting.GetVerticalAlignmentOffset(text.VerticalAlignment, box.Height, size.Y)), size);
    }

    // The empty part of a line: below most letters, about as much above them, and what a line height multiplier adds.
    private static float GetLineSpacing(IFormsText text) =>
        text.DescenderHeight * text.WordWrapFontScale + Math.Max(0, text.LineHeightMultiplier - 1) * text.DrawnGlyphRowHeight;

    private static LayoutOverflow? WithoutSpacing(LayoutOverflow? overflow, float spacing) => overflow == null ? null : OrNull(new LayoutOverflow(
        overflow.Left > spacing ? overflow.Left : 0, overflow.Top > spacing ? overflow.Top : 0,
        overflow.Right > spacing ? overflow.Right : 0, overflow.Bottom > spacing ? overflow.Bottom : 0));

    // A side the text doesn't spill past was outside already, by where its box is.
    private static LayoutOverflow? OnSidesOf(LayoutOverflow spilled, LayoutOverflow? overflow) => overflow == null ? null : OrNull(new LayoutOverflow(
        spilled.Left > 0 ? overflow.Left : 0, spilled.Top > 0 ? overflow.Top : 0,
        spilled.Right > 0 ? overflow.Right : 0, spilled.Bottom > 0 ? overflow.Bottom : 0));

    private static LayoutOverflow? OrNull(LayoutOverflow overflow) => overflow == new LayoutOverflow(0, 0, 0, 0) ? null : overflow;

    private static bool Overlaps(LayoutRectangle a, LayoutRectangle b, float spacing) =>
        Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X) > spacing
        && Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y) > spacing;
}
