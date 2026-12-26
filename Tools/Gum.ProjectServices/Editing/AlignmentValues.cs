using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A variable that anchoring or docking sets.
/// </summary>
/// <param name="Name">The variable's name without the instance.</param>
/// <param name="Value">The value.</param>
/// <param name="TypeName">The variable's type.</param>
/// <param name="IsTextOnly">True for a text alignment, which only an instance of Text (or a type based on it) gets.</param>
public record AlignmentValue(string Name, object Value, string TypeName, bool IsTextOnly = false);

/// <summary>
/// The variables that the tool's Alignment tab and <c>gumcli edit</c> set to anchor or dock an object, in the order they are set.
/// </summary>
public static class AlignmentValues
{
    /// <summary>What <paramref name="anchor"/> sets, <paramref name="margin"/> pixels in from the edges it touches.</summary>
    public static IReadOnlyList<AlignmentValue> For(Anchor anchor, float margin) => anchor switch
    {
        Anchor.TopLeft => X(HorizontalAlignment.Left, margin).Concat(Y(VerticalAlignment.Top, margin)).ToList(),
        Anchor.Top => X(HorizontalAlignment.Center, margin).Concat(Y(VerticalAlignment.Top, margin)).ToList(),
        Anchor.TopRight => X(HorizontalAlignment.Right, margin).Concat(Y(VerticalAlignment.Top, margin)).ToList(),
        Anchor.Left => X(HorizontalAlignment.Left, margin).Concat(Y(VerticalAlignment.Center, margin)).ToList(),
        Anchor.Center => X(HorizontalAlignment.Center, margin).Concat(Y(VerticalAlignment.Center, margin)).ToList(),
        Anchor.Right => X(HorizontalAlignment.Right, margin).Concat(Y(VerticalAlignment.Center, margin)).ToList(),
        Anchor.BottomLeft => X(HorizontalAlignment.Left, margin).Concat(Y(VerticalAlignment.Bottom, margin)).ToList(),
        Anchor.Bottom => X(HorizontalAlignment.Center, margin).Concat(Y(VerticalAlignment.Bottom, margin)).ToList(),
        Anchor.BottomRight => X(HorizontalAlignment.Right, margin).Concat(Y(VerticalAlignment.Bottom, margin)).ToList(),
        Anchor.CenterHorizontally => X(HorizontalAlignment.Center, margin).ToList(),
        Anchor.CenterVertically => Y(VerticalAlignment.Center, margin).ToList(),
        _ => throw new ArgumentOutOfRangeException(nameof(anchor), anchor, null)
    };

    /// <summary>What <paramref name="dock"/> sets, with <paramref name="margin"/> pixels left free on every side it touches.</summary>
    public static IReadOnlyList<AlignmentValue> For(Dock dock, float margin) => dock switch
    {
        Dock.Top => For(Anchor.Top, margin).Concat(FillParent("Width", margin)).ToList(),
        Dock.Bottom => For(Anchor.Bottom, margin).Concat(FillParent("Width", margin)).ToList(),
        Dock.Left => For(Anchor.Left, margin).Concat(FillParent("Height", margin)).ToList(),
        Dock.Right => For(Anchor.Right, margin).Concat(FillParent("Height", margin)).ToList(),
        Dock.Fill => For(Anchor.Center, margin).Concat(FillParent("Width", margin)).Concat(FillParent("Height", margin)).ToList(),
        Dock.FillHorizontally => X(HorizontalAlignment.Center, margin).Concat(FillParent("Width", margin)).ToList(),
        Dock.FillVertically => Y(VerticalAlignment.Center, margin).Concat(FillParent("Height", margin)).ToList(),
        Dock.SizeToChildren => Size("Width", margin * 2, DimensionUnitType.RelativeToChildren)
            .Concat(Size("Height", margin * 2, DimensionUnitType.RelativeToChildren)).ToList(),
        _ => throw new ArgumentOutOfRangeException(nameof(dock), dock, null)
    };

    private static IEnumerable<AlignmentValue> X(HorizontalAlignment alignment, float margin)
    {
        (PositionUnitType units, float value) = alignment switch
        {
            HorizontalAlignment.Left => (PositionUnitType.PixelsFromLeft, margin),
            HorizontalAlignment.Right => (PositionUnitType.PixelsFromRight, -margin),
            _ => (PositionUnitType.PixelsFromCenterX, 0f)
        };
        return Position("X", value, units, alignment, "HorizontalAlignment");
    }

    private static IEnumerable<AlignmentValue> Y(VerticalAlignment alignment, float margin)
    {
        (PositionUnitType units, float value) = alignment switch
        {
            VerticalAlignment.Top => (PositionUnitType.PixelsFromTop, margin),
            VerticalAlignment.Bottom => (PositionUnitType.PixelsFromBottom, -margin),
            _ => (PositionUnitType.PixelsFromCenterY, 0f)
        };
        return Position("Y", value, units, alignment, "VerticalAlignment");
    }

    private static IEnumerable<AlignmentValue> Position(string name, float value, PositionUnitType units, object alignment, string alignmentType)
    {
        yield return new AlignmentValue(name, WithoutNegativeZero(value), "float");
        yield return new AlignmentValue(name + "Origin", alignment, alignmentType);
        yield return new AlignmentValue(name + "Units", units, nameof(PositionUnitType));
        yield return new AlignmentValue(alignmentType, alignment, alignmentType, IsTextOnly: true);
    }

    private static IEnumerable<AlignmentValue> FillParent(string name, float margin) =>
        Size(name, -margin * 2, DimensionUnitType.RelativeToParent);

    private static IEnumerable<AlignmentValue> Size(string name, float value, DimensionUnitType units)
    {
        yield return new AlignmentValue(name, WithoutNegativeZero(value), "float");
        yield return new AlignmentValue(name + "Units", units, nameof(DimensionUnitType));
    }

    // Negating a margin of 0 gives negative zero, which is written to the project file as "-0".
    private static float WithoutNegativeZero(float value) => value == 0f ? 0f : value;
}
