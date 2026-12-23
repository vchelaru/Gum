using Gum.DataTypes;
using Gum.DataTypes.Variables;
using System.Collections.Generic;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Which parents an instance's exposed Parent can name. The name is looked up inside the component that has the instance
/// behind the exposed name, so the checks of an ordinary Parent run there.
/// </summary>
public class ExposedParentRule
{
    private readonly ContainedTypeRule _containedTypeRule;

    public ExposedParentRule()
    {
        _containedTypeRule = new ContainedTypeRule();
    }

    /// <summary>The variable behind <paramref name="name"/> when it is an exposed Parent; otherwise null.</summary>
    public VariableBehindName? Find(string name, InstanceSave? instance)
    {
        VariableBehindName behind = new VariableBehindName(name, instance);
        return behind.IsExposed && behind.RootName == "Parent" ? behind : null;
    }

    /// <summary>
    /// The names from the instance behind the exposed Parent up to itself again when <paramref name="parentName"/> as its
    /// parent closes a loop; otherwise null. The component's other parents are read in <paramref name="state"/>, because
    /// <paramref name="editedInstance"/> can set those too.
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
            if (path.IndexOf(current) < path.Count - 1 || VariableBehindName.FindInstance(behind.Owner!, current) is not { } instance)
            {
                return null;
            }
            current = GetFirstName(state.GetValueRecursive($"{editedInstance.Name}.{behind.GetReadableName("Parent", instance)}") as string);
        }
        return null;
    }

    /// <inheritdoc cref="ContainedTypeRule.GetWhyCannotContain"/>
    public string? GetWhyCannotContain(VariableBehindName behind, string? parentName) =>
        _containedTypeRule.GetWhyCannotContain(behind.Owner!, behind.Owner!.GetDefaultStateOrThrow(), parentName,
            behind.Instance!.Name, behind.Instance.BaseType);

    // A slot path ("Tabs.ContentPanelInstance") is inside the instance it starts with.
    private static string? GetFirstName(string? parentName) => parentName?.Split('.')[0];
}
