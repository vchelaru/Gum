using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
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
        tree.Click(tree.NodeFor(Find(tree, component).GetInstance("Cap")!));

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

    // Lid reads Cap, so Big's Lid follows Big's Cap until the base loses it. Like the base, Big then keeps its last value.
    [AvaloniaFact]
    public void DeletedInstanceThatTheLineReads_KeepsTheLastValueInTheBaseAndTheInheritingComponent()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        InstanceSave lid = tree.Project.AddInstance(Find(tree, "Card"), "Lid", "Container");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(lid));
        tree.Grid.TypeLinesAndApply("VariableReferences", "X = Cap.Width");
        Heights(tree, "Lid.X").ShouldBe(new object?[] { 60f, 200f, 300f, null });
        SelectCap(tree, "Card");
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;

        PressDelete(tree);

        Heights(tree, "Lid.X").ShouldBe(new object?[] { 60f, 200f, 300f, null });
        Heights(tree, "Cap.Width").ShouldBe(new object?[] { null, null, null, null });
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo brings the instance back");
    }

    // A project saved before #9608, or edited by hand, holds no result or an old one. An edit that has nothing to do with
    // it writes only its own file, and undo and redo restore only that file.
    [AvaloniaTheory]
    [InlineData(null, false)]
    [InlineData(999f, false)]
    [InlineData(null, true)]
    [InlineData(999f, true)]
    public void StaleResultInTheInheritingComponent_IsNotTouchedByAnUnrelatedEditOrItsUndo(float? stale, bool ownLine)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        InstanceSave lid = tree.Project.AddInstance(Find(tree, "Card"), "Lid", "Container");
        tree.TreeManager.RefreshUi();
        ComponentSave big = Find(tree, "Big");
        if (ownLine)
        {
            SelectCap(tree, "Big");
            tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width * 2");
        }
        big.DefaultState!.Variables.RemoveAll(item => item.Name == "Cap.Height");
        if (stale != null)
        {
            big.DefaultState.SetValue("Cap.Height", stale.Value, "float");
        }
        tree.SaveAll();
        tree.Click(tree.NodeFor(lid));
        string BigFile() => string.Join(",", tree.Grid.ReadSaved(big).DefaultState!.Variables.Select(item => item.Name + "=" + item.Value));
        string before = BigFile();
        ProjectFileSnapshot files = tree.SnapshotFiles();

        tree.Grid.TypeAndEnter("X", "5");
        BigFile().ShouldBe(before, "the edit");
        tree.Undo();
        BigFile().ShouldBe(before, "undo");
        tree.SnapshotFiles().ShouldMatch(files, "undo restores the files");
        tree.Redo();
        BigFile().ShouldBe(before, "redo");
    }

    // Big follows Card's X, so the step restores Big too. Huge holds an old result and is not in the step: with its own X the
    // edit can't change it, and without one the edit gives the 305 it already holds, which undo has to bring to 301.
    [AvaloniaTheory]
    [InlineData(true, 999f, 999f)]
    [InlineData(false, 305f, 301f)]
    public void OldResultTwoLevelsDown_FollowsOnlyAnEditItDependsOn(bool ownX, float old, float undone)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        SelectCap(tree, "Card");
        tree.Grid.TypeAndEnter("X", "1");
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width + @X");
        if (ownX)
        {
            SelectCap(tree, "Huge");
            tree.Grid.TypeAndEnter("X", "7");
        }
        Find(tree, "Huge").DefaultState!.SetValue("Cap.Height", old, "float");
        tree.SaveAll();
        SelectCap(tree, "Card");

        tree.Grid.TypeAndEnter("X", "5");
        Heights(tree).ShouldBe(new object?[] { 65f, 205f, old, null }, "the edit");
        tree.Undo();
        Heights(tree).ShouldBe(new object?[] { 61f, 201f, undone, null }, "undo");
        tree.Redo();
        Heights(tree).ShouldBe(new object?[] { 65f, 205f, old, null }, "redo");
    }

    [AvaloniaFact]
    public void SeveralSelectedInstances_EachGetTheirResult_AsOneStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        InstanceSave lid = tree.Project.AddInstance(Find(tree, "Card"), "Lid", "Container");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(lid));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width * 2");
        ComponentSave big = Find(tree, "Big");
        tree.Click(tree.NodeFor(big.GetInstance("Cap")!));
        tree.Click(tree.NodeFor(big.GetInstance("Lid")!), RawInputModifiers.Control);

        EditUndoRedo(tree, () => tree.Grid.TypeAndEnter("Width", "250"), "Cap.Height", 60f, 250f, 300f, null);

        Heights(tree, "Lid.Height")[1].ShouldBe(500f);
    }

    [AvaloniaFact]
    public void ACategoryStateThatSetsTheWidth_WritesNoOtherValue()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Build(tree);
        ComponentSave big = Find(tree, "Big");
        StateSave wide = tree.Project.AddState(big, tree.Project.AddCategory(big, "Size"), "Wide");
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        string[] defaults = big.DefaultState!.Variables.Select(item => item.Name + "=" + item.Value).ToArray();

        SelectCap(tree, "Big");
        tree.SelectedState.SelectedStateSave = wide;
        tree.Grid.Settle();
        tree.SnapshotFiles().ShouldMatch(before, "selecting a state writes no file");
        tree.Grid.TypeAndEnter("Width", "500");

        wide.Variables.Select(item => item.Name + "=" + item.Value).ShouldBe(new[] { "Cap.Width=500" });
        big.DefaultState!.Variables.Select(item => item.Name + "=" + item.Value).ShouldBe(defaults);
        Heights(tree).ShouldBe(new object?[] { 60f, 200f, 300f, null });
    }

    [AvaloniaFact]
    public void SliderDragInTheInheritingComponent_IsFollowedDuringTheDrag_AndIsOneStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave icon = tree.Project.AddInstance(card, "Icon", "Sprite");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(icon));
        tree.Grid.TypeAndEnter("Alpha", "255");
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = @Alpha");
        AddDerived(tree, "Big", "Card");
        AddDerived(tree, "Huge", "Big");
        tree.SaveAll();
        ComponentSave big = Find(tree, "Big");
        ProjectFileSnapshot before = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(big.Instances.Single()));
        Control thumb = tree.Grid.Row("Alpha").GetVisualDescendants().OfType<Thumb>().Single();
        Point center = tree.Grid.Input.CenterOf(thumb);
        int steps = tree.UndoManager.History.Actions.Count;

        tree.Grid.Input.PressLeftAt(center);
        tree.Grid.Input.MoveWithLeftHeld(center - new Point(20, 0));
        object? during = Stored(big, "Icon.Alpha");
        during.ShouldNotBeNull();
        Stored(big, "Icon.Width").ShouldBe(Convert.ToSingle(during));
        tree.Grid.Input.MoveWithLeftHeld(center - new Point(40, 0));
        tree.Grid.Input.LosePointerCapture();
        tree.Grid.Settle();

        float released = Convert.ToSingle(Stored(big, "Icon.Alpha"));
        released.ShouldNotBe(Convert.ToSingle(during));
        Stored(tree.Grid.ReadSaved(big), "Icon.Width").ShouldBe(released);
        Stored(Find(tree, "Huge"), "Icon.Width").ShouldBeNull();
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the drag back");
    }

    // Lid's Y follows Cap's X, which the drag changes. Card owns the line and Big inherits it; both behave the same.
    [Theory]
    [InlineData("Card")]
    [InlineData("Big")]
    public void CanvasDrag_IsFollowedDuringTheDrag_AndIsOneStep(string dragged)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.DefaultState!.SetValue("Width", 400f, "float");
            canvas.AddInstance(card, "Cap", "Container", x: 40, y: 40, width: 60, height: 40);
            InstanceSave lid = canvas.AddInstance(card, "Lid", "Container", x: 200, y: 0, width: 20, height: 20);
            tree.Click(tree.NodeFor(lid));
            tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Cap.X");
            AddDerived(tree, "Big", "Card");
            tree.SaveAll();
            ComponentSave edited = Find(tree, dragged);
            ProjectFileSnapshot before = tree.SnapshotFiles();
            tree.Click(tree.NodeFor(edited.GetInstance("Cap")!));
            // AddDerived adds the inherited instances past the canvas.
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
            int steps = tree.UndoManager.History.Actions.Count;

            canvas.PressButton(canvas.WindowPointOf(70, 60));
            canvas.DragTo(canvas.WindowPointOf(80, 60), steps: 3);
            Shown("Cap").X.ShouldBe(50f);
            Shown("Lid").Y.ShouldBe(50f);
            canvas.DragTo(canvas.WindowPointOf(90, 60), steps: 3);
            canvas.ReleaseButton();

            Shown("Lid").Y.ShouldBe(60f);
            canvas.SavedValue(edited, "Cap.X").ShouldBe(60f);
            canvas.SavedValue(edited, "Lid.Y").ShouldBe(60f);
            canvas.SavedValue(card, "Lid.Y").ShouldBe(dragged == "Card" ? 60f : 40f);
            tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            canvas.Undo();
            tree.SnapshotFiles().ShouldMatch(before, "one undo takes the drag back");
            canvas.AssertOracles();

            GraphicalUiElement Shown(string name) => canvas.Wireframe.GetRepresentation(edited.GetInstance(name)!)!;
        });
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
