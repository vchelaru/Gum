using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The state that holds the reference list a row reads. A row on an instance can read a list of the element it is shown
/// on (or a base of it), or the element-level list of the instance's own type (or a base of that type, #9073); the
/// second is evaluated in that type's scope.
/// </summary>
/// <param name="Element">The element whose state holds the list.</param>
/// <param name="State">The state holding the list.</param>
/// <param name="IsInstanceType">True when <see cref="Element"/> is the instance's type or a base of it.</param>
public record ReferenceListDeclaration(ElementSave Element, StateSave State, bool IsInstanceType)
{
    /// <summary>
    /// Finds the state holding <paramref name="list"/>: first in <paramref name="owner"/> and its bases, then in the
    /// type of <paramref name="instance"/> and its bases. Null when <paramref name="list"/> is null or no state holds it.
    /// </summary>
    public static ReferenceListDeclaration? Find(VariableListSave? list, InstanceSave? instance, ElementSave owner, IObjectFinder objectFinder)
    {
        if (list == null)
        {
            return null;
        }

        ReferenceListDeclaration? found = FindIn(list, owner, objectFinder, isInstanceType: false);
        if (found == null && instance != null && objectFinder.GetElementSave(instance) is ElementSave instanceType)
        {
            found = FindIn(list, instanceType, objectFinder, isInstanceType: true);
        }
        return found;
    }

    /// <summary>
    /// The declaration in the instance's type (or a base of it) of the line that sets <paramref name="variableName"/> on
    /// <paramref name="instance"/>'s row in <paramref name="state"/>, so the line resolves in that type's scope; otherwise null.
    /// The type's own list applies inside the instance even when the shown element has an instance list too
    /// (lists of different elements merge), so a variable that list does not set falls through to the type's.
    /// </summary>
    public static ReferenceListDeclaration? FindInInstanceType(InstanceSave? instance, ElementSave owner, StateSave state,
        string variableName, IObjectFinder objectFinder)
    {
        if (instance == null)
        {
            return null;
        }
        ElementSave? instanceType = objectFinder.GetElementSave(instance);
        VariableListSave? list = state.GetVariableListRecursive(instance.Name + ".VariableReferences");
        if (instanceType == null || (list != null && Assigns(list, variableName, instanceType)))
        {
            ReferenceListDeclaration? found = Find(list, instance, owner, objectFinder);
            return found?.IsInstanceType == true ? found : null;
        }
        VariableListSave? typeList = GetInstanceTypeList(instanceType);
        return typeList != null && Assigns(typeList, variableName, instanceType)
            ? FindIn(typeList, instanceType, objectFinder, isInstanceType: true)
            : null;
    }

    /// <summary>The element-level reference list of <paramref name="instanceType"/>'s default state or the nearest base's.</summary>
    public static VariableListSave? GetInstanceTypeList(ElementSave instanceType) =>
        instanceType.DefaultState?.GetVariableListRecursive("VariableReferences");

    private static bool Assigns(VariableListSave list, string variableName, ElementSave lineOwner)
    {
        if (list.ValueAsIList is not IList lines)
        {
            return false;
        }
        foreach (string line in lines.OfType<string>())
        {
            if (line.TrimStart().StartsWith("//"))
            {
                continue;
            }
            foreach (string expanded in ElementSaveExtensions.ExpandCompositeReferenceLine(line, lineOwner, lines))
            {
                int equalsIndex = expanded.IndexOf('=');
                if (equalsIndex > 0 && expanded.Substring(0, equalsIndex).Trim() == variableName)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static ReferenceListDeclaration? FindIn(VariableListSave list, ElementSave element, IObjectFinder objectFinder, bool isInstanceType)
    {
        foreach (ElementSave candidate in new List<ElementSave> { element }.Concat(objectFinder.GetBaseElements(element)))
        {
            StateSave? declaring = candidate.AllStates.FirstOrDefault(state => state.VariableLists.Contains(list));
            if (declaring != null)
            {
                return new ReferenceListDeclaration(candidate, declaring, isInstanceType);
            }
        }
        return null;
    }
}
