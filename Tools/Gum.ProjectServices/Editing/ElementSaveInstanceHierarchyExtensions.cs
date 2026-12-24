using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;

namespace Gum.DataTypes;

/// <summary>
/// Reads which instances of an element are attached under which, through the default state's Parent values.
/// </summary>
public static class ElementSaveInstanceHierarchyExtensions
{
    /// <summary>
    /// <paramref name="instances"/> followed by every instance attached under one of them, at any depth, each
    /// listed once, in the order found. Used by copy and by Create Component.
    /// </summary>
    /// <param name="includeInheritedParents">Whether an instance whose Parent is only set in a base element counts too.</param>
    /// <param name="canTake">Children it returns false for are left out, with everything under them; null takes every child.</param>
    public static List<InstanceSave> GetInstancesAndChildrenOf(this ElementSave container, IEnumerable<InstanceSave> instances,
        bool includeInheritedParents = false, Func<InstanceSave, bool>? canTake = null)
    {
        StateSave state = container.GetDefaultStateOrThrow();
        List<(string? Child, string? Parent)> parents = includeInheritedParents
            ? container.Instances.Select(item => ((string?)item.Name, state.GetValueRecursive($"{item.Name}.Parent") as string)).ToList()
            : state.Variables.Where(item => item.GetRootName() == "Parent").Select(item => (item.SourceObject, item.Value as string)).ToList();
        List<InstanceSave> found = new List<InstanceSave>();
        foreach (InstanceSave instance in instances)
        {
            if (!found.Any(item => item.Name == instance.Name))
            {
                found.Add(instance);
                AddChildrenOf(instance, container, parents, canTake, found);
            }
        }
        return found;
    }

    private static void AddChildrenOf(InstanceSave instance, ElementSave container, List<(string? Child, string? Parent)> parents,
        Func<InstanceSave, bool>? canTake, List<InstanceSave> found)
    {
        foreach ((string? childName, string? parent) in parents)
        {
            if (parent == null || (parent != instance.Name && !parent.StartsWith(instance.Name + ".", StringComparison.Ordinal)))
            {
                continue;
            }
            InstanceSave? child = container.GetInstance(childName);
            if (child != null && canTake?.Invoke(child) != false && !found.Any(item => item.Name == child.Name))
            {
                found.Add(child);
                AddChildrenOf(child, container, parents, canTake, found);
            }
        }
    }
}
