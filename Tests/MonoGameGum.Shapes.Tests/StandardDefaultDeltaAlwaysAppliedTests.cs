using Gum.DataTypes;
using Gum.Managers;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// StandardDefaultDelta skips a standard variable whose value the new runtime already holds, which is only right when
/// its setter does nothing a getter cannot show (no translation, no font, texture, shader or animation load). No
/// reflection can see what a setter does, so every variable of every standard's default state is classified here
/// by its setter: a new variable fails this test until someone has read its setter and put it in
/// <see cref="StoreOnly"/> or in StandardDefaultDelta's always-applied list.
/// </summary>
public class StandardDefaultDeltaAlwaysAppliedTests
{
    // Setters that store the value (and mark layout or the renderable dirty), nothing else. The equivalence tests
    // (StandardDefaultDeltaEquivalenceTests) back this for the properties they read; a setter effect no property
    // shows is only caught by reading the setter before adding a name here.
    private static readonly HashSet<string> StoreOnly = new()
    {
        "Circle.Alpha2", "Circle.Blend", "Circle.Blue2", "Circle.DropshadowAlpha", "Circle.DropshadowBlue", "Circle.DropshadowBlur", "Circle.DropshadowGreen", "Circle.DropshadowOffsetX", "Circle.DropshadowOffsetY", "Circle.DropshadowRed", "Circle.ExposeChildrenEvents", "Circle.FillAlpha", "Circle.FillBlue", "Circle.FillGreen", "Circle.FillRed", "Circle.GradientInnerRadius", "Circle.GradientInnerRadiusUnits", "Circle.GradientOuterRadius", "Circle.GradientOuterRadiusUnits", "Circle.GradientType", "Circle.GradientX1", "Circle.GradientX1Units", "Circle.GradientX2", "Circle.GradientX2Units", "Circle.GradientY1", "Circle.GradientY1Units", "Circle.GradientY2", "Circle.GradientY2Units", "Circle.Green2", "Circle.HasDropshadow", "Circle.HasEvents", "Circle.Height", "Circle.HeightUnits", "Circle.IgnoredByParentLayout", "Circle.IgnoredByParentSize", "Circle.IsFilled", "Circle.RaiseChildrenEventsOutsideOfBounds", "Circle.Red2", "Circle.Rotation", "Circle.StrokeAlpha", "Circle.StrokeBlue", "Circle.StrokeGreen", "Circle.StrokeRed", "Circle.StrokeWidth", "Circle.UseGradient", "Circle.Visible", "Circle.Width", "Circle.WidthUnits", "Circle.X", "Circle.XOrigin", "Circle.XUnits", "Circle.Y", "Circle.YOrigin", "Circle.YUnits",
        "Container.Alpha", "Container.AutoGridHorizontalCells", "Container.AutoGridVerticalCells", "Container.Blend", "Container.ChildrenLayout", "Container.ClipMode", "Container.ClipsChildren", "Container.ExposeChildrenEvents", "Container.FlipHorizontal", "Container.HasEvents", "Container.Height", "Container.HeightUnits", "Container.IgnoredByParentLayout", "Container.IgnoredByParentSize", "Container.RaiseChildrenEventsOutsideOfBounds", "Container.ReversesChildren", "Container.Rotation", "Container.StackSpacing", "Container.Visible", "Container.Width", "Container.WidthUnits", "Container.WrapsChildren", "Container.X", "Container.XOrigin", "Container.XUnits", "Container.Y", "Container.YOrigin", "Container.YUnits",
        "NineSlice.Alpha", "NineSlice.Blend", "NineSlice.Blue", "NineSlice.BorderScale", "NineSlice.ColorOperation", "NineSlice.ExposeChildrenEvents", "NineSlice.Green", "NineSlice.HasEvents", "NineSlice.Height", "NineSlice.HeightUnits", "NineSlice.IgnoredByParentLayout", "NineSlice.IgnoredByParentSize", "NineSlice.IsTilingMiddleSections", "NineSlice.RaiseChildrenEventsOutsideOfBounds", "NineSlice.Red", "NineSlice.Rotation", "NineSlice.TextureAddress", "NineSlice.TextureHeight", "NineSlice.TextureLeft", "NineSlice.TextureTop", "NineSlice.TextureWidth", "NineSlice.Visible", "NineSlice.Width", "NineSlice.WidthUnits", "NineSlice.X", "NineSlice.XOrigin", "NineSlice.XUnits", "NineSlice.Y", "NineSlice.YOrigin", "NineSlice.YUnits",
        "Polygon.Alpha", "Polygon.Blue", "Polygon.ExposeChildrenEvents", "Polygon.FillAlpha", "Polygon.FillBlue", "Polygon.FillGreen", "Polygon.FillRed", "Polygon.Green", "Polygon.HasEvents", "Polygon.IgnoredByParentLayout", "Polygon.IgnoredByParentSize", "Polygon.IsFilled", "Polygon.RaiseChildrenEventsOutsideOfBounds", "Polygon.Red", "Polygon.Rotation", "Polygon.Visible", "Polygon.X", "Polygon.XOrigin", "Polygon.XUnits", "Polygon.Y", "Polygon.YOrigin", "Polygon.YUnits",
        "Rectangle.Alpha2", "Rectangle.Blend", "Rectangle.Blue2", "Rectangle.CornerRadius", "Rectangle.DropshadowAlpha", "Rectangle.DropshadowBlue", "Rectangle.DropshadowBlur", "Rectangle.DropshadowGreen", "Rectangle.DropshadowOffsetX", "Rectangle.DropshadowOffsetY", "Rectangle.DropshadowRed", "Rectangle.ExposeChildrenEvents", "Rectangle.FillAlpha", "Rectangle.FillBlue", "Rectangle.FillGreen", "Rectangle.FillRed", "Rectangle.GradientInnerRadius", "Rectangle.GradientInnerRadiusUnits", "Rectangle.GradientOuterRadius", "Rectangle.GradientOuterRadiusUnits", "Rectangle.GradientType", "Rectangle.GradientX1", "Rectangle.GradientX1Units", "Rectangle.GradientX2", "Rectangle.GradientX2Units", "Rectangle.GradientY1", "Rectangle.GradientY1Units", "Rectangle.GradientY2", "Rectangle.GradientY2Units", "Rectangle.Green2", "Rectangle.HasDropshadow", "Rectangle.HasEvents", "Rectangle.Height", "Rectangle.HeightUnits", "Rectangle.IgnoredByParentLayout", "Rectangle.IgnoredByParentSize", "Rectangle.IsFilled", "Rectangle.RaiseChildrenEventsOutsideOfBounds", "Rectangle.Red2", "Rectangle.Rotation", "Rectangle.StrokeAlpha", "Rectangle.StrokeBlue", "Rectangle.StrokeGreen", "Rectangle.StrokeRed", "Rectangle.StrokeWidth", "Rectangle.UseGradient", "Rectangle.Visible", "Rectangle.Width", "Rectangle.WidthUnits", "Rectangle.X", "Rectangle.XOrigin", "Rectangle.XUnits", "Rectangle.Y", "Rectangle.YOrigin", "Rectangle.YUnits",
        "Sprite.Alpha", "Sprite.Blend", "Sprite.Blue", "Sprite.ColorOperation", "Sprite.ExposeChildrenEvents", "Sprite.FlipHorizontal", "Sprite.FlipVertical", "Sprite.Green", "Sprite.HasEvents", "Sprite.Height", "Sprite.HeightUnits", "Sprite.IgnoredByParentLayout", "Sprite.IgnoredByParentSize", "Sprite.RaiseChildrenEventsOutsideOfBounds", "Sprite.Red", "Sprite.Rotation", "Sprite.TextureAddress", "Sprite.TextureHeight", "Sprite.TextureHeightScale", "Sprite.TextureLeft", "Sprite.TextureTop", "Sprite.TextureWidth", "Sprite.TextureWidthScale", "Sprite.Visible", "Sprite.Width", "Sprite.WidthUnits", "Sprite.Wrap", "Sprite.X", "Sprite.XOrigin", "Sprite.XUnits", "Sprite.Y", "Sprite.YOrigin", "Sprite.YUnits",
        "Text.Alpha", "Text.Blue", "Text.ExposeChildrenEvents", "Text.Green", "Text.HasEvents", "Text.Height", "Text.HeightUnits", "Text.HorizontalAlignment", "Text.IgnoredByParentLayout", "Text.IgnoredByParentSize", "Text.LetterSpacing", "Text.LocalizeText", "Text.RaiseChildrenEventsOutsideOfBounds", "Text.Red", "Text.Rotation", "Text.TextOverflowHorizontalMode", "Text.TextOverflowVerticalMode", "Text.VerticalAlignment", "Text.Visible", "Text.Width", "Text.WidthUnits", "Text.X", "Text.XOrigin", "Text.XUnits", "Text.Y", "Text.YOrigin", "Text.YUnits",
    };

    [Fact]
    public void EveryStandardDefaultVariable_IsClassified()
    {
        var project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);

        List<string> unclassified = project.StandardElements
            .SelectMany(element => element.DefaultState!.Variables
                .Where(variable => variable.SetsValue && variable.Value != null)
                .Where(variable => !StandardDefaultDelta.IsAlwaysApplied(element.Name, variable.Name))
                .Select(variable => element.Name + "." + variable.Name))
            .Distinct()
            .Where(name => !StoreOnly.Contains(name))
            .OrderBy(name => name)
            .ToList();

        unclassified.ShouldBeEmpty(string.Join("|", unclassified));
    }
}
