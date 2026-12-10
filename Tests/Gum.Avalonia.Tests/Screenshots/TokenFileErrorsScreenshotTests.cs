using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Panels;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Plugins.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Errors tab listing GUM0053 rows, a token file that does not parse and a token in error, each with Show in Tokens
/// tab (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; pwsh Tools/fast-test.ps1 TokenFileErrorsScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class TokenFileErrorsScreenshotTests
{
    [Fact]
    public void ErrorsTab() => PrScreenshot.Run(() =>
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokenFileErrorsShot");
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Design.tokens.json"), """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "{colors.gone}" } }
            }
            """);
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Brand.tokens.json"), "{\n  \"brand\": { \"$type\": \"color\",\n");
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();

        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        object content = tabs.AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel viewModel = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        AsyncWorkWait.Until(() => viewModel.Errors.Count(error => error.Code == "GUM0053") >= 2, TimeSpan.FromSeconds(10),
            "the GUM0053 rows", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), fixture.Dialogs.Messages);

        ErrorsView view = new ErrorsView { DataContext = viewModel };
        using HeadlessWindowDriver window = new HeadlessWindowDriver(view, 900, 300, framesFolderName: "GumTokenFileErrorsShot");
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.Window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window.Window);
            PrScreenshot.SaveWindow(window.Window, $"9018-pr6-errors-tab-{theme.Key.ToString()!.ToLowerInvariant()}");
        }
    });
}
