using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A category's selector variable (<c>ButtonCategoryState</c> for <c>ButtonCategory</c>) set in one of that
/// category's own states is circular: applying the state re-drives the category and discards the state's values
/// (GUM0003). Writes and propagation use this to refuse it. A child instance's selector
/// (<c>Border.ColorCategoryState</c>) is a normal cascade and is not one.
/// </summary>
public static class OwnCategorySelector
{
    /// <summary>
    /// Whether <paramref name="variableName"/> is the selector of a category of <paramref name="element"/>
    /// that holds any of <paramref name="states"/>.
    /// </summary>
    public static bool IsOwnSelector(ElementSave element, IEnumerable<StateSave> states, string variableName)
    {
        StateSaveCategory? category = GetSelectedCategory(element, variableName);
        if (category == null)
        {
            return false;
        }
        foreach (StateSave state in states)
        {
            if (category.States.Contains(state))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether <paramref name="variableName"/> is the selector of the category holding <paramref name="state"/>.</summary>
    public static bool IsOwnSelector(ElementSave element, StateSave state, string variableName) =>
        IsOwnSelector(element, new[] { state }, variableName);

    private static StateSaveCategory? GetSelectedCategory(ElementSave element, string variableName)
    {
        if (!variableName.EndsWith("State") || variableName.Contains('.'))
        {
            return null;
        }
        string categoryName = variableName.Substring(0, variableName.Length - "State".Length);
        return element.Categories.Find(category => category.Name == categoryName);
    }
}
