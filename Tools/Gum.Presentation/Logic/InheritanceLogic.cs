using Gum.Commands;
using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Undo;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Logic;

/// <summary>
/// The tool's reaction to instance and base type changes in elements others inherit from. The data change is
/// <see cref="IInheritanceSync"/>, which gumcli runs too; this adds the saving, pruning and refreshing.
/// </summary>
public class InheritanceLogic
{
    private readonly IFileCommands _fileCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IStandardElementsManagerGumTool _standardElementsManagerGumTool;
    private readonly IBaseTypeVariablePruner _baseTypeVariablePruner;
    private readonly IInheritanceSync _inheritanceSync;
    private readonly IUndoManager _undoManager;
    private readonly IInstanceRemovalLogic _instanceRemovalLogic;
    private readonly IInstanceOverrideRemover _instanceOverrideRemover;

    public InheritanceLogic(IFileCommands fileCommands, IGuiCommands guiCommands,
        IStandardElementsManagerGumTool standardElementsManagerGumTool,
        IBaseTypeVariablePruner baseTypeVariablePruner,
        IInheritanceSync inheritanceSync,
        IUndoManager undoManager,
        IInstanceRemovalLogic instanceRemovalLogic,
        IInstanceOverrideRemover instanceOverrideRemover)
    {
        _instanceRemovalLogic = instanceRemovalLogic;
        _instanceOverrideRemover = instanceOverrideRemover;
        _undoManager = undoManager;
        _fileCommands = fileCommands;
        _guiCommands = guiCommands;
        _standardElementsManagerGumTool = standardElementsManagerGumTool;
        _baseTypeVariablePruner = baseTypeVariablePruner;
        _inheritanceSync = inheritanceSync;
    }

    public void HandleInstanceAdded(ElementSave container, InstanceSave instance)
    {
        // Adding the instance again would not always find the same place in an element with its own order.
        _undoManager.IncludeInheritingElements(container);
        SaveAndRefresh(_inheritanceSync.AddInstance(container, instance));
    }

    public void HandleInstanceDeleted(ElementSave? container, InstanceSave instance)
    {
        if (container == null) return;

        SaveAndRefresh(_inheritanceSync.RemoveInstance(container, instance));
    }

    public void HandleInstanceRenamed(ElementSave? container, InstanceSave instance, string oldName)
    {
        if (container == null) return;

        IReadOnlyList<ElementSave> renamedIn = _inheritanceSync.RenameInstance(container, instance, oldName);
        SaveAndRefresh(renamedIn);

        // The plugins hear a rename once per state; only the first renames anything.
        if (renamedIn.Count > 0)
        {
            // Undoing the container's rename removes one instance and adds another, which would leave the values the
            // inheriting elements set on it under the undone name.
            string newName = instance.Name;
            _undoManager.RecordProjectChange(
                undo: () => RenameInInheritingElements(container, newName, oldName),
                redo: () => RenameInInheritingElements(container, oldName, newName));
        }
    }

    private void RenameInInheritingElements(ElementSave container, string from, string to) =>
        SaveAndRefresh(_inheritanceSync.RenameInstance(container, new InstanceSave { Name = to }, from));

    public void HandleInstanceReordered(InstanceSave instance) =>
        SaveAndRefresh(_inheritanceSync.ReorderInstance(instance));

    /// <summary>
    /// Reacts to the instance's base type having changed: removes the variables the new type cannot have from the
    /// container (see <see cref="IBaseTypeVariablePruner"/>; undo restores them), then follows the type in the
    /// elements inheriting from the container. The caller holds the undo lock of the edit.
    /// </summary>
    public void HandleInstanceVariableBaseTypeSet(ElementSave container, InstanceSave instance)
    {
        _undoManager.IncludeInheritingElements(container);
        _baseTypeVariablePruner.PruneInstance(container, instance);

        foreach (ElementSave inheritingElement in _inheritanceSync.SetInstanceBaseType(container, instance))
        {
            _fileCommands.TryAutoSaveElement(inheritingElement);
        }
    }

    /// <summary>
    /// Reacts to the element's base type having changed: removes the variables the new type cannot have (see
    /// <see cref="IBaseTypeVariablePruner"/>; undo restores them) and replaces the instances inherited from the old
    /// base, in the elements inheriting from it too, with what they stored for an instance they lose. The caller holds
    /// the undo lock of the edit.
    /// </summary>
    public void HandleElementBaseType(ElementSave asElementSave, string? oldBaseType)
    {
        List<InstanceSave> instancesBefore = asElementSave.Instances.ToList();
        _undoManager.IncludeInheritingElements(asElementSave);
        _baseTypeVariablePruner.PruneElement(asElementSave);

        IReadOnlyList<ElementSave> changed = _inheritanceSync.ReplaceInheritedInstancesWithInheritingElements(asElementSave);
        _instanceOverrideRemover.RecordRemoved(
            _instanceRemovalLogic.CleanUpAfterBaseTypeChange(asElementSave, instancesBefore, oldBaseType));
        SaveAndRefresh(changed);
        _standardElementsManagerGumTool.FixCustomTypeConverters(asElementSave);

        const bool fullRefresh = true;
        _guiCommands.RefreshElementTreeView(asElementSave);
        _guiCommands.RefreshVariables(fullRefresh);
        _guiCommands.RefreshStateTreeView();
    }

    private void SaveAndRefresh(IReadOnlyList<ElementSave> changedElements)
    {
        foreach (ElementSave element in changedElements)
        {
            _fileCommands.TryAutoSaveElement(element);
            _guiCommands.RefreshElementTreeView(element);
        }
    }
}
