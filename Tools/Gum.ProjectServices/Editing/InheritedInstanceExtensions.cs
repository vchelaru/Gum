using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>Whose instance a name means in an element that inherits from another.</summary>
public static class InheritedInstanceExtensions
{
    /// <summary>
    /// Whether <paramref name="instanceName"/> in <paramref name="element"/>, which inherits from
    /// <paramref name="container"/>, is the container's instance. It is not when the element, or one between the two,
    /// has its own instance of that name.
    /// </summary>
    public static bool InheritsInstance(this ElementSave element, ElementSave container, string instanceName)
    {
        for (ElementSave? current = element; current != null && current != container; current = ObjectFinder.Self.GetBaseElement(current))
        {
            if (current.GetInstance(instanceName) is { DefinedByBase: false })
            {
                return false;
            }
        }
        return true;
    }
}
