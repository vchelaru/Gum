using System.Collections.Generic;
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
    /// For a right side that reaches the instance through other instances (Outer1.Inner.Pic.X), the position of the
    /// instance's name among the dotted segments of the right side; null for other matches.
    /// </summary>
    public int? RightSegmentIndex;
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

        if (VariableReferenceChanges.Count > 0)
        {
            if (!string.IsNullOrEmpty(details)) details += "\n\n";
            details += "This will also modify the following variable references:";
            foreach (var change in VariableReferenceChanges)
            {
                try
                {
                    var line = change.VariableReferenceList.ValueAsIList[change.LineIndex];
                    details += $"\n• {line} in {change.Container.Name}";
                }
                catch { }
            }
        }

        return details;
    }
}

#endregion
