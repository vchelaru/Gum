using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Tests.Animations;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Animations tab's keyframe + menu with its State cascade open, at every zoom level, in both themes
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter AddKeyframeMenuScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class AddKeyframeMenuScreenshotTests
{
    [Fact]
    public void AddKeyframeMenu() => PrScreenshot.Run(() =>
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "Size", "Small", "Large");
        StateSaveCategory color = new StateSaveCategory { Name = "Color" };
        color.States.Add(new StateSave { Name = "Red", ParentContainer = button });
        color.States.Add(new StateSave { Name = "Blue", ParentContainer = button });
        button.Categories.Add(color);
        editor.Select(button);
        editor.AddAnimation("Walk", loops: true);
        editor.AddStateKeyframe("Size/Small");
        MenuFlyout flyout = (MenuFlyout)editor.AddKeyframeButton.Flyout!;

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            editor.Window.RequestedThemeVariant = theme;
            PrScreenshot.SaveContactSheet(editor.Window, $"add-keyframe-menu-{theme.Key.ToString()!.ToLowerInvariant()}",
                prepare: _ =>
                {
                    flyout.ShowAt(editor.AddKeyframeButton);
                    ScreenshotWindow.Pump(editor.Window);
                    MenuItem state = (MenuItem)flyout.Items[0]!;
                    state.IsSelected = true;
                    state.IsSubMenuOpen = true;
                    ScreenshotWindow.Pump(editor.Window);
                    MenuItem size = (MenuItem)state.Items[1]!;
                    size.IsSelected = true;
                    size.IsSubMenuOpen = true;
                    ScreenshotWindow.Pump(editor.Window);
                    ((MenuItem)size.Items[1]!).IsSelected = true;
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
