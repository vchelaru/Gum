using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A line inside a component reads a value that an instance of the component sets. Other has Size (5), Count (an int, 5), Gap (1), Box and
/// Box2, whose Width is exposed as Box2W; Big inherits from Other. Mid has Core (an Other), whose Size it exposes as CoreSize.
/// Main has In (an Other), Large (a Big) and Outer (a Mid). What a screen stores for
/// <c>In.Box.Height</c> is what the game shows there, however the line names what it reads.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InstanceReferenceLineScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Height = Size", "Size", 9f, 11f)]
    [InlineData("Height = Components/Other.Size", "Size", 9f, 11f)]
    [InlineData("Height = Count", "Count", 9f, 11f)]
    [InlineData("Height = Size * 2 + Gap", "Size", 19f, 23f)]
    [InlineData("Height = Components/Other.Size * 2", "Size", 18f, 22f)]
    [InlineData("Height = Box2.Width", "Box2W", 9f, 11f)]
    [InlineData("Height = Box2W", "Box2W", 9f, 11f)]
    [InlineData("Height = Max(Box2.Width, Gap)", "Box2W", 9f, 11f)]
    public void ValueTypedOnTheInstance(string line, string variable, float first, float second)
    {
        using ProjectTreeHarness tree = Build(line);

        TypeUndoRedo(tree, "In", variable, "9", () => CheckIn(tree, "In.Box.Height", first));
        TypeUndoRedo(tree, "In", variable, "11", () => CheckIn(tree, "In.Box.Height", second));

        // With nothing set on the instance, the component's own value is inherited.
        Click(tree, "In");
        UndoRedo(tree, () => tree.Grid.PickRowMenuItem(variable, "Make Default"), () => CheckIn(tree, "In.Box.Height", null));
    }

    [AvaloniaTheory]
    [InlineData("Large", "Size", "Large.Box.Height")]
    [InlineData("Outer", "CoreSize", "Outer.Core.Box.Height")]
    public void DerivedComponent_AndTwoLevelsDeep(string instance, string variable, string stored)
    {
        using ProjectTreeHarness tree = Build("Height = Size * 2 + Gap");

        TypeUndoRedo(tree, instance, variable, "9", () => CheckIn(tree, stored, 19f));
        TypeUndoRedo(tree, instance, variable, "11", () => CheckIn(tree, stored, 23f));
    }

    [AvaloniaFact]
    public void SeveralSelectedInstances()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        Click(tree, "In");
        tree.Click(tree.NodeFor(Main(tree).GetInstance("Large")!), RawInputModifiers.Control);

        UndoRedo(tree, () => tree.Grid.TypeAndEnter("Size", "9"), () =>
        {
            CheckIn(tree, "In.Box.Height", 9f);
            CheckIn(tree, "Large.Box.Height", 9f);
        });
    }

    // Wide of Main's own category sets Size; Highlighted of Other's category gives Size 20 to an instance that picks it.
    [AvaloniaFact]
    public void CategoryStates()
    {
        using ProjectTreeHarness tree = Build("Height = Size + Gap");
        ComponentSave other = Other(tree);
        StateSaveCategory look = tree.Project.AddCategory(other, "Look");
        tree.Project.AddState(other, look, "Highlighted").SetValue("Size", 20f, variableType: "float");
        StateSaveCategory mode = tree.Project.AddCategory(Main(tree), "Mode");
        StateSave wide = tree.Project.AddState(Main(tree), mode, "Wide");
        tree.SaveAll();
        object? InWide() => Main(tree).Categories.Single().States.Single().GetValue("In.Box.Height");

        Click(tree, "In");
        tree.SelectedState.SelectedStateSave = wide;
        tree.SelectedState.SelectedInstance = Main(tree).GetInstance("In");
        UndoRedo(tree, () => tree.Grid.TypeAndEnter("Size", "30"), () =>
        {
            InWide().ShouldBe(31f);
            CheckIn(tree, "In.Box.Height", null);
        });

        // The state shows the instance's Gap, which only the Default state sets.
        tree.SelectedState.SelectedStateSave = Main(tree).DefaultState;
        TypeUndoRedo(tree, "In", "Gap", "3", () =>
        {
            CheckIn(tree, "In.Box.Height", 8f);
            InWide().ShouldBe(33f);
        });

        Click(tree, "In");
        UndoRedo(tree, () => tree.Grid.PickComboItem("LookState", "Highlighted"), () => CheckIn(tree, "In.Box.Height", 23f));
    }

    [AvaloniaFact]
    public void ValueTypedInTheComponent_ReachesTheInstancesThatSetAnotherInput()
    {
        using ProjectTreeHarness tree = Build("Height = Size + Gap");
        TypeUndoRedo(tree, "In", "Size", "9", () => CheckIn(tree, "In.Box.Height", 10f));
        TypeUndoRedo(tree, "Outer", "CoreSize", "20", () => CheckIn(tree, "Outer.Core.Box.Height", 21f));

        tree.Click(tree.NodeFor(Other(tree)));
        UndoRedo(tree, () => tree.Grid.TypeAndEnter("Gap", "4"), () =>
        {
            CheckIn(tree, "In.Box.Height", 13f);
            CheckIn(tree, "Outer.Core.Box.Height", 24f);
            CheckIn(tree, "Large.Box.Height", null);
        });
    }

    [AvaloniaFact]
    public void LineTypedAndRemovedInTheComponent()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        TypeUndoRedo(tree, "In", "Size", "9", () => CheckIn(tree, "In.Box.Height", 9f));
        TypeUndoRedo(tree, "Outer", "CoreSize", "20", () => CheckIn(tree, "Outer.Core.Box.Height", 20f));

        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Size * 3"), () =>
        {
            CheckIn(tree, "In.Box.Height", null);
            CheckIn(tree, "In.Box.Width", 27f);
            CheckIn(tree, "Outer.Core.Box.Height", null);
            CheckIn(tree, "Outer.Core.Box.Width", 60f);
        });
    }

    [AvaloniaFact]
    public void ScreenThatInheritsTheInstance_KeepsItsOwnSize()
    {
        using ProjectTreeHarness tree = Build("Height = Size + Gap");
        ScreenSave derived = tree.Project.AddScreen("Main2");
        derived.BaseType = "Main";
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        derived.DefaultState!.SetValue("In.Size", 40f, variableType: "float");
        tree.TreeManager.RefreshUi();
        tree.SaveAll();

        TypeUndoRedo(tree, "In", "Gap", "3", () =>
        {
            CheckIn(tree, "In.Box.Height", 8f);
            VariableGridHarness.StoredValue(derived, "In.Box.Height").ShouldBe(43f);
            Shown(derived, "In.Box.Height").ShouldBe(43f);
        });
    }

    // Main's own line sets In.Size, so an edit of Other's neighbor reaches Box through two lines.
    [AvaloniaFact]
    public void ValueThatALineOfTheScreenGivesTheInstance()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        ComponentSave styles = tree.Project.AddComponent("Styles");
        AddVariable(styles, "Large", 50f);
        tree.TreeManager.RefreshUi();
        tree.SaveAll();
        Click(tree, "In");
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Size = Components/Styles.Large"), () => CheckIn(tree, "In.Box.Height", 50f));

        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single(item => item.Name == "Styles")));
        UndoRedo(tree, () => tree.Grid.TypeAndEnter("Large", "60"), () => CheckIn(tree, "In.Box.Height", 60f));
    }

    // Large is a Big, which has no line of its own either once Other's goes.
    [AvaloniaTheory]
    [InlineData("Height = Size")]
    [InlineData("Height = Size * 2")]
    [InlineData("Height = Size", "// Height = Size")]
    public void OnlyLineOfTheComponentRemoved(string line, params string[] left)
    {
        using ProjectTreeHarness tree = Build(line);
        float factor = line.Contains('*') ? 2 : 1;
        TypeUndoRedo(tree, "In", "Size", "11", () => CheckIn(tree, "In.Box.Height", 11f * factor));
        TypeUndoRedo(tree, "Large", "Size", "12", () => CheckIn(tree, "Large.Box.Height", 12f * factor));
        TypeUndoRedo(tree, "Outer", "CoreSize", "13", () => CheckIn(tree, "Outer.Core.Box.Height", 13f * factor));

        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", left), () =>
        {
            foreach (string path in new[] { "In.Box.Height", "Large.Box.Height", "Outer.Core.Box.Height" })
            {
                CheckIn(tree, path, null);
                Shown(Main(tree), path).ShouldBe(5f * factor);
            }
        });
    }

    // A project saved before instances stored these values: undo and redo of an edit elsewhere add none.
    [AvaloniaFact]
    public void UndoOfAnotherEdit_AddsNoValueTheFileLacked()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        Main(tree).DefaultState!.SetValue("In.Size", 9f, variableType: "float");
        tree.SaveAll();

        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        ProjectFileSnapshot before = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        tree.Grid.TypeAndEnter("Name", "Frame");
        CheckIn(tree, "In.Frame.Height", null);
        tree.Undo();

        tree.SnapshotFiles().ShouldMatch(before, "undo of the rename");
        CheckIn(tree, "In.Box.Height", null);
    }

    // Other's own Width line does not change, but Box's new line reads its result. Main never stores In.Width. Wide of Main's
    // category sets only Gap, so there Width comes from the Size that the Default state sets.
    [AvaloniaFact]
    public void LineTypedInTheComponent_ThatReadsTheResultOfAnotherLine()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        tree.Click(tree.NodeFor(Other(tree)));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Size * 3");
        TypeUndoRedo(tree, "In", "Size", "9", () => CheckIn(tree, "In.Box.Height", 9f));
        StateSaveCategory mode = tree.Project.AddCategory(Main(tree), "Mode");
        StateSave wide = tree.Project.AddState(Main(tree), mode, "Wide");
        wide.SetValue("In.Gap", 4f, variableType: "float");
        tree.SaveAll();
        object? InWide() => Main(tree).Categories.Single().States.Single().GetValue("In.Box.Height");

        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width"), () =>
        {
            CheckIn(tree, "In.Box.Height", 27f);
            InWide().ShouldBeNull();
        });
        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width + Gap"), () =>
        {
            CheckIn(tree, "In.Box.Height", 28f);
            InWide().ShouldBe(31f);
        });
    }

    // In stores the result and Large, as in a file from an older version, does not. The game shows the right value for both.
    [AvaloniaFact]
    public void ComponentFileChangedOutsideTheTool_CorrectsStoredValuesAndAddsNone()
    {
        using ProjectTreeHarness tree = Build("Height = Size + Gap");
        TypeUndoRedo(tree, "In", "Size", "9", () => CheckIn(tree, "In.Box.Height", 10f));
        Main(tree).DefaultState!.SetValue("Large.Size", 8f, variableType: "float");
        Other(tree).DefaultState!.SetValue("Gap", 4f);
        tree.SaveAll();
        string file = Path.Combine(tree.Project.ProjectFolder, "Components", "Other.gucx");
        string changed = File.ReadAllText(file);
        Other(tree).DefaultState!.SetValue("Gap", 1f);
        tree.SaveAll();
        File.WriteAllText(file, changed);

        FileChangeReactionLogic fileChanges = TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>();
        using (fileChanges.DeferDependentUpdates())
        {
            fileChanges.ReactToFileChanged(new FilePath(file));
        }

        CheckIn(tree, "In.Box.Height", 13f);
        CheckIn(tree, "Large.Box.Height", null);
        Shown(Main(tree), "Large.Box.Height").ShouldBe(12f);
    }

    // Main also reads Other by name, so the same edit changes Main through a line and inside In.
    [AvaloniaFact]
    public void LineTypedInTheComponent_WhenTheScreenAlsoReadsIt()
    {
        using ProjectTreeHarness tree = Build("Height = Size");
        TypeUndoRedo(tree, "In", "Size", "9", () => CheckIn(tree, "In.Box.Height", 9f));
        Click(tree, "Large");
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Components/Other.Box.Width"), () => { });

        tree.Click(tree.NodeFor(Other(tree).GetInstance("Box")!));
        UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Size * 3"), () =>
        {
            CheckIn(tree, "In.Box.Height", null);
            CheckIn(tree, "In.Box.Width", 27f);
            CheckIn(tree, "Large.Height", 15f);
        });
    }

    private static ComponentSave Other(ProjectTreeHarness tree) => tree.Project.Project.Components.Single(item => item.Name == "Other");

    private static ProjectTreeHarness Build(params string[] lines)
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave other = tree.Project.AddComponent("Other");
        AddVariable(other, "Size", 5f);
        AddVariable(other, "Gap", 1f);
        other.DefaultState!.Variables.Add(new VariableSave { Name = "Count", Type = "int", Value = 5, SetsValue = true, IsCustomVariable = true });
        InstanceSave box = tree.Project.AddInstance(other, "Box", "Container");
        InstanceSave box2 = tree.Project.AddInstance(other, "Box2", "Container");
        other.DefaultState!.SetValue("Box2.Width", 5f, box2);
        other.DefaultState.GetVariableSave("Box2.Width")!.ExposedAsName = "Box2W";
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(box));
        tree.Grid.TypeLinesAndApply("VariableReferences", lines);
        InheritedReferenceScenarioTests.AddDerived(tree, "Big", "Other");
        ComponentSave mid = tree.Project.AddComponent("Mid");
        InstanceSave core = tree.Project.AddInstance(mid, "Core", "Other");
        mid.DefaultState!.SetValue("Core.Size", 6f, core);
        mid.DefaultState.GetVariableSave("Core.Size")!.ExposedAsName = "CoreSize";
        ScreenSave main = tree.Project.AddScreen("Main");
        tree.Project.AddInstance(main, "In", "Other");
        tree.Project.AddInstance(main, "Large", "Big");
        tree.Project.AddInstance(main, "Outer", "Mid");
        tree.TreeManager.RefreshUi();
        tree.SaveAll();
        return tree;
    }

    private static void AddVariable(ElementSave element, string name, float value) => element.DefaultState!.Variables.Add(
        new VariableSave { Name = name, Type = "float", Value = value, SetsValue = true, IsCustomVariable = true });

    private static ScreenSave Main(ProjectTreeHarness tree) => tree.Project.Project.Screens.Single(item => item.Name == "Main");

    private static void Click(ProjectTreeHarness tree, string instance) => tree.Click(tree.NodeFor(Main(tree).GetInstance(instance)!));

    private static void TypeUndoRedo(ProjectTreeHarness tree, string instance, string variable, string value, Action check)
    {
        Click(tree, instance);
        UndoRedo(tree, () => tree.Grid.TypeAndEnter(variable, value), check);
    }

    // What Main stores, in memory and in its file, and that a game shows it.
    private static void CheckIn(ProjectTreeHarness tree, string path, float? expected)
    {
        ScreenSave main = Main(tree);
        VariableGridHarness.StoredValue(main, path).ShouldBe(expected);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(main), path).ShouldBe(expected);
        if (expected != null)
        {
            Shown(main, path).ShouldBe(expected.Value);
        }
    }

    private static float Shown(ElementSave element, string path)
    {
        string[] names = path.Split('.');
        GraphicalUiElement shown = ProjectOracles.BuildAsTheCanvasDoes(element);
        foreach (string name in names.SkipLast(1))
        {
            shown = shown.GetGraphicalUiElementByName(name)!;
        }
        return names[^1] == "Height" ? shown.Height : shown.Width;
    }

    // Runs the edit as one step, checks it, and checks that undo and redo restore every file.
    private static void UndoRedo(ProjectTreeHarness tree, Action edit, Action check)
    {
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        edit();
        check();
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the edit back");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "redo brings the edit back");
        check();
        tree.AssertOracles();
    }
}
