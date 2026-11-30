using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;

namespace SkiaGum.Tests.Runtimes;

/// <summary>
/// #8615: every variable of a standard element's default state has a typed case on its stock Skia runtime,
/// so applying the state never reaches a reflection fallback (slow on interpreted WASM).
/// </summary>
public class StandardDefaultStateDispatchTests : BaseTestClass
{
    public StandardDefaultStateDispatchTests()
    {
        new SystemManagers().Initialize();
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        // The Text default font file is not deployed with the tests; this test is about the dispatch.
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
    }

    public override void Dispose()
    {
        GraphicalUiElement.ReflectionFallbackObserver = null;
        base.Dispose();
    }

#pragma warning disable CS0618 // obsolete runtimes are still the stock runtimes of their standards
    public static IEnumerable<object[]> StockRuntimes() => new (string, Func<GraphicalUiElement>)[]
    {
        ("Arc", () => new SkiaGum.GueDeriving.ArcRuntime()),
        ("Circle", () => new SkiaGum.GueDeriving.CircleRuntime()),
        ("ColoredCircle", () => new SkiaGum.GueDeriving.ColoredCircleRuntime()),
        ("ColoredRectangle", () => new SkiaGum.GueDeriving.ColoredRectangleRuntime()),
        ("Container", () => new SkiaGum.GueDeriving.ContainerRuntime()),
        ("Line", () => new SkiaGum.GueDeriving.LineRuntime()),
        ("LottieAnimation", () => new SkiaGum.GueDeriving.LottieAnimationRuntime()),
        ("NineSlice", () => new NineSliceRuntime()),
        ("Polygon", () => new SkiaGum.GueDeriving.PolygonRuntime()),
        ("Rectangle", () => new RectangleRuntime()),
        ("RoundedRectangle", () => new SkiaGum.GueDeriving.RoundedRectangleRuntime()),
        ("Sprite", () => new SkiaGum.GueDeriving.SpriteRuntime()),
        ("Svg", () => new SkiaGum.GueDeriving.SvgRuntime()),
        ("Text", () => new SkiaGum.GueDeriving.TextRuntime()),
    }.Select(item => new object[] { item.Item1, item.Item2 });
#pragma warning restore CS0618

    [Theory]
    [MemberData(nameof(StockRuntimes))]
    public void ApplyState_StandardDefaultStateOnStockRuntime_NeverUsesReflection(string standardName, Func<GraphicalUiElement> create)
    {
        GraphicalUiElement runtime = create();
        StateSave defaultState = StandardElementsManager.Self.GetDefaultStateFor(standardName)!;
        List<string> reflected = new List<string>();
        GraphicalUiElement.ReflectionFallbackObserver = (_, name) => reflected.Add(name);

        runtime.ApplyState(defaultState);

        reflected.ShouldBeEmpty($"{standardName} ({reflected.Count}): {string.Join(", ", reflected)}");
    }
}
