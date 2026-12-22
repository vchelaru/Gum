using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Selecting instances that live in different containers (elements or behaviors) in the Project tree
/// (#9518). The Variables tab builds each instance's rows against its own container.
/// </summary>
public class MixedContainerSelectionScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Component", "Behavior")]
    [InlineData("Behavior", "Component")]
    [InlineData("Screen", "Behavior")]
    [InlineData("Component", "OtherComponent")]
    [InlineData("Component", "Screen")]
    [InlineData("Behavior", "OtherBehavior")]
    public void CtrlClick_InstanceInAnotherContainer_KeepsBothSelectedAndEveryPluginEnabled(string first, string second)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        _ = tree.Grid;

        SelectBoth(tree, targets[first].Node, targets[second].Node);

        tree.SelectedState.SelectedInstances.ShouldBe(new[] { targets[first].Instance, targets[second].Instance }, ignoreOrder: true);
        ShouldHaveNoFailedPlugin();
        tree.AssertOracles();
    }

    // The rows are built per instance, so the instance clicked first does not decide what the tab shows.
    [AvaloniaTheory]
    [InlineData("Component", "Behavior")]
    [InlineData("Component", "Screen")]
    public void CtrlClick_ShowsTheSameRowsInEitherOrder(string first, string second)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        _ = tree.Grid;

        SelectBoth(tree, targets[first].Node, targets[second].Node);
        List<string> rows = ShownRows(tree);
        SelectBoth(tree, targets[second].Node, targets[first].Node);

        rows.ShouldContain("X");
        rows.ShouldContain("Base Type");
        ShownRows(tree).ShouldBe(rows, ignoreOrder: true);
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("OtherComponent")]
    [InlineData("Screen")]
    public void EditingARow_WritesEachInstanceInItsOwnElement_AsOneUndoStep(string second)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        InstanceSave front = targets["Component"].Instance;
        InstanceSave other = targets[second].Instance;
        ElementSave card = front.ParentContainer!;
        ElementSave otherOwner = other.ParentContainer!;
        otherOwner.GetDefaultStateOrThrow().SetValue(other.Name + ".Y", 7f, "float");
        _ = tree.Grid;
        SelectBoth(tree, targets["Component"].Node, targets[second].Node);
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        tree.Grid.TypeAndEnter("X", "42");

        VariableGridHarness.StoredValue(card, "Front.X").ShouldBe(42f);
        VariableGridHarness.StoredValue(otherOwner, other.Name + ".X").ShouldBe(42f);
        card.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.SourceObject == other.Name);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);

        tree.Undo();
        VariableGridHarness.StoredValue(card, "Front.X").ShouldNotBe(42f);
        VariableGridHarness.StoredValue(otherOwner, other.Name + ".X").ShouldNotBe(42f);
        VariableGridHarness.StoredValue(otherOwner, other.Name + ".Y").ShouldBe(7f);
        ShouldHaveNoFailedPlugin();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void EditingARow_InACategoryState_WritesTheOtherElementsDefaultState()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        ElementSave card = targets["Component"].Instance.ParentContainer!;
        ElementSave panel = targets["OtherComponent"].Instance.ParentContainer!;
        StateSaveCategory sizes = tree.Project.AddCategory(card, "Sizes");
        StateSave big = tree.Project.AddState(card, sizes, "Big");
        VariableGridHarness grid = tree.Grid;
        grid.Select(targets["Component"].Instance);
        grid.Select(big);
        grid.Select(targets["Component"].Instance, targets["OtherComponent"].Instance);

        grid.TypeAndEnter("X", "42");

        tree.SelectedState.SelectedStateSave.ShouldBe(big);
        VariableGridHarness.StoredValue(card, "Front.X", big).ShouldBe(42f);
        VariableGridHarness.StoredValue(panel, "Back.X").ShouldBe(42f);
        big.Variables.ShouldNotContain(variable => variable.SourceObject == "Back");
    }

    [AvaloniaFact]
    public void MakeDefault_ResetsEachInstanceInItsOwnElement()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        ElementSave card = targets["Component"].Instance.ParentContainer!;
        ElementSave panel = targets["OtherComponent"].Instance.ParentContainer!;
        card.GetDefaultStateOrThrow().SetValue("Front.X", 5f, "float");
        panel.GetDefaultStateOrThrow().SetValue("Back.X", 6f, "float");
        _ = tree.Grid;
        SelectBoth(tree, targets["Component"].Node, targets["OtherComponent"].Node);

        tree.Grid.Member("X").IsDefault = true;
        tree.Grid.Settle();

        card.GetDefaultStateOrThrow().GetVariableSave("Front.X").ShouldBeNull();
        panel.GetDefaultStateOrThrow().GetVariableSave("Back.X").ShouldBeNull();
        tree.AssertOracles();
    }

    // The tab leaves out a row whose instances offer different choices.
    [AvaloniaTheory]
    [InlineData("Run", "Run", true)]
    [InlineData("Run", "Walk", false)]
    public void AnimationNames_AreReadFromEachInstancesOwnSourceFile(string componentAnimation, string screenAnimation, bool isRowShown)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> targets = BuildProject(tree);
        foreach ((string container, string animation) in new[] { ("Component", componentAnimation), ("Screen", screenAnimation) })
        {
            File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, animation + ".achx"),
                $"<AnimationChainArraySave><AnimationChain><Name>{animation}</Name></AnimationChain></AnimationChainArraySave>");
            InstanceSave instance = targets[container].Instance;
            instance.BaseType = "Sprite";
            instance.ParentContainer!.GetDefaultStateOrThrow().SetValue(instance.Name + ".SourceFile", animation + ".achx", "string");
        }
        _ = tree.Grid;

        SelectBoth(tree, targets["Component"].Node, targets["Screen"].Node);

        tree.Grid.ShownMemberNames().Contains("Front.CurrentChainName").ShouldBe(isRowShown);
        ShouldHaveNoFailedPlugin();
    }

    private static List<string> ShownRows(ProjectTreeHarness tree) =>
        tree.Grid.Grid.Categories.SelectMany(category => category.Members).Select(member => member.DisplayName).ToList();

    private static Dictionary<string, (GumTreeNode Node, InstanceSave Instance)> BuildProject(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave front = tree.Project.AddInstance(card, "Front", "Container");
        ComponentSave panel = tree.Project.AddComponent("Panel");
        InstanceSave back = tree.Project.AddInstance(panel, "Back", "Container");
        ScreenSave main = tree.Project.AddScreen("Main");
        InstanceSave header = tree.Project.AddInstance(main, "Header", "Container");
        BehaviorSave clickable = AddBehavior(tree, "Clickable", "One");
        BehaviorSave draggable = AddBehavior(tree, "Draggable", "Two");
        tree.SaveAll();
        TestAppBuilder.Services.GetRequiredService<IGuiCommands>().RefreshElementTreeView();
        tree.Input.Layout();

        return new Dictionary<string, (GumTreeNode, InstanceSave)>
        {
            ["Component"] = (tree.NodeFor(front), front),
            ["OtherComponent"] = (tree.NodeFor(back), back),
            ["Screen"] = (tree.NodeFor(header), header),
            ["Behavior"] = (tree.NodeFor(clickable).Nodes.Single(), clickable.RequiredInstances.Single()),
            ["OtherBehavior"] = (tree.NodeFor(draggable).Nodes.Single(), draggable.RequiredInstances.Single()),
        };
    }

    private static BehaviorSave AddBehavior(ProjectTreeHarness tree, string name, string instanceName)
    {
        BehaviorSave behavior = new BehaviorSave { Name = name };
        behavior.RequiredInstances.Add(new BehaviorInstanceSave { Name = instanceName, BaseType = "Container" });
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = name });
        return behavior;
    }

    private static void SelectBoth(ProjectTreeHarness tree, GumTreeNode first, GumTreeNode second)
    {
        tree.Click(first);
        tree.Click(second, RawInputModifiers.Control);
        tree.Grid.Settle();
    }

    private static void ShouldHaveNoFailedPlugin()
    {
        PluginManager pluginManager = TestAppBuilder.Services.GetRequiredService<PluginManager>();
        List<string> failures = pluginManager.PluginContainers.Values
            .Where(container => container.FailureException != null)
            .Select(container => $"{container.Name}: {container.FailureDetails}\n{container.FailureException}")
            .ToList();
        failures.ShouldBeEmpty();
    }
}
