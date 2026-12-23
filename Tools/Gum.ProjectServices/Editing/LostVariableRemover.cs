using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds and removes what the project stores for a variable that elements lose, such as the values screens set for an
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
    /// Removes what <see cref="Find"/> finds for a variable <paramref name="element"/> no longer has. Reference lines
    /// that read or set the variable stay. Call it once the variable is gone.
    /// </summary>
    public IReadOnlyList<RemovedVariable> Remove(ElementSave element, string fullName, string name) =>
        _overrideRemover.Remove(Find(element, fullName, name).VariableChanges);

    /// <summary>
    /// Finds the values inheriting elements and instances set for a variable <paramref name="element"/> loses, at any
    /// instance depth (Outer1.Inst.BoxHeight). Whoever still has a variable of that name and type, its own or an
    /// inherited one, keeps its values. An instance's variable that is exposed again goes too, with the values set for
    /// that exposed name. Also finds the reference lines that use any of these names. Changes nothing.
    /// </summary>
    /// <param name="element">The element that has or had the variable.</param>
    /// <param name="fullName">The name it is stored under there, such as Box.Height.</param>
    /// <param name="name">The name others set it by: the exposed name, or the variable's own.</param>
    /// <param name="leaving">The variable itself when it is still there, about to go.</param>
    public VariableChangeResponse Find(ElementSave element, string fullName, string name, VariableSave? leaving = null)
    {
        VariableChangeResponse found = new VariableChangeResponse();
        HashSet<VariableSave> gone = new HashSet<VariableSave>();
        if (leaving != null)
        {
            gone.Add(leaving);
            // A copy in an inheriting element: the name stays, because the base still exposes it.
            if (!IsLostFrom(element, name, leaving, gone))
            {
                found.VariableReferenceChanges.AddRange(
                    _referenceFinder.GetReferencesToVariable(element, fullName, name).VariableReferenceChanges);
                return found;
            }
        }
        AddLost(element, fullName, name, gone, found);
        return found;
    }

    /// <summary>
    /// Finds what else goes when <paramref name="changes"/> are removed: the values set through the ones that are exposed.
    /// </summary>
    public IReadOnlyList<VariableChange> FindSetThrough(IReadOnlyList<VariableChange> changes)
    {
        VariableChangeResponse found = new VariableChangeResponse();
        AddSetThrough(changes, new HashSet<VariableSave>(changes.Select(change => change.Variable)), found);
        return found.VariableChanges;
    }

    private void AddLost(ElementSave element, string fullName, string name, HashSet<VariableSave> gone, VariableChangeResponse found)
    {
        VariableChangeResponse references = _referenceFinder.GetReferencesToVariable(element, fullName, name);
        found.VariableReferenceChanges.AddRange(references.VariableReferenceChanges.Where(line => !found.VariableReferenceChanges
            .Any(item => item.VariableReferenceList == line.VariableReferenceList && item.LineIndex == line.LineIndex)));

        List<VariableChange> lost = new List<VariableChange>();
        void Add(IEnumerable<VariableChange> changes)
        {
            List<VariableChange> added = changes.Where(change => !gone.Contains(change.Variable)).ToList();
            gone.UnionWith(added.Select(change => change.Variable));
            lost.AddRange(added);
        }

        // A value an inheriting element stores on the instance itself (Box.Height) carries the exposed name, so it would
        // count as a variable of that name below.
        Add(references.VariableChanges.Where(change => change.IsInheritingElementValue && IsStoredOnInstanceOf(element, change)));
        Add(references.VariableChanges.Where(change => !(change.IsInheritingElementValue && change.Variable.SourceObject != null)
            && (change.IsRemovableValue || change.Variable.GetRootName() == name)
            && GetElementSetOn(change) is { } target && IsLostFrom(target, name, change.Variable, gone)));
        Add(FindNestedValues(element, name, gone));

        found.VariableChanges.AddRange(lost);
        AddSetThrough(lost, gone, found);
    }

    private void AddSetThrough(IReadOnlyList<VariableChange> changes, HashSet<VariableSave> gone, VariableChangeResponse found)
    {
        foreach ((ElementSave container, string exposedFullName, string exposedName) in changes
            .Where(change => change.Container is ElementSave && !string.IsNullOrEmpty(change.Variable.ExposedAsName))
            .Select(change => ((ElementSave)change.Container, change.Variable.Name, change.Variable.ExposedAsName!))
            .Distinct()
            .ToList())
        {
            AddLost(container, exposedFullName, exposedName, gone, found);
        }
    }

    private bool IsLostFrom(ElementSave element, string name, VariableSave value, HashSet<VariableSave> gone) =>
        !_variableDefinedByType.GetIfVariableIsDefinedByType(name, value.Type, element, gone);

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
    private List<VariableChange> FindNestedValues(ElementSave element, string name, HashSet<VariableSave> gone)
    {
        List<VariableChange> found = new List<VariableChange>();
        if (ObjectFinder.Self.GumProjectSave is not { } project)
        {
            return found;
        }

        HashSet<ElementSave> family = new HashSet<ElementSave>(ObjectFinder.Self.GetElementsInheritingFrom(element)) { element };
        foreach (ElementSave container in project.AllElements)
        {
            foreach (StateSave state in container.AllStates)
            {
                foreach (VariableSave variable in state.Variables.Where(item => item.Name.EndsWith("." + name, StringComparison.Ordinal)))
                {
                    int instanceCount = variable.Name.Split('.').Length - 1;
                    if (instanceCount > 1 && GetElementAt(container, variable.Name, instanceCount) is { } target
                        && family.Contains(target) && IsLostFrom(target, name, variable, gone))
                    {
                        found.Add(new VariableChange
                        {
                            Container = container,
                            Category = container.Categories.FirstOrDefault(category => category.States.Contains(state)),
                            State = state,
                            Variable = variable
                        });
                    }
                }
            }
        }
        return found;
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
