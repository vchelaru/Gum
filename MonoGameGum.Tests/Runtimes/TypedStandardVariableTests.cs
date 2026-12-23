using Gum.Converters;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// #8615: standard variables set by name through their typed cases.
/// </summary>
public class TypedStandardVariableTests : BaseTestClass
{
    private static readonly string[] GradientPositionUnitNames = { "GradientX1Units", "GradientY1Units", "GradientX2Units", "GradientY2Units" };

#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
    private static readonly (PositionUnitType Saved, GeneralUnitType Expected)[] GradientUnitValues =
    {
        (PositionUnitType.PixelsFromLeft, GeneralUnitType.PixelsFromSmall),
        (PositionUnitType.PixelsFromTop, GeneralUnitType.PixelsFromSmall),
        (PositionUnitType.PercentageWidth, GeneralUnitType.Percentage),
        (PositionUnitType.PercentageHeight, GeneralUnitType.Percentage),
        (PositionUnitType.PixelsFromRight, GeneralUnitType.PixelsFromLarge),
        (PositionUnitType.PixelsFromBottom, GeneralUnitType.PixelsFromLarge),
        (PositionUnitType.PixelsFromCenterX, GeneralUnitType.PixelsFromMiddle),
        (PositionUnitType.PixelsFromCenterY, GeneralUnitType.PixelsFromMiddle),
        (PositionUnitType.PixelsFromCenterYInverted, GeneralUnitType.PixelsFromMiddleInverted),
        (PositionUnitType.PixelsFromBaseline, GeneralUnitType.PixelsFromBaseline),
    };
#pragma warning restore CS0618

    public static IEnumerable<object[]> GradientUnitCases() =>
        from shape in new[] { "Circle", "Rectangle" }
        from name in GradientPositionUnitNames
        from value in GradientUnitValues
        select new object[] { shape, name, value.Saved, value.Expected };

    private static GraphicalUiElement CreateShape(string shape) =>
        shape == "Circle" ? new CircleRuntime() : new RectangleRuntime();

    // The tool saves gradient endpoint units as PositionUnitType; the runtime reads them as GeneralUnitType.
    [Theory]
    [MemberData(nameof(GradientUnitCases))]
    public void SetProperty_GradientUnitSavedAsPositionUnitType_ConvertsByMeaning(string shape, string name, PositionUnitType saved, GeneralUnitType expected)
    {
        GraphicalUiElement runtime = CreateShape(shape);

        runtime.SetProperty(name, saved);

        runtime.GetType().GetProperty(name)!.GetValue(runtime).ShouldBe(expected);
    }

    public static IEnumerable<object[]> PositionUnitCases() =>
        from name in new[] { "XUnits", "YUnits" }
        from value in GradientUnitValues
        select new object[] { name, value.Saved, value.Expected };

    // A project file can hold a Y-axis unit on XUnits and an X-axis one on YUnits.
    [Theory]
    [MemberData(nameof(PositionUnitCases))]
    public void SetProperty_PositionUnitSavedForEitherAxis_ConvertsByMeaning(string name, PositionUnitType saved, GeneralUnitType expected)
    {
        ContainerRuntime runtime = new ContainerRuntime();

        runtime.SetProperty(name, saved);

        (name == "XUnits" ? runtime.XUnits : runtime.YUnits).ShouldBe(expected);
    }

    [Theory]
    [InlineData(PositionUnitType.PixelsFromTop, PositionUnitType.PixelsFromLeft, -18, -18)]
    [InlineData(PositionUnitType.PixelsFromBottom, PositionUnitType.PixelsFromRight, 182, 82)]
    public void SetProperty_PositionUnitsSavedForTheOtherAxis_PlaceTheChild(
        PositionUnitType xUnits, PositionUnitType yUnits, float expectedLeft, float expectedTop)
    {
        ContainerRuntime parent = new ContainerRuntime { Width = 200, Height = 100 };
        ContainerRuntime child = new ContainerRuntime { Width = 10, Height = 10, X = -8, Y = -8 };
        child.XOrigin = HorizontalAlignment.Right;
        child.YOrigin = VerticalAlignment.Bottom;
        parent.AddChild(child);

        child.SetProperty("XUnits", xUnits);
        child.SetProperty("YUnits", yUnits);

        child.AbsoluteLeft.ShouldBe(expectedLeft);
        child.AbsoluteTop.ShouldBe(expectedTop);
    }

    [Fact]
    public void SetProperty_NineSliceAnimate_RaisesPropertyChanged()
    {
        NineSliceRuntime nineSlice = new NineSliceRuntime();
        List<string?> changed = new List<string?>();
        nineSlice.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        nineSlice.SetProperty("Animate", true);

        nineSlice.Animate.ShouldBeTrue();
        changed.ShouldContain("Animate");
    }
}
