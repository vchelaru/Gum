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
/// A Forms control always shows one of its category states (Enabled when nothing else applies), at runtime and on
/// the tool canvas, so a reference row in a template's Default state whose left side the Enabled state also
/// references is never what shows. Keeping it there means a theme author has to change the reference in two
/// places, so the templates keep it only in the category states. Applies to the category state a behavior line
/// picks from IsEnabled (EnabledOff for a checkable control) or names as a constant. TabItem's line picks
/// Selected/Unselected, so its Default keeps the rows its EnabledOff state repeats.
/// </summary>
public class DefaultStateReferenceTemplateTests
{
    public static IEnumerable<object[]> TemplateDirectories() => CategoryStateConsistencyTemplateTests.TemplateDirectories();

    /// <summary>
    /// The runtime control applies its category state on creation (<c>FrameworkElement.GetDesiredState</c>), so a
    /// behavior category with an Enabled state needs the tool-only line that shows the same state on the canvas.
    /// </summary>
    [Theory]
    [MemberData(nameof(TemplateDirectories))]
    public void BehaviorCategoryWithEnabledState_ShouldBeDrivenByAToolOnlyLine(string templateDir)
    {
        GumProjectSave project = Load(templateDir);

        List<string> undriven = project.Behaviors
            .SelectMany(behavior => behavior.Categories
                .Where(category => category.States.Any(state => state.Name.StartsWith("Enabled", StringComparison.Ordinal)))
                .Where(category => !behavior.ToolOnlyVariableReferences.Any(line => EnabledStateReferenceRule.LeftSide(line) == category.Name + "State"))
                .Select(category => $"{behavior.Name} {category.Name}"))
            .ToList();

        undriven.ShouldBeEmpty(string.Join(Environment.NewLine, undriven));
    }

    [Theory]
    [MemberData(nameof(TemplateDirectories))]
    public void DefaultState_ShouldNotRepeatAReferenceRowTheEnabledStateHas(string templateDir)
    {
        GumProjectSave project = Load(templateDir);

        List<string> repeated = new();
        foreach (ComponentSave component in project.Components)
        {
            repeated.AddRange(GetRowsRepeatedFromEnabled(project, component)
                .Select(row => $"{component.Name} {row.Owner}: {row.Line}"));
        }

        repeated.ShouldBeEmpty(string.Join(Environment.NewLine, repeated));
    }

    /// <summary>The check above finds a repeated row; without this it could pass by finding nothing to check.</summary>
    [Fact]
    public void GetRowsRepeatedFromEnabled_DefaultRepeatsEnabledRow_ShouldReportIt()
    {
        GumProjectSave project = Load(Path.Combine("FormsThemes", "Hazard"));
        ComponentSave button = project.Components.Single(item => item.Name == "Hazard/Button");
        StateSave enabled = button.Categories.Single(item => item.Name == "ButtonCategory").States.Single(item => item.Name == "Enabled");
        string enabledLine = ((List<string>)enabled.GetVariableListSave("Background.VariableReferences")!.ValueAsIList!)[0];
        VariableListSave defaultList = new VariableListSave<string> { Type = "string", Name = "Background.VariableReferences" };
        defaultList.ValueAsIList!.Add(enabledLine);
        button.DefaultState!.VariableLists.RemoveAll(item => item.Name == "Background.VariableReferences");
        button.DefaultState.VariableLists.Add(defaultList);

        GetRowsRepeatedFromEnabled(project, button).Select(row => row.Line).ShouldContain(enabledLine);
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

    private static IEnumerable<(string Owner, string Line)> GetRowsRepeatedFromEnabled(GumProjectSave project, ComponentSave component)
    {
        StateSave? defaultState = component.DefaultState;
        if (defaultState == null)
        {
            yield break;
        }

        foreach (StateSave enabled in EnabledStateReferenceRule.GetEnabledStatesDrivenByIsEnabled(project, component))
        {
            foreach (VariableListSave list in defaultState.VariableLists.Where(item => item.GetRootName() == "VariableReferences"))
            {
                HashSet<string> enabledLeftSides = new HashSet<string>(
                    (enabled.GetVariableListSave(list.Name)?.ValueAsIList?.OfType<string>() ?? Enumerable.Empty<string>())
                    .Select(EnabledStateReferenceRule.LeftSide).OfType<string>());
                foreach (string line in list.ValueAsIList?.OfType<string>() ?? Enumerable.Empty<string>())
                {
                    string? left = EnabledStateReferenceRule.LeftSide(line);
                    if (left != null && enabledLeftSides.Contains(left))
                    {
                        yield return (list.Name, line);
                    }
                }
            }
        }
    }
}
