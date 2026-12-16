using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.TreeView;
using System.Collections.Generic;

namespace Gum.Managers;

public interface IDragDropManager
{
    IEnumerable<string> ValidTextureExtensions { get; }

    /// <summary>
    /// Valid font file extensions for drag-and-drop operations (e.g., "ttf", "otf", "ttc", "woff"), without the dot.
    /// </summary>
    IEnumerable<string> ValidFontExtensions { get; }

    /// <summary>
    /// Returns a human-readable reason why dragging a texture/font file onto the
    /// wireframe is currently blocked by the editor selection, or null when a file
    /// drop is allowed. Used both to gate the drop and to surface diagnostics in the
    /// output window when a drop silently does nothing. Considers only the selection
    /// state, not whether the drag payload actually contains files.
    /// </summary>
    string? GetFileDropBlockedReason();

    bool IsValidExtensionForFileDrop(string file);
    /// <summary>
    /// Files dropped from the file manager onto <paramref name="targetTreeNode"/>, the row under
    /// the drop (null when none): a screen file dropped on Screens is imported.
    /// </summary>
    void OnFilesDroppedInTreeView(string[] files, ITreeNode? targetTreeNode);

    /// <summary>
    /// Creates an instance of <paramref name="draggedObject"/> (an <see cref="ElementSave"/>) on
    /// the currently-shown element. <paramref name="instanceUnderCursor"/> is whatever instance the
    /// drop point hit-tested onto (if any) — when it's also the current selection, the new instance
    /// is attached as that instance's child instead of the element's top level (#4834).
    /// </summary>
    void OnNodeObjectDroppedInWireframe(object draggedObject, InstanceSave? instanceUnderCursor = null);

    /// <summary>
    /// Handle a drag-drop reorder. <paramref name="dropTarget"/> describes the
    /// destination element and flat-list position; it is null for folder or
    /// behavior drops where flat-list semantics do not apply.
    /// </summary>
    void OnNodeSortingDropped(IEnumerable<ITreeNode> draggedNodes, ITreeNode targetNode, DropTarget? dropTarget);

    /// <summary>
    /// Decides whether a drag entering the wireframe should be accepted, given a
    /// framework-neutral description of the drag payload. The WinForms drag-enter
    /// glue in the view inspects the payload (file drop / node payload), calls this,
    /// then applies the decision (sets the Copy effect, surfaces the blocked reason).
    /// </summary>
    /// <param name="hasFileDrop">True when the payload contains dropped files.</param>
    /// <param name="hasNodes">True when the payload contains tree-node data.</param>
    DragAcceptDecision DecideWireframeDragEffect(bool hasFileDrop, bool hasNodes);

    /// <summary>
    /// Converts a world-space drop point into <paramref name="instance"/>'s X/Y, relative to
    /// <paramref name="parentInstance"/>'s bounds when it's being attached as that instance's child
    /// (#4834), or to the top-level element/component root otherwise. Written to the default state of
    /// the instance's element, whatever state is selected.
    /// </summary>
    void SetInstanceToPosition(float worldX, float worldY, InstanceSave instance, InstanceSave? parentInstance = null);
    /// <inheritdoc cref="OnNodeSortingDropped"/>
    bool ValidateNodeSorting(IEnumerable<ITreeNode> draggedNodes, ITreeNode targetNode, DropTarget? dropTarget);
}
