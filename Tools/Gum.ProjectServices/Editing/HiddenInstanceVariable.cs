using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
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
                .ToList()
            : new List<string>();
        return $"\"{rootName}\" is hidden from instances of \"{typeElement.Name}\". {DescribeWhatToDo(properties)}"
            + DescribePicture(typeElement, rootName, $"{instance.Name}.{rootName}");
    }

    /// <summary>
    /// Why a value set on <paramref name="variableName"/> in <paramref name="element"/>'s default state does not stay:
    /// a behavior of the element, or of the <paramref name="instance"/> the variable belongs to, computes it. Null when
    /// no behavior does. <paramref name="requestedName"/> is the name the user gave.
    /// </summary>
    public static string? GetWhyComputed(ElementSave element, InstanceSave? instance, string variableName, string requestedName)
    {
        List<string>? properties = null;
        if (element is ComponentSave component && ObjectFinder.Self.IsVariableDrivenByToolOnlyReference(component, variableName))
        {
            properties = BehaviorToolOnlyReferencesApplier.GetFormsPropertiesDriving(component, variableName).ToList();
        }
        else if (instance != null && ObjectFinder.Self.GetElementSave(instance) is ComponentSave instanceType
            && ObjectFinder.Self.IsVariableDrivenByToolOnlyReference(instanceType, VariableSave.GetRootName(variableName)))
        {
            properties = BehaviorToolOnlyReferencesApplier.GetFormsPropertiesDriving(instanceType, VariableSave.GetRootName(variableName))
                .Select(name => $"{instance.Name}.{name}").ToList();
        }
        if (properties == null)
        {
            return null;
        }
        ElementSave? typeElement = instance == null ? element : ObjectFinder.Self.GetElementSave(instance);
        return $"A behavior computes \"{requestedName}\" on \"{element.Name}\", so the value would not be kept. {DescribeWhatToDo(properties)}"
            + (typeElement == null ? "" : DescribePicture(typeElement, VariableSave.GetRootName(variableName), requestedName));
    }

    // A control's properties cannot give every state, such as the look of a selected row.
    private static string DescribePicture(ElementSave typeElement, string rootName, string name) =>
        new VariableSave { Name = rootName }.IsState(typeElement, out _, out StateSaveCategory? category) && category != null
            ? $" For a picture of a state, use gumcli screenshot --set {name}=<state>."
            : "";

    private static string DescribeWhatToDo(IReadOnlyList<string> properties)
    {
        List<string> quoted = properties.Select(name => $"\"{name}\"").ToList();
        return quoted.Count switch
        {
            0 => "Add \"allowHidden\": true to the operation to set it anyway.",
            1 => $"Set {quoted[0]} instead.",
            _ => $"Set {string.Join(", ", quoted.Take(quoted.Count - 1))} or {quoted[^1]} instead.",
        };
    }
}
