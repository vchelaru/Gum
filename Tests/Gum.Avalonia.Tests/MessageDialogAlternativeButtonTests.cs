using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Tests.Harness;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// A message with <see cref="MessageDialogStyle.AlternativeText"/> shows a third button between the
/// affirmative and negative ones, so a prompt with three answers stays one click (#8823).
/// </summary>
public class MessageDialogAlternativeButtonTests
{
    [AvaloniaFact]
    public void ShowMessage_TwoButtonStyle_ShowsTwoButtons_AndClickingNegativeAnswersNegative()
    {
        string[]? visibleButtons = null;
        AvaloniaDialogService service = CreateService();
        Dispatcher.UIThread.Post(() =>
        {
            DialogWindow window = service.OpenDialogs[^1];
            visibleButtons = VisibleFooterButtons(window);
            Click(window, DialogWindow.NegativeButtonName);
        });

        MessageDialogResult result = service.ShowMessage("Message", "Title", MessageDialogStyle.YesNo);

        visibleButtons.ShouldBe(new[] { "Yes", "No" });
        result.ShouldBe(MessageDialogResult.Negative);
    }

    [AvaloniaFact]
    public void ShowMessage_AlternativeText_ShowsItBetween_AndClickingItAnswersAlternative()
    {
        string[]? visibleButtons = null;
        AvaloniaDialogService service = CreateService();
        Dispatcher.UIThread.Post(() =>
        {
            DialogWindow window = service.OpenDialogs[^1];
            visibleButtons = VisibleFooterButtons(window);
            Click(window, DialogWindow.AlternativeButtonName);
        });

        MessageDialogResult result = service.ShowMessage("Message", "Title",
            new MessageDialogStyle { AffirmativeText = "Send", AlternativeText = "Ask each time", NegativeText = "Don't send" });

        visibleButtons.ShouldBe(new[] { "Send", "Ask each time", "Don't send" });
        result.ShouldBe(MessageDialogResult.Alternative);
    }

    [AvaloniaFact]
    public void ShowMessage_AlternativeText_ClickingAffirmative_StillAnswersAffirmative()
    {
        AvaloniaDialogService service = CreateService();
        Dispatcher.UIThread.Post(() => Click(service.OpenDialogs[^1], DialogWindow.AffirmativeButtonName));

        MessageDialogResult result = service.ShowMessage("Message", "Title",
            new MessageDialogStyle { AffirmativeText = "Send", AlternativeText = "Ask each time", NegativeText = "Don't send" });

        result.ShouldBe(MessageDialogResult.Affirmative);
    }

    private static AvaloniaDialogService CreateService() =>
        new AvaloniaDialogService(
            TestAppBuilder.Services,
            TestAppBuilder.Services.GetRequiredService<DialogViewRegistry>(),
            new RecordingFilePickers(),
            () => new Window());

    private static string[] VisibleFooterButtons(DialogWindow window) => window.GetVisualDescendants().OfType<Button>()
        .Where(button => button.Name is DialogWindow.AffirmativeButtonName or DialogWindow.AlternativeButtonName or DialogWindow.NegativeButtonName
            && button.IsVisible)
        .Select(button => button.Content?.ToString() ?? "")
        .ToArray();

    private static void Click(DialogWindow window, string buttonName)
    {
        Button button = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == buttonName);
        button.Command!.Execute(null);
    }
}
