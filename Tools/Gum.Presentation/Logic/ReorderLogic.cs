using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Logic;

public class ReorderLogic : IReorderLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IPluginManager _pluginManager;
    private readonly IInheritedOrderNotes _inheritedOrderNotes;
    private readonly IInstanceMover _instanceMover;
    private readonly IOutputManager _outputManager;

    public ReorderLogic(ISelectedState selectedState,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IPluginManager pluginManager,
        IInheritedOrderNotes inheritedOrderNotes,
        IInstanceMover instanceMover,
        IOutputManager outputManager)
    {
        _selectedState = selectedState;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _pluginManager = pluginManager;
        _inheritedOrderNotes = inheritedOrderNotes;
        _instanceMover = instanceMover;
        _outputManager = outputManager;
    }
    
    public void MoveSelectedInstanceForward()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            var siblingInstances = instance.GetSiblingsIncludingThis();
            var thisIndex = siblingInstances.IndexOf(instance);
            bool isLast = thisIndex == siblingInstances.Count - 1;

            if (!isLast)
            {
                MoveInstance(instance, ReorderPlacement.After, siblingInstances[thisIndex + 1]);
            }
        }
    }

    public void MoveSelectedInstanceBackward()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            var siblingInstances = instance.GetSiblingsIncludingThis();
            var thisIndex = siblingInstances.IndexOf(instance);
            bool isFirst = thisIndex == 0;

            if (!isFirst)
            {
                MoveInstance(instance, ReorderPlacement.Before, siblingInstances[thisIndex - 1]);
            }
        }
    }

    public void MoveSelectedInstanceToFront()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            MoveInstance(instance, ReorderPlacement.ToEnd, null);
        }
    }

    public void MoveSelectedInstanceToBack()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            MoveInstance(instance, ReorderPlacement.ToStart, null);
        }
    }

    public void MoveSelectedInstanceInFrontOf(InstanceSave whatToMoveInFrontOf)
    {
        var whatToInsert = _selectedState.SelectedInstance;
        if (whatToInsert != null)
        {
            MoveInstance(whatToInsert, ReorderPlacement.After, whatToMoveInFrontOf);
        }
    }

    /// <inheritdoc/>
    public bool MoveInstance(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor)
    {
        ElementSave? element = instance.ParentContainer;
        using IDisposable undoLock = element != null
            ? _undoManager.RequestLock(element)
            : _undoManager.RequestLock();
        // The order saves, and so does what the plugins change in response: one write once both are done.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        BehaviorSave? behavior = _selectedState.SelectedBehavior;
        InstanceSave[] orderBefore = element?.Instances.ToArray() ?? Array.Empty<InstanceSave>();
        if (element != null)
        {
            if (_instanceMover.Move(instance, placement, anchor) is { } refusal)
            {
                _outputManager.AddOutput(refusal);
                if (ToolLog.IsEnabled)
                {
                    ToolLog.Write("instance.reorder", detail: "refused: " + refusal);
                }
                return false;
            }
            _guiCommands.RefreshElementTreeView(element);
            _fileCommands.TryAutoSaveElement(element);
        }
        else if (behavior != null && instance is BehaviorInstanceSave behaviorInstance)
        {
            ListMover.Move(behavior.RequiredInstances, behaviorInstance, placement, anchor as BehaviorInstanceSave);
            RefreshAndSave();
        }

        NotifyInstanceReordered(instance, orderBefore);
        return true;
    }

    /// <inheritdoc/>
    public void PlaceAddedInstance(InstanceSave instance, DropPosition? position)
    {
        if (position?.GetPlacement() is not { } target)
        {
            return;
        }
        List<InstanceSave> siblings = instance.GetSiblingsIncludingThis();
        int distance = target.Placement == ReorderPlacement.Before ? 1 : -1;
        if (siblings.IndexOf(instance) + distance != siblings.IndexOf(target.Anchor))
        {
            MoveInstance(instance, target.Placement, target.Anchor);
        }
    }

    /// <inheritdoc/>
    public void RefreshInResponseToReorder(InstanceSave instance)
    {
        // The instance's own element, which need not be the selected one.
        if (instance.ParentContainer is { } element)
        {
            _guiCommands.RefreshElementTreeView(element);
            _fileCommands.TryAutoSaveElement(element);
        }
        else
        {
            RefreshAndSave();
        }
        _pluginManager.InstanceReordered(instance);
    }

    /// <inheritdoc/>
    public void NotifyInstanceReordered(InstanceSave instance, IReadOnlyList<InstanceSave> orderBefore)
    {
        // The inheritance plugin moves the instance in the derived elements in response to the event, so each needs its
        // baseline first for its change to join the move's undo step.
        if (instance.ParentContainer is { } container)
        {
            _undoManager.IncludeInheritingElements(container);
        }
        IReadOnlyList<string> notes = _inheritedOrderNotes.SyncAndDescribe(
            instance, orderBefore, () => _pluginManager.InstanceReordered(instance));

        foreach (string note in notes)
        {
            _outputManager.AddOutput(note);
        }
    }

    private void RefreshAndSave()
    {
        if (_selectedState.SelectedInstanceContainer is { } instanceContainer)
        {
            _guiCommands.RefreshElementTreeView(instanceContainer);
        }

        _fileCommands.TryAutoSaveCurrentObject();
    }
}
