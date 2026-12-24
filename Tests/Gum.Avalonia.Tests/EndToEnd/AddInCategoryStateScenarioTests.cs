using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.TreeView;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Adding an instance while a category state is selected: the add goes ahead, everything it writes
/// (Parent, the drop position, pasted values) lands in the element's Default state, the category
/// state stays selected without a state-selection event, and one undo removes the instance.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AddInCategoryStateScenarioTests
{
    [AvaloniaFact]
    public void ChipClick_WithACategoryStateSelected_AddsIntoDefault_KeepsTheState_AndUndoesInOneStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = tree.Project.AddScreen("MainScreen");
        InstanceSave panel = tree.Project.AddInstance(screen, "Panel", "Container");
        StateSave two = tree.Project.AddState(screen, tree.Project.AddCategory(screen, "NumberOfPlayers"), "Two");
        tree.Click(tree.NodeFor(panel));
        tree.States.Click(tree.States.ItemFor("NumberOfPlayers", "Two"));
        tree.Click(tree.NodeFor(panel));
        tree.SelectedState.SelectedStateSave.ShouldBeSameAs(two);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        List<StateSave?> stateSelections = RecordStateSelections(out Action stopRecording);

        ClickChip(tree, "Sprite");
        stopRecording();

        InstanceSave sprite = screen.Instances.Single(instance => instance.BaseType == "Sprite");
        screen.GetDefaultStateOrThrow().GetValue($"{sprite.Name}.Parent").ShouldBe("Panel");
        VariablesOf(two, sprite).ShouldBeEmpty();
        tree.SelectedState.SelectedStateSave.ShouldBeSameAs(two);
        tree.SelectedState.SelectedInstance.ShouldBeSameAs(sprite);
        stateSelections.ShouldBeEmpty("the add must not select a state");

        tree.Undo();
        screen.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Panel" });
        tree.SelectedState.SelectedStateSave?.Name.ShouldBe("Two");
        tree.SnapshotFiles().ShouldMatch(start, "one undo should remove the instance");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void TreeDrag_OfAComponentOntoAContainer_WithACategoryStateSelected_ParentsItInDefault()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave label = tree.Project.AddComponent("Label");
        ScreenSave screen = tree.Project.AddScreen("MainScreen");
        InstanceSave panel = tree.Project.AddInstance(screen, "Panel", "Container");
        StateSave two = tree.Project.AddState(screen, tree.Project.AddCategory(screen, "NumberOfPlayers"), "Two");
        tree.Click(tree.NodeFor(screen));
        tree.States.Click(tree.States.ItemFor("NumberOfPlayers", "Two"));
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Drag(tree.NodeFor(label), tree.NodeFor(panel));

        InstanceSave added = screen.Instances.Single(instance => instance.BaseType == "Label");
        screen.GetDefaultStateOrThrow().GetValue($"{added.Name}.Parent").ShouldBe("Panel");
        VariablesOf(two, added).ShouldBeEmpty();
        tree.SelectedState.SelectedStateSave.ShouldBeSameAs(two);

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should remove the instance");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void Paste_WithACategoryStateSelected_PutsTheParentInDefault_EvenWhenCopiedInThatState()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = tree.Project.AddScreen("MainScreen");
        InstanceSave panel = tree.Project.AddInstance(screen, "Panel", "Container");
        InstanceSave icon = tree.Project.AddInstance(screen, "Icon", "Sprite");
        screen.GetDefaultStateOrThrow().SetValue("Icon.Parent", "Panel", "string");
        StateSave two = tree.Project.AddState(screen, tree.Project.AddCategory(screen, "NumberOfPlayers"), "Two");
        tree.Click(tree.NodeFor(icon));
        tree.States.Click(tree.States.ItemFor("NumberOfPlayers", "Two"));
        tree.Click(tree.NodeFor(icon));

        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        InstanceSave pasted = screen.Instances.Single(instance => instance.Name != "Panel" && instance.Name != "Icon");
        screen.GetDefaultStateOrThrow().GetValue($"{pasted.Name}.Parent").ShouldBe("Panel");
        two.Variables.ShouldNotContain(variable => variable.Name == $"{pasted.Name}.Parent");
        tree.SelectedState.SelectedStateSave.ShouldBeSameAs(two);
        tree.AssertOracles();
    }

    [Fact]
    [NeedsDisplay]
    public void TreeRowDroppedOnTheCanvas_WithACategoryStateSelected_WritesThePositionToDefault()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave icon = canvas.Project.AddComponent("Icon");
            ComponentSave button = canvas.Project.AddComponent("Button");
            StateSave two = canvas.Project.AddState(button, canvas.Project.AddCategory(button, "NumberOfPlayers"), "Two");
            canvas.Tree.Click(canvas.Tree.NodeFor(button));
            canvas.Tree.States.Click(canvas.Tree.States.ItemFor("NumberOfPlayers", "Two"));
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();

            canvas.Tree.BeginDrag(canvas.Tree.NodeFor(icon));
            canvas.DropOnCanvas(canvas.WindowPointOf(60, 70), canvas.Tree.CurrentDrag).ShouldBe(DragDropEffects.Copy);
            canvas.Tree.EndDrag(DragDropEffects.Copy);

            InstanceSave fromTree = button.Instances.ShouldHaveSingleItem();
            canvas.SavedValue(button, $"{fromTree.Name}.X").ShouldBe(60f);
            canvas.SavedValue(button, $"{fromTree.Name}.Y").ShouldBe(70f);
            VariablesOf(two, fromTree).ShouldBeEmpty();
            canvas.Project.SelectedState.SelectedStateSave.ShouldBeSameAs(two);
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "one undo should remove the instance");
            canvas.Project.SelectedState.SelectedStateSave?.Name.ShouldBe("Two");

            canvas.AssertOracles();
        });
    }

    [Fact]
    [NeedsDisplay]
    public void FileDroppedOnTheCanvas_WithACategoryStateSelected_WritesTheNewSpritesValuesToDefault()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            StateSave two = canvas.Project.AddState(button, canvas.Project.AddCategory(button, "NumberOfPlayers"), "Two");
            canvas.Tree.Click(canvas.Tree.NodeFor(button));
            canvas.Tree.States.Click(canvas.Tree.States.ItemFor("NumberOfPlayers", "Two"));
            string hero = Path.Combine(canvas.Project.ProjectFolder, "Hero.png");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png"), hero);

            canvas.DropOnCanvas(canvas.WindowPointOf(120, 80), FileDrop(hero)).ShouldBe(DragDropEffects.Copy);

            InstanceSave sprite = button.Instances.ShouldHaveSingleItem();
            canvas.SavedValue(button, $"{sprite.Name}.SourceFile").ShouldBe("Hero.png");
            canvas.SavedValue(button, $"{sprite.Name}.X").ShouldBe(120f);
            VariablesOf(two, sprite).ShouldBeEmpty();
            canvas.Project.SelectedState.SelectedStateSave.ShouldBeSameAs(two);
            canvas.AssertOracles();
        });
    }

    #region Helpers

    // What a file manager puts in its drag.
    private static DataTransfer FileDrop(string path)
    {
        DataTransfer data = new DataTransfer();
        Mock<IStorageFile> file = new Mock<IStorageFile>();
        file.SetupGet(f => f.Path).Returns(new Uri(path));
        data.Add(DataTransferItem.CreateFile(file.Object));
        return data;
    }

    // Records ReactToStateSaveSelected as one plugin hears it: every plugin hears each selection.
    private static List<StateSave?> RecordStateSelections(out Action stop)
    {
        PluginBase plugin = TestAppBuilder.Services.GetRequiredService<PluginManager>().InitializedPlugins.First();
        List<StateSave?> selections = new List<StateSave?>();
        Action<StateSave?> handler = selections.Add;
        plugin.ReactToStateSaveSelected += handler;
        stop = () => plugin.ReactToStateSaveSelected -= handler;
        return selections;
    }

    private static IEnumerable<VariableSave> VariablesOf(StateSave state, InstanceSave instance) =>
        state.Variables.Where(variable => variable.SourceObject == instance.Name);

    private static void ClickChip(ProjectTreeHarness tree, string typeName)
    {
        // The chip is the innermost Border around the type name's TextBlock.
        Border chip = tree.Input.Window.GetVisualDescendants()
            .OfType<AvaloniaStandardsPalette>().Single()
            .GetVisualDescendants().OfType<Border>()
            .Where(border => border.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == typeName))
            .OrderBy(border => border.GetVisualDescendants().Count())
            .First();
        tree.Input.Click(chip);
        tree.ThrowIfCrashed();
    }

    #endregion
}
