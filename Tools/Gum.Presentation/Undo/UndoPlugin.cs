using Gum.Plugins.BaseClasses;
using System.ComponentModel.Composition;
using Gum.ToolStates;

namespace Gum.Undo;

/// <summary>
/// Records undo baselines as the selection changes and undo steps as the project changes. Shared by
/// both heads: it touches nothing but the plugin events and the undo manager.
/// </summary>
[Export(typeof(Gum.Plugins.BaseClasses.PluginBase))]
public class UndoPlugin : CorePriorityPlugin
{
    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    [ImportingConstructor]
    public UndoPlugin(ISelectedState selectedState, IUndoManager undoManager)
    {
        _selectedState = selectedState;
        _undoManager = undoManager;
    }

    public override void StartUp()
    {
        // A selection is never a step: it starts the baseline the next step compares against.
        this.ElementSelected += _ => _undoManager.RecordState();
        this.InstanceSelected += (_, _) => _undoManager.RecordState();
        this.ReactToStateSaveSelected += _ => _undoManager.RecordState();
        this.ReactToStateSaveCategorySelected += _ => _undoManager.RecordState();
        this.BehaviorSelected += _ => _undoManager.RecordState();

        this.ProjectLoad += _undoManager.HandleProjectLoaded;
        this.ElementReloaded += _undoManager.HandleElementReloaded;
        this.InstanceAdd += (_, _) => _undoManager.RecordUndo();
        this.InstanceDelete += (_, _) => _undoManager.RecordUndo();
        this.InstancesDelete += (_, _) => _undoManager.RecordUndo();
        this.BehaviorReferencesChanged += _ => _undoManager.RecordUndo();
        this.BehaviorInstanceAdd += (_, _) => _undoManager.RecordUndo();

        // A behavior's own changes record here; an element's record when their lock is released.
        this.StateAdd += _ => RecordBehaviorChange();
        this.StateDelete += _ => RecordBehaviorChange();
        this.CategoryAdd += _ => RecordBehaviorChange();
        this.CategoryDelete += _ => RecordBehaviorChange();
        this.InstanceRename += (_, _, _) => RecordBehaviorChange();
    }

    private void RecordBehaviorChange()
    {
        if (_selectedState.SelectedBehavior != null)
        {
            _undoManager.RecordUndo();
        }
    }
}
