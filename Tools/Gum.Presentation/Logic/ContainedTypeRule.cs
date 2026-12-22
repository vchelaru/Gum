using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Linq;

namespace Gum.Logic;

/// <summary>Which instances a container's Contained Type variable lets in.</summary>
public class ContainedTypeRule
{
    /// <summary>
    /// Why an instance of <paramref name="childBaseType"/> cannot have <paramref name="parentName"/> as its
    /// parent, or null when it can. A child fits when it is of the contained type or inherits from it.
    /// </summary>
    /// <param name="state">The state of <paramref name="container"/> to read Contained Type in.</param>
    /// <param name="parentName">The child's Parent value; null for the element's root, which takes anything.</param>
    public string? GetWhyCannotContain(ElementSave container, StateSave state, string? parentName, string childName, string childBaseType)
    {
        if (string.IsNullOrEmpty(parentName) || container.GetInstance(parentName) is not { } parent)
        {
            return null;
        }

        string? containedType = state.GetValueRecursive($"{parent.Name}.ContainedType") as string;
        if (string.IsNullOrEmpty(containedType) || containedType == childBaseType)
        {
            return null;
        }

        bool inherits = ObjectFinder.Self.GetElementSave(containedType) is { } containedElement &&
            ObjectFinder.Self.GetElementsInheritingFrom(containedElement).Any(element => element.Name == childBaseType);
        return inherits
            ? null
            : $"The instance \"{parent.Name}\" has a type restriction of {containedType} so \"{childName}\" cannot be added as a child.";
    }
}
