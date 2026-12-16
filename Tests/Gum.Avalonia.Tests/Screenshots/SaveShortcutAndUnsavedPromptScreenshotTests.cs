using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Commands;
using Gum.Managers;
using Gum.Menus;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>File > Save All showing Ctrl+S, and the Save / Don't Save / Cancel prompt (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>).</summary>
[Trait("Category", PrScreenshot.Category)]
public class SaveShortcutAndUnsavedPromptScreenshotTests
{
    [Fact]
    public void FileMenuShowsCtrlS() => PrScreenshot.Run(() =>
    {
        Menu menu = AvaloniaMenuBuilder.Build(TestAppBuilder.Services.GetRequiredService<MenuModel>());
        menu.VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top;
        using ScreenshotWindow window = PrScreenshot.Show(menu, 520, 420);
        MenuItem file = menu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "File");
        file.Open();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "file-menu-save-all-ctrl-s");
    });

    [Fact]
    public void UnsavedChangesPrompt() => PrScreenshot.Run(() =>
    {
        // The prompt the tool really asks, recorded from FileCommands and shown in the head's dialog window.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        IUnsavedChangesTracker tracker = TestAppBuilder.Services.GetRequiredService<IUnsavedChangesTracker>();
        tracker.MarkUnsaved(TestAppBuilder.Services.GetRequiredService<IProjectManager>().GumProjectSave!);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Alternative);
        TestAppBuilder.Services.GetRequiredService<IFileCommands>().ConfirmDiscardUnsavedChanges().ShouldBeTrue();
        MessageDialogViewModel prompt = tree.Dialogs.LastMessage.ShouldNotBeNull();
        tree.SaveAll();

        foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            MessageDialogViewModel viewModel = new MessageDialogViewModel
            {
                Title = prompt.Title,
                Message = prompt.Message,
                AffirmativeText = prompt.AffirmativeText,
                AlternativeText = prompt.AlternativeText,
                NegativeText = prompt.NegativeText,
            };
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, theme);
            PrScreenshot.SaveWindowAtZoomLevels(window.Window, "unsaved-changes-prompt-" + theme.Key.ToString()!.ToLowerInvariant());
        }
    });
}
