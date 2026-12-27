using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RaylibGum.Tests.Runtimes;

/// <summary>
/// #8615: every variable of a standard element's default state has a typed case on its stock raylib runtime,
/// so applying the state never reaches the reflection fallback (slow on interpreted WASM).
/// </summary>
public class StandardDefaultStateDispatchTests : BaseTestClass
{
    public override void Dispose()
    {
        GraphicalUiElement.ReflectionFallbackObserver = null;
        base.Dispose();
    }

#pragma warning disable CS0618 // ColoredRectangle is obsolete but still a standard element
    public static IEnumerable<object[]> StockRuntimes() => new (string, Func<GraphicalUiElement>)[]
    {
        ("Arc", () => new ArcRuntime()),
        ("Container", () => new ContainerRuntime()),
        ("Circle", () => new CircleRuntime()),
        ("Rectangle", () => new RectangleRuntime()),
        ("ColoredRectangle", () => new ColoredRectangleRuntime()),
        ("Text", () => new TextRuntime()),
        ("Sprite", () => new SpriteRuntime()),
        ("NineSlice", () => new NineSliceRuntime()),
        ("Polygon", () => new PolygonRuntime()),
    }.Select(item => new object[] { item.Item1, item.Item2 });
#pragma warning restore CS0618

    [Theory]
    [MemberData(nameof(StockRuntimes))]
    public void ApplyState_StandardDefaultStateOnStockRuntime_NeverUsesReflection(string standardName, Func<GraphicalUiElement> create)
    {
        GraphicalUiElement runtime = create();
        // Arc is not in a new project's standards yet, so core has no default state for its name.
        StateSave defaultState = standardName == "Arc"
            ? StandardElementsManager.GetArcState()
            : StandardElementsManager.Self.GetDefaultStateFor(standardName)!;
        List<string> reflected = new List<string>();
        GraphicalUiElement.ReflectionFallbackObserver = (_, name) => reflected.Add(name);

        runtime.ApplyState(defaultState);

        reflected.ShouldBeEmpty($"{standardName}: {string.Join(", ", reflected)}");
    }
}
