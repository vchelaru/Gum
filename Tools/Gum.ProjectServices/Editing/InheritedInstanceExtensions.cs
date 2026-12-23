using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;
using ToolsUtilities;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Whose instance a name means in an element that inherits from another, and which names an element's inheriting
/// elements leave free for its instances.
/// </summary>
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

    /// <summary>
    /// Why an instance named <paramref name="instanceName"/> cannot come into <paramref name="element"/>: an element
    /// inheriting from it, at any depth, has its own instance of that name. Null when none does. An inherited copy is
    /// not in the way, and neither is <paramref name="instanceToIgnore"/>.
    /// </summary>
    public static string? GetWhyUsedByInheritingElement(this ElementSave element, string instanceName, InstanceSave? instanceToIgnore = null) =>
        GetWhyUsedByOwnInstance(ObjectFinder.Self.GetElementsInheritingFrom(element), instanceName, instanceToIgnore);

    /// <summary>
    /// Why <paramref name="element"/> cannot inherit the instances of <paramref name="newBase"/>: it, or an element
    /// inheriting from it, has its own instance with the name of one of them. Null when none does.
    /// </summary>
    public static string? GetWhyCannotInheritInstances(this ElementSave element, ElementSave newBase)
    {
        List<ElementSave> elements = ObjectFinder.Self.GetElementsInheritingFrom(element).Prepend(element).ToList();
        return newBase.Instances
            .Select(instance => GetWhyUsedByOwnInstance(elements, instance.Name, instanceToIgnore: null))
            .FirstOrDefault(whyNot => whyNot != null);
    }

    /// <summary>
    /// <paramref name="name"/>, with a number at its end when an instance of <paramref name="element"/> or an own
    /// instance of an element inheriting from it already has it.
    /// </summary>
    public static string GetUniqueInstanceName(this ElementSave element, string name)
    {
        while (FindNamed(element.Instances, name) != null || element.GetWhyUsedByInheritingElement(name) != null)
        {
            name = StringFunctions.IncrementNumberAtEnd(name);
        }
        return name;
    }

    /// <summary>The message for a name that an instance of <paramref name="element"/> has.</summary>
    internal static string GetNameTakenMessage(ElementSave element, InstanceSave instance) =>
        $"\"{element.Name}\" already has an instance named \"{instance.Name}\"";

    /// <summary>The instance whose name is the same as <paramref name="name"/> to the name checks, or null.</summary>
    internal static InstanceSave? FindNamed(IEnumerable<InstanceSave> instances, string name)
    {
        NameRules rules = new NameRules();
        string standardizedName = rules.Standardize(name);
        return instances.FirstOrDefault(item => rules.Standardize(item.Name) == standardizedName);
    }

    private static string? GetWhyUsedByOwnInstance(IEnumerable<ElementSave> elements, string instanceName, InstanceSave? instanceToIgnore)
    {
        foreach (ElementSave element in elements)
        {
            if (FindNamed(element.Instances.Where(item => !item.DefinedByBase && item != instanceToIgnore), instanceName) is { } instance)
            {
                return GetNameTakenMessage(element, instance);
            }
        }
        return null;
    }
}
