using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid.ViewModels;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Undo and redo of a rename leave every file as it was at that point, in derived components and unrelated elements
/// whose lines read the renamed object (#9612). Card has Front; Big derives from Card and its Own reads Front; Huge
/// derives from Big; Reader and Far read them by name.
/// </summary>
[Trait("Category", "EndToEnd")]
public class RenameReferenceUndoScenarioTests
{
    [AvaloniaFact]
    public void InstanceOfTheBase() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Face.X, Components/Big.Own.X) + Shown.Speed + Shown.Lift", "Visible = Shown.ModeState == \"On\""], (tree, card, _) => RenameInstance(tree, card.GetInstance("Front")!, "Face"));

    [AvaloniaFact]
    public void InstanceOfTheDerivedComponent() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Mine.X) + Shown.Speed + Shown.Lift", "Visible = Shown.ModeState == \"On\""], (tree, _, big) => RenameInstance(tree, big.GetInstance("Own")!, "Mine"));

    [AvaloniaFact]
    public void Element() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Speed + Shown.Lift", "Visible = Shown.ModeState == \"On\""], (tree, card, _) =>
    {
        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Dialogs.AnswerNext<Gum.Dialogs.RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
        tree.Press(Key.F2, PhysicalKey.F2);
        card.Name.ShouldBe("Panel");
    });

    [AvaloniaFact]
    public void State() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Speed + Shown.Lift", "Visible = Shown.ModeState == \"Lit\""], (tree, card, _) =>
    {
        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNextUserString("Lit");
        tree.States.RightClick(tree.States.ItemFor("Mode", "On"));
        tree.States.PickMenu("Rename \"On\"");
        card.Categories[0].States[0].Name.ShouldBe("Lit");
    });

    [AvaloniaFact]
    public void Category() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Speed + Shown.Lift", "Visible = Shown.LookState == \"On\""], (tree, card, _) =>
    {
        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNextUserString("Look");
        tree.States.Click(tree.States.ItemFor("Mode"));
        tree.States.RightClick(tree.States.ItemFor("Mode"));
        tree.States.PickMenu("Rename Category");
        card.Categories[0].Name.ShouldBe("Look");
    });

    [AvaloniaFact]
    public void CustomVariable() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Pace + Shown.Lift", "Visible = Shown.ModeState == \"On\""], (tree, card, _) => EditVariable(card, "Speed", () =>
        tree.Dialogs.AnswerNext<AddVariableViewModel>(dialog => { dialog.EnteredName = "Pace"; return true; })));

    [AvaloniaFact]
    public void ExposedVariable() => ShouldRestoreEveryFile(["X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Speed + Shown.Drop", "Visible = Shown.ModeState == \"On\""], (tree, card, _) => EditVariable(card, "Front.Y", () => tree.Dialogs.AnswerNextUserString("Drop")));

    // What the Variables tab's Edit Variable / Rename Variable menu item runs.
    private static void EditVariable(ComponentSave card, string name, Action answer)
    {
        TestAppBuilder.Services.GetRequiredService<ISelectedState>().SelectedElement = card;
        answer();
        TestAppBuilder.Services.GetRequiredService<IEditVariableService>()
            .ShowEditVariableWindow(card.GetDefaultStateOrThrow().Variables.Single(variable => variable.Name == name), card);
    }

    private static void RenameInstance(ProjectTreeHarness tree, InstanceSave instance, string newName)
    {
        tree.Click(tree.NodeFor(instance));
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Grid.TypeAndEnter("Name", newName);
        instance.Name.ShouldBe(newName);
    }

    private static void ShouldRestoreEveryFile(string[] readerLinesAfter, Action<ProjectTreeHarness, ComponentSave, ComponentSave> rename)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IInheritanceSync inheritance = TestAppBuilder.Services.GetRequiredService<IInheritanceSync>();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Front", "Rectangle");
        card.GetDefaultStateOrThrow().SetValue("Front.X", 7f, "float");
        StateSave on = tree.Project.AddState(card, tree.Project.AddCategory(card, "Mode"), "On");
        on.SetValue("Front.X", 9f, "float");
        card.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "Speed", Type = "float", Value = 3f, SetsValue = true, IsCustomVariable = true });
        card.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "Front.Y", Type = "float", Value = 4f, SetsValue = true, ExposedAsName = "Lift" });
        ComponentSave big = tree.Project.AddComponent("Big", "Card");
        inheritance.ReplaceInheritedInstances(big);
        tree.Project.AddInstance(big, "Own", "Rectangle");
        AddLines(big, "Own", "X = Front.X", "Y = (Speed + Lift) * 2 + Front.Y", "Visible = ModeState != \"On\"");
        ComponentSave huge = tree.Project.AddComponent("Huge", "Big");
        inheritance.ReplaceInheritedInstances(huge);
        AddLines(huge, null, "Width = Own.X", "Height = Front.X");
        ComponentSave reader = tree.Project.AddComponent("Reader");
        tree.Project.AddInstance(reader, "Shown", "Card");
        reader.GetDefaultStateOrThrow().SetValue("Shown.ModeState", "On", "Mode");
        AddLines(reader, null, "Width = Components/Card.Front.X", "Height = Components/Big.Own.X", "Y = Shown.Front.X", "X = 1 + Max(Shown.Front.X, Components/Big.Own.X) + Shown.Speed + Shown.Lift",
            "Visible = Shown.ModeState == \"On\"");
        tree.Project.AddInstance(reader, "Set", "Huge");
        AddLines(reader, "Set", "ModeState = \"On\"", "Speed = 5", "Lift = 6");
        ComponentSave far = tree.Project.AddComponent("Far");
        AddLines(far, null, "X = Components/Reader.Width + Components/Huge.Width + Components/Huge.Height");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        big.GetDefaultStateOrThrow().GetValue("Own.X").ShouldBe(7f);

        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        rename(tree, card, big);
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        reader.GetDefaultStateOrThrow().VariableLists[0].ValueAsIList.Cast<string>().TakeLast(2).ShouldBe(readerLinesAfter);
        big.GetDefaultStateOrThrow().Variables.Single(variable => variable.Name is "Own.X" or "Mine.X").Value.ShouldBe(7f);

        for (int round = 1; round <= 3; round++)
        {
            tree.Undo();
            tree.SnapshotFiles().ShouldMatch(before, "undo " + round);
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(after, "redo " + round);
        }
        tree.AssertOracles();
    }

    private static void AddLines(ElementSave element, string? instance, params string[] lines)
    {
        StateSave state = element.GetDefaultStateOrThrow();
        string name = instance == null ? "VariableReferences" : instance + ".VariableReferences";
        state.VariableLists.Add(new VariableListSave<string> { Name = name, Type = "string", Value = lines.ToList() });
        element.ApplyVariableReferences(state);
    }
}
