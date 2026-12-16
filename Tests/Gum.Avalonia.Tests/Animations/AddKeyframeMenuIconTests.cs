using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Gum.Avalonia.Themes;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The keyframe + menu (a MenuFlyout on a Primary-filled button) draws its icons in the menu icon ink,
/// as every other menu does, not in the button's own foreground.
/// </summary>
public class AddKeyframeMenuIconTests
{
    private static Color Resource(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out object? value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new ShouldAssertException($"{key} is not a brush resource.");

    private static Color Ink(Control icon) => ((ISolidColorBrush)TextElement.GetForeground(icon)!).Color;

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void AddKeyframeMenuIcons_AreMuted_AndTextColorWhenHighlighted(string themeName)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        editor.Window.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        ComponentSave button = editor.AddComponent("Button", "AnimationCategory", "Pressed");
        editor.Select(button);
        editor.AddAnimation("Walk");
        MenuFlyout flyout = (MenuFlyout)editor.AddKeyframeButton.Flyout!;
        flyout.ShowAt(editor.AddKeyframeButton);
        editor.Layout();
        MenuItem[] items = flyout.Items.OfType<MenuItem>().ToArray();

        items[1].IsSelected = true;
        editor.Layout();

        Control highlighted = (Control)items[1].Icon!;
        Ink(highlighted).ShouldBe(Resource(highlighted, "Frb.Brushes.Foreground"));
        foreach (MenuItem item in new[] { items[0], items[2] })
        {
            Control icon = (Control)item.Icon!;
            Ink(icon).ShouldBe(Resource(icon, ChromeIconInk.MutedKey), $"{item.Header} icon");
        }
        flyout.Hide();
    }
}
