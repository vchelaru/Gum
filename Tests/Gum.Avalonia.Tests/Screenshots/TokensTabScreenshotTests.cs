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
using Gum.Services.Dialogs;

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

        // #9018 PR3: + Token's type menu, its name prompt, the added row; the delete warning naming the rows that use a
        // token; and the History tab listing the file's steps while the Tokens tab is the view in use.
        Gum.Avalonia.Plugins.DesignTokens.TokensTabView view = window.GetVisualDescendants().OfType<Gum.Avalonia.Plugins.DesignTokens.TokensTabView>().Single();
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        card.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = card });
        tree.Project.Project.Components.Add(card);
        card.DefaultState!.VariableLists.Add(new Gum.DataTypes.Variables.VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Design:numbers.padding}", "Height = {Design:numbers.padding}" },
        });
        viewModel.Refresh();
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr3-used-by");

        global::Avalonia.Controls.Button addToken = view.GetVisualDescendants().OfType<global::Avalonia.Controls.Button>().Single(button => button.Content as string == "+ Token");
        addToken.ContextMenu!.Open(addToken);
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr3-add-token-menu");
        addToken.ContextMenu.Close();

        tree.Dialogs.AnswerNextUserString("accent");
        viewModel.AddToken("color");
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr3-add-token-added");
        (string message, string? title, GetUserStringOptions? options) = tree.Dialogs.LastUserStringPrompt!.Value;
        GetUserStringDialogViewModel prompt = new GetUserStringDialogViewModel(options) { Title = title, Message = message, Value = "primary" };
        prompt.Validate();
        SaveDialog(prompt, "9018-pr3-add-token-name-taken");
        prompt.Value = "accent";
        prompt.Validate();
        SaveDialog(prompt, "9018-pr3-add-token-name");

        tree.Dialogs.AnswerNextMessageInWindow(dialog =>
        {
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                dialog.Window.RequestedThemeVariant = theme;
                ScreenshotWindow.Pump(dialog.Window);
                PrScreenshot.SaveWindow(dialog.Window, $"9018-pr3-delete-warning-{theme.Key.ToString()!.ToLowerInvariant()}");
            }
            dialog.ClickButton("Delete");
        });
        viewModel.DeleteToken(viewModel.Rows.Single(row => row.Path == "numbers.padding"));
        Dispatcher.UIThread.RunJobs();

        ValueBox(window, "#FFFFFF").Focus();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        tabs.Select(tabs.RightBottom.Single(tab => tab.Title == "History"));
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr3-history-tab");

        // #9018 PR4: a row's Set alias menu lists the file's other tokens of its type; a loop is refused on the row; a
        // typography row opens into the values Gum applies, and a refused value stays in its box.
        tabs.Select(tabs.RightBottom.Single(tab => tab.Title == "Tokens"));
        Dispatcher.UIThread.RunJobs();
        global::Avalonia.Controls.Grid accentRow = view.GetVisualDescendants().OfType<global::Avalonia.Controls.TextBlock>()
            .First(text => text.Text == "accent").GetVisualAncestors().OfType<global::Avalonia.Controls.Grid>().First();
        // Headless input has no pointer to open at, so the menu opens under the row as it would under the cursor.
        global::Avalonia.Controls.ContextMenu rowMenu = accentRow.ContextMenu!;
        rowMenu.Placement = global::Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft;
        rowMenu.PlacementTarget = accentRow;
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            // A theme switch closes open menus, so each theme opens the menu and its Set alias list again.
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            rowMenu.Open(accentRow);
            ScreenshotWindow.Pump(window);
            rowMenu.Items.OfType<global::Avalonia.Controls.MenuItem>().First().IsSubMenuOpen = true;
            ScreenshotWindow.Pump(window);
            PrScreenshot.SaveWindow(window, $"9018-pr4-alias-picker-{theme.Key.ToString()!.ToLowerInvariant()}");
            rowMenu.Close();
            ScreenshotWindow.Pump(window);
        }

        viewModel.SetAlias(viewModel.Rows.Single(row => row.Path == "colors.accent"), "colors.primary");
        viewModel.SetAlias(viewModel.Rows.Single(row => row.Path == "colors.primary"), "colors.accent");
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr4-alias-refused");

        ScrollToTypography(view, viewModel);
        global::Avalonia.Controls.Button expander = view.GetVisualDescendants().OfType<global::Avalonia.Controls.Button>()
            .Single(button => button.Name == "TypographyExpander");
        expander.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(global::Avalonia.Controls.Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        ScrollToTypography(view, viewModel);
        Save(window, "9018-pr4-typography");
        viewModel.TrySetTypography(viewModel.Rows.Single(row => row.Path == "typography.body"), DesignTokenTypographyField.LineHeight, "tall");
        Dispatcher.UIThread.RunJobs();
        ScrollToTypography(view, viewModel);
        Save(window, "9018-pr4-typography-refused");
    });

    [Fact]
    public void TokensTabRenameAndMove() => PrScreenshot.Run(() =>
    {
        // #9018 PR5: the rename prompt saying what it rewrites, a taken name refused in it, the Move to group menu and its
        // confirmation, and Used by on the renamed token.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        MainWindow window = ShowTokensTab(tree);
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Design.tokens.json"), """
            {
              "colors": { "$type": "color",
                "primary": { "$value": "#2255ff", "$description": "Main brand color" },
                "accent": { "$value": "{colors.primary}" },
                "text": { "$value": "#f2f4f8" } },
              "brand": { "$type": "color", "main": { "$value": "#e03030" } },
              "numbers": { "$type": "number", "padding": { "$value": 24 } }
            }
            """);
        tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        card.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = card });
        card.DefaultState!.VariableLists.Add(new Gum.DataTypes.Variables.VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string",
            Value = new List<string> { "Red = {Design:colors.primary}.Red", "Width = {Design:numbers.padding}" },
        });
        tree.Project.Project.Components.Add(card);
        ScreenSave screen = new ScreenSave { Name = "Main" };
        Gum.DataTypes.Variables.StateSave screenState = new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = screen };
        screenState.Variables.Add(new Gum.DataTypes.Variables.VariableSave
        {
            Name = "Title.Text", Type = "string", SetsValue = true, Value = "[Color={Design:colors.primary}]Hi[/Color]",
        });
        screen.States.Add(screenState);
        tree.Project.Project.Screens.Add(screen);
        viewModel.Refresh();
        Dispatcher.UIThread.RunJobs();
        Gum.Avalonia.Plugins.DesignTokens.TokensTabView view = window.GetVisualDescendants().OfType<Gum.Avalonia.Plugins.DesignTokens.TokensTabView>().Single();

        // The prompt is captured without answering, so its validator still sees the file before the rename.
        tree.Dialogs.AnswerNextUserString(null);
        viewModel.RenameToken(viewModel.Rows.Single(row => row.Path == "colors.primary"));
        (string message, string? title, GetUserStringOptions? options) = tree.Dialogs.LastUserStringPrompt!.Value;
        GetUserStringDialogViewModel prompt = new GetUserStringDialogViewModel(options) { Title = title, Message = message, Value = "base" };
        prompt.Validate();
        SaveDialog(prompt, "9018-pr5-rename-dialog");
        prompt.Value = "text";
        prompt.Validate();
        SaveDialog(prompt, "9018-pr5-rename-collision");

        // Something reads the token, so the rename asks first, listing what changes, as an element rename does.
        tree.Dialogs.AnswerNextUserString("base");
        tree.Dialogs.AnswerNextMessageInWindow(dialog =>
        {
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                dialog.Window.RequestedThemeVariant = theme;
                ScreenshotWindow.Pump(dialog.Window);
                PrScreenshot.SaveWindow(dialog.Window, $"9018-pr5-rename-confirm-{theme.Key.ToString()!.ToLowerInvariant()}");
            }
            dialog.ClickButton("No");
        });
        viewModel.RenameToken(viewModel.Rows.Single(row => row.Path == "colors.primary"));
        Dispatcher.UIThread.RunJobs();

        global::Avalonia.Controls.Grid primaryRow = view.GetVisualDescendants().OfType<global::Avalonia.Controls.TextBlock>()
            .First(text => text.Text == "primary").GetVisualAncestors().OfType<global::Avalonia.Controls.Grid>().First();
        global::Avalonia.Controls.ContextMenu rowMenu = primaryRow.ContextMenu!;
        rowMenu.Placement = global::Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft;
        rowMenu.PlacementTarget = primaryRow;
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            rowMenu.Open(primaryRow);
            ScreenshotWindow.Pump(window);
            rowMenu.Items.OfType<global::Avalonia.Controls.MenuItem>().Single(item => item.Header as string == "Move to group").IsSubMenuOpen = true;
            ScreenshotWindow.Pump(window);
            PrScreenshot.SaveWindow(window, $"9018-pr5-move-menu-{theme.Key.ToString()!.ToLowerInvariant()}");
            rowMenu.Close();
            ScreenshotWindow.Pump(window);
        }

        tree.Dialogs.AnswerNextMessageInWindow(dialog =>
        {
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                dialog.Window.RequestedThemeVariant = theme;
                ScreenshotWindow.Pump(dialog.Window);
                PrScreenshot.SaveWindow(dialog.Window, $"9018-pr5-move-confirm-{theme.Key.ToString()!.ToLowerInvariant()}");
            }
            dialog.ClickButton("No");
        });
        viewModel.TryMove(viewModel.Rows.Single(row => row.Path == "colors.primary"), "brand");
        Dispatcher.UIThread.RunJobs();

        viewModel.TryRename(viewModel.Rows.Single(row => row.Path == "colors.primary"), "base");
        Dispatcher.UIThread.RunJobs();
        Save(window, "9018-pr5-after-rename");
    });

    private static void ScrollToTypography(Gum.Avalonia.Plugins.DesignTokens.TokensTabView view, TokensTabViewModel viewModel)
    {
        global::Avalonia.Controls.ListBox rows = view.GetVisualDescendants().OfType<global::Avalonia.Controls.ListBox>().First();
        rows.ScrollIntoView(viewModel.Rows.Single(row => row.Path == "typography.body"));
        Dispatcher.UIThread.RunJobs();
    }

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

    private static void SaveDialog(Gum.Services.Dialogs.DialogViewModel viewModel, string name)
    {
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            using ScreenshotWindow dialog = PrScreenshot.ShowDialog(viewModel, theme);
            dialog.Save($"{name}-{theme.Key.ToString()!.ToLowerInvariant()}");
        }
    }
}
