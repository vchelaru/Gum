using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Presentation.Tests;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>A paste gives no instance a parent whose Contained Type refuses it, as a drag doesn't (#9578).</summary>
[Trait("Category", "EndToEnd")]
public class PasteContainedTypeScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Back")]
    [InlineData("Host")]
    [InlineData("OpenHost")]
    [InlineData("Shelf")]
    public void PastingIntoAContainerThatRefusesTheType_ChangesNothing(string target)
    {
        using ProjectTreeHarness tree = CreateProject();
        Copy(tree, "Front");
        tree.Click(tree.NodeFor(Find(tree, target)));
        ProjectFileSnapshot files = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        using CapturedToolLog log = new CapturedToolLog();

        Paste(tree);
        Paste(tree);

        tree.SnapshotFiles().ShouldMatch(files, "a refused paste writes nothing");
        tree.UndoManager.History.Actions.Count.ShouldBe(steps);
        SelectedNames(tree).ShouldBe(new[] { target });
        tree.OutputWritten.ShouldContain("type restriction of Sprite so \"Front\" cannot be added as a child");
        log.Lines("edit.paste").ShouldContain(line => line.Contains("refused: ") && line.Contains("type restriction of Sprite"));
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(files, "a refused paste leaves nothing in memory");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("Back", "Back")]
    [InlineData("Host", "Host.Slot")]
    public void PastingSeveralInstances_AddsOnlyTheOnesTheContainerTakes(string target, string expectedParent)
    {
        using ProjectTreeHarness tree = CreateProject();
        Copy(tree, "Front", "Hero");
        tree.Click(tree.NodeFor(Find(tree, target)));
        string[] before = Names(Card(tree));

        Paste(tree);

        Names(Card(tree)).Except(before).ShouldBe(new[] { "Hero1" });
        SavedParent(tree, "Hero1").ShouldBe(expectedParent);
        SelectedNames(tree).ShouldBe(new[] { "Hero1" });
        tree.NodeFor(Find(tree, "Hero1")).Parent.ShouldBe(tree.NodeFor(Find(tree, target)));
        tree.OutputWritten.ShouldContain("so \"Front\" cannot be added as a child");
        tree.AssertOracles();
    }

    // Leaf is a Sprite, so Back would take it by itself, and it is listed before the container it is in.
    [AvaloniaFact]
    public void PastingARefusedContainer_LeavesOutItsChildrenToo()
    {
        using ProjectTreeHarness tree = CreateProject();
        SetParent(tree, "Leaf", "Middle");
        SetParent(tree, "Middle", "Front");
        Refresh(tree);
        Copy(tree, "Front");
        tree.Click(tree.NodeFor(Find(tree, "Back")));
        string[] before = Names(Card(tree));

        Paste(tree);

        Names(Card(tree)).ShouldBe(before);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void ACutInstanceThatWasRefused_CanBePastedElsewhere()
    {
        using ProjectTreeHarness tree = CreateProject();
        tree.Click(tree.NodeFor(Find(tree, "Front")));
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
        tree.Click(tree.NodeFor(Find(tree, "Back")));
        Paste(tree);
        Names(Card(tree)).ShouldNotContain("Front");

        tree.Click(tree.NodeFor(Find(tree, "Middle")));
        Paste(tree);

        SavedParent(tree, "Front").ShouldBe("Middle");
        tree.AssertOracles();
    }

    // Kid was in Back before Back's Contained Type changed.
    [AvaloniaFact]
    public void DuplicatingAnInstanceItsParentNoLongerTakes_AddsNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        Card(tree).GetDefaultStateOrThrow().SetValue("Back.ContainedType", "Text", "string");
        Refresh(tree);
        tree.Click(tree.NodeFor(Find(tree, "Kid")));
        string[] before = Names(Card(tree));

        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        Names(Card(tree)).ShouldBe(before);
        tree.OutputWritten.ShouldContain("type restriction of Text so \"Kid\" cannot be added as a child");
        tree.AssertOracles();
    }

    // Loose is directly in Host, beside the slot that takes only Sprites.
    [AvaloniaTheory]
    [InlineData("Loose", "Host")]
    [InlineData("Host", "Host1")]
    public void DuplicatingAnInstanceThatIsInNoSlot_KeepsItOutOfTheDefaultSlot(string duplicated, string expectedParent)
    {
        using ProjectTreeHarness tree = CreateProject();
        tree.Project.AddInstance(Card(tree), "Loose", "Container");
        SetParent(tree, "Loose", "Host");
        Refresh(tree);
        tree.Click(tree.NodeFor(Find(tree, duplicated)));

        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        SavedParent(tree, "Loose1").ShouldBe(expectedParent);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DraggingAnInstanceThatWasJustPasted_IntoAnotherElement_PutsItWhereItIsDropped()
    {
        using ProjectTreeHarness tree = CreateProject();
        Copy(tree, "Hero");
        tree.Click(tree.NodeFor(Find(tree, "Back")));
        Paste(tree);

        tree.Drag(tree.NodeFor(Find(tree, "Hero1")), tree.NodeFor(Find(tree, "Shelf")));

        Component(tree, "Panel").GetDefaultStateOrThrow().GetValue("Hero1.Parent").ShouldBe("Shelf");
        tree.AssertOracles();
    }

    private static void Copy(ProjectTreeHarness tree, params string[] names)
    {
        tree.Click(tree.NodeFor(Find(tree, names[0])));
        foreach (string name in names.Skip(1))
        {
            tree.Click(tree.NodeFor(Find(tree, name)), RawInputModifiers.Control);
        }
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
    }

    private static void Paste(ProjectTreeHarness tree) => tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

    private static void SetParent(ProjectTreeHarness tree, string child, string parent) =>
        Card(tree).GetDefaultStateOrThrow().SetValue(child + ".Parent", parent, "string");

    private static string? SavedParent(ProjectTreeHarness tree, string child) =>
        tree.Grid.ReadSaved(Card(tree)).GetDefaultStateOrThrow().GetValue(child + ".Parent") as string;

    private static string[] SelectedNames(ProjectTreeHarness tree) =>
        tree.SelectedState.SelectedInstances.Select(instance => instance.Name).ToArray();

    private static string[] Names(ElementSave element) => element.Instances.Select(instance => instance.Name).ToArray();

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    private static ComponentSave Card(ProjectTreeHarness tree) => Component(tree, "Card");

    private static InstanceSave Find(ProjectTreeHarness tree, string name) =>
        Card(tree).GetInstance(name) ?? Component(tree, "Panel").GetInstance(name)!;

    // Only Sprites go in Back, in the Default Slot of Host (Box), in that of OpenHost (OpenBox, whose slot takes what the
    // instance says) and in Shelf, which is in Panel. Front and Middle take anything.
    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        foreach (string box in new[] { "Box", "OpenBox" })
        {
            ComponentSave component = tree.Project.AddComponent(box);
            tree.Project.AddInstance(component, "Slot", "Container");
            StateSave boxState = component.GetDefaultStateOrThrow();
            boxState.SetValue("DefaultChildContainer", "Slot", "string");
            boxState.SetValue("Slot.ContainedType", box == "Box" ? "Sprite" : "", "string");
            boxState.GetVariableSave("Slot.ContainedType")!.ExposedAsName = box == "Box" ? null : "Holds";
        }
        ComponentSave panel = tree.Project.AddComponent("Panel");
        tree.Project.AddInstance(panel, "Shelf", "Container");
        panel.GetDefaultStateOrThrow().SetValue("Shelf.ContainedType", "Sprite", "string");

        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Leaf", "Sprite");
        tree.Project.AddInstance(card, "Middle", "Container");
        tree.Project.AddInstance(card, "Front", "Container");
        tree.Project.AddInstance(card, "Hero", "Sprite");
        tree.Project.AddInstance(card, "Back", "Container");
        tree.Project.AddInstance(card, "Kid", "Sprite");
        tree.Project.AddInstance(card, "Host", "Box");
        tree.Project.AddInstance(card, "OpenHost", "OpenBox");
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("Back.ContainedType", "Sprite", "string");
        state.SetValue("Kid.Parent", "Back", "string");
        state.SetValue("OpenHost.Holds", "Sprite", "string");
        Refresh(tree);
        return tree;
    }

    // The tests write states directly; the files, the tree and the undo baseline have to include that.
    private static void Refresh(ProjectTreeHarness tree)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.UndoManager.RecordState();
    }
}
