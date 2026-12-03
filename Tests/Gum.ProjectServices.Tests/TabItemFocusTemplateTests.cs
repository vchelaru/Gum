using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Every template's TabItem shows a focus indicator in its focused states and hides it otherwise, so
/// keyboard and gamepad focus on a tab strip is visible.
/// </summary>
public class TabItemFocusTemplateTests
{
    private static readonly string[] FocusedStates =
    {
        "FocusedOn", "FocusedOff", "HighlightedFocusedOn", "HighlightedFocusedOff", "DisabledFocusedOn", "DisabledFocusedOff"
    };

    [Theory]
    [MemberData(nameof(CategoryStateConsistencyTemplateTests.TemplateDirectories), MemberType = typeof(CategoryStateConsistencyTemplateTests))]
    public void TabItem_FocusedStates_ShowAnIndicatorTheUnfocusedStatesHide(string templateDir)
    {
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(CategoryStateConsistencyTemplateTests.FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", templateDir, "GumProject.gumx");
        ProjectLoadResult result = new ProjectLoader().Load(projectPath);
        result.Success.ShouldBeTrue();

        ComponentSave tabItem = result.Project!.Components.Single(c => c.Name.EndsWith("/TabItem"));
        StateSaveCategory category = tabItem.Categories.Single(c => c.Name == "TabItemCategory");

        foreach (StateSave state in category.States)
        {
            bool expected = FocusedStates.Contains(state.Name);
            List<string> shown = state.Variables
                .Where(v => v.Name.EndsWith(".Visible") && v.Value is true)
                .Select(v => v.Name)
                .ToList();
            List<string> hidden = state.Variables
                .Where(v => v.Name.EndsWith(".Visible") && v.Value is false)
                .Select(v => v.Name)
                .ToList();

            if (expected)
            {
                shown.ShouldNotBeEmpty($"{templateDir} {state.Name}");
            }
            else
            {
                hidden.ShouldNotBeEmpty($"{templateDir} {state.Name}");
            }
        }
    }
}
