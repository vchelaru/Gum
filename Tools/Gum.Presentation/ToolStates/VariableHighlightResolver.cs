using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ToolStates;

/// <summary>
/// Turns a Variables tab row (its element, instance and variable name) into the object and variable
/// the canvas shows, following exposed variables down to the inner instance that owns them.
/// </summary>
public class VariableHighlightResolver
{
    /// <summary>The highlighted variable, or null for a row with no element or instance (a behavior's).</summary>
    public HighlightedVariable? Resolve(ElementSave? element, InstanceSave? instance, string rootVariableName)
    {
        if (instance != null)
        {
            ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
            return (instanceType == null ? null : ResolveExposed(instanceType, rootVariableName))
                ?? new HighlightedVariable(instance, rootVariableName);
        }
        if (element != null)
        {
            return ResolveExposed(element, rootVariableName) ?? new HighlightedVariable(element, rootVariableName);
        }
        return null;
    }

    // The inner instance's variable that element exposes as exposedName, or null when it exposes none.
    private HighlightedVariable? ResolveExposed(ElementSave element, string exposedName)
    {
        foreach (ElementSave definingElement in new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element)))
        {
            VariableSave? exposed = definingElement.DefaultState?.Variables
                .FirstOrDefault(variable => variable.ExposedAsName == exposedName);
            if (exposed == null)
            {
                continue;
            }
            // An inheriting element has its own copy of each base instance, which its canvas objects use.
            InstanceSave? inner = element.GetInstance(exposed.SourceObject) ?? definingElement.GetInstance(exposed.SourceObject);
            return inner == null ? null : Resolve(null, inner, exposed.GetRootName());
        }
        return null;
    }
}
