using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Plugins.DesignTokens;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Tokens tab (#9018) in the head: the plugin adds it to the bottom-right area, fills it when a project loads, and the
/// chip menu's Show in Tokens tab brings it forward on the bound token.
/// </summary>
[Trait("Category", "EndToEnd")]
public class TokensTabScenarioTests
{
    [AvaloniaFact]
    public void ProjectLoad_FillsTheTokensTab_AndShowInTokensTab_SelectsTheTabAndTheBoundToken()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTab9018");
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        AvaloniaPluginTab tokensTab = tabs.RightBottom.Single(tab => tab.Title == "Tokens");
        TokensTabView view = tokensTab.Content.ShouldBeOfType<TokensTabView>();
        TokensTabViewModel viewModel = view.DataContext.ShouldBeOfType<TokensTabViewModel>();
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Brand.tokens.json"), """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" } },
              "numbers": { "$type": "number", "padding": { "$value": 24 }, "gap": { "$value": 8 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = {Brand:numbers.gap}" },
        });

        fixture.SaveAndReload();

        viewModel.IsTableVisible.ShouldBeTrue();
        viewModel.Rows.Where(row => row.IsToken).Select(row => row.Path).ShouldBe(new[] { "colors.primary", "numbers.padding", "numbers.gap" });

        tabs.Select(tabs.RightBottom.First(tab => tab != tokensTab));
        tokensTab.IsSelected.ShouldBeFalse();
        ComponentSave reloaded = fixture.Project.Components.Single(item => item.Name == "Card");
        IDesignTokenPicker picker = TestAppBuilder.Services.GetRequiredService<IDesignTokenPicker>();
        DesignTokenRow row = new DesignTokenRow("Width", new[] { "number", "dimension" }, reloaded, null, reloaded.DefaultState!);

        picker.BuildMenu(row).Single(item => item.Header == DesignTokenPicker.ShowInTokensTabHeader).Execute!();

        tokensTab.IsSelected.ShouldBeTrue();
        viewModel.SelectedRow!.Path.ShouldBe("numbers.gap");
    }

    [AvaloniaFact]
    public void ProjectWithNoTokenFile_ShowsTheEmptyState()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabEmpty9018");
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabViewModel viewModel = (TokensTabViewModel)((Control)tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content).DataContext!;

        viewModel.IsEmptyStateVisible.ShouldBeTrue();
        viewModel.NewTokenFileCommand.CanExecute(null).ShouldBeTrue();
    }
}
