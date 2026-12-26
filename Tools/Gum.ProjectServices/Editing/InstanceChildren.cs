using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds what is inside an instance, by the <c>Parent</c> values in the element's default state. The tool's
/// "Delete parent and children" and <c>gumcli edit</c>'s <c>removeInstance</c> share it.
/// </summary>
public static class InstanceChildren
{
    private static readonly InstanceRemovalRule RemovalRule = new InstanceRemovalRule();

    /// <summary>The instances directly in <paramref name="instance"/>, including those in one of its slots.</summary>
    public static InstanceSave[] GetChildren(InstanceSave instance)
    {
        ElementSave? container = instance.ParentContainer;
        if (container?.DefaultState is not { } defaultState)
        {
            return Array.Empty<InstanceSave>();
        }
        return defaultState.Variables
            .Where(item => item.SetsValue && item.GetRootName() == "Parent" && item.Value is string parent
                && IsInstanceOrInside(parent, instance.Name))
            .Select(item => item.SourceObject)
            .Distinct()
            .Select(name => container.GetInstance(name))
            .OfType<InstanceSave>()
            .ToArray();
    }

    /// <summary>
    /// Everything in <paramref name="instance"/> that goes with it, the deepest first. A child that a base defines
    /// stays, with everything in it.
    /// </summary>
    public static IReadOnlyList<InstanceSave> GetRemovableDescendants(InstanceSave instance)
    {
        List<InstanceSave> descendants = new List<InstanceSave>();
        AddRemovableDescendants(instance, descendants, new HashSet<InstanceSave> { instance });
        return descendants;
    }

    // A saved project can hold Parents that form a loop, so an instance already visited is not added again.
    private static void AddRemovableDescendants(InstanceSave instance, List<InstanceSave> descendants, HashSet<InstanceSave> visited)
    {
        foreach (InstanceSave child in GetChildren(instance))
        {
            if (visited.Add(child) && RemovalRule.GetWhyCannotRemove(child) == null)
            {
                AddRemovableDescendants(child, descendants, visited);
                descendants.Add(child);
            }
        }
    }

    /// <summary>Whether the Parent value <paramref name="parentPath"/> names the instance or a slot of it.</summary>
    public static bool IsInstanceOrInside(string parentPath, string instanceName) =>
        parentPath == instanceName || parentPath.StartsWith(instanceName + ".", StringComparison.Ordinal);
}
