using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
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
    /// The declaration of the list the row of <paramref name="instance"/> reads in <paramref name="state"/> when the
    /// instance's type (or a base of it) declares it, so the row's lines resolve in that type's scope; otherwise null.
    /// </summary>
    public static ReferenceListDeclaration? FindInInstanceType(InstanceSave? instance, ElementSave owner, StateSave state, IObjectFinder objectFinder)
    {
        if (instance == null)
        {
            return null;
        }
        VariableListSave? list = state.GetVariableListRecursive(instance.Name + ".VariableReferences");
        ReferenceListDeclaration? found = Find(list, instance, owner, objectFinder);
        return found?.IsInstanceType == true ? found : null;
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
