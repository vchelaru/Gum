using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using System.Collections.Generic;

namespace Gum.Logic;

public interface IReorderLogic
{
    void MoveSelectedInstanceForward();
    void MoveSelectedInstanceBackward();
    void MoveSelectedInstanceToFront();
    void MoveSelectedInstanceToBack();
    void MoveSelectedInstanceInFrontOf(InstanceSave whatToMoveInFrontOf);

    /// <summary>
    /// Moves the instance within its element, which need not be the selected one, or within the selected behavior's
    /// required instances, and saves, as one undo step. Every reorder command goes through this.
    /// </summary>
    /// <param name="instance">The instance to move.</param>
    /// <param name="placement">Where it goes.</param>
    /// <param name="anchor">The other instance <paramref name="placement"/> refers to, if it refers to one.</param>
    /// <returns>False when the move was refused because the canvas could not follow it; Output says why.</returns>
    bool MoveInstance(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor);

    /// <summary>
    /// Refreshes, saves and notifies plugins after a newly added instance was put in its place.
    /// </summary>
    void RefreshInResponseToReorder(InstanceSave instance);

    /// <summary>
    /// Notifies plugins that an existing instance moved within its container, and tells the user in the Output tab
    /// about each derived element whose own order the move changed. The caller holds the undo lock of the move, which
    /// the derived elements' changes join.
    /// </summary>
    /// <param name="instance">The instance, already moved.</param>
    /// <param name="orderBefore">The container's instances from just before the move.</param>
    void NotifyInstanceReordered(InstanceSave instance, IReadOnlyList<InstanceSave> orderBefore);
}
