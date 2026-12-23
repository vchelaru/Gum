using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Logic;

// Rename and delete impact types, shared by the tool and gumcli edit. The namespace stays Gum.Logic so
// tool-side consumers compile unchanged.

#region Enums

public enum NameChangeAction
{
    Move,
    Rename
}

public enum SideOfEquals
{
    Left,
    Right,
    Both
}

#endregion

#region VariableChange Class

public class VariableChange
{
    public required IStateContainer Container;
    /// <summary>The category holding <see cref="State"/>, or null for an uncategorized state.</summary>
    public StateSaveCategory? Category;
    // Always set by ReferenceFinder; a delete-impact test builds one without it.
    public StateSave State = null!;
    public required VariableSave Variable;
    public object? NewValue;

    /// <summary>
    /// True when <see cref="Variable"/> is an inheriting element's own value for the variable, such as
    /// FancyButton setting LabelText that its base Button exposes, rather than an instance's value.
    /// </summary>
    public bool IsInheritingElementValue;

    /// <summary>
    /// True when <see cref="Variable"/> is a value that can be removed and restored: one an instance sets,
    /// or one an inheriting element sets on itself. False when an inheriting element exposes a different
    /// variable of its own under the same name.
    /// </summary>
    public bool IsRemovableValue => IsInheritingElementValue || string.IsNullOrEmpty(Variable.ExposedAsName);
}

public class VariableReferenceChange
{
    public required ElementSave Container;
    public required VariableListSave VariableReferenceList;
    public int LineIndex;
    public SideOfEquals ChangedSide;
    /// <summary>
    /// Where the line names the renamed thing: the position of each name and the name as written, in order.
    /// </summary>
    public List<(int Start, string Text)> Names = new List<(int Start, string Text)>();

    /// <summary>A change to the line at <paramref name="lineIndex"/>, on the sides of its '=' that hold the names.</summary>
    public static VariableReferenceChange Create(ElementSave container, VariableListSave list, int lineIndex, IEnumerable<(int Start, string Text)> names)
    {
        List<(int Start, string Text)> ordered = names.OrderBy(item => item.Start).ToList();
        int equals = ((string)list.ValueAsIList[lineIndex]!).IndexOf('=');
        return new VariableReferenceChange
        {
            Container = container,
            VariableReferenceList = list,
            LineIndex = lineIndex,
            Names = ordered,
            ChangedSide = ordered[0].Start > equals ? SideOfEquals.Right
                : ordered[ordered.Count - 1].Start < equals ? SideOfEquals.Left
                : SideOfEquals.Both
        };
    }

    /// <summary>Adds a paragraph listing the changed lines to <paramref name="details"/>, or nothing when there are none.</summary>
    internal static string AppendLines(string details, IReadOnlyCollection<VariableReferenceChange> changes, string heading)
    {
        if (changes.Count == 0)
        {
            return details;
        }
        return (details.Length == 0 ? details : details + "\n\n") + heading + string.Concat(changes
            .Where(change => change.LineIndex < change.VariableReferenceList.ValueAsIList.Count)
            .Select(change => $"\n• {change.VariableReferenceList.ValueAsIList[change.LineIndex]} in {change.Container.Name}"));
    }
}

public class VariableChangeResponse
{
    public List<VariableChange> VariableChanges = new List<VariableChange>();
    public List<VariableReferenceChange> VariableReferenceChanges = new List<VariableReferenceChange>();

    public string GetChangesDetails()
    {
        var details = string.Empty;

        if (VariableChanges.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "This will also rename the following variables:";
            foreach (var change in VariableChanges)
            {
                var containerName = change.Container is ElementSave elementSave
                    ? elementSave.Name
                    : change.Container.ToString();
                details += $"\n• {change.Variable.Name} in {containerName}";
            }
        }

        return VariableReferenceChange.AppendLines(details, VariableReferenceChanges, "This will also modify the following variable references:");
    }
}

#endregion
