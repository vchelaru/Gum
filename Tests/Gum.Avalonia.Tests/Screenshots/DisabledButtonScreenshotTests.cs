using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Themes;
using Gum.Dialogs;
using Gum.Services.Dialogs;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// Dialogs whose OK is disabled, and each button family enabled beside disabled, in both themes
/// (#9081). Uses only API that main already has, so the same file renders the "before" side.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class DisabledButtonScreenshotTests
{
    private static readonly ThemeVariant[] Themes = { ThemeVariant.Dark, ThemeVariant.Light };

    [Fact]
    public void EmptyNameDialog() => PrScreenshot.Run(() =>
    {
        foreach (ThemeVariant theme in Themes)
        {
            GetUserStringDialogViewModel viewModel = new GetUserStringDialogViewModel { Title = "Add Component", Message = "Enter new Component name:" };
            viewModel.Value = "";
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, theme);
            window.Save($"empty-name-{Name(theme)}");
        }
    });

    [Fact]
    public void NameTakenDialog() => PrScreenshot.Run(() =>
    {
        foreach (ThemeVariant theme in Themes)
        {
            ExposeColorDialogViewModel viewModel = new ExposeColorDialogViewModel(
                "Fill", new[] { "Red", "Green", "Blue" }, name => name == "FillRed" ? "FillRed is already a variable." : null);
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, theme);
            window.Save($"name-taken-{Name(theme)}");
        }
    });

    [Fact]
    public void ButtonFamilies() => PrScreenshot.Run(() =>
    {
        foreach (ThemeVariant theme in Themes)
        {
            StackPanel rows = new StackPanel { Spacing = 8, Margin = new global::Avalonia.Thickness(12) };
            foreach (string? buttonClass in new[] { null, GumChromeStyles.IconButtonClass, GumChromeStyles.FlatButtonClass, GumChromeStyles.AlignmentButtonClass })
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                row.Children.Add(new TextBlock { Text = buttonClass ?? "default", Width = 140, VerticalAlignment = VerticalAlignment.Center });
                foreach (bool enabled in new[] { true, false })
                {
                    Button button = new Button { Content = enabled ? "Enabled" : "Disabled", IsEnabled = enabled, MinWidth = 80 };
                    if (buttonClass != null)
                    {
                        button.Classes.Add(buttonClass);
                    }
                    row.Children.Add(button);
                }
                rows.Children.Add(row);
            }
            using ScreenshotWindow window = PrScreenshot.Show(rows, 360, 170, theme);
            window.Save($"button-families-{Name(theme)}");
        }
    });

    private static string Name(ThemeVariant theme) => theme.Key.ToString()!.ToLowerInvariant();
}
