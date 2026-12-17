using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.SettingsWindow;
using Microsoft.Extensions.DependencyInjection;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The General page with the Settings folder value selected, and the Code generation page with a short
/// and a long project-wide usings list, for a PR's before/after table
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter SettingsFieldSizingScreenshotTests</c>).
/// Uses only API that main already has, so the same file renders the "before" side.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class SettingsFieldSizingScreenshotTests
{
    [Fact]
    public void GeneralPage_SettingsFolderSelected() => PrScreenshot.Run(() =>
    {
        // A made-up folder, so the image names no real user.
        string? originalFolder = FileManager.UserApplicationDataFolderOverride;
        FileManager.UserApplicationDataFolderOverride = @"C:\Users\someone\AppData\Roaming\Gum";
        try
        {
            SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
            viewModel.SelectPage(SettingsPageIds.General);
            window.Window.SizeToContent = SizeToContent.Manual;
            window.Window.MaxHeight = double.PositiveInfinity;
            window.Window.Height = 700;
            window.Window.UpdateLayout();
            // Main shows the value in a plain TextBlock, so nothing is found and nothing is selected.
            SelectableTextBlock? value = window.FindAll<SelectableTextBlock>().FirstOrDefault(text => text.Text?.Contains("someone") == true);
            value?.SelectAll();
            window.Window.UpdateLayout();
            window.Save("settings-general-folder-selected");
        }
        finally
        {
            FileManager.UserApplicationDataFolderOverride = originalFolder;
        }
    });

    [Theory]
    [InlineData("short", 4)]
    [InlineData("long", 30)]
    public void CodeGenerationPage_ProjectWideUsings(string name, int lineCount) => PrScreenshot.Run(() =>
    {
        string usings = string.Join("\\n", Enumerable.Range(1, lineCount).Select(i => $"using My.Namespace{i};"));
        using CodeTabHarness code = new CodeTabHarness(projectFolder => File.WriteAllText(
            Path.Combine(projectFolder, "ProjectCodeSettings.codsj"),
            "{ \"SyntaxVersion\": \"3\", \"Version\": 1, \"CommonUsingStatements\": \"" + usings + "\" }"));
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
        viewModel.SelectPage(SettingsPageIds.CodeGeneration);
        window.Window.SizeToContent = SizeToContent.Manual;
        window.Window.MaxHeight = double.PositiveInfinity;
        window.Window.Height = 1000;
        window.Window.UpdateLayout();
        // Scroll the usings box into view.
        TextBox box = window.FindAll<TextBox>().First(candidate => candidate.Text?.Contains("My.Namespace1;") == true);
        box.BringIntoView();
        window.Window.UpdateLayout();
        window.Save($"settings-code-usings-{name}");
    });
}
