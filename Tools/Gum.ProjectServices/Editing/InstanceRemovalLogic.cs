using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Removes an instance from a Screen or Component: the data change behind the tool's instance delete.
/// </summary>
public interface IInstanceRemovalLogic
{
    /// <summary>
    /// Why <paramref name="instance"/> cannot be removed, or null when it can. An instance defined in a base
    /// element cannot be removed from a derived one.
    /// </summary>
    string? GetWhyCannotRemove(InstanceSave instance);

    /// <summary>
    /// Removes <paramref name="instance"/>, its events and every variable that sets or names it from
    /// <paramref name="element"/>. The same goes for the elements that inherit it, except the copy in their instance
    /// lists, which <see cref="IInheritanceSync.RemoveInstance"/> takes out. Children still there move to the instance's
    /// own parent (<see cref="IInstanceChildDetacher"/>). Also removes the values other elements set on the variables
    /// exposed from it and the values they store on it through their own instances, and returns those. When a base has
    /// an instance of that name too, the element inherits it from then on.
    /// </summary>
    IReadOnlyList<RemovedVariable> RemoveInstance(InstanceSave instance, ElementSave element);

    /// <summary>
    /// As <see cref="RemoveInstance"/>, but what the inheriting elements store for the instance and put in it stays:
    /// for an instance that Cut may paste back. Nothing stays when a base has an instance of that name.
    /// </summary>
    IReadOnlyList<RemovedVariable> RemoveInstanceKeepingInheritingValues(InstanceSave instance, ElementSave element);

    /// <summary>
    /// As <see cref="RemoveInstanceKeepingInheritingValues"/>, but the values other elements store on the instance
    /// through their own instances stay too: for an instance the caller replaces with another of the same name.
    /// </summary>
    IReadOnlyList<RemovedVariable> RemoveReplacedInstance(InstanceSave instance, ElementSave element);

    /// <summary>
    /// After <paramref name="element"/>'s base type changed and its inherited instances were replaced
    /// (<see cref="IInheritanceSync.ReplaceInheritedInstancesWithInheritingElements"/>), cleans up after the instances
    /// it lost as <see cref="RemoveInstance"/> does, in the element and those inheriting from it. Also removes the
    /// values set for a variable that came with the old base (exposed, custom, a category's selector) and that the
    /// element no longer has.
    /// </summary>
    /// <param name="element">The element whose base type changed.</param>
    /// <param name="instancesBefore">The element's instances before they were replaced.</param>
    /// <param name="oldBaseType">The base type the element had.</param>
    IReadOnlyList<RemovedVariable> CleanUpAfterBaseTypeChange(ElementSave element, IReadOnlyList<InstanceSave> instancesBefore, string? oldBaseType);

    /// <summary>
    /// Removes the variables and variable lists in <paramref name="element"/>'s states that set a value on
    /// <paramref name="instance"/>, and the Parent and render target source variables that name it.
    /// </summary>
    void RemoveReferencesToInstance(InstanceSave instance, ElementSave element);
}

/// <inheritdoc/>
public class InstanceRemovalLogic : IInstanceRemovalLogic
{
    private readonly IReferenceFinder _referenceFinder;
    private readonly IVariableDefinedByTypeLogic _variableDefinedByType;
    private readonly LostVariableRemover _lostVariableRemover;
    private readonly InstanceRemovalRule _removalRule;
    private readonly InstanceChildDetacher _childDetacher;

    public InstanceRemovalLogic(IReferenceFinder referenceFinder, IVariableOverrideRemover overrideRemover)
    {
        _referenceFinder = referenceFinder;
        _variableDefinedByType = new VariableDefinedByTypeLogic();
        _lostVariableRemover = new LostVariableRemover(referenceFinder, overrideRemover, _variableDefinedByType);
        _removalRule = new InstanceRemovalRule();
        _childDetacher = new InstanceChildDetacher();
    }

    /// <inheritdoc/>
    public string? GetWhyCannotRemove(InstanceSave instance) => _removalRule.GetWhyCannotRemove(instance);

