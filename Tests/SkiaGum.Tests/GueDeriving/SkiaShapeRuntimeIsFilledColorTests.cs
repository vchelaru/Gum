using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// Issue #9531: assigning IsFilled keeps the color set through Color or Red/Green/Blue/Alpha. A loaded project
/// applies IsFilled between those channels, so losing them there left the shape transparent.
/// </summary>
public class SkiaShapeRuntimeIsFilledColorTests
{
    public SkiaShapeRuntimeIsFilledColorTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    private static SKColor DrawnColor(SkiaShapeRuntime shape) => ((RenderableShapeBase)shape.RenderableComponent!).Color;

#pragma warning disable CS0618 // the obsolete single-color runtimes and members still load from older projects
    private static SkiaShapeRuntime Create(string shape) => shape switch
    {
        "Arc" => new ArcRuntime(),
        "Circle" => new CircleRuntime(),
        "ColoredCircle" => new ColoredCircleRuntime(),
        "Line" => new LineRuntime(),
        "LineGrid" => new LineGridRuntime(),
        "Polygon" => new PolygonRuntime(),
        "Rectangle" => new RectangleRuntime(),
        _ => new RoundedRectangleRuntime(),
    };

    [Fact]
    public void ApplyState_ColoredCircleDefaults_DrawsOpaqueWhite()
    {
        ColoredCircleRuntime sut = new ColoredCircleRuntime();
        StateSave defaults = StandardElementsManager.GetColoredCircleState();

        // Alphabetical, the order the tool saves them in.
        foreach (VariableSave variable in defaults.Variables.Where(item => item.Value != null).OrderBy(item => item.Name))
        {
            sut.SetProperty(variable.Name, variable.Value);
        }

        DrawnColor(sut).ShouldBe(SKColors.White);
    }

    [Theory]
    [InlineData("Arc")]
    [InlineData("ColoredCircle")]
    [InlineData("Line")]
    [InlineData("LineGrid")]
    [InlineData("RoundedRectangle")]
    public void IsFilled_SetToTrue_KeepsColor(string shape)
    {
        SkiaShapeRuntime untouched = Create(shape);
        SKColor defaultColor = DrawnColor(untouched);
        untouched.IsFilled = true;
        DrawnColor(untouched).ShouldBe(defaultColor);

        SkiaShapeRuntime channels = Create(shape);
        channels.Alpha = 40;
        channels.Green = 20;
        channels.IsFilled = true;
        channels.Red = 10;
        channels.Blue = 30;
        DrawnColor(channels).ShouldBe(new SKColor(10, 20, 30, 40));
    }

    // One color paints the fill or the outline, as on MonoGame.
    [Fact]
    public void IsFilled_SetToFalseOnColoredCircle_KeepsColorForOutline()
    {
        ColoredCircleRuntime sut = new ColoredCircleRuntime();
        sut.Color = SKColors.Red;

        sut.IsFilled = false;

        DrawnColor(sut).ShouldBe(SKColors.Red);
        ((RenderableShapeBase)sut.RenderableComponent!).IsFilled.ShouldBeFalse();
    }

    [Fact]
    public void IsFilled_SetToFalseOnRoundedRectangle_HidesFillUntilSetToTrue()
    {
        RoundedRectangleRuntime sut = new RoundedRectangleRuntime();
        sut.Alpha = 40;
        sut.Green = 20;
        sut.IsFilled = false;
        sut.Red = 10;
        sut.Blue = 30;
        DrawnColor(sut).Alpha.ShouldBe((byte)0);
        sut.Alpha.ShouldBe(40);

        sut.IsFilled = true;

        DrawnColor(sut).ShouldBe(new SKColor(10, 20, 30, 40));
    }

