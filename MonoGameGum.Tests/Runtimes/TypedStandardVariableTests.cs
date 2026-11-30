using Gum.Converters;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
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
