using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// A Forms control whose behavior picks a category state from IsEnabled (<c>ButtonCategoryState = IsEnabled ?
/// "Enabled" : "Disabled"</c>) always shows one of that category's states, at runtime and on the tool canvas, so a
/// Default value the Enabled state's references also set never shows. The theme templates keep such a reference
/// only in the category states. Shared by the template tests that check references.
/// </summary>
internal static class EnabledStateReferenceRule
{
    /// <summary>The Enabled state of each category of <paramref name="component"/> that a behavior drives from IsEnabled.</summary>
    public static IEnumerable<StateSave> GetEnabledStatesDrivenByIsEnabled(GumProjectSave project, ComponentSave component)
    {
        List<string> behaviorLines = component.Behaviors
            .Select(reference => project.Behaviors.FirstOrDefault(item => item.Name == reference.BehaviorName))
            .OfType<BehaviorSave>()
            .SelectMany(behavior => behavior.ToolOnlyVariableReferences)
            .ToList();

        foreach (StateSaveCategory category in component.Categories)
        {
            bool drivenByIsEnabled = behaviorLines.Any(line =>
                LeftSide(line) == category.Name + "State" && line.Contains("IsEnabled") && line.Contains("\"Enabled\""));
            StateSave? enabled = category.States.FirstOrDefault(item => item.Name == "Enabled");
            if (drivenByIsEnabled && enabled != null)
            {
                yield return enabled;
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="variableName"/> (such as <c>Background.FillRed</c>) is a Default-state value that an
    /// IsEnabled-driven Enabled state sets through a reference row, a composite row (<c>FillColor =</c>) included.
    /// </summary>
    public static bool IsDefaultValueReferencedByEnabled(GumProjectSave project, ComponentSave component, StateSave state, string variableName)
    {
        if (state != component.DefaultState)
        {
            return false;
        }

        foreach (StateSave enabled in GetEnabledStatesDrivenByIsEnabled(project, component))
        {
            foreach (VariableListSave list in enabled.VariableLists.Where(item => item.GetRootName() == "VariableReferences"))
            {
                string prefix = string.IsNullOrEmpty(list.SourceObject) ? "" : list.SourceObject + ".";
                foreach (string? left in (list.ValueAsIList?.OfType<string>() ?? Enumerable.Empty<string>()).Select(LeftSide))
                {
                    if (left != null && ExpandChannels(left).Any(name => prefix + name == variableName))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>The left side of a reference row, or null for a comment or a row with no assignment.</summary>
    public static string? LeftSide(string line)
    {
        if (line.TrimStart().StartsWith("//") || !line.Contains('='))
        {
            return null;
        }
        return line.Split('=', 2)[0].Trim();
    }

    // FillColor sets FillRed, FillGreen and FillBlue; any other name sets itself.
    private static IEnumerable<string> ExpandChannels(string left)
    {
        if (!left.EndsWith("Color", StringComparison.Ordinal))
        {
            return new[] { left };
        }
        string prefix = left.Substring(0, left.Length - "Color".Length);
        return new[] { "Red", "Green", "Blue" }.Select(channel => prefix + channel);
    }
}
