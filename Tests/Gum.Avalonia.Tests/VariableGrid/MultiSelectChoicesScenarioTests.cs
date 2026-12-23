using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Presentation.Tests;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// With several instances selected, a row is shown only when every instance can store what is picked in it (#9577).
/// </summary>
public class MultiSelectChoicesScenarioTests
{
    /// <summary>How the two instances reach the category "Look" that their types both have.</summary>
    public enum Reach
    {
        Own,
        Inherited,
        ExposedTwice,
    }

    [AvaloniaTheory]
    [InlineData(Reach.Own, true)]
    [InlineData(Reach.Inherited, false)]
    [InlineData(Reach.ExposedTwice, true)]
    public void AStateRow_IsShownOnlyWhileTheTypesHaveTheSameStates(Reach reach, bool twoElements)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave first = AddLook(grid, "First", "A", "B", "C");
        ComponentSave second = AddLook(grid, "Second", "A", "B", "Z");
        InstanceSave[] pair = AddPair(grid, Reached(grid, first, reach), Reached(grid, second, reach), twoElements);

        using (CapturedToolLog log = new CapturedToolLog())
        {
            grid.Select(pair);
            log.Lines("variables.multiSelect").ShouldAllBe(line => line.Contains("Look State") && !line.Contains("Visible"));
            log.Lines("variables.multiSelect").ShouldNotBeEmpty();
        }
        Shows(grid, "LookState").ShouldBeFalse();
        Shows(grid, "Visible").ShouldBeTrue();

        // Each instance alone lists its own states.
        grid.Select(pair[0]);
        Choices(grid, "LookState").ShouldBe(new[] { "A", "B", "C" });
        grid.Select(pair[1]);
        Choices(grid, "LookState").ShouldBe(new[] { "A", "B", "Z" });

        // The same states in another order.
        grid.Project.AddState(first, first.Categories.Single(), "Z");
        grid.Project.AddState(second, second.Categories.Single(), "C");
        grid.Select(pair[0]);
        grid.Select(pair);

        grid.PickComboItem("LookState", "C");

