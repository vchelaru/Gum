using Gum.DataTypes;
using Gum.DataTypes.Variables;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds the reference lines that depend on a paste, which the tool and <c>gumcli edit</c> apply again because a pasted line
/// carries the value it had where it was copied.
/// </summary>
public class PastedReferenceFinder
{
    /// <summary>
    /// The lines of <paramref name="state"/> to apply again, as edits to react to: those of the pasted instances and those
    /// that read one.
    /// </summary>
    /// <param name="element">The element pasted into, or the pasted element itself.</param>
    /// <param name="state">The state to look in.</param>
    /// <param name="pastedInstances">The pasted instances; null when the whole state was pasted.</param>
    public List<EditedMember> Find(ElementSave element, StateSave state, IReadOnlyCollection<InstanceSave>? pastedInstances)
    {
        VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, state);
        return graph.OrderedRows.Concat(graph.CyclicRows)
            .Where(row => pastedInstances == null || pastedInstances.Any(pasted => row.SourceObject == pasted.Name ||
                row.Reads.Any(read => read.StartsWith(pasted.Name + ".", StringComparison.Ordinal))))
            .Select(row => row.SourceObject).Distinct()
            .Select(owner => new EditedMember(
                string.IsNullOrEmpty(owner) ? null : element.GetInstance(owner),
                "VariableReferences",
                string.IsNullOrEmpty(owner) ? "VariableReferences" : owner + ".VariableReferences",
                // A pasted instance had no rows here before.
                OldReferenceRows: pastedInstances?.Any(pasted => pasted.Name == owner) == true ? Array.Empty<string>() : null))
            .ToList();
    }
}
