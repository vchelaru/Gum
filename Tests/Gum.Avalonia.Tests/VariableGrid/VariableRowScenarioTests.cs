using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid.ViewModels;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>The other row kinds and row actions: check boxes, combos, label scrubbing, Add Variable, and renaming through the Name row.</summary>
public class VariableRowScenarioTests
{
    [AvaloniaFact]
    public void ClickingACheckBox_SetsTheValue_AndUndoClearsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);

        CheckBox visible = grid.Editor<CheckBoxDisplay>("Visible").CheckBox;
        grid.Input.Click(visible);
        grid.Settle();

        VariableGridHarness.StoredValue(button, "Label.Visible").ShouldBe(false);

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Visible").ShouldBeNull();
        grid.Editor<CheckBoxDisplay>("Visible").CheckBox.IsChecked.ShouldBe(true);
    }

    [AvaloniaFact]
    public void ScrubbingALabel_SetsTheValue_AndRecordsOneUndo()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        grid.TypeAndEnter("X", "10");
        TextBoxDisplay x = grid.Editor<TextBoxDisplay>("X");
        TextBlock xLabel = x.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "X");
        global::Avalonia.Point start = grid.Input.CenterOf(xLabel);

        grid.Input.Drag(start, new global::Avalonia.Point(start.X + 20, start.Y), steps: 4);
        grid.Settle();

        VariableGridHarness.StoredValue(button, "Label.X").ShouldBe(30f);
        grid.FieldText("X").ShouldBe("30");

        grid.Undo();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.X").ShouldBe(10f);
    }

    [AvaloniaFact]
    public void PickingAParent_FromTheCombo_SetsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Holder", "Container");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);

        grid.PickComboItem("Parent", "Holder");

        VariableGridHarness.StoredValue(button, "Label.Parent").ShouldBe("Holder");
        grid.ComboText("Parent").ShouldBe("Holder");
    }

    [AvaloniaFact]
    public void IsSlotAndDefaultSlot_SetFromTheGrid_AreSaved()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave iconButton = grid.Project.AddComponent("IconButton");
        InstanceSave content = grid.Project.AddInstance(iconButton, "Content", "Container");
        grid.Select(content);

        grid.Editor<CheckBoxDisplay>("IsSlot").CheckBox.IsChecked = true;
        grid.Settle();
        grid.Select(iconButton);
        grid.PickComboItem("DefaultChildContainer", "Content");

        ComponentSave saved = grid.ReadSaved(iconButton);
        saved.Instances.Single().IsSlot.ShouldBeTrue();
        saved.GetDefaultStateOrThrow().GetValue("DefaultChildContainer").ShouldBe("Content");
    }

    // Toggle has the category; IconToggle and LeafToggle inherit it one and two levels down.
    [AvaloniaTheory]
    [InlineData("Toggle")]
    [InlineData("IconToggle")]
    [InlineData("LeafToggle")]
    public void InstanceInAComponent_ShowsTheRowsItShowsInAScreen_AndPickingAnInheritedStateIsOneUndoStep(string type)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddToggles(grid);
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave inScreen = grid.Project.AddInstance(screen, "Item", type);
        ComponentSave menu = grid.Project.AddComponent("Menu");
        InstanceSave inMenu = grid.Project.AddInstance(menu, "Item", type);
        grid.Select(inScreen);
        List<string> screenRows = grid.ShownMemberNames();

        grid.Select(inMenu);

        // Is Slot is offered only inside a component.
        grid.ShownMemberNames().Where(name => name != "IsSlot" && name != "Item.IsSlot").ShouldBe(screenRows);
        screenRows.ShouldContain("Item.LooksState");

        int historyBefore = grid.UndoManager.History.Actions.Count;
        grid.PickComboItem("LooksState", "Small");

        grid.ComboText("LooksState").ShouldBe("Small");
        VariableGridHarness.StoredValue(menu, "Item.LooksState").ShouldBe("Small");
        grid.ReadSaved(menu).DefaultState!.GetValue("Item.LooksState").ShouldBe("Small");
        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore + 1);

        grid.Undo();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Item.LooksState").ShouldBeNull();

        grid.Redo();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Item.LooksState").ShouldBe("Small");
    }

    [AvaloniaFact]
    public void InheritedInstance_InADerivedComponent_ShowsItsTypesInheritedCategory_AndStoresThePickThere()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddToggles(grid);
        ComponentSave menu = grid.Project.AddComponent("Menu");
        ComponentSave wideMenu = grid.Project.AddComponent("WideMenu", "Menu");
        grid.Project.AddInstance(menu, "Item", "LeafToggle");
        InstanceSave inherited = wideMenu.Instances.Single();
        inherited.DefinedByBase.ShouldBeTrue();
        grid.Select(inherited);

        grid.PickComboItem("LooksState", "Small");

        VariableGridHarness.StoredValue(wideMenu, "Item.LooksState").ShouldBe("Small");
        VariableGridHarness.StoredValue(menu, "Item.LooksState").ShouldBeNull();
    }

    [AvaloniaFact]
    public void InheritedCategory_HiddenFromInstancesByTheBase_HasNoRowInAComponent()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave toggle = AddToggles(grid);
        toggle.VariablesHiddenFromInstances.Add("LooksState");
        ComponentSave menu = grid.Project.AddComponent("Menu");
        InstanceSave item = grid.Project.AddInstance(menu, "Item", "LeafToggle");

        grid.Select(item);

        grid.ShownMemberNames().ShouldContain("Item.X");
        grid.ShownMemberNames().ShouldNotContain("Item.LooksState");
    }

    [AvaloniaFact]
    public void InheritedCategory_OnSeveralInstancesInACategoryState_SetsEach_AndOneUndoClearsThem()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddToggles(grid);
        ComponentSave menu = grid.Project.AddComponent("Menu");
        InstanceSave first = grid.Project.AddInstance(menu, "First", "IconToggle");
        InstanceSave second = grid.Project.AddInstance(menu, "Second", "LeafToggle");
        StateSaveCategory sizes = grid.Project.AddCategory(menu, "Sizes");
        StateSave compact = grid.Project.AddState(menu, sizes, "Compact");
        grid.Select(menu);
        grid.Select(compact);
        grid.Select(first, second);

        grid.PickComboItem("LooksState", "Small");

        VariableGridHarness.StoredValue(menu, "First.LooksState", compact).ShouldBe("Small");
        VariableGridHarness.StoredValue(menu, "Second.LooksState", compact).ShouldBe("Small");

        grid.Undo();

        StateSave undone = grid.SelectedState.SelectedElement!.Categories.Single().States.Single();
        undone.GetVariableSave("First.LooksState").ShouldBeNull();
        undone.GetVariableSave("Second.LooksState").ShouldBeNull();
    }

    private static ComponentSave AddToggles(VariableGridHarness grid)
    {
        ComponentSave toggle = grid.Project.AddComponent("Toggle");
        StateSaveCategory looks = grid.Project.AddCategory(toggle, "Looks");
        grid.Project.AddState(toggle, looks, "Big");
        grid.Project.AddState(toggle, looks, "Small");
        grid.Project.AddComponent("IconToggle", "Toggle");
        grid.Project.AddComponent("LeafToggle", "IconToggle");
        return toggle;
    }

    [AvaloniaFact]
    public void PickingACategoryState_OnAnInstance_SetsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSaveCategory looks = grid.Project.AddCategory(icon, "Looks");
        grid.Project.AddState(icon, looks, "Big");
        grid.Project.AddState(icon, looks, "Small");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave iconInstance = grid.Project.AddInstance(button, "IconInstance", "Icon");
        grid.Select(iconInstance);

        grid.PickComboItem("LooksState", "Small");

        VariableGridHarness.StoredValue(button, "IconInstance.LooksState").ShouldBe("Small");
        grid.ComboText("LooksState").ShouldBe("Small");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickingAStateOfAGrandparentsCategory_ListsItsStates_AndSavesThePick(bool onInstance)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave toggle = grid.Project.AddComponent("Toggle");
        StateSaveCategory looks = grid.Project.AddCategory(toggle, "Looks");
        grid.Project.AddState(toggle, looks, "Big");
        grid.Project.AddState(toggle, looks, "Small");
        grid.Project.AddComponent("IconToggle", "Toggle");
        ComponentSave leaf = grid.Project.AddComponent("LeafToggle", "IconToggle");
        ScreenSave menu = grid.Project.AddScreen("Menu");
        InstanceSave leafInstance = grid.Project.AddInstance(menu, "Leaf", "LeafToggle");
        ElementSave owner = onInstance ? menu : leaf;
        if (onInstance)
        {
            grid.Select(leafInstance);
        }
        else
        {
            grid.Select(leaf);
        }

        List<string?> listed = grid.Combo("LooksState").Items.Select(item => item?.ToString()).ToList();
        listed.ShouldContain("Big");
        listed.ShouldContain("Small");
        grid.PickComboItem("LooksState", "Small");

        string stored = onInstance ? "Leaf.LooksState" : "LooksState";
        grid.ComboText("LooksState").ShouldBe("Small");
        VariableGridHarness.StoredValue(owner, stored).ShouldBe("Small");
        StateSave saved = onInstance ? grid.ReadSaved(menu).DefaultState! : grid.ReadSaved(leaf).DefaultState!;
        saved.GetValue(stored).ShouldBe("Small");
    }

    // The Forms template's components store a State variable in their Default state.
    [AvaloniaFact]
    public void StoredRootState_HasNoRow_AndSelectingItWritesNothing()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave toggle = grid.Project.AddComponent("Toggle");
        StateSaveCategory looks = grid.Project.AddCategory(toggle, "Looks");
        grid.Project.AddState(toggle, looks, "Big");
        toggle.DefaultState!.SetValue("State", "Default", "State");
        int historyBefore = grid.UndoManager.History.Actions.Count;

        grid.Select(toggle);

        grid.ShownMemberNames().ShouldContain("LooksState");
        grid.ShownMemberNames().ShouldNotContain("State");
        VariableGridHarness.StoredValue(toggle, "State").ShouldBe("Default");
        VariableGridHarness.StoredValue(toggle, "LooksState").ShouldBeNull();
        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore);
    }

    [AvaloniaFact]
    public void PickingAnInstancesCategoryState_InACategoryState_FillsTheSiblings_AndOneUndoRemovesBoth()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSaveCategory color = grid.Project.AddCategory(icon, "Color");
        grid.Project.AddState(icon, color, "Black");
        grid.Project.AddState(icon, color, "White");
        grid.Project.AddState(icon, color, "Gray");
        icon.DefaultState!.SetValue("ColorState", "White", "Color");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave iconInstance = grid.Project.AddInstance(button, "IconInstance", "Icon");
        StateSaveCategory look = grid.Project.AddCategory(button, "Look");
        grid.Project.AddState(button, look, "Enabled");
        StateSave disabled = grid.Project.AddState(button, look, "Disabled");
        grid.Select(button);
        grid.Select(disabled);
        grid.Select(iconInstance);

        grid.PickComboItem("ColorState", "Gray");

        StoredInLook().ShouldBe(new object?[] { "White", "Gray" });
        VariableGridHarness.StoredValue(button, "IconInstance.ColorState").ShouldBeNull();

        grid.Undo();

        StoredInLook().ShouldBe(new object?[] { null, null });

        // Undo replaces the element's states, so they are read from the selected element.
        object?[] StoredInLook() => grid.SelectedState.SelectedElement!.Categories.Single().States
            .Select(state => state.GetVariableSave("IconInstance.ColorState")?.Value).ToArray();
    }

    [AvaloniaFact]
    public void StateCombo_ShowsAStateNameTheCategoryNoLongerHas_WithoutWritingIt_AndPickingAnotherCommitsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSaveCategory looks = grid.Project.AddCategory(icon, "Looks");
        grid.Project.AddState(icon, looks, "Big");
        grid.Project.AddState(icon, looks, "Small");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave iconInstance = grid.Project.AddInstance(button, "IconInstance", "Icon");
        button.DefaultState!.SetValue("IconInstance.LooksState", "Deleted", "Looks");
        grid.Select(button);
        int historyBefore = grid.UndoManager.History.Actions.Count;

        grid.Select(iconInstance);

        grid.ComboText("LooksState").ShouldBe("Deleted");
        VariableGridHarness.StoredValue(button, "IconInstance.LooksState").ShouldBe("Deleted");
        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore);

        grid.PickComboItem("LooksState", "Small");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "IconInstance.LooksState").ShouldBe("Small");
        grid.ComboText("LooksState").ShouldBe("Small");
        grid.Combo("LooksState").Items.Cast<object?>().ShouldNotContain("Deleted");
    }

    [AvaloniaFact]
    public void FontCombo_ShowsAFontThatIsNotInstalled_WithoutWritingIt_AndPickingAnotherCommitsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        button.DefaultState!.SetValue("Label.Font", "Not Installed Sans", "string");
        grid.Select(button);
        int historyBefore = grid.UndoManager.History.Actions.Count;

        grid.Select(label);

        grid.ComboText("Font").ShouldBe("Not Installed Sans");
        // The font field is editable, so it shows the name as text and lists only installed families.
        grid.Combo("Font").Items.Cast<object?>().ShouldBe(new object?[] { "Arial", "Verdana" });
        VariableGridHarness.StoredValue(button, "Label.Font").ShouldBe("Not Installed Sans");
        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore);

        grid.PickComboItem("Font", "Verdana");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Font").ShouldBe("Verdana");
        grid.ComboText("Font").ShouldBe("Verdana");
    }

    [AvaloniaFact]
    public void AddVariable_AddsARowForTheNewVariable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);

        grid.Dialogs.AnswerNext<AddVariableViewModel>(dialog =>
        {
            dialog.SelectedItem = "float";
            dialog.EnteredName = "Speed";
            return true;
        });
        grid.Input.Click(grid.View.AddVariableButton);
        grid.Settle();

        button.GetDefaultStateOrThrow().GetVariableSave("Speed").ShouldNotBeNull();
        grid.ShownMemberNames().ShouldContain("Speed");
        grid.TypeAndEnter("Speed", "4");
        VariableGridHarness.StoredValue(button, "Speed").ShouldBe(4f);
    }

    [AvaloniaFact]
    public void TypingANewInstanceName_RenamesTheInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        grid.TypeAndEnter("X", "12");

        grid.TypeAndEnter("Name", "Caption");

        label.Name.ShouldBe("Caption");
        VariableGridHarness.StoredValue(button, "Caption.X").ShouldBe(12f);
        grid.ShownMemberNames().ShouldContain("Caption.X");
        grid.Dialogs.Messages.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void MakeDefault_OnAMultiSelection_ClearsEveryInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave left = grid.Project.AddInstance(button, "Left", "Text");
        InstanceSave right = grid.Project.AddInstance(button, "Right", "Text");
        grid.Select(left, right);
        grid.TypeAndEnter("Y", "8");

        grid.PickRowMenuItem("Y", "Make Default");

        VariableGridHarness.StoredValue(button, "Left.Y").ShouldBeNull();
        VariableGridHarness.StoredValue(button, "Right.Y").ShouldBeNull();
    }

    [AvaloniaFact]
    public void EnteringTheSameValueAgain_RecordsNoUndo()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        grid.TypeAndEnter("Height", "44");
        int historyBefore = grid.UndoManager.History.Actions.Count;

        grid.TypeAndEnter("Height", "44");

        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore);
    }

    // Each stored value is the opposite of the inherited one, so the check box can only show it by reading it.
    [AvaloniaTheory]
    [InlineData("Container", "HasEvents", false)]
    [InlineData("Container", "ExposeChildrenEvents", false)]
    [InlineData("Container", "IgnoredByParentSize", true)]
    [InlineData("Container", "ClipsChildren", true)]
    [InlineData("Container", "WrapsChildren", true)]
    [InlineData("Container", "RaiseChildrenEventsOutsideOfBounds", true)]
    [InlineData("Sprite", "FlipVertical", true)]
    public void StoredBool_ShowsInItsCheckBox_AndClickingStoresTheOther(string type, string variable, bool stored)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave item = grid.Project.AddInstance(screen, "Item", type);
        if (variable == "WrapsChildren")
        {
            screen.DefaultState!.SetValue("Item.ChildrenLayout", ChildrenLayout.TopToBottomStack, nameof(ChildrenLayout));
        }
        grid.Project.Standard(type).DefaultState!.GetValue(variable).ShouldBe(!stored);
        screen.DefaultState!.SetValue("Item." + variable, stored, "bool");
        grid.Select(screen);
        grid.Select(item);
        grid.Editor<CheckBoxDisplay>(variable).CheckBox.IsChecked.ShouldBe(stored);

        grid.Input.Click(grid.Editor<CheckBoxDisplay>(variable).CheckBox);
        grid.Settle();

        grid.Editor<CheckBoxDisplay>(variable).CheckBox.IsChecked.ShouldBe(!stored);
        VariableGridHarness.StoredValue(screen, "Item." + variable).ShouldBe(!stored);
        VariableGridHarness.StoredValue(grid.ReadSaved(screen), "Item." + variable).ShouldBe(!stored);
    }

    [AvaloniaTheory]
    [InlineData("Text", "Text", "Line one\nLine two")]
    [InlineData("Sprite", "SourceFile", "../Content/Sprites/Hud.png")]
    public void StoredString_ShowsAsStored_AndLeavingWritesNothing(string type, string variable, string stored)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = grid.Project.AddComponent("Panel");
        grid.Project.AddInstance(panel, "Item", type);
        panel.DefaultState!.SetValue("Item." + variable, stored, "string");
        grid.Project.SaveAndReload();
        panel = grid.Project.Project.Components.Single();
        string file = Path.Combine(grid.Project.ProjectFolder, "Components", "Panel.gucx");
        string savedBefore = File.ReadAllText(file);
        int historyBefore = grid.UndoManager.History.Actions.Count;

        grid.Select(panel.GetInstance("Item")!);
        grid.FieldText(variable).ShouldBe(stored);
        grid.ClickAndLeave(variable);

        grid.FieldText(variable).ShouldBe(stored);
        VariableGridHarness.StoredValue(panel, "Item." + variable).ShouldBe(stored);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyBefore);
        File.ReadAllText(file).ShouldBe(savedBefore);
    }

    [AvaloniaFact]
    public void PickingASlotInsideAComponentInstance_StoresTheDottedParent_AndSelectingAgainShowsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave window = grid.Project.AddComponent("Window");
        grid.Project.AddInstance(window, "Body", "Container");
        window.DefaultState!.SetValue("DefaultChildContainer", "Body", "string");
        ScreenSave screen = grid.Project.AddScreen("Main");
        grid.Project.AddInstance(screen, "Dialog", "Window");
        InstanceSave label = grid.Project.AddInstance(screen, "Label", "Text");
        grid.Select(label);

        grid.PickComboItem("Parent", "Dialog.Body");

        grid.ComboText("Parent").ShouldBe("Dialog.Body");
        VariableGridHarness.StoredValue(screen, "Label.Parent").ShouldBe("Dialog.Body");
        VariableGridHarness.StoredValue(grid.ReadSaved(screen), "Label.Parent").ShouldBe("Dialog.Body");

        grid.Select(screen);
        grid.Select(label);

        grid.ComboText("Parent").ShouldBe("Dialog.Body");
    }
}
