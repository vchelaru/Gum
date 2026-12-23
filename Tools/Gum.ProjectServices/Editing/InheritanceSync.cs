using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Keeps the elements that derive from a component in sync with it: the data change behind the tool's
/// inheritance reactions to an instance added, removed, renamed, reordered or retyped, and to an element's base
/// type changing. Each method returns the elements it changed so the caller can save and refresh them. A
/// <c>follows</c> predicate leaves out the elements it is false for; bases are asked before what derives from them.
/// </summary>
public interface IInheritanceSync
{
    /// <summary>
    /// Adds a <c>DefinedByBase</c> copy of <paramref name="instance"/> to every element inheriting from
    /// <paramref name="container"/> that lacks one, at the position that mirrors the base.
    /// </summary>
    IReadOnlyList<ElementSave> AddInstance(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null);

    /// <summary>
    /// Removes the instance named like <paramref name="instance"/> from every element inheriting from
    /// <paramref name="container"/>. An element with its own instance of that name, and what derives from it, keeps
    /// it. When the container now inherits one of that name from its own base, those elements get that one instead.
    /// Returns the elements that had it.
    /// </summary>
    IReadOnlyList<ElementSave> RemoveInstance(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null);

    /// <summary>
    /// Renames the instance called <paramref name="oldName"/> in every element inheriting from
    /// <paramref name="container"/> to <paramref name="instance"/>'s name. An element with its own instance of that name,
    /// and what derives from it, keeps it. When the container's own base has an instance called
    /// <paramref name="oldName"/>, the container and those elements inherit it now, and the container is returned too.
    /// </summary>
    IReadOnlyList<ElementSave> RenameInstance(ElementSave container, InstanceSave instance, string oldName, Func<ElementSave, bool>? follows = null);

    /// <summary>
    /// Moves the instance in every element inheriting from its container so it keeps the base's relative order.
    /// </summary>
    IReadOnlyList<ElementSave> ReorderInstance(InstanceSave instance);

    /// <summary>
    /// Gives the instance named like <paramref name="instance"/> in every element inheriting from
    /// <paramref name="container"/> the same base type. An element with its own instance of that name, and what derives
    /// from it, keeps its type.
    /// </summary>
    IReadOnlyList<ElementSave> SetInstanceBaseType(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null);

    /// <summary>
    /// Replaces the instances <paramref name="element"/> inherited with copies of the ones its current base type
    /// has, marked <c>DefinedByBase</c>. Does nothing for a standard base type.
    /// </summary>
    void ReplaceInheritedInstances(ElementSave element);

    /// <summary>
    /// <see cref="ReplaceInheritedInstances"/> on <paramref name="element"/>, whose base type just changed, then the same
    /// instances removed from and added to every element inheriting from it. Returns the inheriting elements that changed.
    /// </summary>
    IReadOnlyList<ElementSave> ReplaceInheritedInstancesWithInheritingElements(ElementSave element);
}

