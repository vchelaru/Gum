using Gum.DataTypes;
using Gum.DataTypes.Variables;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Which parents an instance's Parent can name, set directly or through an exposed name. An exposed Parent is looked up
/// inside the component that has the instance behind the name, so it is checked there.
/// </summary>
public class ParentRule
{
    private readonly ContainedTypeRule _containedTypeRule;
    private readonly InnerInstanceValueReader _innerValues;

    public ParentRule()
    {
        _containedTypeRule = new ContainedTypeRule();
        _innerValues = new InnerInstanceValueReader();
    }

    /// <summary>The variable behind <paramref name="name"/> when it is an exposed Parent; otherwise null.</summary>
    public VariableBehindName? FindExposed(string name, InstanceSave? instance)
    {
        VariableBehindName behind = new VariableBehindName(name, instance);
        return behind.IsExposed && behind.RootName == "Parent" ? behind : null;
    }

    /// <summary>
    /// The names from the instance behind the exposed Parent up to itself again when <paramref name="parentName"/> as its
    /// parent closes a loop; otherwise null. The component's other parents are read as <paramref name="editedInstance"/>
    /// shows them in <paramref name="state"/>, because it can set those too.
    /// </summary>
    public List<string>? GetLoop(VariableBehindName behind, InstanceSave editedInstance, StateSave state, string parentName)
    {
        string childName = behind.Instance!.Name;
        List<string> path = new List<string> { childName };
        string? current = GetFirstName(parentName);
        while (!string.IsNullOrEmpty(current))
        {
            path.Add(current);
            if (current == childName)
            {
                return path;
            }
            // A loop the child is not in is not this parent's.
            if (path.IndexOf(current) < path.Count - 1 || VariableBehindName.FindInstance(behind.Owner!, current) == null)
            {
                return null;
            }
            current = GetFirstName(_innerValues.GetValue(editedInstance.ParentContainer!, state,
                behind.GetOwnerPath(editedInstance).Append(current).ToList(), "Parent") as string);
        }
        return null;
    }

    /// <summary>
    /// Why the Parent that <paramref name="variableName"/> stands for on <paramref name="instance"/> cannot be
    /// <paramref name="parentName"/> because of a Contained Type; null when it can, or when the variable is no Parent.
    /// </summary>
    /// <param name="instance">The edited instance.</param>
    /// <param name="variableName">The variable's name without the instance.</param>
    /// <param name="state">The state of the instance's element that is edited.</param>
    /// <param name="parentName">The Parent value to check.</param>
    public string? GetWhyCannotContain(InstanceSave instance, string variableName, StateSave state, string? parentName)
    {
        VariableBehindName behind = new VariableBehindName(variableName, instance);
        return behind.RootName == "Parent"
            ? _containedTypeRule.GetWhyCannotContain(instance.ParentContainer!, state, parentName, behind.Instance!.Name,
                behind.Instance.BaseType, behind.GetOwnerPath(instance))
            : null;
    }

    // A slot path ("Tabs.ContentPanelInstance") is inside the instance it starts with.
    private static string? GetFirstName(string? parentName) => parentName?.Split('.')[0];
}
