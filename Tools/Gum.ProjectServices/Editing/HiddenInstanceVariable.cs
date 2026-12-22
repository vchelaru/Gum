using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The variables a component hides from its instances (<see cref="ElementSave.VariablesHiddenFromInstances"/>), which
/// the tool's Variables tab does not list on an instance and <c>gumcli edit</c> does not set there.
/// </summary>
internal static class HiddenInstanceVariable
{
    /// <summary>
    /// Why <paramref name="rootName"/> cannot be set on <paramref name="instance"/>, naming the Forms properties to set
    /// instead when a behavior computes the variable from them; null when the variable is not hidden.
    /// </summary>
    public static string? GetWhyCannotSet(InstanceSave instance, string rootName)
    {
        ElementSave? typeElement = ObjectFinder.Self.GetElementSave(instance);
        if (typeElement == null || !ObjectFinder.Self.IsVariableHiddenRecursively(typeElement, rootName))
        {
            return null;
        }

        List<string> properties = typeElement is ComponentSave component
            ? BehaviorToolOnlyReferencesApplier.GetFormsPropertiesDriving(component, rootName)
                .Where(name => !ObjectFinder.Self.IsVariableHiddenRecursively(component, name))
                .Select(name => $"\"{name}\"")
                .ToList()
            : new List<string>();
        string whatToDo = properties.Count switch
        {
            0 => "Add \"allowHidden\": true to the operation to set it anyway.",
            1 => $"Set {properties[0]} instead.",
            _ => $"Set {string.Join(", ", properties.Take(properties.Count - 1))} or {properties[^1]} instead.",
        };
        return $"\"{rootName}\" is hidden from instances of \"{typeElement.Name}\". {whatToDo}";
    }
}
