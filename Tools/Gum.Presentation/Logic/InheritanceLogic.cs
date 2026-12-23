using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Undo;
using System;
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

    // The rename the undo or redo in progress repeats, until the container's instance events arrive.
    private (string From, string To)? _replayedRename;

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

    // Undo and redo raise the container's instance events too, but restore the inheriting elements the step holds. Only the
    // others follow the container then: those imported, or reloaded from disk, since the edit.
    private Func<ElementSave, bool> NotRestored(ElementSave container, string instanceName) => element =>
        _undoManager.ElementsBeingRestored?.Contains(element) != true && element.InheritsInstance(container, instanceName);

    public void HandleInstanceAdded(ElementSave container, InstanceSave instance)
    {
        if (_undoManager.ElementsBeingRestored != null)
        {
            // Before the add, so the renamed instance keeps the values set on it.
            if (_replayedRename is { } rename && rename.To == instance.Name)
            {
                Func<ElementSave, bool> follows = NotRestored(container, rename.From);
                SaveAndRefresh(_inheritanceSync.RenameInstance(container, instance, rename.From,
                    element => element.GetInstance(rename.To) == null && follows(element)));
            }
            SaveAndRefresh(_inheritanceSync.AddInstance(container, instance, NotRestored(container, instance.Name)));
            return;
        }

        _undoManager.IncludeInheritingElements(container);
        SaveAndRefresh(_inheritanceSync.AddInstance(container, instance));
    }

    public void HandleInstanceDeleted(ElementSave? container, InstanceSave instance)
    {
        if (container == null) return;

        _replayedRename = null;
        SaveAndRefresh(_inheritanceSync.RemoveInstance(container, instance,
            _undoManager.ElementsBeingRestored == null ? null : NotRestored(container, instance.Name)));
    }

    public void HandleInstanceRenamed(ElementSave? container, InstanceSave instance, string oldName)
    {
        // The plugins hear a rename once per state. After the first, the old name can only be an instance the container
        // inherits now that its own no longer hides it.
        if (container == null || container.GetInstance(oldName) != null) return;

        _undoManager.IncludeInheritingElements(container);
        SaveAndRefresh(_inheritanceSync.RenameInstance(container, instance, oldName));
        // An element whose own instance had the old name inherits this one now that the names differ.
        SaveAndRefresh(_inheritanceSync.AddInstance(container, instance));

        // The restored container only tells that one instance went and another came.
        string newName = instance.Name;
        _undoManager.RecordProjectChange(
            undo: () => _replayedRename = (newName, oldName),
            redo: () => _replayedRename = (oldName, newName));
    }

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

        if (_undoManager.GetElementBeforeEdit(container)?.GetInstance(instance.Name)?.BaseType is { } oldType && oldType != instance.BaseType)
        {
            string containerName = container.Name;
            string instanceName = instance.Name;
            string newType = instance.BaseType;
            _undoManager.RecordProjectChange(
                undo: () => RetypeNotRestored(containerName, instanceName, oldType),
                redo: () => RetypeNotRestored(containerName, instanceName, newType));
        }
    }

    // By name: a project reload since the edit replaced the container.
    private void RetypeNotRestored(string containerName, string instanceName, string type)
    {
        if (ObjectFinder.Self.GetElementSave(containerName) is { } container)
        {
            SaveAndRefresh(_inheritanceSync.SetInstanceBaseType(container, new InstanceSave { Name = instanceName, BaseType = type },
                NotRestored(container, instanceName)));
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
