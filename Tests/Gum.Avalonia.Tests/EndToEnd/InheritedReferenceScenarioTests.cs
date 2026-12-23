using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Services.Dialogs;
using Gum.ProjectServices.Editing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9608: Card has the instance Cap, 60 wide, with the line <c>Height = @Width</c>. Big inherits from Card and sets Cap's
/// Width to 200; Huge inherits from Big and sets 300. Each stores the height the canvas shows, and undo and redo restore
/// every file.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InheritedReferenceScenarioTests
{
    private static void Build(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave cap = tree.Project.AddInstance(card, "Cap", "Container");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(cap));
        tree.Grid.TypeAndEnter("Width", "60");
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width");
        AddDerived(tree, "Big", "Card");
        AddDerived(tree, "Huge", "Big");
        // Inherits everything, so its file is never written.
        AddDerived(tree, "Plain", "Card");
        SelectCap(tree, "Big");
        tree.Grid.TypeAndEnter("Width", "200");
        SelectCap(tree, "Huge");
        tree.Grid.TypeAndEnter("Width", "300");
        tree.SaveAll();
        Heights(tree).ShouldBe(new object?[] { 60f, 200f, 300f, null });
    }

    private static void AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        tree.TreeManager.RefreshUi();
    }

    private static ComponentSave Find(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(component => component.Name == name);

    private static void SelectCap(ProjectTreeHarness tree, string component) =>
        tree.Click(tree.NodeFor(Find(tree, component).Instances.Single()));

    private static object? Stored(ElementSave element, string name) =>
        element.DefaultState!.Variables.SingleOrDefault(item => item.Name == name)?.Value;

    // What Card, Big, Huge and Plain store, after checking that their files hold the same.
    private static object?[] Heights(ProjectTreeHarness tree, string name = "Cap.Height") =>
        new[] { "Card", "Big", "Huge", "Plain" }.Select(component =>
        {
            ComponentSave element = Find(tree, component);
            object? height = Stored(element, name);
            Stored(tree.Grid.ReadSaved(element), name).ShouldBe(height, component);
            return height;
        }).ToArray();

    // Runs the edit, then checks that one undo and one redo restore every file.
    private static void EditUndoRedo(ProjectTreeHarness tree, Action edit, string name, params object?[] expected)
    {
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        edit();
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        Heights(tree, name).ShouldBe(expected);
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the edit back");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "redo brings the edit back");
        tree.AssertOracles();
    }

    private static void PressDelete(ProjectTreeHarness tree)
    {
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    [AvaloniaFact]
    public void TheVariablesTab_ShowsTheHeight_AndTheRowStaysLocked()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);

        SelectCap(tree, "Big");

        tree.Grid.FieldText("Height").ShouldBe("200");
        tree.Grid.Member("Height").IsReadOnly.ShouldBeTrue();
        tree.Grid.Member("Height").DetailText!.ShouldContain("Set in base Card");
    }

    [AvaloniaFact]
    public void TypedValueInTheInheritingComponent()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Big");

        EditUndoRedo(tree, () => tree.Grid.TypeAndEnter("Width", "250"), "Cap.Height", 60f, 250f, 300f, null);
    }

    [AvaloniaFact]
    public void ClearedValueInTheInheritingComponent()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Big");

        EditUndoRedo(tree, () => tree.Grid.PickRowMenuItem("Width", "Make Default"), "Cap.Height", 60f, null, 300f, null);
        Find(tree, "Big").DefaultState!.Variables.ShouldAllBe(item => item.SourceObject != "Cap");
    }

    [AvaloniaFact]
    public void ValueInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => tree.Grid.TypeAndEnter("Width", "200"), "Cap.Height", 200f, null, 300f, null);
    }

    [AvaloniaFact]
    public void EditedLineInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width * 2"),
            "Cap.Height", 120f, 400f, 600f, null);
    }

    [AvaloniaFact]
    public void ClearedLineInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => tree.Grid.PickRowMenuItem("VariableReferences", "Make Default"), "Cap.Height", 60f, null, null, null);
    }

    [AvaloniaFact]
    public void EmptiedLineInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences"), "Cap.Height", 60f, null, null, null);
    }

    [AvaloniaFact]
    public void DeletedInstanceInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => PressDelete(tree), "Cap.Height", null, null, null, null);
    }

    [AvaloniaFact]
    public void RenamedInstanceInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");

        EditUndoRedo(tree, () => tree.Grid.TypeAndEnter("Name", "Lid"), "Lid.Height", 60f, 200f, 300f, null);
    }

    [AvaloniaFact]
    public void AReloadedProject_WritesNothingWhenSaved()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();

        tree.Project.SaveAndReload();
        tree.SaveAll();

        tree.SnapshotFiles().ShouldMatch(before, "loading and saving changes no file");
    }
}
