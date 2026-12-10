using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Plugins.Errors;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>GUM0053 in the Errors tab follows the token file, including edits made in the Tokens tab (#9018).</summary>
[Trait("Category", "EndToEnd")]
public class TokenFileErrorsScenarioTests
{
    [AvaloniaFact]
    public void ABrokenAlias_CountsInTheErrorsTabHeader_AndFixingItInTheTokensTab_ClearsTheRow()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokenFileErrors9018");
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Design.tokens.json"), """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "{colors.gone}" } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        object content = tabs.AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel errors = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        AsyncWorkWait.Until(() => errors.Errors.Any(error => error.Code == "GUM0053"), TimeSpan.FromSeconds(10),
            "the GUM0053 row", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), fixture.Dialogs.Messages);
        errors.CountDescription.ShouldBe("1 Error");

        TokensTabViewModel tokensTab = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        tokensTab.Refresh();
        // A broken alias has no type to check the target against, so it can be pointed at any token.
        tokensTab.SetAlias(tokensTab.Rows.Single(row => row.Path == "colors.accent"), "colors.primary").ShouldBeTrue();

        AsyncWorkWait.Until(() => !errors.Errors.Any(error => error.Code == "GUM0053"), TimeSpan.FromSeconds(10),
            "the GUM0053 row to clear", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), fixture.Dialogs.Messages);
        errors.CountDescription.ShouldBe("0 Errors");
    }

    [AvaloniaFact]
    public void AnOutsideEditThatFixesTheFile_ClearsTheRow()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokenFileErrorsExternal9018");
        string tokenFile = Path.Combine(fixture.ProjectFolder, "Design.tokens.json");
        File.WriteAllText(tokenFile, "{\n  \"colors\": { \"$type\": \"color\",\n");
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        object content = tabs.AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel errors = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        AsyncWorkWait.Until(() => errors.Errors.Any(error => error.Code == "GUM0053"), TimeSpan.FromSeconds(10),
            "the GUM0053 row", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), fixture.Dialogs.Messages);

        File.WriteAllText(tokenFile, """{ "colors": { "$type": "color", "primary": { "$value": "#2255ff" } } }""");
        TestAppBuilder.Services.GetRequiredService<Gum.Managers.FileChangeReactionLogic>().ReactToFileChanged(new ToolsUtilities.FilePath(tokenFile));

        AsyncWorkWait.Until(() => !errors.Errors.Any(error => error.Code == "GUM0053"), TimeSpan.FromSeconds(10),
            "the GUM0053 row to clear", () => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(), fixture.Dialogs.Messages);
    }
}
