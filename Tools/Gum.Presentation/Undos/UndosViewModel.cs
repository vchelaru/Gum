using Gum.Plugins.InternalPlugins.Undos;
using Gum.ToolStates;
using Gum.Undo;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

namespace Gum.Plugins.Undos
{
    /// <summary>
    /// The History tab: the project's one undo history, each row naming its target, or the history of the view in use
    /// (a token file, #9018).
    /// </summary>
    public class UndosViewModel : INotifyPropertyChanged
    {
        private readonly IUndoManager _undoManager;
        private readonly IUndoContext _undoContext;

        ObservableCollection<UndoItemViewModel> _historyItems = new ObservableCollection<UndoItemViewModel>();
        public ObservableCollection<UndoItemViewModel> HistoryItems
        {
            get
            {
                return _historyItems;
            }
        }

        /// <summary>Whose history the tab lists when it is not the project's: the view in use (a token file, #9018); else null.</summary>
        public string? HistorySource => _undoContext.ActiveTarget?.HistoryName;

        public int GetIndexOfCurrent() => CurrentItem is { } current
            ? _historyItems.IndexOf(current)
            : -1;

        /// <summary>The most recent action that can be undone, which the History list highlights; null when there is none.</summary>
        public UndoItemViewModel? CurrentItem => _historyItems.LastOrDefault(x => x.UndoOrRedo is UndoOrRedo.Undo);

        /// <summary>Raised by <see cref="FocusCurrentItem"/> so the view can select and scroll to <see cref="CurrentItem"/>.</summary>
        public event Action? FocusCurrentItemRequested;

        /// <summary>Asks the view to bring <see cref="CurrentItem"/> into view. The History plugin calls this when its tab gets focus.</summary>
        public void FocusCurrentItem() => FocusCurrentItemRequested?.Invoke();

        void RefreshHistoryItems()
        {
            // Always the same collection: a view bound to it before the refresh keeps showing it.
            _historyItems.Clear();
            if (_undoContext.ActiveTarget is { } target)
            {
                // A view with its own history (the Tokens tab, #9018) lists its steps while it is the one in use.
                IReadOnlyList<string> items = target.HistoryItems;
                if (items.Count == 0)
                {
                    _historyItems.Add(new UndoItemViewModel { Display = "No history" });
                }
                foreach (string item in items)
                {
                    _historyItems.Add(new UndoItemViewModel { Display = item });
                }
                return;
            }

            List<HistoryAction> actions = _undoManager.History.Actions;
            if (actions.Count == 0)
            {
                _historyItems.Add(new UndoItemViewModel { Display = "No history" });
            }
            foreach (HistoryAction action in actions)
            {
                _historyItems.Add(CreateItem(action));
            }
        }

        private static UndoItemViewModel CreateItem(HistoryAction action) =>
            new UndoItemViewModel { Target = action.TargetName, Display = action.DisplayDescription };

        void AppendOneHistoryItem()
        {
            List<HistoryAction> actions = _undoManager.History.Actions;

            if (actions.Count <= 1 || actions.Count >= UndoHistory.MaxActions)
            {
                // The first action replaces "No history"; at the cap the oldest row may have been dropped too.
                RefreshHistoryItems();
            }
            else
            {
                // The rows before the new action stay; the redo rows it replaced go.
                int rowsToKeep = actions.Count - 1;
                while (_historyItems.Count > rowsToKeep)
                {
                    _historyItems.RemoveAt(_historyItems.Count - 1);
                }
                _historyItems.Add(CreateItem(actions[^1]));
            }
        }

        void RefreshIndexes()
        {
            int undoIndex = UndoIndex;
            for (int i = 0; i < _historyItems.Count; i++)
            {
                _historyItems[i].UndoOrRedo = i <= undoIndex
                    ? UndoOrRedo.Undo : UndoOrRedo.Redo;
            }
        }

        public int UndoIndex => _undoContext.ActiveTarget?.UndoIndex ?? _undoManager.History.UndoIndex;

        public UndosViewModel(ISelectedState selectedState, IUndoManager undoManager, IUndoContext undoContext)
        {
            _undoManager = undoManager;
            _undoManager.UndosChanged += HandleUndosChanged;
            _undoContext = undoContext;
            _undoContext.Changed += HandleUndoContextChanged;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void HandleUndoContextChanged()
        {
            RefreshHistoryItems();
            RaiseChanged();
        }

        private void HandleUndosChanged(object? sender, UndoOperationEventArgs e)
        {
            if (_undoContext.ActiveTarget != null)
            {
                // The History tab lists the view's history; the project's comes back when that view loses it.
                return;
            }
            if (e.Operation == UndoOperation.EntireHistoryChange)
            {
                RefreshHistoryItems();
            }
            else if (e.Operation == UndoOperation.HistoryAppended)
            {
                AppendOneHistoryItem();
            }
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            RefreshIndexes();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistoryItems)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistorySource)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UndoIndex)));
        }
    }
}
