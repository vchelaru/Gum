using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A copy in the same component has the source's values in every state, and one undo takes them all out (#9912). Card has
/// Panel, Follower and the category Size, whose states set Panel.Width, which Follower reads there. BigCard inherits Card and
/// sets Panel.Height in its own category.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CopyKeepsCategoryStatesScenarioTests
{
    [AvaloniaFact]
    public void Duplicate_IsOneUndoStepForEveryState()
    {
        using ProjectTreeHarness tree = CreateProject();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        Select(tree, "Card", "Panel", "Follower");

        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        void ShouldHaveTheCopy()
        {
            Saved(tree, "Card", "Size", "Small").GetValue("Panel1.Width").ShouldBe(100f);
            StateSave big = Saved(tree, "Card", "Size", "Big");
            big.GetValue("Panel1.Width").ShouldBe(400f);
            big.GetValue("Follower1.Width").ShouldBe(400f);
            big.VariableLists.Single(item => item.Name == "Follower1.VariableReferences").ValueAsIList.Cast<string>()
                .ShouldBe(new[] { "Width = Panel1.Width" });
        }
        ShouldHaveTheCopy();
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the copy out of every state");
        tree.Redo();
        ShouldHaveTheCopy();
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void CutAndPaste_InTheSameComponent_KeepsTheValuesOfEveryState()
    {
        using ProjectTreeHarness tree = CreateProject();
        Select(tree, "Card", "Panel", "Follower");
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
        Saved(tree, "Card", "Size", "Big").GetValue("Panel.Width").ShouldBeNull();

        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        Saved(tree, "Card", "Size", "Small").GetValue("Panel.Width").ShouldBe(100f);
        Saved(tree, "Card", "Size", "Big").GetValue("Panel.Width").ShouldBe(400f);
        Saved(tree, "Card", "Size", "Big").GetValue("Follower.Width").ShouldBe(400f);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DuplicateOfAnInheritedInstance_KeepsTheValuesOfTheDerivedComponentsStates()
    {
        using ProjectTreeHarness tree = CreateProject();
        Select(tree, "BigCard", "Panel");

        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        Saved(tree, "BigCard", "Own", "Tall").GetValue("Panel1.Height").ShouldBe(90f);
        tree.AssertOracles();
    }

    private static void Select(ProjectTreeHarness tree, string element, params string[] names)
    {
        RawInputModifiers modifiers = RawInputModifiers.None;
        foreach (string name in names)
        {
            tree.Click(tree.NodeFor(Component(tree, element).GetInstance(name)!), modifiers);
            modifiers = RawInputModifiers.Control;
        }
    }

    private static StateSave Saved(ProjectTreeHarness tree, string element, string category, string state) =>
        tree.Grid.ReadSaved(Component(tree, element)).Categories.Single(item => item.Name == category)
            .States.Single(item => item.Name == state);

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Panel", "Container");
        tree.Project.AddInstance(card, "Follower", "Container");
        card.GetDefaultStateOrThrow().SetValue("Panel.Width", 200f, "float");
        StateSaveCategory size = tree.Project.AddCategory(card, "Size");
        StateSave small = tree.Project.AddState(card, size, "Small");
        StateSave big = tree.Project.AddState(card, size, "Big");
        small.SetValue("Panel.Width", 100f, "float");
        small.SetValue("Follower.Width", 100f, "float");
        small.VariableLists.Add(CreateLines());
        big.SetValue("Panel.Width", 400f, "float");
        big.SetValue("Follower.Width", 400f, "float");
        big.VariableLists.Add(CreateLines());

        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(bigCard);
        tree.Project.AddState(bigCard, tree.Project.AddCategory(bigCard, "Own"), "Tall").SetValue("Panel.Height", 90f, "float");

        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.UndoManager.RecordState();
        return tree;
    }

    private static VariableListSave<string> CreateLines() => new VariableListSave<string>
    {
        Name = "Follower.VariableReferences", Type = "string", Value = new List<string> { "Width = Panel.Width" },
    };
}
