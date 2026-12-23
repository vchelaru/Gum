using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>Which instances a container's Contained Type variable lets in.</summary>
public class ContainedTypeRule
{
    /// <summary>
    /// Why an instance of <paramref name="childBaseType"/> cannot have <paramref name="parentName"/> as its
    /// parent, or null when it can. A child fits when it is of the contained type or inherits from it.
    /// </summary>
    /// <param name="state">The state of <paramref name="container"/> to read Contained Type in.</param>
    /// <param name="parentName">
    /// The child's Parent value; null for the element's root, which takes anything. In a path into a slot
    /// ("Host.Slot") each instance named restricts the child: Host in <paramref name="state"/>, Slot in Host's component.
    /// </param>
    public string? GetWhyCannotContain(ElementSave container, StateSave state, string? parentName, string childName, string childBaseType)
    {
        if (string.IsNullOrEmpty(parentName))
        {
            return null;
        }

        ElementSave? owner = container;
        StateSave? ownerState = state;
        string path = string.Empty;
        foreach (string name in parentName.Split('.'))
        {
            if (ownerState == null || owner?.GetInstance(name) is not { } parent)
            {
                return null;
            }
            path = path.Length == 0 ? name : $"{path}.{name}";

            string? containedType = ownerState.GetValueRecursive($"{name}.ContainedType") as string;
            if (!string.IsNullOrEmpty(containedType) && !IsOrInheritsFrom(childBaseType, containedType))
            {
                return $"The instance \"{path}\" has a type restriction of {containedType} so \"{childName}\" cannot be added as a child.";
            }

            owner = ObjectFinder.Self.GetElementSave(parent);
            ownerState = owner?.DefaultState;
        }
        return null;
    }

    private static bool IsOrInheritsFrom(string type, string baseType) =>
        type == baseType ||
        (ObjectFinder.Self.GetElementSave(baseType) is { } baseElement &&
            ObjectFinder.Self.GetElementsInheritingFrom(baseElement).Any(element => element.Name == type));
}
