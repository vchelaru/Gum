using Gum.DataTypes;
using Gum.DataTypes.Variables;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The reference lines an instance or element has itself in one state. An edit reads and writes only these; lines it
/// inherits (from Default, a base, or the instance's type) stay where they are written.
/// </summary>
public static class OwnReferenceLines
{
    /// <summary>The name a state stores the lines of <paramref name="instance"/> under, or the element's own when null.</summary>
    public static string GetListName(InstanceSave? instance) =>
        instance == null ? "VariableReferences" : instance.Name + ".VariableReferences";

    /// <summary>A copy of the lines <paramref name="state"/> stores for <paramref name="instance"/>; empty when it has none.</summary>
    public static List<string> Get(StateSave? state, InstanceSave? instance) =>
        state?.GetVariableListSave(GetListName(instance))?.ValueAsIList?.OfType<string>().ToList() ?? new List<string>();
}
