using System;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>A value that follows from an edit, such as the texture coordinates of a Custom texture address.</summary>
/// <param name="Name">The variable's name without the instance.</param>
/// <param name="Value">The value to store.</param>
/// <param name="Type">The variable's type.</param>
public sealed record FollowingValue(string Name, object Value, string Type)
{
    /// <summary>
    /// Stores the value in the state the edit was made in, then calls <paramref name="propagate"/> with the stored name
    /// to give the other states of its category one. A locked variable keeps its value.
    /// </summary>
    /// <returns>Whether the value was stored.</returns>
    public bool Store(ElementSave element, InstanceSave? instance, StateSave state, Action<string> propagate)
    {
        if (new VariableLocks(element, instance, state).IsLocked(Name))
        {
            return false;
        }
        string qualifiedName = instance == null ? Name : instance.Name + "." + Name;
        state.SetValue(qualifiedName, Value, instance, Type);
        propagate(qualifiedName);
        return true;
    }
}
