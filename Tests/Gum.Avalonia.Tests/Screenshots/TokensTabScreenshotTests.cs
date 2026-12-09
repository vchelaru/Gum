using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>The Tokens tab (#9018) in the real window at 1280x720: a token file Save as Token wrote, and the empty state.</summary>
[Trait("Category", PrScreenshot.Category)]
public class TokensTabScreenshotTests
{
    [Fact]
    public void TokensTab() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        MainWindow window = ShowTokensTab(tree);

        viewModel.Refresh();
        Save(window, "9018-tokens-tab-empty");

        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Design.tokens.json"), """
            {
              "colors": { "$type": "color",
                "primary": { "$value": "#2255ff", "$description": "Main brand color" },
                "text": { "$value": "#f2f4f8" } },
              "numbers": { "$type": "number", "padding": { "$value": 24 } },
              "strings": { "$type": "string", "title": { "$value": "Token-styled card" } },
              "booleans": { "$type": "boolean", "showShadow": { "$value": true } },
              "typography": { "$type": "typography", "body": { "$value": {
                "fontFamily": "Arial", "fontSize": { "value": 18, "unit": "px" }, "fontWeight": 400,
                "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
            }
            """);
        tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        viewModel.Refresh();
        Save(window, "9018-tokens-tab");

        // #9018 PR2: a color row's swatch opens the Variables tab's compact picker; closing it unchanged writes nothing.
        Save(window, "9018-pr2-color-picker-closed");
        global::Avalonia.Controls.Button swatch = window.GetVisualDescendants().OfType<Gum.Avalonia.Plugins.DesignTokens.TokensTabView>().Single()
            .GetVisualDescendants().OfType<global::Avalonia.Controls.Button>().First(button => button.Flyout != null);
        swatch.Flyout!.ShowAt(swatch);
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr2-color-picker-open");
        swatch.Flyout.Hide();
        Dispatcher.UIThread.RunJobs();

        // A refused number keeps the old value and says why under the row; a valid one is written and clears it.
        viewModel.TrySetValue(viewModel.Rows.Single(row => row.Path == "numbers.padding"), "32px");
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr2-number-refused");
        viewModel.TrySetValue(viewModel.Rows.Single(row => row.Path == "numbers.padding"), "32");
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr2-number-applied");
    });

    private static global::Avalonia.Controls.TextBox ValueBox(MainWindow window, string text) =>
        window.GetVisualDescendants().OfType<global::Avalonia.Controls.TextBox>().First(box => box.Text == text);

    private static MainWindow ShowTokensTab(ProjectTreeHarness tree)
    {
        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1280;
        window.Height = 720;
        window.Show();
        // The bottom-right splitter dragged up, so every row of the sample file shows.
        global::Avalonia.Controls.Grid rightGrid = window.GetVisualDescendants().OfType<global::Avalonia.Controls.Grid>()
            .First(grid => grid.RowDefinitions.Count == 3 && grid.RowDefinitions[2].Height.IsAbsolute);
        rightGrid.RowDefinitions[2].Height = new global::Avalonia.Controls.GridLength(320);
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        tabs.Select(tabs.RightBottom.Single(tab => tab.Title == "Tokens"));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Save(MainWindow window, string name)
    {
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            PrScreenshot.SaveWindow(window, $"{name}-{theme.Key.ToString()!.ToLowerInvariant()}");
        }
    }
}
