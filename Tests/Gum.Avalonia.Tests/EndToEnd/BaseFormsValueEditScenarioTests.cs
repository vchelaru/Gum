using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Turning IsEnabled off on a component updates the category states the behavior line wrote on its instances in other
/// elements, as a change of the component's file on disk does. A state the user stored stays.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BaseFormsValueEditScenarioTests
{
    private const string State = "CheckBoxCategoryState";

    [AvaloniaFact]
    public void DisablingAComponent_UpdatesTheStatesItsLineWroteInOtherElements_AsOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave checkBox = AddCheckBox(tree);
        tree.Project.AddComponent("FancyCheckBox", "CheckBox");
        ScreenSave title = tree.Project.AddScreen("Title");
        ScreenSave derivedTitle = tree.Project.AddScreen("DerivedTitle");
        foreach (string name in new[] { "Checked", "Picked", "Untouched", "Enabled" })
        {
            tree.Project.AddInstance(title, name, "CheckBox");
        }
        tree.Project.AddInstance(title, "Fancy", "FancyCheckBox");
        tree.Project.AddInstance(derivedTitle, "Fancy", "FancyCheckBox");
        tree.TreeManager.RefreshUi();
        foreach (InstanceSave instance in new[] { title.GetInstance("Checked")!, title.GetInstance("Fancy")!, derivedTitle.Instances.Single() })
        {
            tree.Click(tree.NodeFor(instance));
            Toggle(tree, "IsChecked");
        }
        // Beside a Forms value of its own, which gives another state.
        title.DefaultState!.SetValue("Picked.IsChecked", true, "bool");
        title.DefaultState!.SetValue("Picked." + State, "Highlighted", "string");
        title.DefaultState!.SetValue("Enabled.IsEnabled", true, "bool");
        title.DefaultState!.SetValue("Enabled.IsChecked", true, "bool");
        title.DefaultState!.SetValue("Enabled." + State, "EnabledOn", "string");
        Stored(title).ShouldBe(new[] { "Checked=EnabledOn", "Enabled=EnabledOn", "Fancy=EnabledOn", "Picked=Highlighted" });
        tree.SaveAll();
        tree.Click(tree.NodeFor(checkBox));
        ProjectFileSnapshot start = tree.SnapshotFiles();

        Toggle(tree, "IsEnabled");

        checkBox.DefaultState!.GetValue("IsEnabled").ShouldBe(false);
        Stored(title).ShouldBe(new[] { "Checked=DisabledOn", "Enabled=EnabledOn", "Fancy=DisabledOn", "Picked=Highlighted" });
        Stored(derivedTitle).ShouldBe(new[] { "Fancy=DisabledOn" });
        File.ReadAllText(Path.Combine(tree.Project.ProjectFolder, "Screens", "Title.gusx")).ShouldContain("DisabledOn");
        ProjectFileSnapshot disabled = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(disabled, "redo");
        tree.Grid.PickRowMenuItem("IsEnabled", "Make Default");
        Stored(title).ShouldBe(new[] { "Checked=EnabledOn", "Enabled=EnabledOn", "Fancy=EnabledOn", "Picked=Highlighted" });
    }

    // Every Forms project has a line that writes a Width.
    [AvaloniaTheory]
    [InlineData("Sprite")]
    [InlineData("Container")]
    public void EditingAStandardElement_InAFormsProject_KeepsTheStatesStoredInOtherElements(string standard)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave title = AddScreenWithCheckedBox(tree, "Icon.Width = IsChecked ? 10 : 20");
        tree.Project.AddInstance(title, "Other", standard);
        tree.Grid.Select(tree.Project.Standard(standard));

        tree.Grid.TypeAndEnter("Width", "9");

        tree.ThrowIfCrashed();
        tree.Project.Standard(standard).DefaultState!.GetValue("Width").ShouldBe(9f);
        Stored(title).ShouldBe(new[] { "Checked=EnabledOn" });
    }

    [AvaloniaFact]
    public void EditingAStandardElement_UpdatesTheStateOfALineThatReadsTheValue()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave title = AddScreenWithCheckedBox(tree, State + " = Rotation > 5 ? (IsChecked ? \"DisabledOn\" : \"DisabledOff\") : (IsChecked ? \"EnabledOn\" : \"EnabledOff\")");
        tree.Grid.Select(tree.Project.Standard("Container"));

        tree.Grid.TypeAndEnter("Rotation", "9");

        tree.ThrowIfCrashed();
        Stored(title).ShouldBe(new[] { "Checked=DisabledOn" });
    }

    [AvaloniaTheory]
    [InlineData("Width = IsChecked ? Height * 2 : 10", 60f)]
    [InlineData("Width = Height * Rotation", 0f)]
    [InlineData("Width = IsChecked ? Height : Rotation", 30f)]
    public void EditingAValueALineReads_UpdatesTheLineOnTheInstanceAndTheComponent(string line, float width)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave title = AddScreenWithCheckedBox(tree, line);
        ComponentSave checkBox = tree.Project.Project.Components.Single(item => item.Name == "CheckBox");
        tree.Click(tree.NodeFor(title.Instances.Single()));

        tree.Grid.TypeAndEnter("Height", "30");
        title.DefaultState!.GetValueRecursive("Checked.Width").ShouldBe(width);

        tree.Grid.Select(checkBox);
        Toggle(tree, "IsChecked");
        tree.Grid.TypeAndEnter("Height", "30");
        checkBox.DefaultState!.GetValueRecursive("Width").ShouldBe(width);
    }

    private static ScreenSave AddScreenWithCheckedBox(ProjectTreeHarness tree, string line)
    {
        AddCheckBox(tree);
        List<string> lines = tree.Project.Project.Behaviors.Single(item => item.Name == "CheckBoxBehavior").ToolOnlyVariableReferences;
        lines.RemoveAll(item => item.StartsWith(line.Split('=')[0], StringComparison.Ordinal));
        lines.Add(line);
        ScreenSave title = tree.Project.AddScreen("Title");
        InstanceSave instance = tree.Project.AddInstance(title, "Checked", "CheckBox");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(instance));
        Toggle(tree, "IsChecked");
        Stored(title).ShouldBe(new[] { "Checked=EnabledOn" });
        return title;
    }

    private static ComponentSave AddCheckBox(ProjectTreeHarness tree)
    {
        GumProjectSave project = tree.Project.Project;
        BehaviorSave behavior = new BehaviorSave { Name = "CheckBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsChecked", Value = false });
        behavior.ToolOnlyVariableReferences.Add(
            State + " = IsEnabled ? (IsChecked ? \"EnabledOn\" : \"EnabledOff\") : (IsChecked ? \"DisabledOn\" : \"DisabledOff\")");
        project.Behaviors.RemoveAll(item => item.Name == behavior.Name);
        project.BehaviorReferences.RemoveAll(item => item.Name == behavior.Name);
        project.Behaviors.Add(behavior);
        project.BehaviorReferences.Add(new BehaviorReference { Name = behavior.Name });

        ComponentSave checkBox = tree.Project.AddComponent("CheckBox");
        checkBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
        StateSaveCategory category = tree.Project.AddCategory(checkBox, "CheckBoxCategory");
        foreach (string state in new[] { "EnabledOn", "EnabledOff", "DisabledOn", "DisabledOff", "Highlighted" })
        {
            tree.Project.AddState(checkBox, category, state);
        }
        return checkBox;
    }

    private static void Toggle(ProjectTreeHarness tree, string member)
    {
        tree.Grid.Input.Click(tree.Grid.Row(member).GetVisualDescendants().OfType<CheckBox>().Single());
        tree.Grid.Settle();
        tree.ThrowIfCrashed();
    }

    private static string[] Stored(ElementSave element) => element.DefaultState!.Variables
        .Where(item => item.GetRootName() == State)
        .Select(item => $"{item.SourceObject}={item.Value}")
        .Order(StringComparer.Ordinal).ToArray();
}