    /// <inheritdoc/>
    public IReadOnlyList<RemovedVariable> RemoveInstance(InstanceSave instance, ElementSave element)
    {
        IReadOnlyList<RemovedVariable> removed = RemoveWhatNames(new[] { instance.Name }, element,
            ObjectFinder.Self.GetBaseElement(element), includesInheriting: true);
        element.Instances.Remove(instance);
        // Only in a project saved with an own instance under an inherited name: the base's is no longer hidden.
        InheritanceSync.InheritFromBase(element, instance.Name);
        return removed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<RemovedVariable> RemoveInstanceKeepingInheritingValues(InstanceSave instance, ElementSave element)
    {
        // The base's instance takes the name, so a paste gets another one and the values would end up on the base's.
        if (ObjectFinder.Self.GetBaseElement(element)?.GetInstance(instance.Name) != null)
        {
            return RemoveInstance(instance, element);
        }
        IReadOnlyList<RemovedVariable> removed = RemoveWhatNames(new[] { instance.Name }, element,
            ObjectFinder.Self.GetBaseElement(element), includesInheriting: false);
        element.Instances.Remove(instance);
        return removed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<RemovedVariable> RemoveReplacedInstance(InstanceSave instance, ElementSave element)
    {
        IReadOnlyList<RemovedVariable> removed = RemoveWhatNames(new[] { instance.Name }, element,
            ObjectFinder.Self.GetBaseElement(element), includesInheriting: false, keepsValuesSetThroughOtherInstances: true);
        element.Instances.Remove(instance);
        return removed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<RemovedVariable> CleanUpAfterBaseTypeChange(ElementSave element, IReadOnlyList<InstanceSave> instancesBefore, string? oldBaseType)
    {
        List<string> lost = instancesBefore.Select(item => item.Name).Where(name => element.GetInstance(name) == null).ToList();
        ElementSave? oldBase = string.IsNullOrEmpty(oldBaseType) ? null : ObjectFinder.Self.GetElementSave(oldBaseType!);
        List<RemovedVariable> removed = RemoveWhatNames(lost, element, oldBase, includesInheriting: true).ToList();
        if (oldBase != null)
        {
            removed.AddRange(RemoveValuesOfVariablesFrom(oldBase, element));
        }
        return removed;
    }

    // A variable of the old base's standard element (a Text's FontSize) is left as it is on other elements (#7191).
    private IReadOnlyList<RemovedVariable> RemoveValuesOfVariablesFrom(ElementSave oldBase, ElementSave element)
    {
        StandardElementSave? standard = ObjectFinder.Self.GetRootStandardElementSave(oldBase);
        List<string> names = _variableDefinedByType.GetVariablesDefinedByType(oldBase).Select(item => item.Name)
            .Where(name => standard == null || !_variableDefinedByType.GetIfVariableIsDefinedByType(name, standard))
            .ToList();
        List<RemovedVariable> removed = new List<RemovedVariable>();
        foreach (string name in names)
        {
            // An inheriting element can have a variable of the name itself.
            removed.AddRange(_lostVariableRemover.Remove(element, name, name,
                item => !_variableDefinedByType.GetIfVariableIsDefinedByType(name, item)));
        }
        return removed;
    }

    /// <param name="names">The instances that go away together.</param>
    /// <param name="element">The element that loses them.</param>
    /// <param name="baseElement">The base <paramref name="element"/> had while it held the instances.</param>
    /// <param name="includesInheriting">Whether the elements that inherit them lose them too.</param>
    /// <param name="keepsValuesSetThroughOtherInstances">Whether values such as Outer1.Inner.Pic.X stay.</param>
    private IReadOnlyList<RemovedVariable> RemoveWhatNames(IReadOnlyCollection<string> names, ElementSave element,
        ElementSave? baseElement, bool includesInheriting, bool keepsValuesSetThroughOtherInstances = false)
    {
        List<ElementSave> inheriting = ObjectFinder.Self.GetElementsInheritingFrom(element).ToList();
        List<(string Name, ElementSave Owner, string? NewParent)> removals = new List<(string, ElementSave, string?)>();
        List<RemovedVariable> removed = new List<RemovedVariable>();
        foreach (string name in names)
        {
            HashSet<ElementSave> owners = new HashSet<ElementSave>(inheriting.Where(item => item.InheritsInstance(element, name))) { element };
            foreach (ElementSave owner in includesInheriting ? owners : new HashSet<ElementSave> { element })
            {
                // All read before anything is removed: the parent can be stored in a base, or be another removed instance.
                removals.Add((name, owner, GetParentThatStays(name, names, owner, element, baseElement)));
                // Must run before the instance's exposed variables are removed below.
                removed.AddRange(RemoveValuesSetOnExposedVariablesOf(name, owner, owners));
            }
            if (!keepsValuesSetThroughOtherInstances)
            {
                removed.AddRange(RemoveValuesSetThroughOtherInstances(name, element, owners));
            }
        }

        foreach ((string name, ElementSave owner, string? newParent) in removals)
        {
            _childDetacher.DetachChildren(name, newParent, owner);
            owner.Events.RemoveAll(item => item.GetSourceObject() == name);
            RemoveReferencesToInstance(name, owner);
        }
        return removed;
    }

    private static string? GetParentThatStays(string name, IReadOnlyCollection<string> removedNames, ElementSave owner,
        ElementSave element, ElementSave? baseElement)
    {
        HashSet<string> visited = new HashSet<string>();
        string? parent = name;
        // A path into a removed instance (Box.Slot) goes with it.
        while (!string.IsNullOrEmpty(parent) && removedNames.Contains(parent!.Split('.')[0]))
        {
            if (!visited.Add(parent!) || (parent != name && parent!.Contains('.')))
            {
                return null;
            }
            parent = GetStoredParent(parent!, owner, element, baseElement);
        }
        return parent;
    }

    // Reads up the bases like GetVariableRecursive, but through the base the element had.
    private static string? GetStoredParent(string name, ElementSave owner, ElementSave element, ElementSave? baseElement)
    {
        ElementSave? current = owner;
        while (current != null)
        {
            if (current.DefaultState?.GetVariableSave(name + ".Parent") is { } variable)
            {
                return variable.Value as string;
            }
            if (current.GetInstance(name) is { DefinedByBase: false })
            {
                return null;
            }
            current = current == element ? baseElement : ObjectFinder.Self.GetBaseElement(current);
        }
        return null;
    }

    /// <summary>
    /// Values other elements store on the instance through their own instances, such as Outer1.Inner.Pic.X for Pic,
    /// set a variable on nothing once it is gone. Only those that reach one of <paramref name="owners"/>: another
    /// inheriting element has its own instance of the name.
    /// </summary>
    private IReadOnlyList<RemovedVariable> RemoveValuesSetThroughOtherInstances(string name, ElementSave element, HashSet<ElementSave> owners)
    {
        List<RemovedVariable> removed = new List<RemovedVariable>();
        InstanceReferences references = _referenceFinder.GetReferencesToInstance(element, new InstanceSave { Name = name }, name);
        foreach (InstancePathReference reference in references.PathReferences
            .Where(item => !item.IsInValue && ReachesOneOf(owners, item)))
        {
            reference.State.Variables.Remove(reference.Variable);
            removed.Add(new RemovedVariable(reference.Container, reference.State, reference.Variable));
        }
        return removed;
    }

    private static bool ReachesOneOf(HashSet<ElementSave> owners, InstancePathReference reference) =>
        LostVariableRemover.GetElementAt(reference.Container, reference.Variable.Name, reference.SegmentIndex) is { } target
        && owners.Contains(target);

    /// <summary>
    /// Removing an instance removes the variables the element exposes from it, so the values other elements set
    /// for those exposed names (RowA.Caption, a derived component's own value) would be orphans. An inheriting element
    /// that is not one of <paramref name="owners"/> has its own instance of the name, so those values are its own.
    /// </summary>
    private IReadOnlyList<RemovedVariable> RemoveValuesSetOnExposedVariablesOf(string name, ElementSave element, HashSet<ElementSave> owners)
    {
        List<RemovedVariable> removed = new List<RemovedVariable>();
        foreach (VariableSave exposed in (element.DefaultState?.Variables ?? new List<VariableSave>())
            .Where(v => v.SourceObject == name && !string.IsNullOrEmpty(v.ExposedAsName))
            .ToList())
        {
            removed.AddRange(_lostVariableRemover.Remove(element, exposed.Name, exposed.ExposedAsName!, owners.Contains));
        }
        return removed;
    }

    /// <inheritdoc/>
    public void RemoveReferencesToInstance(InstanceSave instance, ElementSave element) =>
        RemoveReferencesToInstance(instance.Name, element);

    private static void RemoveReferencesToInstance(string instanceName, ElementSave element)
    {
        foreach (StateSave state in element.AllStates)
        {
            for (int i = state.Variables.Count - 1; i > -1; i--)
            {
                VariableSave variable = state.Variables[i];

                if (variable.SourceObject == instanceName)
                {
                    // Sets a value on the removed object.
                    state.Variables.RemoveAt(i);
                }
                else if ((variable.GetRootName() == "Parent" || variable.GetRootName() == "RenderTargetTextureSource") &&
                         variable.Value is string valueAsString &&
                         (valueAsString == instanceName || valueAsString.StartsWith(instanceName + ".")))
                {
                    // Names the removed object: a Parent assignment (or a dotted reference like "Parent.Container")
                    // or a Sprite's render-target source.
                    state.Variables.RemoveAt(i);
                }
            }
            for (int i = state.VariableLists.Count - 1; i > -1; i--)
            {
                if (state.VariableLists[i].SourceObject == instanceName)
                {
                    state.VariableLists.RemoveAt(i);
                }
            }
        }
    }
}
