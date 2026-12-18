using Avalonia.Styling;
using Gum.Avalonia.Panels;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Dialogs;
using Gum.Plugins.Undos;
using Gum.Undo;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Project tree and the History tab after adding the Card component, then after Ctrl+Z and Ctrl+Y, each image
/// labeled with its state.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class AddUndoScreenshotTests
{
    [Fact]
    public void TreeAndHistoryAfterAddThenUndoThenRedo() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Button");
        tree.Project.AddScreen("Main");
        tree.SaveAll();
        UndosViewModel history = new UndosViewModel(tree.SelectedState, tree.UndoManager, new UndoContext(tree.UndoManager));
        using ScreenshotWindow historyWindow = PrScreenshot.Show(new HistoryTabView { DataContext = history }, 420, 160, ThemeVariant.Light);

        tree.Dialogs.AnswerNext<AddComponentDialogViewModel>(dialog => { dialog.Value = "Card"; return true; });
        tree.RightClick(tree.RootNode("Components"));
        tree.PickMenu("Add Component");
        DeleteUndoScreenshotTests.SaveLabeled(tree.Input.Window, historyWindow.Window,
            "AFTER ADD: Card is selected, History has the add step", "add-undo-1-after-add");

        tree.Undo();
        DeleteUndoScreenshotTests.SaveLabeled(tree.Input.Window, historyWindow.Window,
            "AFTER CTRL+Z: Card is gone, the step is undone", "add-undo-2-after-undo");

        tree.Redo();
        DeleteUndoScreenshotTests.SaveLabeled(tree.Input.Window, historyWindow.Window,
            "AFTER CTRL+Y: Card is back and selected", "add-undo-3-after-redo");
    });
}
