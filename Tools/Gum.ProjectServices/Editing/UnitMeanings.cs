using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What a number in each unit measures, in one line for <c>gumcli edit</c>'s help and notes.
/// </summary>
public static class UnitMeanings
{
    /// <summary>The units of <c>WidthUnits</c> and <c>HeightUnits</c>.</summary>
    public static IReadOnlyDictionary<DimensionUnitType, string> Dimensions { get; } = new Dictionary<DimensionUnitType, string>
    {
        [DimensionUnitType.Absolute] = "pixels",
        [DimensionUnitType.RelativeToParent] = "pixels added to the parent's size, 0 fills the parent",
        [DimensionUnitType.PercentageOfParent] = "percent of the parent's size, 100 fills the parent",
        [DimensionUnitType.RelativeToChildren] = "pixels added to the size of its content, 0 fits the content",
        [DimensionUnitType.Ratio] = "share of the space the parent's other children leave",
        [DimensionUnitType.RelativeToMaxParentOrChildren] = "pixels added to the size of its content, but never smaller than the parent",
        [DimensionUnitType.PercentageOfOtherDimension] = "percent of its own other dimension, so 50 as a width is half the height",
        [DimensionUnitType.PercentageOfSourceFile] = "percent of the image's size",
        [DimensionUnitType.MaintainFileAspectRatio] = "percent of the size that keeps the image's proportions",
        [DimensionUnitType.ScreenPixel] = "pixels on the screen, whatever the camera zoom",
        [DimensionUnitType.AbsoluteMultipliedByFontScale] = "pixels times the device's font scale",
    };

    /// <summary>The name of <paramref name="units"/>, as an operations file takes it.</summary>
    public static string GetName(DimensionUnitType units) => EnumNames.Get(units);

    /// <summary>The units of <c>XUnits</c> and <c>YUnits</c>, without the obsolete <c>PixelsFromCenterYInverted</c>.</summary>
    public static IReadOnlyDictionary<PositionUnitType, string> Positions { get; } = new Dictionary<PositionUnitType, string>
    {
        [PositionUnitType.PixelsFromLeft] = "pixels right of the parent's left edge",
        [PositionUnitType.PixelsFromCenterX] = "pixels right of the parent's center",
        [PositionUnitType.PixelsFromRight] = "pixels right of the parent's right edge, negative to stay inside",
        [PositionUnitType.PercentageWidth] = "percent of the parent's width, from its left edge",
        [PositionUnitType.PixelsFromTop] = "pixels below the parent's top edge",
        [PositionUnitType.PixelsFromCenterY] = "pixels below the parent's center",
        [PositionUnitType.PixelsFromBottom] = "pixels below the parent's bottom edge, negative to stay inside",
        [PositionUnitType.PercentageHeight] = "percent of the parent's height, from its top edge",
        [PositionUnitType.PixelsFromBaseline] = "pixels below the baseline of a parent Text",
    };
}