    [Fact]
    public void IsFilled_OnColoredCircleWithFillAndStrokeColors_ShowsFillColorOnlyWhenTrue()
    {
        ColoredCircleRuntime sut = new ColoredCircleRuntime();
        sut.StrokeColor = SKColors.Blue;
        sut.IsFilled = false;
        sut.FillColor = SKColors.Red;
        DrawnColor(sut).ShouldBe(SKColors.Blue);

        sut.IsFilled = true;

        DrawnColor(sut).ShouldBe(SKColors.Red);
    }

    public static IEnumerable<object[]> SingleColorShapes() =>
        new[] { "Arc", "ColoredCircle", "Line", "LineGrid" }.Select(shape => new object[] { shape });

    public static IEnumerable<object[]> TwoColorShapes() =>
        new[] { "Circle", "Polygon", "Rectangle", "RoundedRectangle" }.Select(shape => new object[] { shape });

    // The single color of these shapes colors the fill and the outline, so Alpha fades both.
    [Theory]
    [MemberData(nameof(SingleColorShapes))]
    public void IsFilled_AfterAlphaOnSingleColorShape_KeepsFillAndStrokeColors(string shape)
    {
        SkiaShapeRuntime unfilledFirst = Create(shape);
        unfilledFirst.IsFilled = false;
        unfilledFirst.FillColor = SKColors.Red;
        unfilledFirst.Alpha = 128;
        unfilledFirst.IsFilled = true;
        DrawnColor(unfilledFirst).ShouldBe(SKColors.Red.WithAlpha(128));

        SkiaShapeRuntime both = Create(shape);
        both.FillColor = SKColors.Red;
        both.StrokeColor = SKColors.Blue;
        both.Alpha = 128;
        DrawnColor(both).ShouldBe(SKColors.Blue.WithAlpha(128));
        both.IsFilled = true;
        DrawnColor(both).ShouldBe(SKColors.Red.WithAlpha(128));
        both.IsFilled = false;
        DrawnColor(both).ShouldBe(SKColors.Blue.WithAlpha(128));
        both.StrokeColor.ShouldBe(DrawnColor(both));
    }

    // These draw the stroke in a slot of its own, so the fill slot only shows or hides FillColor.
    [Theory]
    [MemberData(nameof(TwoColorShapes))]
    public void IsFilled_OnTwoColorShape_ShowsFillColorAndKeepsStrokeColor(string shape)
    {
        SkiaShapeRuntime sut = Create(shape);
        sut.IsFilled = false;
        sut.FillColor = SKColors.Red;
        sut.StrokeColor = SKColors.Blue;
        DrawnColor(sut).ShouldBe(SKColor.Empty);

        sut.IsFilled = true;

        DrawnColor(sut).ShouldBe(SKColors.Red);
        ((RenderableShapeBase)sut.RenderableComponent!).Children.OfType<RenderableShapeBase>().Single().Color.ShouldBe(SKColors.Blue);
    }

    [Theory]
    [InlineData("Arc", "Red")]
    [InlineData("Arc", "Red1")]
    [InlineData("ColoredCircle", "Red")]
    [InlineData("Line", "Red")]
    [InlineData("LineGrid", "Red")]
    [InlineData("RoundedRectangle", "Red")]
    public void IsFilled_AfterSetPropertyOfRed_KeepsRed(string shape, string variable)
    {
        SkiaShapeRuntime sut = Create(shape);
        sut.SetProperty(variable, 10);

        sut.IsFilled = true;

        DrawnColor(sut).Red.ShouldBe((byte)10);
        sut.Red.ShouldBe(10);
    }

    [Theory]
    [MemberData(nameof(SingleColorShapes))]
    [InlineData("RoundedRectangle")]
    public void Clone_OfUnfilledShape_KeepsFillColor(string shape)
    {
        SkiaShapeRuntime sut = Create(shape);
        sut.StrokeColor = SKColors.Blue;
        sut.IsFilled = false;
        sut.FillColor = SKColors.Red;

        SkiaShapeRuntime clone = (SkiaShapeRuntime)sut.Clone();
        clone.IsFilled = true;

        DrawnColor(clone).ShouldBe(SKColors.Red);
    }
#pragma warning restore CS0618
}
