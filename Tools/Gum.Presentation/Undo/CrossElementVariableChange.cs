using Gum.DataTypes;
using Gum.DataTypes.Variables;
using System.Linq;

namespace Gum.Undo;

/// <summary>
/// One variable change made on an element other than the one that owns the undo entry it's attached
/// to - for example, deleting a state removes MyButton.VisibilityState wherever another element set
/// it, and renaming the state rewrites that value. A change holds either a variable
/// (<see cref="Before"/>/<see cref="After"/>) or a variable list such as VariableReferences
/// (<see cref="BeforeList"/>/<see cref="AfterList"/>). Captured when the change is made so the owning
/// element's undo entry can reverse it on undo and re-apply it on redo, without the other element
/// needing its own undo entry. See ADR 0016.
/// </summary>
public class CrossElementVariableChange
{
    public ElementSave Container { get; set; } = null!;

    /// <summary>
    /// The instance the variable assigns, or null for a variable the container sets on itself (an
    /// element deriving from the one whose state changed).
    /// </summary>
    public InstanceSave? Instance { get; set; }

    /// <summary>
    /// The state the variable lives in - not necessarily <see cref="Container"/>'s default state, since
    /// a variable can be assigned inside any category state.
    /// </summary>
    public StateSave State { get; set; } = null!;

    /// <summary>
    /// The category <see cref="State"/> belonged to when captured, or null for an uncategorized state.
    /// Used to find the state by name if the container's own undo has since replaced it with a clone.
    /// </summary>
    public string? CategoryName { get; set; }

    /// <summary>
    /// A copy of the variable before the change, or null when the change added it.
    /// </summary>
    public VariableSave? Before { get; set; }

    /// <summary>
    /// A copy of the variable after the change, or null when the change removed it.
    /// </summary>
    public VariableSave? After { get; set; }

    /// <summary>
    /// A copy of the variable list before the change, for a list modification such as rewriting
    /// VariableReferences lines. Null for a variable change.
    /// </summary>
    public VariableListSave? BeforeList { get; set; }

    /// <summary>
    /// A copy of the variable list after the change, or null when the change removed it. Null for a
    /// variable change.
    /// </summary>
    public VariableListSave? AfterList { get; set; }

    /// <summary>
    /// The unqualified name of the changed variable or list, used to notify plugins on replay.
    /// </summary>
    public string RootName => (BeforeList ?? AfterList)?.GetRootName() ?? (After ?? Before)!.GetRootName();

    /// <summary>
    /// Whether the change did anything: its before and after copies differ. Queued changes that all did nothing make no
    /// undo step of their own, so a cancelled or no-op action leaves no empty step.
    /// </summary>
    public bool ChangesAnything => BeforeList != null || AfterList != null
        ? !ToolsUtilities.FileManager.AreSaveObjectsEqual(BeforeList, AfterList)
        : !ToolsUtilities.FileManager.AreSaveObjectsEqual(Before, After);

    /// <summary>
    /// Copies <paramref name="variable"/> as <see cref="Before"/>. Call before the change; a removal
    /// needs nothing more, a modification calls <see cref="CaptureAfter"/> once it is done.
    /// </summary>
    public static CrossElementVariableChange CaptureBefore(ElementSave container, StateSave state, VariableSave variable)
    {
        return new CrossElementVariableChange
        {
            Container = container,
            Instance = string.IsNullOrEmpty(variable.SourceObject) ? null : container.GetInstance(variable.SourceObject),
            State = state,
            CategoryName = container.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name,
            Before = variable.Clone(),
        };
    }

    /// <summary>
    /// Records the modified variable as <see cref="After"/>.
    /// </summary>
    public void CaptureAfter(VariableSave variable)
    {
        After = variable.Clone();
    }

    /// <summary>
    /// Copies <paramref name="list"/> as <see cref="BeforeList"/>. Call before the change; a removal
    /// needs nothing more, a modification calls <see cref="CaptureAfter(VariableListSave)"/> once it is done.
    /// </summary>
    public static CrossElementVariableChange CaptureBefore(ElementSave container, StateSave state, VariableListSave list)
    {
        return new CrossElementVariableChange
        {
            Container = container,
            Instance = string.IsNullOrEmpty(list.SourceObject) ? null : container.GetInstance(list.SourceObject),
            State = state,
            CategoryName = container.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name,
            BeforeList = list.Clone(),
        };
    }

    /// <summary>
    /// Records the modified list as <see cref="AfterList"/>.
    /// </summary>
    public void CaptureAfter(VariableListSave list)
    {
        AfterList = list.Clone();
    }
}
