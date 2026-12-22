using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Setting an exposed variable in a category state copies its exposed name onto that state's variable, but instances
/// list exposures from the default states only. This keeps the copies equal to the name the default state gives the
/// variable, its own or an inherited one. Every edit that changes that name runs it.
/// </summary>
public interface IExposedNameSync
{
    /// <summary>
    /// Renames or clears the copies in <paramref name="element"/> and in the elements inheriting from it. Only
    /// <see cref="VariableSave.ExposedAsName"/> changes. Returns what changed.
    /// </summary>
    IReadOnlyList<ExposedNameChange> Sync(ElementSave element);

    /// <summary>
    /// Does the same for one state about to be added to <paramref name="element"/>, such as a pasted one.
    /// </summary>
    IReadOnlyList<ExposedNameChange> SyncState(ElementSave element, StateSave state);
}

/// <summary>A copied exposed name that <see cref="IExposedNameSync"/> changed.</summary>
/// <param name="Element">The element holding <paramref name="State"/>.</param>
/// <param name="State">The state holding <paramref name="Variable"/>.</param>
/// <param name="Variable">The variable, which already has its new name.</param>
/// <param name="OldName">The exposed name the variable had before.</param>
public record ExposedNameChange(ElementSave Element, StateSave State, VariableSave Variable, string OldName);

/// <inheritdoc/>
public class ExposedNameSync : IExposedNameSync
{
    /// <inheritdoc/>
    public IReadOnlyList<ExposedNameChange> Sync(ElementSave element)
    {
        List<ExposedNameChange> changes = new List<ExposedNameChange>();
        foreach (ElementSave current in ObjectFinder.Self.GetElementsInheritingFrom(element).Prepend(element))
        {
            foreach (StateSave state in current.AllStates.Where(state => state != current.DefaultState))
            {
                changes.AddRange(SyncState(current, state));
            }
        }
        return changes;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ExposedNameChange> SyncState(ElementSave element, StateSave state)
    {
        List<ExposedNameChange> changes = new List<ExposedNameChange>();
        foreach (VariableSave variable in state.Variables)
        {
            if (string.IsNullOrEmpty(variable.ExposedAsName) || !TryGetDeclaredName(element, variable.Name, out string? declaredName)
                || variable.ExposedAsName == declaredName)
            {
                continue;
            }
            string oldName = variable.ExposedAsName!;
            variable.ExposedAsName = declaredName;
            changes.Add(new ExposedNameChange(element, state, variable, oldName));
        }
        return changes;
    }

    // False when a base the project does not have could still declare the name, so nothing is known about it.
    private static bool TryGetDeclaredName(ElementSave element, string variableName, out string? declaredName)
    {
        ElementSave last = element;
        foreach (ElementSave current in ObjectFinder.Self.GetBaseElements(element).Prepend(element))
        {
            last = current;
            declaredName = current.DefaultState?.Variables
                .FirstOrDefault(item => item.Name == variableName && !string.IsNullOrEmpty(item.ExposedAsName))?.ExposedAsName;
            if (declaredName != null)
            {
                return true;
            }
        }
        declaredName = null;
        return string.IsNullOrEmpty(last.BaseType) || ObjectFinder.Self.GetElementSave(last.BaseType) != null
            || StandardElementsManager.Self.IsDefaultType(last.BaseType);
    }
}
