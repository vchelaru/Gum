using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// A category that sets a variable to the same value in every one of its states, where Default sets that same
/// value too, never changes it, so the templates leave it out of the category. Applying any of the category's
/// states, or previewing one in the tool, then shows Default's value exactly as before. The variable stays when
/// anything else could make the category's copy matter: another category sets it, a reference row sets it, it is
/// exposed, it selects a state, or another element sets it through an instance or by deriving.
/// </summary>
public class RedundantCategoryVariableTemplateTests
{
    public static IEnumerable<object[]> TemplateDirectories()
    {
        yield return new object[] { "FormsTemplate" };
        foreach (string theme in new[] { "Base", "Bubblegum", "DarkPro", "Editor", "ForestGlade", "Hazard", "Meadow", "Neon", "Retro95" })
        {
            yield return new object[] { Path.Combine("FormsThemes", theme) };
        }
    }

    // The code theme sets these per state (ForestGladeButtonChrome.Apply's ring argument), so the template keeps them.
    private static readonly HashSet<string> KeptByDesign = new()
    {
        "ForestGlade/ToggleButton ToggleCategory: FocusRing.Visible",
    };

    [Theory]
    [MemberData(nameof(TemplateDirectories))]
    public void Category_ShouldNotSetAVariableToDefaultsValueInEveryState(string templateDir)
    {
        GumProjectSave project = Load(templateDir);

        List<string> redundant = GetRedundantCategoryVariables(project)
            .Select(item => $"{item.Element} {item.Category}: {item.Variable}")
            .Where(entry => !KeptByDesign.Contains(entry))
            .ToList();

        redundant.ShouldBeEmpty(string.Join(Environment.NewLine, redundant));
    }

    /// <summary>The check above finds a redundant variable; without this it could pass by finding nothing to check.</summary>
    [Fact]
    public void GetRedundantCategoryVariables_EveryStateRepeatsDefault_ShouldReportOnlyThatVariable()
    {
        ComponentSave component = new() { Name = "Test/Button", BaseType = "Container" };
        StateSave defaultState = new() { Name = "Default" };
        defaultState.Variables.Add(new VariableSave { Type = "bool", Name = "Background.HasDropshadow", Value = false, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Type = "float", Name = "Background.Width", Value = 10f, SetsValue = true });
        component.States.Add(defaultState);
        StateSaveCategory category = new() { Name = "ButtonCategory" };
        foreach (string stateName in new[] { "Enabled", "Disabled" })
        {
            StateSave state = new() { Name = stateName };
            state.Variables.Add(new VariableSave { Type = "bool", Name = "Background.HasDropshadow", Value = false, SetsValue = true });
            // Same in every state but differs from Default, so it does change the look.
            state.Variables.Add(new VariableSave { Type = "float", Name = "Background.Width", Value = 20f, SetsValue = true });
            category.States.Add(state);
        }
        component.Categories.Add(category);
        GumProjectSave project = new();
        project.Components.Add(component);

        GetRedundantCategoryVariables(project).Select(item => item.Variable)
            .ShouldBe(new[] { "Background.HasDropshadow" });
    }

    internal static IEnumerable<(string Element, string Category, string Variable)> GetRedundantCategoryVariables(GumProjectSave project)
    {
        List<ElementSave> elements = project.Screens.Cast<ElementSave>().Concat(project.Components).ToList();
        foreach (ElementSave element in elements)
        {
            StateSave? defaultState = element.DefaultState;
            if (defaultState == null)
            {
                continue;
            }

            HashSet<string> referenced = new(element.AllStates
                .SelectMany(state => state.VariableLists.Where(list => list.GetRootName() == "VariableReferences"))
                .SelectMany(list => (list.ValueAsIList?.OfType<string>() ?? Enumerable.Empty<string>())
                    .Select(EnabledStateReferenceRule.LeftSide).OfType<string>()
                    .SelectMany(ExpandChannels)
                    .Select(left => string.IsNullOrEmpty(list.SourceObject) ? left : list.SourceObject + "." + left)));

            foreach (StateSaveCategory category in element.Categories.Where(item => item.States.Count > 0))
            {
                foreach (string name in category.States[0].Variables.Where(item => item.SetsValue).Select(item => item.Name).Distinct())
                {
                    VariableSave? defaultVariable = defaultState.Variables.FirstOrDefault(item => item.Name == name);
                    bool sameInEveryState = defaultVariable is { SetsValue: true } && category.States.All(state =>
                        state.Variables.Count(item => item.Name == name) == 1 &&
                        state.Variables.Single(item => item.Name == name) is { SetsValue: true } variable &&
                        Equals(variable.Value, defaultVariable.Value));
                    if (!sameInEveryState)
                    {
                        continue;
                    }

                    bool otherCategorySetsIt = element.Categories.Any(other => other != category &&
                        other.States.Any(state => state.Variables.Any(item => item.Name == name)));
                    bool isExposed = element.AllStates.SelectMany(state => state.Variables)
                        .Any(item => item.Name == name && !string.IsNullOrEmpty(item.ExposedAsName));
                    bool selectsAState = name.EndsWith("State", StringComparison.Ordinal);
                    if (otherCategorySetsIt || isExposed || selectsAState || referenced.Contains(name) ||
                        IsSetFromAnotherElement(elements, element, name))
                    {
                        continue;
                    }

                    yield return (element.Name, category.Name, name);
                }
            }
        }
    }

    // An instance of the element, or an element deriving from it, setting the variable would be overwritten by
    // the category's copy whenever a state applies, so that copy matters. Any other element's variable whose name
    // ends in the same path counts, a conservative match that also covers nested instances.
    private static bool IsSetFromAnotherElement(List<ElementSave> elements, ElementSave owner, string name)
    {
        return elements.Where(item => item != owner).Any(other =>
            other.AllStates.SelectMany(state => state.Variables).Any(item =>
                item.Name.EndsWith("." + name, StringComparison.Ordinal) ||
                (other.BaseType == owner.Name && item.Name == name)));
    }

    // FillColor sets FillRed, FillGreen and FillBlue; any other name sets itself.
    private static IEnumerable<string> ExpandChannels(string left)
    {
        if (!left.EndsWith("Color", StringComparison.Ordinal))
        {
            return new[] { left };
        }
        string prefix = left.Substring(0, left.Length - "Color".Length);
        return new[] { left }.Concat(new[] { "Red", "Green", "Blue" }.Select(channel => prefix + channel));
    }

    private static GumProjectSave Load(string templateDir)
    {
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(CategoryStateConsistencyTemplateTests.FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", templateDir, "GumProject.gumx");
        ProjectLoadResult result = new ProjectLoader().Load(projectPath);
        result.Success.ShouldBeTrue(result.ErrorMessage);
        return result.Project!;
    }
}
