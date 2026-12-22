using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A value that applying a state gives an element or something inside it.
/// </summary>
/// <param name="Path">The instances down to the variable, whatever name it is exposed as: <c>Panel.Icon.Height</c>.</param>
/// <param name="Name">The variable's name in the element, or null when the element can't set it.</param>
/// <param name="Value">The value.</param>
internal record AppliedValue(string Path, string? Name, object Value);

/// <summary>
/// Reads the values a state applies the way the runtime does, following selectors into the type states they select, at
/// any depth.
/// </summary>
internal static class AppliedStateValues
{
    /// <summary>
    /// The order a state's variables are saved in, so the order a loaded state applies its selectors in. An edit appends.
    /// </summary>
    public static readonly IComparer<string> SavedOrder = Comparer<string>.Create(GumProjectSave.CompareNames);

    /// <summary>The values in the order they are applied, so the last one for a path wins.</summary>
    public static List<AppliedValue> Get(ElementSave element, StateSave state) => Get(element, state, new List<StateSave>());

    /// <summary>The values that setting <paramref name="variableName"/> to <paramref name="stateName"/> applies; none when it is no selector.</summary>
    public static List<AppliedValue> GetForSelector(ElementSave element, string variableName, string stateName) =>
        GetForSelector(element, variableName, stateName, new List<StateSave>());

    /// <summary>The values an instance shows before the element that holds it sets any, by their path in that element.</summary>
    public static Dictionary<string, object> GetTypeValues(ElementSave element, InstanceSave instance)
    {
        Dictionary<string, object> values = new Dictionary<string, object>();
        if (ObjectFinder.Self.GetElementSave(instance) is { } type)
        {
            AddOwnValues(type, instance.Name + ".", values);
        }
        return values;
    }

    /// <summary>The variable's path: an exposed variable's name leads to the instance it is exposed from.</summary>
    public static string GetPath(ElementSave element, string variableName)
    {
        if (VariableSave.GetSourceObject(variableName) is not { Length: > 0 } instanceName ||
            CategoryVariablePropagator.GetInstanceType(element, instanceName) is not { } type)
        {
            return variableName;
        }
        return instanceName + "." + GetPath(type, CategoryVariablePropagator.GetNameInType(type, variableName));
    }

    private static void AddOwnValues(ElementSave element, string prefix, Dictionary<string, object> values)
    {
        foreach (InstanceSave instance in element.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is { } type)
            {
                AddOwnValues(type, prefix + instance.Name + ".", values);
            }
        }
        foreach (StateSave state in Enumerable.Reverse(CategoryVariablePropagator.GetDefaultStates(element)))
        {
            foreach (AppliedValue applied in Get(element, state))
            {
                values[prefix + applied.Path] = applied.Value;
            }
        }
    }

    // appliedStates: the type states being read, so one that selects itself ends.
    private static List<AppliedValue> Get(ElementSave element, StateSave state, List<StateSave> appliedStates)
    {
        List<AppliedValue> fromSelectors = new List<AppliedValue>();
        List<AppliedValue> plain = new List<AppliedValue>();
        foreach (VariableSave variable in state.Variables.OrderBy(item => item.Name, SavedOrder))
        {
            if (!variable.SetsValue || variable.Value is not { } value)
            {
                continue;
            }
            List<AppliedValue> selected = value is string stateName
                ? GetForSelector(element, variable.Name, stateName, appliedStates)
                : new List<AppliedValue>();
            fromSelectors.AddRange(selected);
            if (selected.Count == 0)
            {
                plain.Add(new AppliedValue(GetPath(element, variable.Name), variable.Name, value));
            }
        }
        return fromSelectors.Concat(plain).ToList();
    }

    private static List<AppliedValue> GetForSelector(ElementSave element, string variableName, string stateName, List<StateSave> appliedStates)
    {
        if (VariableSave.GetSourceObject(variableName) is { Length: > 0 } instanceName)
        {
            if (CategoryVariablePropagator.GetInstanceType(element, instanceName) is not { } type)
            {
                return new List<AppliedValue>();
            }
            string selectorInType = CategoryVariablePropagator.GetNameInType(type, variableName);
            return GetForSelector(type, selectorInType, stateName, appliedStates)
                .Select(applied => new AppliedValue(instanceName + "." + applied.Path, GetNameOnInstance(type, instanceName, applied.Name), applied.Value))
                .ToList();
        }
        StateSave? selected = CategoryVariablePropagator.FindTypeState(element, variableName, stateName);
        return selected == null || appliedStates.Contains(selected)
            ? new List<AppliedValue>()
            : Get(element, selected, appliedStates.Append(selected).ToList());
    }

    private static string? GetNameOnInstance(ElementSave type, string instanceName, string? nameInType)
    {
        string? rootName = nameInType?.Contains('.') == true
            ? CategoryVariablePropagator.GetDefaultStates(type).SelectMany(state => state.Variables)
                .FirstOrDefault(variable => variable.Name == nameInType)?.ExposedAsName
            : nameInType;
        return string.IsNullOrEmpty(rootName) ? null : instanceName + "." + rootName;
    }
}
