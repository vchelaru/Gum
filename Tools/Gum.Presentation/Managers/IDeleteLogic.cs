using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using System.Collections.Generic;

namespace Gum.Managers;

public interface IDeleteLogic
{
    void HandleDeleteCommand();
    void RemoveElement(ElementSave element);
    void RemoveBehavior(BehaviorSave behavior);

    /// <summary>
    /// Makes the add of <paramref name="element"/> a project change of the current undo lock's step, called under that
    /// lock before the add changes anything. Undo deletes the element as a confirmed delete with the delete dialog's
    /// default options and puts back the previous selection; redo restores the same object, its files and selection.
    /// </summary>
    /// <param name="element">The screen or component being added, already named.</param>
    /// <param name="historyVerb">The History tab's verb: <c>Add</c>, <c>Duplicate</c> or <c>Paste</c>.</param>
    void RecordUndoableAdd(ElementSave element, string historyVerb);

    /// <summary>The behavior counterpart of <see cref="RecordUndoableAdd(ElementSave, string)"/>.</summary>
    void RecordUndoableAdd(BehaviorSave behavior);
    void RemoveStateCategory(StateSaveCategory category, IStateContainer stateCategoryListContainer);
    List<BehaviorSave> GetBehaviorsNeedingCategory(StateSaveCategory category, ComponentSave? componentSave);
    void Remove(StateSave stateSave);
    void RemoveInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom);

    /// <summary>
    /// As <see cref="RemoveInstance"/>, but what the inheriting elements store for the instance and put in it stays:
    /// for an instance that Cut may paste back.
    /// </summary>
    void RemoveInstanceKeepingInheritingValues(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom);

    /// <summary>
    /// As <see cref="RemoveInstanceKeepingInheritingValues"/>, but the values other elements store on the instance
    /// through their own instances stay too: for an instance the caller replaces with another of the same name.
    /// </summary>
    void RemoveReplacedInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom);
    void RemoveReferencesToInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom);
    void RemoveInstances(List<InstanceSave> instances, ElementSave elementToRemoveFrom);
    void RemoveState(StateSave stateSave, IStateContainer elementToRemoveFrom);
    void DeleteFolders(List<ITreeNode> folderNodes);
}
