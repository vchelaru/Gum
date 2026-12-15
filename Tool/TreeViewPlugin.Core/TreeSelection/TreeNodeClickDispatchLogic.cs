namespace Gum.Controls;

/// <summary>
/// Which selection strategy a click on a tree node should use. Returned by
/// <see cref="TreeNodeClickDispatchLogic.GetReaction"/> for <see cref="GumTreeView"/> to act on.
/// </summary>
public enum TreeNodeClickReaction
{
    /// <summary>Toggle the clicked node's selected state, leaving other selected nodes alone.</summary>
    ToggleSelection,

    /// <summary>Select every node between the previously-selected node and the clicked node.</summary>
    RangeSelect,

    /// <summary>Clear the selection and select only the clicked node.</summary>
    SingleSelect,
}

/// <summary>
/// Decides which selection strategy applies to a clicked tree node. The decision depends only on its
/// arguments, not on any live control state, so it can be unit-tested without click plumbing. The
/// caller still owns performing the actual selection mutation.
/// </summary>
public class TreeNodeClickDispatchLogic
{
    /// <summary>
    /// Ctrl+Click (or no prior selection, or <see cref="MultiSelectBehavior.RegularClick"/>)
    /// toggles the clicked node;
    /// Shift+Click selects the range from the current selection; a plain click selects only the
    /// clicked node.
    /// </summary>
    public TreeNodeClickReaction GetReaction(
        bool hasExistingSelection,
        TreeModifierKeys effectiveModifiers,
        MultiSelectBehavior multiSelectBehavior)
    {
        if (!hasExistingSelection ||
            effectiveModifiers == TreeModifierKeys.Control ||
            multiSelectBehavior == MultiSelectBehavior.RegularClick)
        {
            return TreeNodeClickReaction.ToggleSelection;
        }

        if (effectiveModifiers == TreeModifierKeys.Shift)
        {
            return TreeNodeClickReaction.RangeSelect;
        }

        return TreeNodeClickReaction.SingleSelect;
    }
}
