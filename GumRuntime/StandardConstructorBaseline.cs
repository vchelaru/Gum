using System.Collections.Generic;

namespace GumRuntime;

/// <summary>
/// For each standard element, the default-state variables whose stock value every runtime's constructor already
/// produces (MonoGame/KNI/FNA, raylib and Skia). FullyInCode codegen (syntax version 9 and up) uses it to set a
/// standard child's default state in typed code without the variables the constructor already holds (#8615).
/// Each backend's tests check the list against <c>StandardDefaultDelta</c>, which compares a real constructed
/// runtime. A standard missing here keeps <c>SetInitialState()</c> in generated code.
/// </summary>
internal static class StandardConstructorBaseline
{
    private static readonly string[] Layout =
    {
        "IgnoredByParentLayout", "IgnoredByParentSize", "Rotation", "Visible",
        "X", "XOrigin", "XUnits", "Y", "YOrigin", "YUnits",
    };

    private static readonly string[] Size = { "Width", "WidthUnits", "Height", "HeightUnits" };

    private static readonly string[] Shape =
    {
        "DropshadowAlpha", "DropshadowBlue", "DropshadowBlur", "DropshadowGreen", "DropshadowOffsetX", "DropshadowRed",
        "FillAlpha", "FillBlue", "FillGreen", "FillRed",
        "GradientInnerRadiusUnits", "GradientOuterRadiusUnits", "GradientType",
        "GradientX1", "GradientX1Units", "GradientX2Units", "GradientY1",
        "HasDropshadow", "IsFilled", "StrokeAlpha", "StrokeBlue", "StrokeGreen", "StrokeRed", "UseGradient",
    };

    private static HashSet<string> Names(params IEnumerable<string>[] groups)
    {
        var names = new HashSet<string>();
        foreach (IEnumerable<string> group in groups)
        {
            names.UnionWith(group);
        }
        return names;
    }

    internal static readonly IReadOnlyDictionary<string, HashSet<string>> SetByConstructor = new Dictionary<string, HashSet<string>>
    {
        ["Container"] = Names(Layout, Size, new[]
        {
            "Alpha", "AutoGridHorizontalCells", "AutoGridVerticalCells", "Blend", "ChildrenLayout", "ClipMode", "ClipsChildren",
            "ExposeChildrenEvents", "FlipHorizontal", "HasEvents", "RaiseChildrenEventsOutsideOfBounds", "StackSpacing",
            "ReversesChildren", "WrapsChildren",
        }),
        ["Circle"] = Names(Layout, Size, Shape),
        ["Rectangle"] = Names(Layout, Size, Shape, new[] { "Blend", "CornerRadius" }),
        ["Sprite"] = Names(Layout, Size, new[]
        {
            "Alpha", "Blue", "ColorOperation", "FlipHorizontal", "FlipVertical", "Green", "Red", "TextureAddress",
            "TextureHeight", "TextureHeightScale", "TextureLeft", "TextureTop", "TextureWidth", "TextureWidthScale", "Wrap",
        }),
        ["NineSlice"] = Names(Layout, new[]
        {
            "WidthUnits", "HeightUnits", "Alpha", "Blue", "BorderScale", "ColorOperation", "ExposeChildrenEvents", "Green",
            "HasEvents", "IsTilingMiddleSections", "RaiseChildrenEventsOutsideOfBounds", "Red", "TextureAddress",
            "TextureHeight", "TextureLeft", "TextureTop", "TextureWidth",
        }),
        ["Text"] = Names(Layout, new[]
        {
            "Alpha", "Blue", "Green", "HasEvents", "HorizontalAlignment", "LetterSpacing", "LocalizeText", "RaiseChildrenEventsOutsideOfBounds",
            "Red", "TextOverflowHorizontalMode", "TextOverflowVerticalMode", "VerticalAlignment",
        }),
    };
}
