using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The Variable References box shows and stores only the lines the selected instance or component has itself (#9558).
/// The row of a variable that an inherited line sets stays locked and says where that line is.
/// </summary>
public class OwnReferenceLinesScenarioTests
{
    private const string References = "VariableReferences";

    [AvaloniaFact]
    public void SelectedStateOfTheComponentHasALine_AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        Select(grid, card, one);
        ShownLines(grid).ShouldBeEmpty();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Unique state");

        AddLine(grid, "X = Y");

        OwnLines(card.GetDefaultStateOrThrow()).ShouldBe(new[] { "X = Y" });
        VariableGridHarness.StoredValue(card, "One.Width").ShouldBeNull();
        ShownLines(grid).ShouldBe(new[] { "X = Y" });
        grid.Member("Width").IsReadOnly.ShouldBeTrue();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Unique state");
        ComponentSave saved = grid.ReadSaved(card);
        OwnLines(saved.States[0]).ShouldBe(new[] { "X = Y" });
    }

    [AvaloniaFact]
    public void CategoryStateSelectsTheComponentsState_AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        hovered.SetValue("One.StyleState", "Unique", "Style");
        Select(grid, card, one, hovered);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(hovered).ShouldBe(new[] { "X = Y" });
        hovered.GetVariableSave("One.Width").ShouldBeNull();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Unique state");
    }

    [AvaloniaFact]
    public void DefaultHasALine_AddingALineInACategoryState_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out _, out InstanceSave box);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        Select(grid, card, box);
        AddLine(grid, "Width = One.Width");
        Select(grid, card, box, hovered);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(hovered, "Box").ShouldBe(new[] { "X = Y" });
        hovered.GetVariableSave("Box.Width").ShouldBeNull();
        OwnLines(card.GetDefaultStateOrThrow(), "Box").ShouldBe(new[] { "Width = One.Width" });
        grid.Member("Width").DetailText.ShouldBe("Set by One.Width\nSet in Default state");
    }

    [AvaloniaFact]
    public void CategoryStateHasItsOwnValueNextToItsLines_TheValueStaysEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out _, out InstanceSave box);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        SetLines(card.GetDefaultStateOrThrow(), "Box", "Width = One.Width");
        SetLines(hovered, "Box", "X = Y");
        hovered.SetValue("Box.Width", 70f, "float");

        Select(grid, card, box, hovered);

        grid.Member("Width").IsReadOnly.ShouldBeFalse();
        grid.FieldText("Width").ShouldBe("70");
    }

    [AvaloniaFact]
    public void ComponentDefaultHasALine_AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        SetLines(grid.Project.Project.Components.Single(item => item.Name == "Icon").GetDefaultStateOrThrow(), null, "Width = Height");
        Select(grid, card, one);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(card.GetDefaultStateOrThrow()).ShouldBe(new[] { "X = Y" });
        VariableGridHarness.StoredValue(card, "One.Width").ShouldBeNull();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Default state");
    }

    [AvaloniaFact]
    public void InheritedInstance_AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        // Created first, so adding the base's instances adds their inherited copies here.
        ComponentSave derived = grid.Project.AddComponent("Derived", "Card");
        InstanceSave box = grid.Project.AddInstance(card, "Box", "Container");
        Select(grid, card, box);
        AddLine(grid, "Width = Height");
        Select(grid, derived, derived.GetInstance("Box")!);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(derived.GetDefaultStateOrThrow(), "Box").ShouldBe(new[] { "X = Y" });
        VariableGridHarness.StoredValue(derived, "Box.Width").ShouldBeNull();
        grid.Member("Width").IsReadOnly.ShouldBeTrue();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in base Card");
    }

    [AvaloniaFact]
    public void DerivedComponent_AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        ComponentSave derived = grid.Project.AddComponent("Derived", "Card");
        grid.Select(card);
        AddLine(grid, "Width = Height");
        grid.Select(derived);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(derived.GetDefaultStateOrThrow(), null).ShouldBe(new[] { "X = Y" });
        VariableGridHarness.StoredValue(derived, "Width").ShouldBeNull();
        grid.Member("Width").IsReadOnly.ShouldBeTrue();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in base Card");
    }

    [AvaloniaFact]
    public void OwnLineForTheSameVariable_OverridesTheInheritedOne()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        card.GetDefaultStateOrThrow().SetValue("Box.Width", 90f, "float");
        Select(grid, card, one);

        AddLine(grid, "Width = Box.Width");

        OwnLines(card.GetDefaultStateOrThrow()).ShouldBe(new[] { "Width = Box.Width" });
        VariableGridHarness.StoredValue(card, "One.Width").ShouldBe(90f);
        grid.Member("Width").DetailText.ShouldBe("Set by Box.Width");
        grid.Member("Width").DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void SeveralInstances_AddingALine_StoresOnlyThatLineOnEach()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        InstanceSave two = grid.Project.AddInstance(card, "Two", "Icon");
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        card.GetDefaultStateOrThrow().SetValue("Two.StyleState", "Unique", "Style");
        grid.Select(card);
        grid.Select(one, two);
        ShownLines(grid).ShouldBeEmpty();

        AddLine(grid, "X = Y");

        OwnLines(card.GetDefaultStateOrThrow(), "One").ShouldBe(new[] { "X = Y" });
        OwnLines(card.GetDefaultStateOrThrow(), "Two").ShouldBe(new[] { "X = Y" });
        VariableGridHarness.StoredValue(card, "One.Width").ShouldBeNull();
        VariableGridHarness.StoredValue(card, "Two.Width").ShouldBeNull();
    }

    [AvaloniaFact]
    public void UndoRedoAndMakeDefault_ChangeOnlyTheOwnLines()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        Select(grid, card, one);
        AddLine(grid, "X = Y");

        grid.Undo();
        OwnLines(grid.SelectedState.SelectedElement!.GetDefaultStateOrThrow()).ShouldBeEmpty();
        ShownLines(grid).ShouldBeEmpty();

        grid.Redo();
        OwnLines(grid.SelectedState.SelectedElement!.GetDefaultStateOrThrow()).ShouldBe(new[] { "X = Y" });
        ShownLines(grid).ShouldBe(new[] { "X = Y" });

        grid.PickRowMenuItem(References, "Make Default");
        grid.SelectedState.SelectedElement!.GetDefaultStateOrThrow().GetVariableListSave("One." + References).ShouldBeNull();
        ShownLines(grid).ShouldBeEmpty();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Unique state");
    }

    [AvaloniaFact]
    public void ClearingTheBox_KeepsTheInheritedLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        Select(grid, card, one);
        AddLine(grid, "X = Y");

        grid.TypeLinesAndApply(References);

        OwnLines(card.GetDefaultStateOrThrow()).ShouldBeEmpty();
        grid.Member("Width").IsReadOnly.ShouldBeTrue();
        grid.Member("Width").DetailText.ShouldBe("Set by Height\nSet in Icon, Unique state");
    }

    [AvaloniaFact]
    public void CopyAndPasteOfTheInstance_CarriesOnlyTheOwnLines()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        Select(grid, card, one);
        AddLine(grid, "X = Y");
        List<string> before = card.Instances.Select(instance => instance.Name).ToList();
        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();

        copyPaste.OnCopy(CopyType.InstanceOrElement);
        copyPaste.OnPaste(CopyType.InstanceOrElement);

        string pasted = card.Instances.Select(instance => instance.Name).Except(before).ShouldHaveSingleItem();
        OwnLines(card.GetDefaultStateOrThrow(), pasted).ShouldBe(new[] { "X = Y" });
    }

    [AvaloniaFact]
    public void StoredCopiesOfInheritedLines_StayAndAreShown()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        SetLines(card.GetDefaultStateOrThrow(), "One", "Width = Height", "X = Y");
        Select(grid, card, one);
        ShownLines(grid).ShouldBe(new[] { "Width = Height", "X = Y" });

        AddLine(grid, "Rotation = Box.Rotation");

        OwnLines(card.GetDefaultStateOrThrow()).ShouldBe(new[] { "Width = Height", "X = Y", "Rotation = Box.Rotation" });
    }

    // Card holds One, an Icon, and Box. Icon's Style/Unique state has Height 44 and the line Width = Height.
    private static ComponentSave AddCardWithIcon(VariableGridHarness grid, out InstanceSave one, out InstanceSave box)
    {
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSave unique = grid.Project.AddState(icon, grid.Project.AddCategory(icon, "Style"), "Unique");
        unique.SetValue("Height", 44f, "float");
        unique.SetValue("Width", 44f, "float");
        SetLines(unique, null, "Width = Height");
        ComponentSave card = grid.Project.AddComponent("Card");
        one = grid.Project.AddInstance(card, "One", "Icon");
        box = grid.Project.AddInstance(card, "Box", "Container");
        return card;
    }

    private static void Select(VariableGridHarness grid, ElementSave element, InstanceSave instance, StateSave? state = null)
    {
        grid.Select(element);
        if (state != null)
        {
            grid.Select(state);
        }
        grid.Select(instance);
        grid.SelectedState.SelectedStateSave.ShouldBe(state ?? element.DefaultState);
    }

    // What a user does: types one more line under what the box shows.
    private static void AddLine(VariableGridHarness grid, string line) =>
        grid.TypeLinesAndApply(References, ShownLines(grid).Append(line).ToArray());

    private static string[] ShownLines(VariableGridHarness grid) =>
        (grid.Editor<StringListTextBoxDisplay>(References).EditorTextBox.Text ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static List<string> OwnLines(StateSave state, string? instanceName = "One") =>
        state.GetVariableListSave(ListName(instanceName))?.ValueAsIList.Cast<string>().ToList() ?? new List<string>();

    private static void SetLines(StateSave state, string? instanceName, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string> { Name = ListName(instanceName), Type = "string", Value = lines.ToList() });

    private static string ListName(string? instanceName) => instanceName == null ? References : instanceName + "." + References;
}
