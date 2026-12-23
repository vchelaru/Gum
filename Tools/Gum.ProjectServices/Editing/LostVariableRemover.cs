using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Removes what the project stores for a variable that elements no longer have, such as the values screens set for an
/// exposed variable whose instance is gone.
/// </summary>
internal class LostVariableRemover
{
    private readonly IReferenceFinder _referenceFinder;
    private readonly IVariableOverrideRemover _overrideRemover;
    private readonly IVariableDefinedByTypeLogic _variableDefinedByType;

    public LostVariableRemover(IReferenceFinder referenceFinder, IVariableOverrideRemover overrideRemover,
        IVariableDefinedByTypeLogic variableDefinedByType)
    {
        _referenceFinder = referenceFinder;
        _overrideRemover = overrideRemover;
        _variableDefinedByType = variableDefinedByType;
    }

    /// <summary>
    /// Removes the values inheriting elements and instances set for a variable <paramref name="element"/> lost, at any
    /// instance depth (Outer1.Inst.BoxHeight). Whoever still has a variable of that name and type, its own or an
    /// inherited one, keeps its values. An instance's variable that is exposed again goes too, with the values set for
    /// that exposed name. Reference lines that read or set the variable stay. Call it once the variable is gone.
    /// </summary>
    /// <param name="element">The element that had the variable.</param>
    /// <param name="fullName">The name it was stored under there, such as Box.Height.</param>
    /// <param name="name">The name others set it by: the exposed name, or the variable's own.</param>
    public IReadOnlyList<RemovedVariable> Remove(ElementSave element, string fullName, string name)
    {
        List<VariableChange> changes = _referenceFinder.GetReferencesToVariable(element, fullName, name).VariableChanges;
        // A value an inheriting element stores on the instance itself (Box.Height) carries the exposed name, so it would
        // count as a variable of that name below.
        List<RemovedVariable> removed = _overrideRemover.Remove(changes
            .Where(change => change.IsInheritingElementValue && IsStoredOnInstanceOf(element, change))).ToList();
        removed.AddRange(_overrideRemover.Remove(changes
            .Where(change => !(change.IsInheritingElementValue && change.Variable.SourceObject != null)
                && (change.IsRemovableValue || change.Variable.GetRootName() == name)
                && GetElementSetOn(change) is { } target && IsLostFrom(target, name, change.Variable))
            .ToList()));
        removed.AddRange(RemoveNestedValues(element, name));

        foreach ((ElementSave container, string exposedFullName, string exposedName) in removed
            .Where(item => !string.IsNullOrEmpty(item.Variable.ExposedAsName))
            .Select(item => (item.Container, item.Variable.Name, item.Variable.ExposedAsName!))
            .Distinct()
            .ToList())
        {
            removed.AddRange(Remove(container, exposedFullName, exposedName));
        }
        return removed;
    }

    private bool IsLostFrom(ElementSave element, string name, VariableSave value) =>
        !_variableDefinedByType.GetIfVariableIsDefinedByType(name, value.Type, element);

    private static bool IsStoredOnInstanceOf(ElementSave element, VariableChange change) =>
        change.Variable.SourceObject is { } instanceName && change.Container is ElementSave container
        && container.InheritsInstance(element, instanceName);

    private static ElementSave? GetElementSetOn(VariableChange change)
    {
        ElementSave? container = change.Container as ElementSave;
        return change.IsInheritingElementValue || container?.GetInstance(change.Variable.SourceObject) is not { } instance
            ? container
            : ObjectFinder.Self.GetElementSave(instance);
    }

    // The reference finder lists only values set directly on an instance.
    private List<RemovedVariable> RemoveNestedValues(ElementSave element, string name)
    {
        List<RemovedVariable> removed = new List<RemovedVariable>();
        if (ObjectFinder.Self.GumProjectSave is not { } project)
        {
            return removed;
        }

        HashSet<ElementSave> family = new HashSet<ElementSave>(ObjectFinder.Self.GetElementsInheritingFrom(element)) { element };
        foreach (ElementSave container in project.AllElements)
        {
            foreach (StateSave state in container.AllStates)
            {
                foreach (VariableSave variable in state.Variables.Where(item => item.Name.EndsWith("." + name, StringComparison.Ordinal)).ToList())
                {
                    int instanceCount = variable.Name.Split('.').Length - 1;
                    if (instanceCount > 1 && GetElementAt(container, variable.Name, instanceCount) is { } target
                        && family.Contains(target) && IsLostFrom(target, name, variable))
                    {
                        state.Variables.Remove(variable);
                        removed.Add(new RemovedVariable(container, state, variable));
                    }
                }
            }
        }
        return removed;
    }

    /// <summary>
    /// The type of the instance that the first <paramref name="instanceCount"/> names of <paramref name="path"/> reach
    /// from <paramref name="container"/>, or null when one of them does not exist.
    /// </summary>
    public static ElementSave? GetElementAt(ElementSave container, string path, int instanceCount)
    {
        ElementSave? current = container;
        foreach (string segment in path.Split('.').Take(instanceCount))
        {
            current = current?.GetInstance(segment) is { } instance ? ObjectFinder.Self.GetElementSave(instance) : null;
        }
        return current;
    }
}
