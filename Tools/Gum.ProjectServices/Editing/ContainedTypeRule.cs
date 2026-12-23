using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>Which instances a container's Contained Type variable lets in.</summary>
public class ContainedTypeRule
{
    private readonly InnerInstanceValueReader _innerValues = new InnerInstanceValueReader();

    /// <summary>
    /// Why an instance of <paramref name="childBaseType"/> cannot have <paramref name="parentName"/> as its
    /// parent, or null when it can. A child fits when it is of the contained type or inherits from it.
    /// </summary>
    /// <param name="container">The element whose state is edited.</param>
    /// <param name="state">The state of <paramref name="container"/> to read Contained Type in.</param>
    /// <param name="parentName">
    /// The child's Parent value; null for the element's root, which takes anything. In a path into a slot
    /// ("Host.Slot") each instance named restricts the child, by the Contained Type it ends up with there.
    /// </param>
    /// <param name="childName">The child's name, for the message.</param>
    /// <param name="childBaseType">The child's type.</param>
    /// <param name="instancePath">
    /// The instances from <paramref name="container"/> inward to the component that has the child and the parent; null when
    /// <paramref name="container"/> has them itself.
    /// </param>
    public string? GetWhyCannotContain(ElementSave container, StateSave state, string? parentName, string childName, string childBaseType,
        IReadOnlyList<string>? instancePath = null)
    {
        if (string.IsNullOrEmpty(parentName))
        {
            return null;
        }

        ElementSave? owner = container;
        List<string> path = new List<string>();
        foreach (string name in instancePath ?? Array.Empty<string>())
        {
            owner = GetType(owner, name);
            path.Add(name);
        }
        int parentStart = path.Count;
        foreach (string name in parentName.Split('.'))
        {
            if (owner == null || VariableBehindName.FindInstance(owner, name) == null)
            {
                return null;
            }
            path.Add(name);

            string? containedType = _innerValues.GetValue(container, state, path, "ContainedType") as string;
            if (!string.IsNullOrEmpty(containedType) && !IsOrInheritsFrom(childBaseType, containedType))
            {
                return $"The instance \"{string.Join(".", path.Skip(parentStart))}\" has a type restriction of {containedType} so \"{childName}\" cannot be added as a child.";
            }

            owner = GetType(owner, name);
        }
        return null;
    }

    private static ElementSave? GetType(ElementSave? owner, string instanceName) =>
        owner != null && VariableBehindName.FindInstance(owner, instanceName) is { } instance ? ObjectFinder.Self.GetElementSave(instance) : null;

    private static bool IsOrInheritsFrom(string type, string baseType) =>
        type == baseType ||
        (ObjectFinder.Self.GetElementSave(baseType) is { } baseElement &&
            ObjectFinder.Self.GetElementsInheritingFrom(baseElement).Any(element => element.Name == type));
}
