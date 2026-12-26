using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds the state an animation keyframe or <c>gumcli describe --state</c> names: <c>Category/State</c>, or a bare name
/// for an uncategorized state.
/// </summary>
public static class AnimationStateLookup
{
    /// <summary>
    /// Whether <paramref name="element"/> has the state <paramref name="categorizedStateName"/> names.
    /// </summary>
    public static bool StateExists(string categorizedStateName, ElementSave element) =>
        FindState(categorizedStateName, element) != null;

    /// <summary>
    /// The state of <paramref name="element"/> that <paramref name="categorizedStateName"/> names, or null when it has none.
    /// </summary>
    public static StateSave? FindState(string categorizedStateName, ElementSave element)
    {
        int slashIndex = categorizedStateName.IndexOf('/');
        if (slashIndex >= 0)
        {
            string categoryName = categorizedStateName.Substring(0, slashIndex);
            string stateName = categorizedStateName.Substring(slashIndex + 1);
            StateSaveCategory? category = element.Categories.FirstOrDefault(item => item.Name == categoryName);
            return category?.States.FirstOrDefault(item => item.Name == stateName);
        }

        return element.States.FirstOrDefault(item => item.Name == categorizedStateName);
    }
}