        Stored(pair, "LookState").ShouldBe(new object?[] { "C", "C" });
        grid.Undo();
        Stored(pair, "LookState").ShouldBe(new object?[] { null, null });
        grid.Redo();
        Stored(pair, "LookState").ShouldBe(new object?[] { "C", "C" });
        grid.Select(pair[0]);
        grid.Select(pair);
        grid.PickRowMenuItem("LookState", grid.RowMenu("LookState").Single());
        Stored(pair, "LookState").ShouldBe(new object?[] { null, null });
    }

    [AvaloniaFact]
    public void PastingACategory_LeavesAStateThatOneInstanceLacksUnset()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave first = AddLook(grid, "First", "A", "B", "C");
        ComponentSave second = AddLook(grid, "Second", "A", "B", "Z");
        InstanceSave[] pair = AddPair(grid, first, second, twoElements: false);
        InstanceSave source = grid.Project.AddInstance(pair[0].ParentContainer!, "Source", "First");
        StateSave state = source.ParentContainer!.GetDefaultStateOrThrow();
        state.SetValue("Source.LookState", "C", "Look");
        state.SetValue("Source.Visible", false, "bool");
        grid.Select(source);
        grid.PickCategoryMenuItem("States and Visibility", "Copy Values");

        grid.Select(pair);
        grid.PickCategoryMenuItem("States and Visibility", "Paste Values");

        Stored(pair, "Visible").ShouldBe(new object?[] { false, false });
        Stored(pair, "LookState").ShouldBe(new object?[] { null, null });
    }

    [AvaloniaTheory]
    [InlineData("int", "string", false)]
    [InlineData("int", "int", true)]
    public void ABehaviorPropertyOfTheSameName_IsShownOnlyWhenTheTypeIsTheSame(string firstType, string secondType, bool isShown)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave first = AddWithProperty(grid, "First", firstType);
        ComponentSave second = AddWithProperty(grid, "Second", secondType);
        InstanceSave[] pair = AddPair(grid, first, second, twoElements: false);

        grid.Select(pair);

        Shows(grid, "Amount").ShouldBe(isShown);
        grid.Select(pair[1]);
        Shows(grid, "Amount").ShouldBeTrue();
    }

    // A state set by a reference is stored with the type "string", not the category's.
    [AvaloniaFact]
    public void AStateSetByAReference_DoesNotHideTheRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave type = AddLook(grid, "First", "A", "B");
        InstanceSave[] pair = AddPair(grid, type, type, twoElements: false);
        ScreenSave screen = (ScreenSave)pair[0].ParentContainer!;
        InstanceSave three = grid.Project.AddInstance(screen, "Three", type.Name);
        grid.Select(pair[0]);
        grid.PickComboItem("LookState", "B");
        grid.Select(pair[1]);
        grid.TypeLinesAndApply("VariableReferences", "LookState = One.LookState");
        screen.DefaultState!.GetVariableSave("Two.LookState")!.Value.ShouldBe("B");

        grid.Select(pair);
        Shows(grid, "LookState").ShouldBeTrue();
        grid.Select(pair[1], three);
        Shows(grid, "LookState").ShouldBeTrue();

        // The value outlives the reference, and so does its stored type.
        grid.Select(pair[1]);
        grid.TypeLinesAndApply("VariableReferences");
        screen.DefaultState!.SetValue("Two.LookState", "B");
        grid.Select(pair[1], three);
        grid.PickComboItem("LookState", "A");
        Stored(new[] { pair[1], three }, "LookState").ShouldBe(new object?[] { "A", "A" });
    }

    [AvaloniaTheory]
    [InlineData("Width", "MaxWidth", true)]
    [InlineData("MaxWidth", "Width", true)]
    [InlineData("Width", "FontSize", false)]
    public void ANumberRow_IsShownWhenBothTakeTheSameNumbers_AndIsNotEmptiedWhenOneCannotBe(string first, string second, bool isShown)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave[] pair = AddPair(grid, ExposingSize(grid, first), ExposingSize(grid, second), twoElements: false);

        grid.Select(pair);

        Shows(grid, "Size").ShouldBe(isShown);
        if (isShown)
        {
            grid.TypeAndEnter("Size", "7");
            Stored(pair, "Size").ShouldBe(new object?[] { 7f, 7f });
            grid.TypeAndEnter("Size", "");
            Stored(pair, "Size").ShouldBe(new object?[] { 0f, 0f });
        }
    }

    private static ComponentSave ExposingSize(VariableGridHarness grid, string variable)
    {
        ComponentSave component = grid.Project.AddComponent("With" + variable);
        grid.Project.AddInstance(component, "Inner", variable == "FontSize" ? "Text" : "Container");
        component.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Inner." + variable,
            Type = variable switch { "FontSize" => "int", "MaxWidth" => "float?", _ => "float" },
            ExposedAsName = "Size",
        });
        return component;
    }

    private static ComponentSave AddWithProperty(VariableGridHarness grid, string name, string type)
    {
        BehaviorSave behavior = new BehaviorSave { Name = name + "Behavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = type, Name = "Amount" });
        grid.Project.Project.Behaviors.Add(behavior);
        ComponentSave component = grid.Project.AddComponent(name);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
        return component;
    }

    private static ComponentSave AddLook(VariableGridHarness grid, string name, params string[] states)
    {
        ComponentSave component = grid.Project.AddComponent(name);
        StateSaveCategory look = grid.Project.AddCategory(component, "Look");
        foreach (string state in states)
        {
            grid.Project.AddState(component, look, state);
        }
        return component;
    }

    private static ComponentSave Reached(VariableGridHarness grid, ComponentSave component, Reach reach)
    {
        switch (reach)
        {
            case Reach.Inherited:
                return grid.Project.AddComponent(component.Name + "Derived", component.Name);
            case Reach.ExposedTwice:
                return Exposing(grid, Exposing(grid, component));
            default:
                return component;
        }
    }

    private static ComponentSave Exposing(VariableGridHarness grid, ComponentSave component)
    {
        ComponentSave outer = grid.Project.AddComponent(component.Name + "Outer");
        grid.Project.AddInstance(outer, "Inner", component.Name);
        outer.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Inner.LookState",
            Type = "Look",
            ExposedAsName = "LookState",
        });
        return outer;
    }

    private static InstanceSave[] AddPair(VariableGridHarness grid, ComponentSave first, ComponentSave second, bool twoElements)
    {
        ScreenSave screen = grid.Project.AddScreen("Main");
        ElementSave other = twoElements ? grid.Project.AddScreen("Other") : screen;
        return new[]
        {
            grid.Project.AddInstance(screen, "One", first.Name),
            grid.Project.AddInstance(other, "Two", second.Name),
        };
    }

    private static bool Shows(VariableGridHarness grid, string name) =>
        grid.ShownMemberNames().Any(shown => shown.EndsWith("." + name, StringComparison.Ordinal));

    private static List<string?> Choices(VariableGridHarness grid, string name) =>
        grid.Combo(name).Items.Cast<object?>().Select(item => item?.ToString()).ToList();

    // Undo replaces an element's content, so the values are read from the element the project has now.
    private static object?[] Stored(InstanceSave[] instances, string name) => instances
        .Select(instance => VariableGridHarness.StoredValue(
            Gum.Managers.ObjectFinder.Self.GetElementSave(instance.ParentContainer!.Name)!, instance.Name + "." + name))
        .ToArray();
}
