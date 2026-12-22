using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;

namespace Gum.ProjectServices;

/// <summary>
/// Whether a component has a variable one of its behaviors requires. The Errors tab, <c>gumcli check</c> and the Variables
/// tab all ask this, so they agree.
/// </summary>
public static class BehaviorVariableRequirement
{
    /// <summary>
    /// Looks <paramref name="required"/> up by name or exposed name in the component's default state and its base elements.
    /// <paramref name="found"/> is the variable with that name, also when it has the wrong type.
    /// </summary>
    public static bool IsMet(ComponentSave component, VariableSave required, out VariableSave? found)
    {
        found = component.GetDefaultStateOrThrow().GetVariableRecursive(required.Name);
        return found != null && UnitVariableTypes.MeetsRequirement(required.Type, found.Type);
    }
}
