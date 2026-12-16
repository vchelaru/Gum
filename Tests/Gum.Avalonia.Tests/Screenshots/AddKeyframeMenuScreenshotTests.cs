using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Tests.Animations;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Animations tab's open keyframe + menu at every zoom level, in both themes
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter AddKeyframeMenuScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class AddKeyframeMenuScreenshotTests
{
    [Fact]
    public void AddKeyframeMenu() => PrScreenshot.Run(() =>
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "AnimationCategory", "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk", loops: true);
        editor.AddStateKeyframe("AnimationCategory/Pressed");
        MenuFlyout flyout = (MenuFlyout)editor.AddKeyframeButton.Flyout!;

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            editor.Window.RequestedThemeVariant = theme;
            PrScreenshot.SaveContactSheet(editor.Window, $"add-keyframe-menu-{theme.Key.ToString()!.ToLowerInvariant()}",
                prepare: _ =>
                {
                    flyout.ShowAt(editor.AddKeyframeButton);
                    ScreenshotWindow.Pump(editor.Window);
                    ((MenuItem)flyout.Items[1]!).IsSelected = true;
                    ScreenshotWindow.Pump(editor.Window);
                },
                cleanup: () =>
                {
                    flyout.Hide();
                    ScreenshotWindow.Pump(editor.Window);
                });
        }
    });
}
