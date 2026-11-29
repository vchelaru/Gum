using Gum.Converters;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using Shouldly;
using System.Reflection;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// #8615: applying a standard element's default state to its stock Apos.Shapes runtime gives the values the runtime
/// has when each variable is assigned to the runtime's own property directly, and the dispatch handles only the rest.
/// Also pins the standard variables the Apos dispatch used to drop.
/// </summary>
public class StandardDefaultStateValuesTests : RegistrationIsolatedTest
{
    public StandardDefaultStateValuesTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    public static IEnumerable<object[]> StockRuntimes() => StandardDefaultStateDispatchTests.StockRuntimes();

    // Assigns the value to the runtime's own property, converting as a direct assignment in code would.
    private static void SetDirectly(GraphicalUiElement runtime, string name, object value)
    {
        PropertyInfo? property = runtime.GetType().GetProperty(name);
        // Points and SourceFile have their own cases in the dispatch, so no runtime property ever took them.
        if (property == null || !property.CanWrite || property.DeclaringType == typeof(GraphicalUiElement) ||
            name is "Points" or "SourceFile")
        {
            runtime.SetProperty(name, value);
            return;
        }
        Type target = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        object converted = value.GetType() == target ? value
            : value is Gum.Managers.PositionUnitType positionUnit && target == typeof(GeneralUnitType) ? UnitConverter.ConvertToGeneralUnit(positionUnit)
            : target.IsEnum ? Enum.ToObject(target, value)
            : Convert.ChangeType(value, target);
        property.SetValue(runtime, converted);
    }

    // Every readable value-typed or string property of the visual and its renderable. Layout results and
    // identity are left out.
    private static Dictionary<string, object?> Snapshot(GraphicalUiElement element)
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        foreach ((object? target, string prefix) in new (object?, string)[] { (element, ""), (element.RenderableComponent, "Renderable.") })
        {
            if (target == null) continue;
            foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Type propertyType = property.PropertyType;
                if (!property.CanRead || property.GetIndexParameters().Length > 0 ||
                    !(propertyType.IsValueType || propertyType == typeof(string)) || propertyType == typeof(DateTime) ||
                    property.Name.StartsWith("Absolute") || property.Name is "Name" or "IsFullyCreated" ||
                    (prefix != "" && property.Name is "X" or "Y" or "Width" or "Height"))
                {
                    continue;
                }
                object? value;
                try
                {
                    value = property.GetValue(target);
                }
                catch (TargetInvocationException exception)
                {
                    value = exception.InnerException?.GetType().Name;
                }
                values[prefix + property.Name] = value;
            }
        }
        return values;
    }

    [Theory]
    [MemberData(nameof(StockRuntimes))]
    public void ApplyState_StandardDefaultState_MatchesTheValuesSetDirectly(string standardName, Func<GraphicalUiElement> create)
    {
        StateSave defaultState = StandardElementsManager.Self.GetDefaultStateFor(standardName)!;
        GraphicalUiElement applied = create();
        GraphicalUiElement direct = create();

        applied.ApplyState(defaultState);
        foreach (VariableSave variable in defaultState.Variables.Where(v => v.SetsValue && v.Value != null))
        {
            SetDirectly(direct, variable.Name, variable.Value!);
        }
        foreach (VariableListSave list in defaultState.VariableLists)
        {
            direct.SetProperty(list.Name, list.ValueAsIList);
        }

        Dictionary<string, object?> expected = Snapshot(direct);
        Dictionary<string, object?> actual = Snapshot(applied);
        foreach (KeyValuePair<string, object?> pair in expected)
        {
            actual[pair.Key].ShouldBe(pair.Value, $"{standardName}.{pair.Key}");
        }
    }

#pragma warning disable CS0618 // obsolete runtimes are still the stock runtimes of their standards
    public static IEnumerable<object[]> RuntimesWithPerAxisBlur() => new (string, Func<AposShapeRuntime>)[]
    {
        ("Line", () => new LineRuntime()),
    }.Select(item => new object[] { item.Item1, item.Item2 });
#pragma warning restore CS0618

    [Theory]
    [MemberData(nameof(RuntimesWithPerAxisBlur))]
    public void SetProperty_DropshadowBlur_SetsBothBlurAxes(string standardName, Func<AposShapeRuntime> create)
    {
        AposShapeRuntime runtime = create();

        runtime.SetProperty("DropshadowBlur", 10f);

        runtime.DropshadowBlurX.ShouldBe(10f, standardName);
        runtime.DropshadowBlurY.ShouldBe(10f, standardName);
    }

    private static readonly string[] GradientPositionUnitNames = { "GradientX1Units", "GradientY1Units", "GradientX2Units", "GradientY2Units" };

#pragma warning disable CS0618 // PixelsFromMiddleInverted and the obsolete shape runtimes still load from older projects
    private static readonly (Gum.Managers.PositionUnitType Saved, GeneralUnitType Expected)[] GradientUnitValues =
    {
        (Gum.Managers.PositionUnitType.PixelsFromLeft, GeneralUnitType.PixelsFromSmall),
        (Gum.Managers.PositionUnitType.PercentageWidth, GeneralUnitType.Percentage),
        (Gum.Managers.PositionUnitType.PixelsFromRight, GeneralUnitType.PixelsFromLarge),
        (Gum.Managers.PositionUnitType.PixelsFromCenterX, GeneralUnitType.PixelsFromMiddle),
        (Gum.Managers.PositionUnitType.PixelsFromCenterYInverted, GeneralUnitType.PixelsFromMiddleInverted),
        (Gum.Managers.PositionUnitType.PixelsFromBaseline, GeneralUnitType.PixelsFromBaseline),
    };

    private static readonly (string Name, Func<GraphicalUiElement> Create)[] GradientShapes =
    {
        ("Arc", () => new ArcRuntime()),
        ("Circle", () => new CircleRuntime()),
        ("Line", () => new LineRuntime()),
        ("Rectangle", () => new RectangleRuntime()),
    };
#pragma warning restore CS0618

    public static IEnumerable<object[]> GradientUnitCases() =>
        from shape in GradientShapes
        from name in GradientPositionUnitNames
        from value in GradientUnitValues
        select new object[] { shape.Name, name, value.Saved, value.Expected };

    // The tool saves gradient endpoint units as PositionUnitType; the runtime reads them as GeneralUnitType.
    [Theory]
    [MemberData(nameof(GradientUnitCases))]
    public void SetProperty_GradientUnitSavedAsPositionUnitType_ConvertsByMeaning(string shape, string name, Gum.Managers.PositionUnitType saved, GeneralUnitType expected)
    {
        GraphicalUiElement runtime = GradientShapes.First(item => item.Name == shape).Create();

        runtime.SetProperty(name, saved);

        runtime.GetType().GetProperty(name)!.GetValue(runtime).ShouldBe(expected);
    }
}
