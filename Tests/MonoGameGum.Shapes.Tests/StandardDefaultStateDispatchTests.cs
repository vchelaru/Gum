using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// #8615: every variable of a standard element's default state has a typed case on its stock Apos.Shapes runtime,
/// so applying the state never reaches a reflection fallback (slow on interpreted WASM).
/// </summary>
public class StandardDefaultStateDispatchTests : RegistrationIsolatedTest
{
    public StandardDefaultStateDispatchTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        // Circle, Rectangle and Polygon take Apos renderables only once the shape renderer is initialized.
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    public override void Dispose()
    {
        GraphicalUiElement.ReflectionFallbackObserver = null;
        base.Dispose();
    }

#pragma warning disable CS0618 // obsolete runtimes are still the stock runtimes of their standards
    public static IEnumerable<object[]> StockRuntimes() => new (string, Func<GraphicalUiElement>)[]
    {
        ("Arc", () => new ArcRuntime()),
        ("Circle", () => new CircleRuntime()),
        ("Line", () => new LineRuntime()),
        ("Polygon", () => new PolygonRuntime()),
        ("Rectangle", () => new RectangleRuntime()),
        ("Svg", () => new SvgRuntime()),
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

    // #9977: a project's Arc without an initialized shape renderer.
    [Fact]
    public void ApplyState_ArcDefaultStateOnThePlainArc_NeverUsesReflection()
    {
        ShapeRenderer.Self.SetIsInitializedForTesting(false);

        ApplyState_StandardDefaultStateOnStockRuntime_NeverUsesReflection("Arc", () => new ArcRuntime());
    }
}
