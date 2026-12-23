using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Presentation.Tests;
using Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;
using Gum.Avalonia.Shell;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Alignment tab and the rows with a list of the element's own instances, with instances of several
/// elements selected (#9548).
/// </summary>
[Trait("Category", "EndToEnd")]
public class MultiElementAlignmentScenarioTests
{

    // Every button of the tab goes through the same writer, so each is pressed once.
    [AvaloniaFact]
    public void EveryButton_WritesEachInstanceInItsOwnElement_AsOneUndoStepAndOneSavePerFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = SelectPair(tree);
        using HeadlessWindowDriver alignment = HostAlignmentTab();
        List<Button> buttons = alignment.Window.GetVisualDescendants().OfType<Button>().Where(button => ToolTip.GetTip(button) is string).ToList();
        buttons.Count.ShouldBeGreaterThan(15);
        // Each button is undone at the end, and the next step replaces the one left to redo.
        int steps = tree.UndoManager.History.Actions.Count;
        foreach (Button button in buttons)
        {
            string tip = (string)ToolTip.GetTip(button)!;
            ProjectFileSnapshot start = tree.SnapshotFiles();
            int output = tree.OutputWritten.Length;

            alignment.Click(button);
            tree.ThrowIfCrashed();

            string written = tree.OutputWritten.Substring(output);
            List<string> frontValues = ValuesOf(front);
            frontValues.ShouldNotBeEmpty(tip);
            ValuesOf(back).ShouldBe(frontValues, tip);
            front.ParentContainer!.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.SourceObject == "Back", tip);
            Saves(written, "Card").ShouldBe(1, tip);
            Saves(written, "Panel").ShouldBe(1, tip);
            tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1, tip);
            ProjectFileSnapshot after = tree.SnapshotFiles();
            tree.Undo();
            tree.SnapshotFiles().ShouldMatch(start, tip + " undone");
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(after, tip + " redone");
            tree.Undo();
        }
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AButton_LogsOneLinePerInstance_AndSavesOnlyWhatItChanged()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = AddPair(tree, "Text");
        front.Locked = true;
        Refresh(tree);
        tree.Grid.Select(front, back);
        using HeadlessWindowDriver alignment = HostAlignmentTab();
        int output = tree.OutputWritten.Length;
        using CapturedToolLog log = new CapturedToolLog();

        alignment.Click(ButtonWithTip(alignment, "Fill"));
        tree.ThrowIfCrashed();

        string[] lines = log.Lines("edit.align");
        lines.Length.ShouldBe(2, string.Join("|", lines));
        lines.ShouldContain(line => line.Contains("skipped Card.Front: locked"));
        lines.ShouldContain(line => line.Contains("Panel/Default: Back: ") && line.Contains("WidthUnits = ") && line.Contains("HeightUnits = "));
        string written = tree.OutputWritten.Substring(output);
        Saves(written, "Card").ShouldBe(0);
        Saves(written, "Panel").ShouldBe(1);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AButton_WithACategoryStateSelected_WritesTheOtherElementsDefaultState()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = AddPair(tree);
        StateSave big = tree.Project.AddState(front.ParentContainer!, tree.Project.AddCategory(front.ParentContainer!, "Sizes"), "Big");
        tree.Grid.Select(front);
        tree.Grid.Select(big);
        tree.Grid.Select(front, back);
        using HeadlessWindowDriver alignment = HostAlignmentTab();

        alignment.Click(ButtonWithTip(alignment, "Fill"));
        tree.ThrowIfCrashed();

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front.WidthUnits", big).ShouldBe(DimensionUnitType.RelativeToParent);
        VariableGridHarness.StoredValue(back.ParentContainer!, "Back.WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        big.Variables.ShouldNotContain(variable => variable.SourceObject == "Back");
        front.ParentContainer!.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.Name == "Front.WidthUnits");
    }

    // A behavior's instance has no element, so no position to align.
    [AvaloniaFact]
    public void AButton_WithABehaviorInstanceSelectedToo_WritesOnlyTheElementsInstance()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, _) = AddPair(tree);
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        behavior.RequiredInstances.Add(new BehaviorInstanceSave { Name = "One", BaseType = "Container" });
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = "Clickable" });
        Refresh(tree);
        tree.Click(tree.NodeFor(front));
        tree.Click(tree.NodeFor(behavior).Nodes.Single(), RawInputModifiers.Control);
        using HeadlessWindowDriver alignment = HostAlignmentTab();

        alignment.Click(ButtonWithTip(alignment, "Fill"));
        tree.ThrowIfCrashed();

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front.WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        front.ParentContainer!.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.SourceObject == "One");
        tree.AssertOracles();
    }

    // Each component has its own instance names, so no name in the list fits both.
    [AvaloniaTheory]
    [InlineData("Parent", "Container")]
    [InlineData("RenderTargetTextureSource", "Sprite")]
    public void ARowListingInstances_IsLeftOut_WhenTheElementsHoldOtherInstances(string row, string type)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = AddPair(tree, type);
        AddTarget(tree, front.ParentContainer!, "CardSlot");
        AddTarget(tree, back.ParentContainer!, "PanelSlot");
        Refresh(tree);

        tree.Grid.Select(front, back);

        List<string> shown = tree.Grid.ShownMemberNames();
        shown.ShouldNotContain("Front." + row);
        shown.ShouldNotContain("Back." + row);
    }

    [AvaloniaTheory]
    [InlineData("Parent", "Container")]
    [InlineData("RenderTargetTextureSource", "Sprite")]
    public void ARowListingInstances_WritesEachElement_WhenBothHoldTheSameNames(string row, string type)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = AddPair(tree, type);
        AddTarget(tree, front.ParentContainer!, "Slot");
        AddTarget(tree, back.ParentContainer!, "Slot");
        Refresh(tree);
        tree.Grid.Select(front, back);

        tree.Grid.PickComboItem(row, "Slot");

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front." + row).ShouldBe("Slot");
        VariableGridHarness.StoredValue(back.ParentContainer!, "Back." + row).ShouldBe("Slot");
    }

    [AvaloniaTheory]
    [InlineData("Parent", "Container")]
    [InlineData("RenderTargetTextureSource", "Sprite")]
    public void ARowListingInstances_ShowsForTwoInstancesOfOneElement_WithoutTheSelectedOnes(string row, string type)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave front = tree.Project.AddInstance(card, "Front", type);
        InstanceSave other = tree.Project.AddInstance(card, "Other", type);
        AddTarget(tree, card, "Slot");
        Refresh(tree);

        tree.Grid.Select(front, other);

        List<string?> choices = tree.Grid.Member(row).CustomOptions!.Select(option => option?.ToString()).ToList();
        choices.ShouldContain("Slot");
        choices.ShouldNotContain("Front");
        choices.ShouldNotContain("Other");
    }

    // The types are the same for every element; only their order follows the instance.
    [AvaloniaFact]
    public void ContainedType_ShowsForInstancesOfTwoElements_AndWritesEach()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (InstanceSave front, InstanceSave back) = AddPair(tree);
        AddTarget(tree, back.ParentContainer!, "PanelSlot");
        Refresh(tree);
        tree.Grid.Select(front, back);

        tree.Grid.PickComboItem("ContainedType", "Sprite");

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front.ContainedType").ShouldBe("Sprite");
        VariableGridHarness.StoredValue(back.ParentContainer!, "Back.ContainedType").ShouldBe("Sprite");
    }

    private static void AddTarget(ProjectTreeHarness tree, ElementSave owner, string name)
    {
        tree.Project.AddInstance(owner, name, "Container");
        owner.GetDefaultStateOrThrow().SetValue(name + ".IsRenderTarget", true, "bool");
    }

    private static List<string> ValuesOf(InstanceSave instance) =>
        instance.ParentContainer!.GetDefaultStateOrThrow().Variables
            .Where(variable => variable.SourceObject == instance.Name && variable.Value != null)
            .Select(variable => $"{variable.GetRootName()}={variable.Value}").OrderBy(line => line).ToList();

    private static int Saves(string output, string name) => output.Split('\n').Count(line => line.Contains("Saved " + name + " "));

    private static (InstanceSave Front, InstanceSave Back) AddPair(ProjectTreeHarness tree, string type = "Container")
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave front = tree.Project.AddInstance(card, "Front", type);
        ComponentSave panel = tree.Project.AddComponent("Panel");
        InstanceSave back = tree.Project.AddInstance(panel, "Back", type);
        Refresh(tree);
        return (front, back);
    }

    private static (InstanceSave Front, InstanceSave Back) SelectPair(ProjectTreeHarness tree)
    {
        (InstanceSave front, InstanceSave back) = AddPair(tree);
        tree.Click(tree.NodeFor(front));
        tree.Click(tree.NodeFor(back), RawInputModifiers.Control);
        return (front, back);
    }

    private static void Refresh(ProjectTreeHarness tree)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
    }

    private static HeadlessWindowDriver HostAlignmentTab()
    {
        AvaloniaTabManager tabs = (AvaloniaTabManager)TestAppBuilder.Services.GetRequiredService<ITabManager>();
        return new HeadlessWindowDriver((Control)tabs.AllTabs.Single(tab => tab.Title == "Alignment").Content, 500, 700, framesFolderName: "GumAlignment");
    }

    private static Button ButtonWithTip(HeadlessWindowDriver window, string tip) =>
        window.Window.GetVisualDescendants().OfType<Button>().Single(button => ToolTip.GetTip(button) as string == tip);
}
