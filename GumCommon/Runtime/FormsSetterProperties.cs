using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices;

/// <summary>
/// The Forms properties whose setter applies a category state that the control applies at no other time, such as a
/// ScrollBar's Orientation. Which ones they are comes from the behavior line that picks the state
/// (<c>OrientationCategoryState = Orientation == ...</c>).
/// </summary>
internal static class FormsSetterProperties
{
    /// <summary>
    /// The categories only a property setter applies. A control applies every other one after the values of the element
    /// around it.
    /// </summary>
    public static readonly HashSet<string> Categories = new HashSet<string> { "LineModeCategory", "OrientationCategory" };

    private const int MaxDepth = 32;
    private const string StateSuffix = "State";

    /// <summary>
    /// The state variable (<c>OrientationCategoryState</c>) that the setter behind <paramref name="name"/> writes, or null
    /// when <paramref name="name"/> is no such property. <paramref name="name"/> is a variable of
    /// <paramref name="element"/>, or one it exposes. Allocates nothing for any other variable.
    /// </summary>
    public static string? FindStateVariable(ElementSave element, string name)
    {
        (ElementSave? current, name) = GetVariableBehindExposed(element, name);
        if (ObjectFinder.Self.GumProjectSave == null)
        {
            return null;
        }
        for (int depth = 0; current != null && depth < MaxDepth; depth++)
        {
            List<ElementBehaviorReference> references = current.Behaviors;
            for (int i = 0; i < references.Count; i++)
            {
                List<string>? lines = ObjectFinder.Self.GetBehavior(references[i])?.ToolOnlyVariableReferences;
                for (int j = 0; j < lines?.Count; j++)
                {
                    if (FindStateVariableInLine(lines[j], name) is { } stateVariable)
                    {
                        return stateVariable;
                    }
                }
            }
            current = ObjectFinder.Self.GetBaseElement(current);
        }
        return null;
    }

    /// <summary>
    /// The element and variable that <paramref name="name"/> sets on <paramref name="element"/>, with every exposed name
    /// followed to the variable behind it. The element is null when an instance on the way has no type.
    /// </summary>
    public static (ElementSave? Element, string Name) GetVariableBehindExposed(ElementSave element, string name)
    {
        for (int depth = 0; depth < MaxDepth; depth++)
        {
            VariableSave? exposed = ElementSaveExtensionMethods.FindExposedVariable(element, name, out _);
            if (exposed == null || string.IsNullOrEmpty(exposed.SourceObject))
            {
                break;
            }
            InstanceSave? instance = element.GetInstance(exposed.SourceObject);
            ElementSave? type = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
            name = exposed.GetRootName();
            if (type == null)
            {
                return (null, name);
            }
            element = type;
        }
        return (element, name);
    }

    private static string? FindStateVariableInLine(string line, string property)
    {
        int equals = line.IndexOf('=');
        if (equals < 0 || !ReadsIdentifier(line, equals + 1, property))
        {
            return null;
        }
        string left = line.Substring(0, equals).Trim();
        return left.EndsWith(StateSuffix, StringComparison.Ordinal) && Categories.Contains(left.Substring(0, left.Length - StateSuffix.Length))
            ? left
            : null;
    }

    // Whether the name stands in the line as a whole word, outside quotes.
    private static bool ReadsIdentifier(string line, int start, string name)
    {
        bool isQuoted = false;
        for (int i = start; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (!isQuoted && !IsNameCharacter(line, i - 1) && !IsNameCharacter(line, i + name.Length) &&
                string.CompareOrdinal(line, i, name, 0, name.Length) == 0)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsNameCharacter(string line, int index) =>
        index >= 0 && index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_' || line[index] == '.');
}
