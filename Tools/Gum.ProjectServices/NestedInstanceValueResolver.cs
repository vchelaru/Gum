using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices;

/// <summary>
/// Resolves the value a variable has on an element, or on an instance any number of components deep, once the
/// runtime has built the outermost element. It follows the order the runtime applies values in, so the last one
/// applied wins: an inner element before the ones containing it, a base element before the ones deriving from it,
/// and within one state the order <see cref="StateApplyOrder"/> gives.
/// </summary>
/// <remarks>
/// <c>StateSave.GetValueRecursive</c> follows a dotted path too, but it does not see a value set further out
/// through an exposed variable, or a state picked for a component in the middle of the path.
/// </remarks>
internal class NestedInstanceValueResolver
{
    private const string StateSuffix = "State";

    private readonly IReadOnlyList<InstanceSave> _path;

    // Item i is the element that contains _path[i]. The last item is the type of the last instance.
    private readonly List<Level> _levels;

    // One element on the path, with what it inherits from its base elements.
    private class Level
    {
        // The element, then its bases, most derived first.
        public List<ElementSave> Elements { get; }
        public Dictionary<string, string> UnderlyingNameByExposedName { get; } = new Dictionary<string, string>();
        public Dictionary<string, StateSaveCategory> CategoriesByName { get; } = new Dictionary<string, StateSaveCategory>();

        public Level(ElementSave element)
        {
            Elements = new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element)).ToList();

            // Base first, so a derived element's exposed name or category replaces a same-named one from its base.
            foreach (ElementSave current in Elements.AsEnumerable().Reverse())
            {
                foreach (VariableSave variable in current.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>())
                {
                    if (!string.IsNullOrEmpty(variable.ExposedAsName))
                    {
                        UnderlyingNameByExposedName[variable.ExposedAsName] = variable.Name;
                    }
                }
                foreach (StateSaveCategory category in current.Categories)
                {
                    CategoriesByName[category.Name] = category;
                }
            }
        }
    }

    private NestedInstanceValueResolver(IReadOnlyList<InstanceSave> path, List<Level> levels)
    {
        _path = path;
        _levels = levels;
    }

    /// <summary>
    /// Creates a resolver for the instance <paramref name="path"/> leads to, or for <paramref name="element"/>
    /// itself when the path is empty. Null when an instance's type is not in the project or has no default state.
    /// </summary>
    public static NestedInstanceValueResolver? Create(ElementSave element, IReadOnlyList<InstanceSave> path)
    {
        List<Level> levels = new List<Level> { new Level(element) };
        foreach (InstanceSave instance in path)
        {
            ElementSave? type = ObjectFinder.Self.GetElementSave(instance);
            if (type?.DefaultState == null)
            {
                return null;
            }
            levels.Add(new Level(type));
        }
        return new NestedInstanceValueResolver(path, levels);
    }

    /// <summary>The value of <paramref name="variableName"/> (unqualified), or null when nothing sets it.</summary>
    public object? GetValue(string variableName)
    {
        // Last applied first: outermost element, most derived first.
        for (int level = 0; level < _levels.Count; level++)
        {
            foreach (ElementSave element in _levels[level].Elements)
            {
                object? value = element.DefaultState == null
                    ? null
                    : GetValueAppliedBy(element.DefaultState, level, variableName, new HashSet<(StateSave, int)>());
                if (value != null)
                {
                    return value;
                }
            }
        }
        return null;
    }

    // The value variableName is left with after state is applied to the element at level, or null if state leaves it alone.
    private object? GetValueAppliedBy(StateSave state, int level, string variableName, HashSet<(StateSave, int)> applying)
    {
        // A state that picks itself: the runtime ignores the inner pick.
        if (!applying.Add((state, level)))
        {
            return null;
        }

        object? value = null;
        List<VariableSave> ordered = GetReachingVariablesInApplyOrder(state, level, variableName);
        for (int i = ordered.Count - 1; i >= 0 && value == null; i--)
        {
            (int targetLevel, string targetName) = FindTarget(level, ordered[i].Name)!.Value;
            if (IsRequested(targetLevel, targetName, variableName))
            {
                value = ordered[i].Value;
            }
            else if (GetPickedState(targetLevel, targetName, ordered[i].Value) is { } picked)
            {
                value = GetValueAppliedBy(picked, targetLevel, variableName, applying);
            }
        }

        applying.Remove((state, level));
        return value;
    }

    private List<VariableSave> GetReachingVariablesInApplyOrder(StateSave state, int level, string variableName)
    {
        // Only the variables on the path, so an unrelated instance with a missing type is never looked at.
        StateSave reaching = new StateSave { Name = state.Name, ParentContainer = state.ParentContainer };
        reaching.Variables.AddRange(state.Variables.Where(item => item.SetsValue && item.Value != null
            && FindTarget(level, item.Name) is { } target
            && (IsRequested(target.Level, target.Name, variableName)
                || GetPickedState(target.Level, target.Name, item.Value) != null)));
        if (reaching.Variables.Count < 2)
        {
            return reaching.Variables;
        }

        StateApplyOrder order = StateApplyOrder.Rent();
        try
        {
            order.Fill(reaching, owner: null);
            return order.Ordered.ToList();
        }
        finally
        {
            StateApplyOrder.Return(order);
        }
    }

    private bool IsRequested(int level, string name, string variableName) =>
        level == _levels.Count - 1 && name == variableName;

    // Follows a name set on the element at level the way GraphicalUiElement.SetProperty does, to the element on the
    // path it ends at and the variable there. Null when it leads to an instance off the path.
    private (int Level, string Name)? FindTarget(int level, string name)
    {
        while (true)
        {
            bool isExposed = _levels[level].UnderlyingNameByExposedName.TryGetValue(name, out string? underlyingName);
            if (isExposed)
            {
                name = underlyingName!;
            }

            string? instanceName = VariableSave.GetSourceObject(name);
            if (instanceName == null)
            {
                return isExposed ? null : (level, name);
            }
            if (level == _path.Count || _path[level].Name != instanceName)
            {
                return null;
            }
            name = VariableSave.GetRootName(name);
            level++;
        }
    }

    private StateSave? GetPickedState(int level, string name, object? value)
    {
        if (value is not string stateName || !name.EndsWith(StateSuffix, StringComparison.Ordinal))
        {
            return null;
        }
        return _levels[level].CategoriesByName.TryGetValue(name.Substring(0, name.Length - StateSuffix.Length), out StateSaveCategory? category)
            ? category.States.FirstOrDefault(item => item.Name == stateName)
            : null;
    }
}
