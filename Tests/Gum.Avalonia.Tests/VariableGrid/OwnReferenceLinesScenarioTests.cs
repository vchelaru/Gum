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

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("X = Y")]
    public void CategoryStateStoresAValueThatDefaultHasALineFor_TheValueIsEditable(string? ownLine)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out _, out InstanceSave box);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        SetLines(card.GetDefaultStateOrThrow(), "Box", "Width = One.Width");
        if (ownLine != null)
        {
            SetLines(hovered, "Box", ownLine.Length == 0 ? Array.Empty<string>() : new[] { ownLine });
        }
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

    // The picked state's Width beats the line in a running game. When it also sets the Height the line reads, the line runs again.
    [AvaloniaTheory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    public void CategoryStatePicksAStateThatStoresAValue_TheRowIsLockedOnlyWhenTheLineRunsAgain(bool lineInDefault, bool pickedSetsHeight, bool isLocked)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out InstanceSave one, out _);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        ComponentSave icon = grid.Project.Project.Components.Single(item => item.Name == "Icon");
        // Its own category, so that it is not filled with what Unique sets.
        StateSave small = grid.Project.AddState(icon, grid.Project.AddCategory(icon, "Size"), "Small");
        small.SetValue("Width", 24f, "float");
        if (pickedSetsHeight)
        {
            small.SetValue("Height", 30f, "float");
        }
        if (lineInDefault)
        {
            SetLines(card.GetDefaultStateOrThrow(), "One", "Width = One.Height");
        }
        else
        {
            SetLines(icon.GetDefaultStateOrThrow(), null, "Width = Height");
        }
        hovered.SetValue("One.SizeState", "Small", "Size");

        Select(grid, card, one, hovered);

        grid.Member("Width").IsReadOnly.ShouldBe(isLocked);
    }

    // The line runs again on the canvas and in a game, because the state changes what it reads.
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("X = Y")]
    public void CategoryStateAlsoSetsWhatDefaultsLineReads_TheValueIsLocked(string? ownLine)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out _, out InstanceSave box);
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        SetLines(card.GetDefaultStateOrThrow(), "Box", "Width = One.Width");
        if (ownLine != null)
        {
            SetLines(hovered, "Box", ownLine);
        }
        hovered.SetValue("Box.Width", 70f, "float");
        hovered.SetValue("One.Width", 50f, "float");

        Select(grid, card, box, hovered);

        grid.Member("Width").IsReadOnly.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void EmptyListInACategoryState_KeepsTheRowOfDefaultsLineLocked()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = AddCardWithIcon(grid, out _, out InstanceSave box);
        StateSaveCategory look = grid.Project.AddCategory(card, "Look");
        StateSave hovered = grid.Project.AddState(card, look, "Hovered");
        StateSave pressed = grid.Project.AddState(card, look, "Pressed");
        SetLines(card.GetDefaultStateOrThrow(), "Box", "Width = One.Width");
        Select(grid, card, box, hovered);

        AddLine(grid, "X = Y");
        Select(grid, card, box, pressed);
        pressed.GetVariableListSave("Box." + References).ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        ShouldBeSetInDefault(grid);

        Select(grid, card, box, hovered);
        grid.TypeLinesAndApply(References);
        hovered.GetVariableListSave("Box." + References).ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        ShouldBeSetInDefault(grid);

        static void ShouldBeSetInDefault(VariableGridHarness grid)
        {
            grid.Member("Width").IsReadOnly.ShouldBeTrue();
            grid.Member("Width").DetailText.ShouldBe("Set by One.Width\nSet in Default state");
        }
    }

    // The base picks Unique, whose line sets Width. The derived component picks a state that stores a Width instead, in the
    // same category or in another one.
    [AvaloniaTheory]
    [InlineData("Style", "Plain")]
    [InlineData("Size", "Big")]
    public void DerivedComponentPicksAStateWithAValue_TheLineOfTheBasesStateDoesNotLockIt(string category, string state)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave derived = AddDerivedOfCard(grid, out ComponentSave card);
        ComponentSave icon = grid.Project.Project.Components.Single(item => item.Name == "Icon");
        StateSaveCategory picked = icon.Categories.FirstOrDefault(item => item.Name == category) ?? grid.Project.AddCategory(icon, category);
        grid.Project.AddState(icon, picked, state).SetValue("Width", 31f, "float");
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        Select(grid, derived, derived.GetInstance("One")!);
        grid.Member("Width").IsReadOnly.ShouldBeTrue();

        grid.PickComboItem(category + "State", state);

        grid.FieldText("Width").ShouldBe("31");
        grid.Member("Width").IsReadOnly.ShouldBeFalse();
        grid.Member("Width").DetailText.ShouldBeNullOrEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Paste", "X = Y", new[] { "Width = Height", "Rotation = Height", "X = Y" })]
    [InlineData("PasteInAnotherElement", "X = Y", new[] { "Width = Height", "Rotation = Height", "X = Y" })]
    [InlineData("Duplicate", "X = Y", new[] { "Width = Height", "Rotation = Height", "X = Y" })]
    [InlineData("Paste", "Width = One.Width", new[] { "Rotation = Height", "Width = One.Width" })]
    public void PastingAnInheritedInstance_KeepsTheLinesOfItsBase(string command, string ownLine, string[] expected)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave derived = AddDerivedOfCard(grid, out ComponentSave card);
        SetLines(card.GetDefaultStateOrThrow(), "Box", "Width = Height", "Rotation = Height");
        SetLines(derived.GetDefaultStateOrThrow(), "Box", ownLine);
        ComponentSave target = command == "PasteInAnotherElement" ? grid.Project.AddComponent("Other") : derived;
        List<string> before = target.Instances.Select(instance => instance.Name).ToList();
        Select(grid, derived, derived.GetInstance("Box")!);
        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();

        if (command == "Duplicate")
        {
            copyPaste.OnDuplicate(CopyType.InstanceOrElement);
        }
        else
        {
            copyPaste.OnCopy(CopyType.InstanceOrElement);
            if (target != derived)
            {
                grid.Select(target);
            }
            copyPaste.OnPaste(CopyType.InstanceOrElement);
        }

        string pasted = target.Instances.Select(instance => instance.Name).Except(before).ShouldHaveSingleItem();
        OwnLines(target.GetDefaultStateOrThrow(), pasted).ShouldBe(expected);
        OwnLines(card.GetDefaultStateOrThrow(), "Box").ShouldBe(new[] { "Width = Height", "Rotation = Height" });
        OwnLines(derived.GetDefaultStateOrThrow(), "Box").ShouldBe(new[] { ownLine });
    }

    // Unique sets Width, so the copy leaves out only the base's Width line.
    [AvaloniaFact]
    public void PastingAnInheritedInstanceWithASelectedState_KeepsTheBasesOtherLines()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave derived = AddDerivedOfCard(grid, out ComponentSave card);
        SetLines(card.GetDefaultStateOrThrow(), "One", "Width = Box.Width", "Rotation = Box.Rotation");
        derived.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        List<string> before = derived.Instances.Select(instance => instance.Name).ToList();
        Select(grid, derived, derived.GetInstance("One")!);
        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();

        copyPaste.OnCopy(CopyType.InstanceOrElement);
        copyPaste.OnPaste(CopyType.InstanceOrElement);

        string pasted = derived.Instances.Select(instance => instance.Name).Except(before).ShouldHaveSingleItem();
        OwnLines(derived.GetDefaultStateOrThrow(), pasted).ShouldBe(new[] { "Rotation = Box.Rotation" });
    }

    private static ComponentSave AddDerivedOfCard(VariableGridHarness grid, out ComponentSave card)
    {
        card = AddCardWithIcon(grid, out _, out _, addDerived: true);
        return grid.Project.Project.Components.Single(item => item.Name == "Derived");
    }

    // Card holds One, an Icon, and Box. Icon's Style/Unique state has Height 44 and the line Width = Height.
    private static ComponentSave AddCardWithIcon(VariableGridHarness grid, out InstanceSave one, out InstanceSave box, bool addDerived = false)
    {
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSave unique = grid.Project.AddState(icon, grid.Project.AddCategory(icon, "Style"), "Unique");
        unique.SetValue("Height", 44f, "float");
        unique.SetValue("Width", 44f, "float");
        SetLines(unique, null, "Width = Height");
        ComponentSave card = grid.Project.AddComponent("Card");
        if (addDerived)
        {
            // Before the instances, so that adding them adds their inherited copies here.
            grid.Project.AddComponent("Derived", "Card");
        }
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
