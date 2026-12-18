using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Panels;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Plugins.Undos;
using Gum.Services.Dialogs;
using Gum.Undo;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Project tree and the History tab after deleting the Card component, then after Ctrl+Z, each image labeled with
/// its state.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class DeleteUndoScreenshotTests
{
    [Fact]
    public void TreeAndHistoryAfterDeleteThenUndo() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Button");
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddScreen("Main");
        tree.SaveAll();
        UndosViewModel history = new UndosViewModel(tree.SelectedState, tree.UndoManager, new UndoContext(tree.UndoManager));
        using ScreenshotWindow historyWindow = PrScreenshot.Show(new HistoryTabView { DataContext = history }, 420, 160, ThemeVariant.Light);

        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
        SaveLabeled(tree.Input.Window, historyWindow.Window, "AFTER DELETE: Card is gone, History has the delete step", "delete-undo-1-after-delete");

        tree.Undo();
        SaveLabeled(tree.Input.Window, historyWindow.Window, "AFTER CTRL+Z: Card is back and selected, the step is undone", "delete-undo-2-after-undo");
    });

    // The tree and History windows side by side under a banner naming the state.
    internal static void SaveLabeled(Window treeWindow, Window historyWindow, string label, string name)
    {
        ScreenshotWindow.Pump(treeWindow);
        ScreenshotWindow.Pump(historyWindow);
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap treeFrame = treeWindow.CaptureRenderedFrame() ?? throw new InvalidOperationException("No tree frame.");
        using WriteableBitmap historyFrame = historyWindow.CaptureRenderedFrame() ?? throw new InvalidOperationException("No History frame.");
        const int bannerHeight = 36;
        int width = treeFrame.PixelSize.Width + historyFrame.PixelSize.Width;
        int height = bannerHeight + Math.Max(treeFrame.PixelSize.Height, historyFrame.PixelSize.Height);
        using RenderTargetBitmap sheet = new RenderTargetBitmap(new PixelSize(width, height));
        using (DrawingContext context = sheet.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.DarkGreen, new Rect(0, 0, width, height));
            FormattedText text = new FormattedText(label, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, 18, Brushes.White);
            context.DrawText(text, new Point(8, 6));
            context.DrawImage(treeFrame, new Rect(0, bannerHeight, treeFrame.PixelSize.Width, treeFrame.PixelSize.Height));
            context.DrawImage(historyFrame, new Rect(treeFrame.PixelSize.Width, bannerHeight, historyFrame.PixelSize.Width, historyFrame.PixelSize.Height));
        }
        string folder = PrScreenshot.OutputDirectory!;
        Directory.CreateDirectory(folder);
        sheet.Save(Path.Combine(folder, name + ".png"));
    }
}
