using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Deleting several selected instances at once is one undo step: one Ctrl+Z brings all of them back in their
/// order with their values, and Ctrl+Y deletes them all again.
/// </summary>
[Trait("Category", "EndToEnd")]
public class MultiInstanceDeleteUndoScenarioTests
{
    [AvaloniaFact]
    public void DeletingTwoSelectedInstances_OneUndoRestoresBoth_AndRedoDeletesBothAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = tree.Project.AddInstance(card, "First", "Sprite");
        tree.Project.AddInstance(card, "Middle", "Text");
        InstanceSave last = tree.Project.AddInstance(card, "Last", "Sprite");
        card.DefaultState.SetValue("Last.X", 40f, "float");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();

        tree.Click(tree.NodeFor(first));
        tree.Click(tree.NodeFor(last), RawInputModifiers.Control);
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Middle" });

        tree.Undo();
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "First", "Middle", "Last" }, "one undo");
        card.DefaultState.GetValue("Last.X").ShouldBe(40f);

        tree.Redo();
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Middle" }, "one redo");
        tree.AssertOracles();
    }
}
