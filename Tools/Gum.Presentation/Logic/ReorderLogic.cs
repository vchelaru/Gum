using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.Plugins;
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
    private readonly IOutputManager _outputManager;

    public ReorderLogic(ISelectedState selectedState,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IPluginManager pluginManager,
        IInheritedOrderNotes inheritedOrderNotes,
        IOutputManager outputManager)
    {
        _selectedState = selectedState;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _pluginManager = pluginManager;
        _inheritedOrderNotes = inheritedOrderNotes;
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
                Move(instance, ReorderPlacement.After, siblingInstances[thisIndex + 1]);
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
                Move(instance, ReorderPlacement.Before, siblingInstances[thisIndex - 1]);
            }
        }
    }

    public void MoveSelectedInstanceToFront()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            Move(instance, ReorderPlacement.ToEnd, null);
        }
    }

    public void MoveSelectedInstanceToBack()
    {
        var instance = _selectedState.SelectedInstance;

        if (instance != null)
        {
            Move(instance, ReorderPlacement.ToStart, null);
        }
    }

    public void MoveSelectedInstanceInFrontOf(InstanceSave whatToMoveInFrontOf)
    {
        var whatToInsert = _selectedState.SelectedInstance;
        if (whatToInsert != null)
        {
            Move(whatToInsert, ReorderPlacement.After, whatToMoveInFrontOf);
        }
    }

    /// <summary>
    /// Moves the instance within the selected element's instances, or the selected behavior's required instances,
    /// as one undo step.
    /// </summary>
    private void Move(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor)
    {
        using IDisposable undoLock = _undoManager.RequestLock();

        ElementSave? element = _selectedState.SelectedElement;
        BehaviorSave? behavior = _selectedState.SelectedBehavior;
        InstanceSave[] orderBefore = element?.Instances.ToArray() ?? Array.Empty<InstanceSave>();
        if (element != null)
        {
            ListMover.Move(element.Instances, instance, placement, anchor);
        }
        else if (behavior != null && instance is BehaviorInstanceSave behaviorInstance)
        {
            ListMover.Move(behavior.RequiredInstances, behaviorInstance, placement, anchor as BehaviorInstanceSave);
        }

        RefreshAndSave();
        NotifyInstanceReordered(instance, orderBefore);
    }

    /// <inheritdoc/>
    public void RefreshInResponseToReorder(InstanceSave instance)
    {
        RefreshAndSave();
        _pluginManager.InstanceReordered(instance);
    }

    /// <inheritdoc/>
    public void NotifyInstanceReordered(InstanceSave instance, IReadOnlyList<InstanceSave> orderBefore)
    {
        // The inheritance plugin moves the instance in the derived elements in response to the event, so each needs its
        // baseline first for its change to join the move's undo step.
        List<UndoLock> derivedLocks = instance.ParentContainer is { } container
            ? ObjectFinder.Self.GetElementsInheritingFrom(container).Select(_undoManager.RequestLock).ToList()
            : new List<UndoLock>();
        IReadOnlyList<string> notes = _inheritedOrderNotes.SyncAndDescribe(
            instance, orderBefore, () => _pluginManager.InstanceReordered(instance));
        foreach (UndoLock derivedLock in derivedLocks)
        {
            derivedLock.Dispose();
        }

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
