using System;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds which state gives a variable the value that <c>GetValueRecursive</c> reads from an element's default state.
/// </summary>
internal static class VariableValueSource
{
    /// <summary>The source of a value the described element's own default state sets.</summary>
    public const string SetHere = "set here";

    /// <summary>
    /// Where <paramref name="variableName"/> (<c>Instance.Variable</c> for an instance's variable) gets its value in the
    /// default state of <paramref name="element"/>: <see cref="SetHere"/>, the element it comes from, or the selected
    /// category state. Null when nothing sets it.
    /// </summary>
    public static string? Find(ElementSave element, string variableName)
    {
        (ElementSave Owner, VariableSave Variable)? setter = FindSetter(element, variableName);
        if (setter == null)
        {
            return null;
        }
        return Describe(element, setter.Value.Owner, state => state.Variables.Contains(setter.Value.Variable));
    }

    /// <summary>Where <paramref name="list"/>, which <paramref name="element"/> reads, is set. Worded like <see cref="Find"/>.</summary>
    public static string? FindOwner(ElementSave element, VariableListSave list) =>
        FindOwner(state => state.VariableLists.Contains(list)) is { } owner
            ? Describe(element, owner, state => state.VariableLists.Contains(list))
            : null;

    private static string Describe(ElementSave element, ElementSave owner, Func<StateSave, bool> setsIt)
    {
        StateSaveCategory? category = owner.Categories.FirstOrDefault(item => item.States.Any(setsIt));
        if (category != null)
        {
            StateSave state = category.States.First(setsIt);
            return $"state {category.Name}/{state.Name} of {owner.Name}";
        }
        return owner == element ? SetHere
            : owner is StandardElementSave ? $"{owner.Name} default"
            : $"from {owner.Name}";
    }

    // Reads the layers in the order GetValueRecursive does: the element, its bases, then the instance's type.
    private static (ElementSave Owner, VariableSave Variable)? FindSetter(ElementSave element, string variableName)
    {
        string name = variableName.Contains('.')
            ? variableName
            : ElementSaveExtensionMethods.FindExposedVariable(element, variableName, out _)?.Name ?? variableName;

        StateSaveExtensionMethods.ApplyingStates applying = new StateSaveExtensionMethods.ApplyingStates(element.DefaultState);
        ElementSave owner = element;
        StateSave? state = element.DefaultState;
        for (int depth = 0; state != null && depth < ElementSaveExtensionMethods.MaxBaseTypeDepth; depth++)
        {
            if (state.GetVariableSave(name) is { } set && set.IsAppliedWhenStateApplies(state))
            {
                return (owner, set);
            }
            if (StateSaveExtensionMethods.GetVariableFromSelectors(state, element, name, applying) is { } selected)
            {
                return (FindOwner(item => item.Variables.Contains(selected)) ?? owner, selected);
            }
            state = StateSaveExtensionMethods.GetStateBelow(state, ref owner);
        }

        return VariableSave.GetSourceObject(name) is { } instanceName
            && VariableBehindName.FindInstance(element, instanceName) is { } instance
            && ObjectFinder.Self.GetElementSave(instance) is { } type
                ? FindSetter(type, VariableSave.GetRootName(name))
                : null;
    }

    private static ElementSave? FindOwner(Func<StateSave, bool> setsIt) =>
        ObjectFinder.Self.GumProjectSave?.AllElements.FirstOrDefault(element => element.AllStates.Any(setsIt));
}
