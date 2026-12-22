using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.Tests.Shared;

/// <summary>
/// Finds stranded exposures: a category state's variable whose <see cref="VariableSave.ExposedAsName"/> the default
/// state, its own or an inherited one, does not give that variable. Instances list exposures from the default states
/// only, so none of them shows such a name.
/// </summary>
public static class StrandedExposures
{
    /// <summary>One line per stranded exposure in any element of the project <see cref="ObjectFinder"/> holds.</summary>
    public static List<string> Find()
    {
        List<string> stranded = new List<string>();
        foreach (ElementSave element in ObjectFinder.Self.GumProjectSave!.AllElements)
        {
            foreach (StateSaveCategory category in element.Categories)
            {
                foreach (StateSave state in category.States)
                {
                    foreach (VariableSave variable in state.Variables.Where(item => !string.IsNullOrEmpty(item.ExposedAsName)))
                    {
                        string? declared = GetDeclaredName(element, variable.Name);
                        if (declared != variable.ExposedAsName)
                        {
                            stranded.Add($"{element.Name} {category.Name}/{state.Name}: {variable.Name} is \"{variable.ExposedAsName}\", default has \"{declared}\"");
                        }
                    }
                }
            }
        }
        return stranded;
    }

    public static void ShouldBeNone(string because) => Find().ShouldBeEmpty(because);

    private static string? GetDeclaredName(ElementSave element, string variableName) =>
        new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element))
            .Select(item => item.DefaultState?.Variables
                .FirstOrDefault(variable => variable.Name == variableName && !string.IsNullOrEmpty(variable.ExposedAsName))?.ExposedAsName)
            .FirstOrDefault(name => name != null);
}
