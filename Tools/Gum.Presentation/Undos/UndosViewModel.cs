using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.Undos;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolStates;
using Gum.Undo;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using ToolsUtilities;

namespace Gum.Plugins.Undos
{
    public class UndosViewModel : INotifyPropertyChanged
    {
        private readonly ISelectedState _selectedState;
        private readonly IUndoManager _undoManager;
        private readonly IUndoContext _undoContext;
        //ObservableCollection<string> mUndos = new ObservableCollection<string>();
        //public ObservableCollection<string> Undos
        //{
        //    get
        //    {
        //        return mUndos;
        //    }
        //}

        ObservableCollection<UndoItemViewModel> _historyItems = new ObservableCollection<UndoItemViewModel>();
        public ObservableCollection<UndoItemViewModel> HistoryItems
        {
            get
            {
                return _historyItems;
            }
        }

        /// <summary>Whose history the tab lists: the view in use (a token file, #9018), else the selected behavior or element.</summary>
        public string? HistorySource => _undoContext.ActiveTarget?.HistoryName ?? _selectedState.SelectedBehavior?.Name ?? _selectedState.SelectedElement?.Name;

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
            if (_undoContext.ActiveTarget is { } target)
            {
                // A view with its own history (the Tokens tab, #9018) lists its steps while it is the one in use.
                _historyItems.Clear();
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

            if (_selectedState.SelectedBehavior != null)
            {
                RefreshBehaviorHistoryItems();
                return;
            }

            var elementHistory = _undoManager.CurrentElementHistory;

            // Always the same collection: a view bound to it before the refresh keeps showing it.
            _historyItems.Clear();
            if (elementHistory == null || elementHistory.Actions.Count == 0)
            {
                _historyItems.Add(new UndoItemViewModel { Display = "No history" });
            }
            else
            {
                foreach (HistoryAction action in elementHistory.Actions)
                {
                    _historyItems.Add(new UndoItemViewModel { Display = action.Description });
                }
            }
        }

        private void RefreshBehaviorHistoryItems()
        {
            _historyItems.Clear();

            var behaviorHistory = _undoManager.CurrentBehaviorHistory;

            if (behaviorHistory == null || behaviorHistory.Actions.Count == 0)
            {
                _historyItems.Add(new UndoItemViewModel { Display = "No history" });
                return;
            }

            foreach (var action in behaviorHistory.Actions)
            {
                var description = BehaviorUndoStrategy.GetBehaviorActionDescription(action);
                _historyItems.Add(new UndoItemViewModel { Display = description });
            }
        }

        void AppendOneHistoryItem()
        {
            var elementHistory = _undoManager.CurrentElementHistory;

            if (elementHistory == null || elementHistory.Actions.Count == 0)
            {
                _historyItems.Clear();
                _historyItems.Add(new UndoItemViewModel { Display = "No history" });
            }
            else if (elementHistory.Actions.Count == 1 || elementHistory.Actions.Count >= ElementHistory.MaxActions)
            {
                // The first action replaces "No history"; at the cap the oldest row may have been dropped too.
                RefreshHistoryItems();
            }
            else
            {
                // The rows before the new action stay; the redo rows it replaced go.
                int rowsToKeep = elementHistory.Actions.Count - 1;
                while (_historyItems.Count > rowsToKeep)
                {
                    _historyItems.RemoveAt(_historyItems.Count - 1);
                }
                _historyItems.Add(new UndoItemViewModel { Display = elementHistory.Actions[^1].Description });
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

        public int UndoIndex
        {
            get
            {
                if (_undoContext.ActiveTarget is { } target)
                {
                    return target.UndoIndex;
                }

                if (_selectedState.SelectedBehavior != null)
                {
                    return _undoManager.CurrentBehaviorHistory?.UndoIndex ?? -1;
                }

                var elementHistory = _undoManager.CurrentElementHistory;

                if (elementHistory == null)
                {
                    return -1;
                }
                else
                {
                    return elementHistory.UndoIndex;
                }
            }
        }

        public UndosViewModel(ISelectedState selectedState, IUndoManager undoManager, IUndoContext undoContext)
        {
            _selectedState = selectedState;
            _undoManager = undoManager;
            _undoManager.UndosChanged += HandleUndosChanged;
            _undoContext = undoContext;
            _undoContext.Changed += HandleUndoContextChanged;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void HandleUndoContextChanged()
        {
            RefreshHistoryItems();
            RefreshIndexes();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistoryItems)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistorySource)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UndoIndex)));
        }

        private void HandleUndosChanged(object? sender, UndoOperationEventArgs e)
        {
            if (_undoContext.ActiveTarget != null)
            {
                // The History tab lists the view's history; the element's comes back when that view loses it.
                return;
            }
            if (_selectedState.SelectedBehavior != null)
            {
                RefreshHistoryItems();
            }
            else if (e.Operation == UndoOperation.EntireHistoryChange)
            {
                RefreshHistoryItems();
            }
            else if (e.Operation == UndoOperation.HistoryAppended)
            {
                AppendOneHistoryItem();
            }
            RefreshIndexes();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistoryItems)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HistorySource)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UndoIndex)));
        }


    }
}
