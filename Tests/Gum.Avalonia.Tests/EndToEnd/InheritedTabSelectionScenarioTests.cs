using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9527: a tab is selected by its place in its tab control. Moving tabs in a base component updates that in the base and
/// in every component that inherits from it, as one undo step that saves each changed file once.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InheritedTabSelectionScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    // Card has the tabs A, B, C in Tabs, with B selected. BigCard selects C, HugeCard (from BigCard) selects A, and
    // PlainCard sets nothing.
    private sealed record Cards(ComponentSave Card, ComponentSave Big, ComponentSave Huge, ComponentSave Plain)
    {
        public ComponentSave[] All => new[] { Card, Big, Huge, Plain };
    }

    // With parts, the tab control is built as the Forms one is: the tabs go in its InnerPanelInstance.
    private static Cards Build(ProjectTreeHarness tree, bool hasParts = false)
    {
        AddBehavior(tree, "TabControlBehavior").FormsProperties.Add(new VariableSave { Type = "int", Name = "SelectedIndex", Value = 0 });
        AddBehavior(tree, "TabItemBehavior").ToolOnlyVariableReferences.Add(
            "TabItemCategoryState = @FindAncestor<TabControlBehavior>().SelectedIndex == @Index ? \"Selected\" : \"Unselected\"");
        ComponentSave tabControl = tree.Project.AddComponent("TabControl");
        tabControl.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TabControlBehavior" });
        if (hasParts)
        {
            tree.Project.AddInstance(tabControl, "InnerPanelInstance", "Container");
            tree.Project.AddInstance(tabControl, "ContentBackground", "NineSlice");
            tree.Project.AddInstance(tabControl, "ContentPanelInstance", "Container");
        }
        ComponentSave tabItem = tree.Project.AddComponent("TabItem");
        tabItem.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TabItemBehavior" });
        StateSaveCategory category = tree.Project.AddCategory(tabItem, "TabItemCategory");
        tree.Project.AddState(tabItem, category, "Selected");
        tree.Project.AddState(tabItem, category, "Unselected");

        tree.Project.AddComponent("Empty");
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Tabs", "TabControl");
        foreach (string name in new[] { "A", "B", "C" })
        {
            tree.Project.AddInstance(card, name, "TabItem");
            card.DefaultState!.SetValue($"{name}.Parent", hasParts ? "Tabs.InnerPanelInstance" : "Tabs", "string");
        }
        tree.Project.AddInstance(card, "Other", "TabControl");
        tree.Project.AddInstance(card, "Box", "Container");
        tree.TreeManager.RefreshUi();
        SelectTab(tree, card, "1");
        ComponentSave big = AddDerived(tree, "BigCard", "Card");
        SelectTab(tree, big, "2");
        ComponentSave huge = AddDerived(tree, "HugeCard", "BigCard");
        SelectTab(tree, huge, "0");
        ComponentSave plain = AddDerived(tree, "PlainCard", "Card");
        tree.SaveAll();
        ShowCard(tree, card);

        Cards cards = new Cards(card, big, huge, plain);
        Selected(cards).ShouldBe(new[] { "B", "C", "A", "-" });
        return cards;
    }

    private static BehaviorSave AddBehavior(ProjectTreeHarness tree, string name)
    {
        GumProjectSave project = tree.Project.Project;
        project.Behaviors.RemoveAll(item => item.Name == name);
        project.BehaviorReferences.RemoveAll(item => item.Name == name);
        BehaviorSave behavior = new BehaviorSave { Name = name };
        project.Behaviors.Add(behavior);
        project.BehaviorReferences.Add(new BehaviorReference { Name = name });
        return behavior;
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        tree.TreeManager.RefreshUi();
        return derived;
    }

    private static void SelectTab(ProjectTreeHarness tree, ComponentSave component, string index)
    {
        tree.Click(tree.NodeFor(component.GetInstance("Tabs")!));
        tree.Grid.TypeAndEnter("SelectedIndex", index);
    }

    private static void ShowCard(ProjectTreeHarness tree, ComponentSave card)
    {
        tree.Click(tree.NodeFor(card));
        tree.NodeFor(card).IsExpanded = true;
    }

    /// <summary>The tabs each component stores as selected, "-" for one that stores no tab state.</summary>
    private static string[] Selected(Cards cards) => cards.All.Select(component =>
    {
        List<VariableSave> stored = component.DefaultState!.Variables.Where(item => item.GetRootName() == "TabItemCategoryState").ToList();
        return stored.Count == 0 ? "-" : string.Join("+", stored.Where(item => item.Value as string == "Selected").Select(item => item.SourceObject));
    }).ToArray();

    private static object? Stored(ComponentSave component, string name) =>
        component.DefaultState!.Variables.FirstOrDefault(item => item.Name == name)?.Value;

    private static List<string> SavedDuring(ProjectTreeHarness tree, Action action)
    {
        PluginBase plugin = ((PluginManager)Services.GetRequiredService<IPluginManager>()).InitializedPlugins.First();
        List<string> saved = new List<string>();
        Action<ElementSave> onSave = element => saved.Add(element.Name);
        plugin.BeforeElementSave += onSave;
        try
        {
            action();
            tree.ThrowIfCrashed();
        }
        finally
        {
            plugin.BeforeElementSave -= onSave;
        }
        saved.Sort(StringComparer.Ordinal);
        return saved;
    }

    public enum Gesture { DragToBox, DragToRoot, DragToOther, DragAfterC, AltDown, PickParent, PickNoParent, MakeParentDefault, Cut, CutLast, Delete, DeleteLast, DeleteTwo, DeleteTabControl, Rename, RenameTabControl }

    private static void Perform(ProjectTreeHarness tree, ComponentSave card, Gesture gesture)
    {
        InstanceSave tabs = card.GetInstance("Tabs")!;
        InstanceSave a = card.GetInstance("A")!;
        InstanceSave b = card.GetInstance("B")!;
        switch (gesture)
        {
            case Gesture.DragToBox: tree.Drag(tree.NodeFor(b), tree.NodeFor(card.GetInstance("Box")!)); break;
            case Gesture.DragToRoot: tree.Drag(tree.NodeFor(b), tree.NodeFor(card)); break;
            case Gesture.DragToOther: tree.Drag(tree.NodeFor(b), tree.NodeFor(card.GetInstance("Other")!)); break;
            case Gesture.DragAfterC: tree.Drag(tree.NodeFor(a), tree.NodeFor(card.GetInstance("C")!), 0.9); break;
            case Gesture.AltDown:
                tree.Click(tree.NodeFor(a));
                tree.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);
                break;
            case Gesture.PickParent: tree.Click(tree.NodeFor(b)); tree.Grid.PickComboItem("Parent", "Box"); break;
            case Gesture.PickNoParent: tree.Click(tree.NodeFor(b)); tree.Grid.PickComboItem("Parent", "<NONE>"); break;
            case Gesture.MakeParentDefault: tree.Click(tree.NodeFor(b)); tree.Grid.PickRowMenuItem("Parent", "Make Default"); break;
            case Gesture.Cut:
                tree.Click(tree.NodeFor(b));
                tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
                break;
            case Gesture.CutLast:
                tree.Click(tree.NodeFor(card.GetInstance("C")!));
                tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
                break;
            case Gesture.Delete: tree.Click(tree.NodeFor(b)); PressDelete(tree); break;
            case Gesture.DeleteLast: tree.Click(tree.NodeFor(card.GetInstance("C")!)); PressDelete(tree); break;
            case Gesture.DeleteTwo:
                tree.Click(tree.NodeFor(a));
                tree.Click(tree.NodeFor(b), RawInputModifiers.Control);
                PressDelete(tree);
                break;
            case Gesture.DeleteTabControl: tree.Click(tree.NodeFor(tabs)); PressDelete(tree); break;
            case Gesture.Rename: tree.Click(tree.NodeFor(b)); tree.Grid.TypeAndEnter("Name", "Second"); break;
            case Gesture.RenameTabControl: tree.Click(tree.NodeFor(tabs)); tree.Grid.TypeAndEnter("Name", "Pages"); break;
        }
    }

    private static void PressDelete(ProjectTreeHarness tree)
    {
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    // PlainCard stores no tab state whatever happens. Its file changes only with its instances. With two tabs left, the
    // index 2 of BigCard has no tab and Card's 1 is used; with one left, Card's has none either and 0 is.
    [AvaloniaTheory]
    [InlineData(Gesture.DragToBox, "C", "C", "A", true)]
    [InlineData(Gesture.DragToRoot, "C", "C", "A", true)]
    [InlineData(Gesture.DragToOther, "B+C", "B+C", "A+B", true)]
    [InlineData(Gesture.DragAfterC, "C", "A", "B", true)]
    [InlineData(Gesture.AltDown, "A", "C", "B", true)]
    [InlineData(Gesture.PickParent, "C", "C", "A", false)]
    [InlineData(Gesture.PickNoParent, "C", "C", "A", false)]
    [InlineData(Gesture.MakeParentDefault, "C", "C", "A", false)]
    [InlineData(Gesture.Cut, "C", "C", "A", true)]
    [InlineData(Gesture.Delete, "C", "C", "A", true)]
    [InlineData(Gesture.DeleteTwo, "C", "C", "C", true)]
    [InlineData(Gesture.DeleteTabControl, "-", "-", "-", true)]
    public void MovingATabInTheBase_SelectsTheRightTabInEveryComponent_AsOneStepAndOneSaveEach(Gesture gesture,
        string card, string big, string huge, bool changesPlain)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        List<string> saved = SavedDuring(tree, () => Perform(tree, cards.Card, gesture));

        Selected(cards).ShouldBe(new[] { card, big, huge, "-" });
        saved.ShouldBe(changesPlain ? new[] { "BigCard", "Card", "HugeCard", "PlainCard" } : new[] { "BigCard", "Card", "HugeCard" });
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot moved = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(moved, "redo should bring back every file");
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(moved, "every change was saved");
    }

    [AvaloniaTheory]
    [InlineData(Gesture.Rename, "Second", "C", "A")]
    [InlineData(Gesture.RenameTabControl, "B", "C", "A")]
    public void RenamingATabOrItsTabControl_KeepsTheSelectedTabs(Gesture gesture, string card, string big, string huge)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        Perform(tree, cards.Card, gesture);

        Selected(cards).ShouldBe(new[] { card, big, huge, "-" });
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
    }

    [AvaloniaFact]
    public void PuttingATabBackInATabControl_SelectsExactlyOne()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);

        Perform(tree, cards.Card, Gesture.PickParent);
        tree.Grid.PickComboItem("Parent", "Tabs");
        Selected(cards).ShouldBe(new[] { "B", "C", "A", "-" });

        Perform(tree, cards.Card, Gesture.DragToBox);
        tree.Drag(tree.NodeFor(cards.Card.GetInstance("B")!), tree.NodeFor(cards.Card.GetInstance("Tabs")!));
        // B is the last tab now.
        Selected(cards).ShouldBe(new[] { "C", "B", "A", "-" });
    }

    // On plain Tabs a tab is a child of the tab control itself, after its parts, so it is not one of the strip's tabs. A
    // game builds it there too and shows the strip's two tabs.
    [AvaloniaFact]
    public void PickingTheTabControlItselfAsTheParent_DoesNotCountTheTabInTheStrip()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);

        Perform(tree, cards.Card, Gesture.PickParent);
        tree.Grid.PickComboItem("Parent", "Tabs");

        Stored(cards.Card, "B.Parent").ShouldBe("Tabs");
        Selected(cards).ShouldBe(new[] { "C", "C", "A", "-" });
    }

    // A tab next to the pages is not one of the strip's tabs either.
    [AvaloniaFact]
    public void PickingTheSlotOfThePagesAsTheParent_DoesNotCountTheTabInTheStrip()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        foreach (string slot in new[] { "InnerPanelInstance", "ContentPanelInstance" })
        {
            tree.Project.Project.Components.Single(item => item.Name == "TabControl").GetInstance(slot)!.IsSlot = true;
        }
        SelectTab(tree, cards.Card, "0");

        tree.Click(tree.NodeFor(cards.Card.GetInstance("B")!));
        tree.Grid.PickComboItem("Parent", "Tabs.ContentPanelInstance");

        Selected(cards).ShouldBe(new[] { "A", "A", "A", "-" });
    }

    // BigCard and HugeCard set their own index, and PlainCard, whose first tab is C, inherits it.
    [AvaloniaFact]
    public void ChangingTheSelectedIndexOfTheBase_KeepsOneSelectedTabInEveryComponent_AsOneStepAndOneSaveEach()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ShowCard(tree, cards.Plain);
        tree.Drag(tree.NodeFor(cards.Plain.GetInstance("C")!), tree.NodeFor(cards.Plain.GetInstance("A")!), 0.1);
        Shown(cards).ShouldBe(new[] { "B", "C", "A", "A" });
        ShowCard(tree, cards.Card);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        List<string> saved = SavedDuring(tree, () => SelectTab(tree, cards.Card, "0"));

        Shown(cards).ShouldBe(new[] { "A", "C", "A", "C" });
        saved.Distinct().Count().ShouldBe(saved.Count);
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    /// <summary>The tabs each component shows as selected, inherited states included.</summary>
    private static string[] Shown(Cards cards) => cards.All.Select(ShownIn).ToArray();

    private static string ShownIn(ComponentSave component) => string.Join("+", component.Instances
        .Where(item => component.DefaultState!.GetValueRecursive(item.Name + ".TabItemCategoryState") as string == "Selected")
        .Select(item => item.Name));

    // Card selects its last tab, C, and PlainCard inherits it. BigCard and HugeCard set their own index.
    [AvaloniaTheory]
    [InlineData(Gesture.DeleteLast)]
    [InlineData(Gesture.CutLast)]
    public void RemovingTheLastTabWhileItIsSelected_SelectsTheTabAGameSelects_AsOneStep(Gesture gesture)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        SelectTab(tree, cards.Card, "2");
        ShowCard(tree, cards.Card);
        Shown(cards).ShouldBe(new[] { "C", "C", "A", "C" });
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        Perform(tree, cards.Card, gesture);

        Shown(cards).ShouldBe(new[] { "A", "A", "A", "A" });
        Stored(cards.Card, "Tabs.SelectedIndex").ShouldBe(2);
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot removed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(removed, "every change was saved");
        tree.Undo();
        Shown(cards).ShouldBe(new[] { "C", "C", "A", "C" });
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        Shown(cards).ShouldBe(new[] { "A", "A", "A", "A" });
        tree.SnapshotFiles().ShouldMatch(removed, "redo should bring back every file");
    }

    // BigCard's own index has no tab, so it follows Card's.
    [AvaloniaTheory]
    [InlineData("9")]
    [InlineData("-2")]
    public void TypingAnIndexWithNoTab_SelectsTheTabAGameSelects(string index)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);

        SelectTab(tree, cards.Big, index);
        Shown(cards).ShouldBe(new[] { "B", "B", "A", "B" });

        ShowCard(tree, cards.Card);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        SelectTab(tree, cards.Card, "2");
        Shown(cards).ShouldBe(new[] { "C", "C", "A", "C" });
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");

        SelectTab(tree, cards.Card, index);
        Shown(cards).ShouldBe(new[] { "A", "A", "A", "A" });
    }

    // The tool used to save no selected tab for such an index.
    [AvaloniaFact]
    public void ShowingAComponentSavedWithNoSelectedTab_WritesNoFile_AndTheNextTabEditSavesTheRightTab()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        cards.Card.DefaultState!.SetValue("Tabs.SelectedIndex", 9, "int");
        cards.Card.DefaultState.SetValue("B.TabItemCategoryState", "Unselected", cards.Card.GetInstance("B"));
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();

        ShowCard(tree, cards.Plain);
        ShowCard(tree, cards.Card);
        tree.SnapshotFiles().ShouldMatch(start, "showing a component is not an edit");

        Perform(tree, cards.Card, Gesture.DeleteLast);
        Selected(cards)[0].ShouldBe("A");
    }

    // Card's own index has no tab, so Card shows what the tab control component says. BigCard and HugeCard set their own.
    [AvaloniaTheory]
    [InlineData("2", "C")]
    [InlineData("-1", "")]
    [InlineData("4", "")]
    public void EditingTheIndexOfTheTabControlComponent_UpdatesTheComponentsThatUseIt_AsOneStep(string index, string expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        SelectTab(tree, cards.Card, "5");
        Shown(cards).ShouldBe(new[] { "A", "C", "A", "A" });
        ComponentSave tabControl = tree.Project.Project.Components.Single(item => item.Name == "TabControl");
        tree.Click(tree.NodeFor(tabControl));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        tree.Grid.TypeAndEnter("SelectedIndex", index);

        Shown(cards).ShouldBe(new[] { expected, "C", "A", expected });
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    // A tab in the component is counted before Card's own, and a new base brings its own index.
    [AvaloniaTheory]
    [InlineData(false, new[] { "A", "B", "", "A" })]
    [InlineData(true, new[] { "C", "C", "A", "C" })]
    public void ChangingTheTabsOrTheBaseOfTheTabControlComponent_UpdatesTheComponentsThatUseIt_AsOneStep(bool changesBase, string[] expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        ComponentSave tabControl = tree.Project.Project.Components.Single(item => item.Name == "TabControl");
        ComponentSave inner = AddDerived(tree, "InnerTabs", "TabControl");
        ComponentSave second = AddDerived(tree, "SecondTabs", "TabControl");
        second.DefaultState!.SetValue("SelectedIndex", 2, "int");
        InstanceSave? added = null;
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Tabs")!));
        tree.Grid.PickComboItem("BaseType", "InnerTabs");
        if (changesBase)
        {
            SelectTab(tree, cards.Card, "9");
            tree.Click(tree.NodeFor(inner));
        }
        else
        {
            added = tree.Project.AddInstance(inner, "In0", "TabItem");
            tree.TreeManager.RefreshUi();
            tree.Click(tree.NodeFor(added));
        }
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        if (changesBase)
        {
            tree.Grid.PickComboItem("BaseType", "SecondTabs");
        }
        else
        {
            tree.Grid.PickComboItem("Parent", "InnerPanelInstance");
        }
        tree.ThrowIfCrashed();

        Shown(cards).ShouldBe(expected);
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    // OneTab holds a tab of its own, which is counted before Card's.
    [AvaloniaFact]
    public void ChangingTheTypeOfTheTabControl_UpdatesTheComponentsThatInherit_AsOneStepAndOneSaveEach()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        ComponentSave oneTab = AddDerived(tree, "OneTab", "TabControl");
        tree.Project.AddInstance(oneTab, "In0", "TabItem");
        oneTab.DefaultState!.SetValue("In0.Parent", "InnerPanelInstance", "string");
        tree.TreeManager.RefreshUi();
        tree.SaveAll();
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Tabs")!));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        List<string> saved = SavedDuring(tree, () => tree.Grid.PickComboItem("BaseType", "OneTab"));

        Shown(cards).ShouldBe(new[] { "A", "B", "", "A" });
        saved.ShouldBe(new[] { "BigCard", "Card", "HugeCard", "PlainCard" });
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        Shown(cards).ShouldBe(new[] { "B", "C", "A", "B" });
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    // PlainCard's default state selects the category state of Card, and Card's own does not.
    [AvaloniaFact]
    public void EditingTheIndexOfACategoryState_UpdatesTheComponentWhoseDefaultStateSelectsIt_AsOneStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        StateSaveCategory category = tree.Project.AddCategory(cards.Card, "Mode");
        StateSave on = tree.Project.AddState(cards.Card, category, "On");
        on.SetValue("Tabs.SelectedIndex", 0, cards.Card.GetInstance("Tabs"), "int");
        SelectTab(tree, cards.Card, "0");
        cards.Card.DefaultState!.Variables.RemoveAll(item => item.Name == "Tabs.SelectedIndex");
        cards.Plain.DefaultState!.SetValue("ModeState", "On", "Mode");
        tree.SaveAll();
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Tabs")!));
        Services.GetRequiredService<ISelectedState>().SelectedStateSave = on;
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        tree.Grid.TypeAndEnter("SelectedIndex", "2");
        tree.ThrowIfCrashed();

        Shown(cards)[3].ShouldBe("C");
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    // PlainCard stores nothing before the edit. LowCard inherits from it, so it shows PlainCard's tab.
    [AvaloniaTheory]
    [InlineData("2", "C")]
    [InlineData("-1", "")]
    [InlineData("9", "B")]
    public void TheFirstIndexEditInAComponentThatFollowsItsBase_UndoesToTheSameFile(string index, string expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        ComponentSave low = AddDerived(tree, "LowCard", "PlainCard");
        tree.SaveAll();
        ShowCard(tree, cards.Plain);
        tree.Click(tree.NodeFor(cards.Plain.GetInstance("Tabs")!));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        tree.Grid.TypeAndEnter("SelectedIndex", index);

        Shown(cards)[3].ShouldBe(expected);
        ShownIn(low).ShouldBe(expected);
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        for (int i = 0; i < 2; i++)
        {
            tree.Undo();
            Shown(cards)[3].ShouldBe("B");
            tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
            tree.Redo();
            Shown(cards)[3].ShouldBe(expected);
            tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
        }
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");

        // A reload that changes nothing keeps the steps.
        foreach (string name in new[] { "PlainCard", "LowCard" })
        {
            Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(
                new FilePath(Path.Combine(tree.Project.ProjectFolder, "Components", name + ".gucx")));
        }
        tree.Project.Project.Components.ShouldNotContain(cards.Plain);
        tree.SnapshotFiles().ShouldMatch(changed, "a reload is not an edit");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo after a reload should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo after a reload should bring back every file");
    }

    // PlainCard's default state selects Look.On, which selects a state of Mode, which sets the index. LowCard inherits it.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EditingAStateThatAnotherSelectedStateSelects_UpdatesTheComponentWhoseDefaultStateReachesIt_AsOneStep(bool editsIndex)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        InstanceSave tabs = cards.Card.GetInstance("Tabs")!;
        StateSaveCategory mode = tree.Project.AddCategory(cards.Card, "Mode");
        StateSave first = tree.Project.AddState(cards.Card, mode, "First");
        first.SetValue("Tabs.SelectedIndex", 0, tabs, "int");
        StateSave last = tree.Project.AddState(cards.Card, mode, "Last");
        last.SetValue("Tabs.SelectedIndex", 2, tabs, "int");
        StateSave look = tree.Project.AddState(cards.Card, tree.Project.AddCategory(cards.Card, "Look"), "On");
        look.SetValue("ModeState", "First", "Mode");
        SelectTab(tree, cards.Card, "0");
        cards.Card.DefaultState!.Variables.RemoveAll(item => item.Name == "Tabs.SelectedIndex");
        cards.Plain.DefaultState!.SetValue("LookState", "On", "Look");
        ComponentSave low = AddDerived(tree, "LowCard", "PlainCard");
        tree.SaveAll();
        tree.Click(editsIndex ? tree.NodeFor(tabs) : tree.NodeFor(cards.Card));
        Services.GetRequiredService<ISelectedState>().SelectedStateSave = editsIndex ? first : look;
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        if (editsIndex)
        {
            tree.Grid.TypeAndEnter("SelectedIndex", "2");
        }
        else
        {
            tree.Grid.PickComboItem("ModeState", "Last");
        }
        tree.ThrowIfCrashed();

        Shown(cards).ShouldBe(new[] { "A", "C", "A", "C" });
        ShownIn(low).ShouldBe("C");
        tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    // Each step takes the component's tab In0 away and brings one back at the same place, so its tabs count the same before
    // and after. The tabs are In1, In0, A, B, C: Card's index 1 is In0, BigCard's 2 is A and HugeCard's 0 is In1.
    [AvaloniaTheory]
    [InlineData("CreateComponent")]
    [InlineData("ParentThereAndBack")]
    [InlineData("BaseTypeThereAndBack")]
    public void AStepThatRemovesATabOfTheTabControlComponentAndBringsItBack_KeepsTheTabInTheComponentsThatUseIt(string edit)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        ComponentSave inner = AddDerived(tree, "InnerTabs", "TabControl");
        ComponentSave second = AddDerived(tree, "SecondTabs", "TabControl");
        second.DefaultState!.SetValue("SelectedIndex", 2, "int");
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Tabs")!));
        tree.Grid.PickComboItem("BaseType", "InnerTabs");
        foreach (string name in new[] { "In1", "In0" })
        {
            InstanceSave added = tree.Project.AddInstance(inner, name, "TabItem");
            tree.TreeManager.RefreshUi();
            tree.Click(tree.NodeFor(added));
            tree.Grid.PickComboItem("Parent", "InnerPanelInstance");
        }
        bool changesBase = edit == "BaseTypeThereAndBack";
        if (changesBase)
        {
            // With no tab at this index, the component's own index counts.
            SelectTab(tree, cards.Card, "9");
        }
        string[] expected = new[] { "", "A", "", "" };
        Shown(cards).ShouldBe(expected);
        tree.Click(changesBase ? tree.NodeFor(inner) : tree.NodeFor(inner.GetInstance("In0")!));
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int step = tree.UndoManager.History.UndoIndex;

        if (edit == "CreateComponent")
        {
            tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
            tree.RightClick(tree.NodeFor(inner.GetInstance("In0")!));
            tree.PickMenu("Create Component");
        }
        else
        {
            using UndoLock undoLock = tree.UndoManager.RequestLock();
            tree.Grid.PickComboItem(changesBase ? "BaseType" : "Parent", changesBase ? "SecondTabs" : "<NONE>");
            Shown(cards).ShouldNotBe(expected);
            tree.Grid.PickComboItem(changesBase ? "BaseType" : "Parent", changesBase ? "TabControl" : "InnerPanelInstance");
        }
        tree.ThrowIfCrashed();

        Shown(cards).ShouldBe(expected);
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(changed, "every change was saved");
        if (tree.UndoManager.History.UndoIndex > step)
        {
            tree.UndoManager.History.UndoIndex.ShouldBe(step + 1);
            tree.Undo();
            Shown(cards).ShouldBe(expected);
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
        }
    }

    // Undoing Card's edit derives its tabs again, so it restores the file only when the component's edit had updated them.
    [AvaloniaFact]
    public void UndoOfAnIndexEditAfterTheTabControlComponentChanged_RestoresTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        SelectTab(tree, cards.Card, "5");
        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single(item => item.Name == "TabControl")));
        tree.Grid.TypeAndEnter("SelectedIndex", "2");
        ShowCard(tree, cards.Card);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        SelectTab(tree, cards.Card, "0");
        tree.Undo();

        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
    }

    [AvaloniaFact]
    public void AddingTheTabAnIndexWasMissing_SelectsIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree, hasParts: true);
        SelectTab(tree, cards.Card, "3");
        Shown(cards)[0].ShouldBe("A");
        tree.Project.Project.Components.Single(item => item.Name == "TabControl").GetInstance("InnerPanelInstance")!.IsSlot = true;
        InstanceSave added = tree.Project.AddInstance(cards.Card, "D", "TabItem");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(added));

        tree.Grid.PickComboItem("Parent", "Tabs.InnerPanelInstance");

        Shown(cards)[0].ShouldBe("D");
    }

    // An index with no tab is Card's 1: B, then C once B is deleted.
    [AvaloniaTheory]
    [InlineData("3", "Own", "C")]
    [InlineData("4", "B", "C")]
    [InlineData("2", "C", "Own")]
    public void ATabADerivedComponentAdds_IsCountedOnceAfterTheInheritedTabs(string index, string before, string after)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        InstanceSave own = tree.Project.AddInstance(cards.Big, "Own", "TabItem");
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(own));
        tree.Grid.PickComboItem("Parent", "Tabs");
        SelectTab(tree, cards.Big, index);
        Selected(cards)[1].ShouldBe(before);
        tree.SaveAll();
        ShowCard(tree, cards.Card);

        Perform(tree, cards.Card, Gesture.Delete);

        Selected(cards)[1].ShouldBe(after);
    }

    [AvaloniaFact]
    public void DraggingTwoTabs_SavesEachFileOnce()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        GumTreeNode a = tree.NodeFor(cards.Card.GetInstance("A")!);
        GumTreeNode b = tree.NodeFor(cards.Card.GetInstance("B")!);
        tree.Click(a);
        tree.Click(b, RawInputModifiers.Control);

        List<string> saved = SavedDuring(tree, () => tree.Drag(b, tree.NodeFor(cards.Card.GetInstance("Box")!)));

        Stored(cards.Card, "A.Parent").ShouldBe("Box");
        Selected(cards).ShouldBe(new[] { "C", "C", "C", "-" });
        saved.ShouldBe(new[] { "BigCard", "Card", "HugeCard", "PlainCard" });
    }

    [AvaloniaFact]
    public void DeletingATabTogetherWithAComponent_SavesEachFileOnce_AndLeavesTheDeletedFileGone()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ComponentSave empty = tree.Project.Project.Components.Single(item => item.Name == "Empty");
        tree.Click(tree.NodeFor(cards.Card.GetInstance("B")!));
        tree.Click(tree.NodeFor(empty), RawInputModifiers.Control);

        List<string> saved = SavedDuring(tree, () => PressDelete(tree));

        tree.Project.Project.Components.ShouldNotContain(empty);
        Selected(cards).ShouldBe(new[] { "C", "C", "A", "-" });
        saved.ShouldBe(new[] { "BigCard", "Card", "HugeCard", "PlainCard" });
    }

    [AvaloniaFact]
    public void PastingACutTabOutsideATabControl_LeavesItUnselected()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);

        Perform(tree, cards.Card, Gesture.Cut);
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Box")!));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        cards.Card.GetInstance("B").ShouldNotBeNull();
        Selected(cards).ShouldBe(new[] { "C", "C", "A", "-" });
    }

    [AvaloniaFact]
    public void ATabStateSetInADerivedComponent_StaysWhenTheTabDidNotMove()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        cards.Plain.DefaultState!.SetValue("A.TabItemCategoryState", "Selected", cards.Plain.GetInstance("A"));
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();

        Perform(tree, cards.Card, Gesture.DragToBox);

        Selected(cards).ShouldBe(new[] { "C", "C", "A", "A" });
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
    }

    [AvaloniaFact]
    public void MovingTheContainerOfATab_UpdatesTheTab()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        tree.Click(tree.NodeFor(cards.Card.GetInstance("Box")!));
        tree.Grid.PickComboItem("Parent", "Tabs");
        Perform(tree, cards.Card, Gesture.PickParent);
        // B follows Tabs again, but a game takes only its direct children as tabs, so B is never the selected one.
        Selected(cards).ShouldBe(new[] { "C", "C", "A", "-" });
        Stored(cards.Card, "B.TabItemCategoryState").ShouldBe("Unselected");

        tree.Click(tree.NodeFor(cards.Card.GetInstance("Box")!));
        tree.Grid.PickComboItem("Parent", "<NONE>");

        Selected(cards).ShouldBe(new[] { "C", "C", "A", "-" });
        cards.All.ShouldAllBe(component => Stored(component, "B.TabItemCategoryState") == null);
    }

    [AvaloniaFact]
    public void ChangingTheBaseTypeOfTheMiddleComponent_FollowsInTheOneBelowIt_AsOneStepAndOneSaveEach()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(cards.Big));

        List<string> saved = SavedDuring(tree, () => tree.Grid.PickComboItem("BaseType", "Empty"));

        cards.Huge.Instances.ShouldBeEmpty();
        Selected(cards).ShouldBe(new[] { "B", "-", "-", "-" });
        saved.ShouldBe(new[] { "BigCard", "HugeCard" });
        ProjectFileSnapshot changed = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore every file");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(changed, "redo should bring back every file");
    }

    [AvaloniaFact]
    public void WithAutoSaveOff_EveryChangedComponentIsMarkedUnsaved_AndNothingIsWritten()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        IUnsavedChangesTracker tracker = Services.GetRequiredService<IUnsavedChangesTracker>();
        bool autoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;

            Perform(tree, cards.Card, Gesture.PickParent);

            tree.SnapshotFiles().ShouldMatch(start, "Auto Save is off");
            cards.All.Where(tracker.HasUnsavedChanges).Select(item => item.Name).ShouldBe(new[] { "Card", "BigCard", "HugeCard" });
        }
        finally
        {
            projectManager.AutoSave = autoSave;
        }
    }

    [AvaloniaFact]
    public void RowsThatReadAValueFollowingTheIndex_FollowInEveryState_AndInDerivedComponents()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        AddRow(cards.Card.DefaultState!, "A", "Width = @Index * 10 + 50");
        AddRow(cards.Card.DefaultState!, "Other", "Width = A.Width");
        StateSave wide = tree.Project.AddState(cards.Card, tree.Project.AddCategory(cards.Card, "Look"), "Wide");
        AddRow(wide, "Box", "Width = A.Width");
        AddRow(cards.Big.DefaultState!, "Box", "Width = A.Width");
        StateSave own = tree.Project.AddState(cards.Big, tree.Project.AddCategory(cards.Big, "Own"), "Wide");
        AddRow(own, "Box", "Width = A.Width");
        tree.SaveAll();
        ShowCard(tree, cards.Card);

        Perform(tree, cards.Card, Gesture.DragAfterC);

        Stored(cards.Card, "A.Width").ShouldBe(70f);
        Stored(cards.Card, "Other.Width").ShouldBe(70f);
        wide.GetValue("Box.Width").ShouldBe(70f);
        Stored(cards.Big, "Box.Width").ShouldBe(70f);
        own.GetValue("Box.Width").ShouldBe(70f);
    }

    [AvaloniaFact]
    public void ARowInADerivedComponentThatReadsTheParent_FollowsANewParentInTheBase()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        cards.Card.DefaultState!.SetValue("Tabs.Width", 300f, "float");
        cards.Card.DefaultState.SetValue("Box.Width", 200f, "float");
        AddRow(cards.Big.DefaultState!, "B", "Width = @Parent.Width");
        cards.Big.DefaultState!.SetValue("B.Width", 300f, "float");
        tree.SaveAll();
        ShowCard(tree, cards.Card);

        Perform(tree, cards.Card, Gesture.PickParent);

        Stored(cards.Big, "B.Width").ShouldBe(200f);
    }

    private static void AddRow(StateSave state, string instance, string row)
    {
        VariableListSave<string> list = new VariableListSave<string> { Name = instance + ".VariableReferences", Type = "string" };
        list.Value.Add(row);
        state.VariableLists.Add(list);
        state.SetValue(instance + ".Width", 50f, "float");
    }
}
