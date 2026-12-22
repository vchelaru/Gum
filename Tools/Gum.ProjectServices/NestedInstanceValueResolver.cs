using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices;

/// <summary>
/// Resolves the value a variable has on an element, or on an instance any number of components deep, as seen
/// from the default state of the outermost element. The outermost element that sets the value wins, whether it
/// sets it by path (<c>Row1.Icon.SourceFile</c>), through an exposed variable, or by picking a category state.
/// </summary>
/// <remarks>
/// <c>StateSave.GetValueRecursive</c> follows a dotted path too, but it does not see a value set further out
/// through an exposed variable, or a state picked for a component in the middle of the path.
/// </remarks>
internal class NestedInstanceValueResolver
{
    private readonly IReadOnlyList<InstanceSave> _path;

    // Item i is the element that contains _path[i], followed by its base elements. The last item is the type of
    // the last instance.
    private readonly List<List<ElementSave>> _levels;

    private NestedInstanceValueResolver(IReadOnlyList<InstanceSave> path, List<List<ElementSave>> levels)
    {
        _path = path;
        _levels = levels;
    }

    /// <summary>
    /// Creates a resolver for the instance <paramref name="path"/> leads to, or for <paramref name="element"/>
    /// itself when the path is empty. Null when an instance's type is not in the project.
    /// </summary>
    public static NestedInstanceValueResolver? Create(ElementSave element, IReadOnlyList<InstanceSave> path)
    {
        List<List<ElementSave>> levels = new List<List<ElementSave>> { GetElementAndBases(element) };
        foreach (InstanceSave instance in path)
        {
            ElementSave? type = ObjectFinder.Self.GetElementSave(instance);
            if (type == null)
            {
                return null;
            }
            levels.Add(GetElementAndBases(type));
        }
        return new NestedInstanceValueResolver(path, levels);
    }

    /// <summary>The value of <paramref name="variableName"/> (unqualified), or null when nothing sets it.</summary>
    public object? GetValue(string variableName)
    {
        for (int level = 0; level < _levels.Count; level++)
        {
            foreach (ElementSave element in _levels[level])
            {
                object? value = element.DefaultState == null
                    ? null
                    : GetValueSetBy(element.DefaultState, level, variableName, new HashSet<StateSave>());
                if (value != null)
                {
                    return value;
                }
            }
        }
        return null;
    }

    // The runtime applies the states a state picks before its other variables, so a direct value wins.
    private object? GetValueSetBy(StateSave state, int level, string variableName, HashSet<StateSave> visited)
    {
        if (!visited.Add(state))
        {
            return null;
        }

        object? value = FindSetValue(state, GetNames(level, _levels.Count - 1, variableName));
        if (value != null)
        {
            return value;
        }

        for (int stateLevel = _levels.Count - 1; stateLevel >= level; stateLevel--)
        {
            foreach (ElementSave owner in _levels[stateLevel])
            {
                foreach ((string selector, List<StateSave> states) in GetStateSelectors(owner))
                {
                    string? pickedName = FindSetValue(state, GetNames(level, stateLevel, selector)) as string;
                    StateSave? picked = string.IsNullOrEmpty(pickedName)
                        ? null
                        : states.FirstOrDefault(item => item.Name == pickedName);
                    value = picked == null ? null : GetValueSetBy(picked, stateLevel, variableName, visited);
                    if (value != null)
                    {
                        return value;
                    }
                }
            }
        }
        return null;
    }

    private static IEnumerable<(string Selector, List<StateSave> States)> GetStateSelectors(ElementSave element)
    {
        // A lone Default state leaves nothing to pick.
        if (element.States.Count > 1)
        {
            yield return ("State", element.States);
        }
        foreach (StateSaveCategory category in element.Categories)
        {
            yield return (category.Name + "State", category.States);
        }
    }

    // Variables apply in list order, so the last one wins when a state sets the same value under two names.
    private static object? FindSetValue(StateSave state, HashSet<string> names) =>
        state.Variables.LastOrDefault(item => item.SetsValue && item.Value != null && names.Contains(item.Name))?.Value;

    // Every name an element at fromLevel can use for a variable of the element at toLevel: the dotted path, and
    // the names exposed on the way.
    private HashSet<string> GetNames(int fromLevel, int toLevel, string variableName)
    {
        HashSet<string> names = new HashSet<string> { variableName };
        AddExposedNames(names, toLevel);
        for (int level = toLevel - 1; level >= fromLevel; level--)
        {
            string prefix = _path[level].Name + ".";
            names = names.Select(name => prefix + name).ToHashSet();
            AddExposedNames(names, level);
        }
        return names;
    }

    private void AddExposedNames(HashSet<string> names, int level)
    {
        foreach (ElementSave element in _levels[level])
        {
            foreach (VariableSave variable in element.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>())
            {
                if (!string.IsNullOrEmpty(variable.ExposedAsName) && names.Contains(variable.Name))
                {
                    names.Add(variable.ExposedAsName);
                }
            }
        }
    }

    private static List<ElementSave> GetElementAndBases(ElementSave element) =>
        new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element)).ToList();
}