/// <inheritdoc/>
public class InheritanceSync : IInheritanceSync
{
    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> AddInstance(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null)
    {
        List<ElementSave> changed = new List<ElementSave>();
        foreach (ElementSave inheritingElement in ObjectFinder.Self.GetElementsInheritingFrom(container))
        {
            if (follows?.Invoke(inheritingElement) == false || inheritingElement.GetInstance(instance.Name) != null)
            {
                continue;
            }

            // An inheriting element's base type always exists.
            AddInheritedCopy(ObjectFinder.Self.GetElementSave(inheritingElement.BaseType)!, inheritingElement, instance);
            changed.Add(inheritingElement);
        }
        return changed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> RemoveInstance(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null)
    {
        List<ElementSave> changed = ObjectFinder.Self.GetElementsInheritingFrom(container)
            .Where(inheriting => follows?.Invoke(inheriting) != false
                && inheriting.InheritsInstance(container, instance.Name)
                && inheriting.Instances.RemoveAll(item => item.Name == instance.Name) > 0)
            .ToList();
        if (container.GetInstance(instance.Name) is { DefinedByBase: true } inherited)
        {
            AddInstance(container, inherited, changed.Contains);
        }
        return changed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> RenameInstance(ElementSave container, InstanceSave instance, string oldName, Func<ElementSave, bool>? follows = null)
    {
        List<ElementSave> changed = new List<ElementSave>();
        foreach (ElementSave inheritingElement in ObjectFinder.Self.GetElementsInheritingFrom(container))
        {
            if (follows?.Invoke(inheritingElement) != false && inheritingElement.InheritsInstance(container, oldName)
                && inheritingElement.GetInstance(oldName) is { } toRename)
            {
                toRename.Name = instance.Name;
                // What the inheriting element set on the inherited instance is keyed by its name.
                new RenameReferenceApplier().RenameInstanceInContainer(inheritingElement, toRename, oldName);
                changed.Add(inheritingElement);
            }
        }
        if (InheritFromBase(container, oldName) is { } inherited)
        {
            AddInstance(container, inherited, changed.Contains);
            changed.Add(container);
        }
        return changed;
    }

    /// <summary>
    /// Gives <paramref name="element"/> its base's instance called <paramref name="instanceName"/>, as a load does.
    /// Null when the base has none or the element already has an instance of that name.
    /// </summary>
    internal static InstanceSave? InheritFromBase(ElementSave element, string instanceName)
    {
        if (element.GetInstance(instanceName) != null
            || ObjectFinder.Self.GetBaseElement(element) is not { } baseElement
            || baseElement.GetInstance(instanceName) is not { } instance)
        {
            return null;
        }
        return AddInheritedCopy(baseElement, element, instance);
    }

    private static InstanceSave AddInheritedCopy(ElementSave directBase, ElementSave element, InstanceSave instance)
    {
        InstanceSave clone = instance.Clone();
        clone.DefinedByBase = true;
        clone.ParentContainer = element;
        element.Instances.Add(clone);
        AdjustInstance(directBase, element, clone.Name);
        return clone;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> ReorderInstance(InstanceSave instance)
    {
        List<ElementSave> changed = new List<ElementSave>();
        if (instance.ParentContainer is { } baseElement)
        {
            foreach (ElementSave inheritingElement in ObjectFinder.Self.GetElementsInheritingFrom(baseElement))
            {
                if (AdjustInstance(baseElement, inheritingElement, instance.Name))
                {
                    changed.Add(inheritingElement);
                }
            }
        }
        return changed;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> SetInstanceBaseType(ElementSave container, InstanceSave instance, Func<ElementSave, bool>? follows = null)
    {
        List<ElementSave> changed = new List<ElementSave>();
        foreach (ElementSave inheritingElement in ObjectFinder.Self.GetElementsInheritingFrom(container))
        {
            if (follows?.Invoke(inheritingElement) != false && inheritingElement.InheritsInstance(container, instance.Name)
                && inheritingElement.GetInstance(instance.Name) is { } toChange)
            {
                toChange.BaseType = instance.BaseType;
                changed.Add(inheritingElement);
            }
        }
        return changed;
    }

    /// <inheritdoc/>
    public void ReplaceInheritedInstances(ElementSave element)
    {
        element.Instances.RemoveAll(item => item.DefinedByBase);

        string? newValue = element.BaseType;
        if (string.IsNullOrEmpty(newValue) || StandardElementsManager.Self.IsDefaultType(newValue))
        {
            return;
        }

        if (ObjectFinder.Self.GetElementSave(newValue) is not { } baseElement)
        {
            return;
        }

        foreach (InstanceSave instance in baseElement.Instances)
        {
            if (element.Instances.FirstOrDefault(item => item.Name == instance.Name) is { } alreadyExists)
            {
                alreadyExists.DefinedByBase = true;
            }
            else
            {
                InstanceSave derivedInstance = instance.Clone();
                derivedInstance.DefinedByBase = true;
                element.Instances.Add(derivedInstance);
            }
        }
        element.Initialize(new StateSave());
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> ReplaceInheritedInstancesWithInheritingElements(ElementSave element)
    {
        List<InstanceSave> instancesBefore = element.Instances.ToList();
        ReplaceInheritedInstances(element);

        HashSet<ElementSave> changed = new HashSet<ElementSave>();
        foreach (InstanceSave removed in instancesBefore.Where(item => element.GetInstance(item.Name) == null))
        {
            changed.UnionWith(RemoveInstance(element, removed));
        }
        foreach (InstanceSave added in element.Instances.Where(item => instancesBefore.All(old => old.Name != item.Name)).ToList())
        {
            changed.UnionWith(AddInstance(element, added));
        }
        return changed.ToList();
    }

    private static bool AdjustInstance(ElementSave baseElement, ElementSave derivedElement, string instanceName)
    {
        InstanceSave? instanceInBase = baseElement.GetInstance(instanceName);
        // Without the instance in the derived element there is nothing to move; going on would
        // insert null into its instance list.
        if (derivedElement.GetInstance(instanceName) is not { } instanceInDerived)
        {
            return false;
        }

        int indexInBase = IndexOf(baseElement.Instances, instanceInBase);
        string? nameOfObjectBefore = null;
        if (indexInBase > 0)
        {
            nameOfObjectBefore = baseElement.Instances[indexInBase - 1].Name;
        }

        string? nameOfObjectAfter = null;
        if (indexInBase < baseElement.Instances.Count - 1)
        {
            nameOfObjectAfter = baseElement.Instances[indexInBase + 1].Name;
        }

        int exclusiveLowerIndexInDerived = -1;
        if (nameOfObjectBefore != null)
        {
            exclusiveLowerIndexInDerived = IndexOf(derivedElement.Instances, derivedElement.GetInstance(nameOfObjectBefore));
        }

        int exclusiveUpperIndexInDerived = derivedElement.Instances.Count;
        if (nameOfObjectAfter != null)
        {
            exclusiveUpperIndexInDerived = IndexOf(derivedElement.Instances, derivedElement.GetInstance(nameOfObjectAfter));
        }

        int currentDerivedIndex = derivedElement.Instances.IndexOf(instanceInDerived);

        int desiredIndex = System.Math.Min(currentDerivedIndex, exclusiveUpperIndexInDerived - 1);
        desiredIndex = System.Math.Max(desiredIndex, exclusiveLowerIndexInDerived + 1);

        if (desiredIndex == currentDerivedIndex)
        {
            return false;
        }

        derivedElement.Instances.Remove(instanceInDerived);
        derivedElement.Instances.Insert(currentDerivedIndex < desiredIndex ? desiredIndex - 1 : desiredIndex, instanceInDerived);
        return true;
    }

    // List.IndexOf returns -1 for a missing (null) instance, the same as for one not in the list.
    private static int IndexOf(List<InstanceSave> instances, InstanceSave? instance) =>
        instance == null ? -1 : instances.IndexOf(instance);
}
