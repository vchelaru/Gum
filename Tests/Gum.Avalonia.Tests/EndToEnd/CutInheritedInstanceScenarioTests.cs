using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Cut leaves an instance that a base element defines where it is, as Delete does.</summary>
[Trait("Category", "EndToEnd")]
public class CutInheritedInstanceScenarioTests
{
    // Host holds the inherited Kid and BigCard's own OwnInHost.
    [AvaloniaTheory]
    [InlineData("Plain", false, "The instance \"Plain\" cannot be deleted because it is defined in a base object.")]
    [InlineData("Plain", true, "The instance \"Plain\" cannot be deleted because it is defined in a base object.")]
    [InlineData("Host", false, "The instance \"Host\" cannot be deleted because it is defined in a base object.")]
    [InlineData("Host", true, "The instance \"Host\" cannot be deleted because it is defined in a base object.")]
    [InlineData("Plain,Host", false, "All selected instances are defined in a base object, so cannot be deleted")]
    public void CuttingOnlyInheritedInstances_ChangesNothingAndKeepsTheClipboard(string selected, bool useMenu, string message)
    {
        using ProjectTreeHarness tree = CreateProject();
        Select(tree, "Own");
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        Select(tree, selected.Split(','));
        ProjectFileSnapshot files = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        if (useMenu)
        {
            tree.RightClick(tree.NodeFor(BigCard(tree).GetInstance(selected)!));
            tree.PickMenu("Cut");
        }
        else
        {
            Cut(tree);
        }

        tree.Dialogs.Messages.ShouldContain(message);
        tree.SnapshotFiles().ShouldMatch(files, "a refused cut writes nothing");
        tree.UndoManager.History.Actions.Count.ShouldBe(steps);
        SelectedNames(tree).ShouldBe(selected.Split(','), ignoreOrder: true);

        tree.Click(tree.NodeFor(BigCard(tree)));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        Names(tree).ShouldContain("Own1", "the instance copied before is still on the clipboard");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void CuttingInheritedAndOwnInstances_TakesOnlyTheOwnOnes()
    {
        using ProjectTreeHarness tree = CreateProject();
        string[] before = Names(tree);
        Select(tree, "Host", "Own");

        Cut(tree);

        Names(tree).ShouldBe(before.Except(new[] { "Own" }));
        tree.OutputWritten.ShouldContain("The instance \"Host\" cannot be deleted because it is defined in a base object.");

        tree.Click(tree.NodeFor(BigCard(tree)));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        Names(tree).ShouldBe(before, ignoreOrder: true);
        tree.AssertOracles();
    }

    // Side is inherited and BigCard moved it into its own Box. Deep is BigCard's own, in Side.
    [AvaloniaFact]
    public void CuttingAnOwnContainer_LeavesAnInheritedChildAndWhatIsInIt()
    {
        using ProjectTreeHarness tree = CreateProject();
        string[] before = Names(tree);
        Select(tree, "Box");

        Cut(tree);

        Names(tree).ShouldBe(before.Except(new[] { "Box", "InBox" }));
        Parent(tree, "Deep").ShouldBe("Side");

        tree.Click(tree.NodeFor(BigCard(tree)));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        Names(tree).ShouldBe(before, ignoreOrder: true);
        Parent(tree, "InBox").ShouldBe("Box");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void CuttingAnOwnInstanceInAnInheritedContainer_TakesIt()
    {
        using ProjectTreeHarness tree = CreateProject();
        string[] before = Names(tree);
        Select(tree, "OwnInHost");

        Cut(tree);

        Names(tree).ShouldBe(before.Except(new[] { "OwnInHost" }));
        tree.AssertOracles();
    }

    private static void Select(ProjectTreeHarness tree, params string[] names)
    {
        tree.Click(tree.NodeFor(BigCard(tree)));
        for (int i = 0; i < names.Length; i++)
        {
            tree.Click(tree.NodeFor(BigCard(tree).GetInstance(names[i])!), i == 0 ? RawInputModifiers.None : RawInputModifiers.Control);
        }
    }

    private static void Cut(ProjectTreeHarness tree) => tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);

    private static ComponentSave BigCard(ProjectTreeHarness tree) =>
        tree.Project.Project.Components.Single(item => item.Name == "BigCard");

    private static string[] Names(ProjectTreeHarness tree) =>
        tree.Grid.ReadSaved(BigCard(tree)).Instances.Select(instance => instance.Name).ToArray();

    private static string? Parent(ProjectTreeHarness tree, string name) =>
        BigCard(tree).GetDefaultStateOrThrow().GetValue(name + ".Parent") as string;

    private static string[] SelectedNames(ProjectTreeHarness tree) =>
        tree.SelectedState.SelectedInstances.Select(instance => instance.Name).ToArray();

    // BigCard inherits Plain, Host, Kid and Side from Card.
    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Plain", "Sprite");
        tree.Project.AddInstance(card, "Host", "Container");
        tree.Project.AddInstance(card, "Kid", "Sprite");
        tree.Project.AddInstance(card, "Side", "Container");
        card.GetDefaultStateOrThrow().SetValue("Kid.Parent", "Host", "string");

        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(bigCard);
        tree.Project.AddInstance(bigCard, "Own", "Sprite");
        tree.Project.AddInstance(bigCard, "OwnInHost", "Sprite");
        tree.Project.AddInstance(bigCard, "Box", "Container");
        tree.Project.AddInstance(bigCard, "InBox", "Sprite");
        tree.Project.AddInstance(bigCard, "Deep", "Sprite");
        StateSave state = bigCard.GetDefaultStateOrThrow();
        state.SetValue("OwnInHost.Parent", "Host", "string");
        state.SetValue("Side.Parent", "Box", "string");
        state.SetValue("InBox.Parent", "Box", "string");
        state.SetValue("Deep.Parent", "Side", "string");
        // The lines above write states directly; the files, the tree and the undo baseline have to include that.
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.UndoManager.RecordState();
        return tree;
    }
}
