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
        "ColoredCircle" => new ColoredCircleRuntime(),
        "Line" => new LineRuntime(),
        "LineGrid" => new LineGridRuntime(),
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
#pragma warning restore CS0618
}
