using CommunityToolkit.Mvvm.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.Mvvm;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Gum.Plugins.Behaviors
{
    public class BehaviorsViewModel : ViewModel
    {
        private readonly ISelectedState _selectedState;
        private readonly IProjectManager _projectManager;

        public event EventHandler? ApplyChangedValues;

        public ObservableCollection<CheckListBehaviorItem> AddedBehaviors { get; set; } = new ObservableCollection<CheckListBehaviorItem>();
        public ObservableCollection<CheckListBehaviorItem> AllBehaviors { get; set; } = new ObservableCollection<CheckListBehaviorItem>();

        ElementSave? ElementSave { get; set; }

        public CheckListBehaviorItem? SelectedBehavior
        {
            get => Get<CheckListBehaviorItem?>();
            set
            {
                if (Set(value))
                {
                    PublishSelectedBehaviorReference();
                }
            }
        }

        /// <summary>
        /// Whether the Behaviors tab is in front. The States tab marks what the selected behavior
        /// requires only while it is; the list keeps its selection either way.
        /// </summary>
        public bool IsTabInFront
        {
            get => Get<bool>();
            set
            {
                if (Set(value))
                {
                    PublishSelectedBehaviorReference();
                }
            }
        }

        private void PublishSelectedBehaviorReference()
        {
            if (ElementSave == null)
            {
                return;
            }

            ElementBehaviorReference? reference = IsTabInFront
                ? ElementSave.Behaviors.FirstOrDefault(item => item.BehaviorName == SelectedBehavior?.Name)
                : null;

            if (_selectedState.SelectedBehaviorReference != reference)
            {
                _selectedState.SelectedBehaviorReference = reference;
            }
        }

        /// <summary>
        /// Whether the behaviors list is in edit (checklist) mode rather than the read-only added-list
        /// view. The view converts this to Visibility for the two complementary panels (bool for
        /// headless-VM neutrality, ADR-0005 Phase 3 - see code-style.md).
        /// </summary>
        public bool IsEditing
        {
            get { return Get<bool>(); }
            set { Set(value); }
        }

        /// <summary>Switches to the edit checklist for the selected component.</summary>
        public RelayCommand EditCommand { get; }

        /// <summary>Applies the checklist (raises <see cref="ApplyChangedValues"/>) and leaves edit mode.</summary>
        public RelayCommand ConfirmEditCommand { get; }

        /// <summary>Leaves edit mode without applying the checklist.</summary>
        public RelayCommand CancelEditCommand { get; }

        public BehaviorsViewModel(ISelectedState selectedState, IProjectManager projectManager)
        {
            _selectedState = selectedState;
            _projectManager = projectManager;
            EditCommand = new RelayCommand(StartEditing);
            ConfirmEditCommand = new RelayCommand(ConfirmEdit);
            CancelEditCommand = new RelayCommand(CancelEdit);
        }

        private void StartEditing()
        {
            if (_selectedState.SelectedComponent is { } component)
            {
                UpdateTo(component);
            }
            IsEditing = true;
        }

        private void ConfirmEdit()
        {
            HandleOkEditClick();
            IsEditing = false;
        }

        private void CancelEdit() => IsEditing = false;

        public void HandleOkEditClick()
        {
            ApplyChangedValues?.Invoke(this, EventArgs.Empty);
        }

        public void UpdateTo(ComponentSave component)
        {
            ElementSave = component;

            HashSet<string> projectBehaviorNames = new HashSet<string>(
                _projectManager.GumProjectSave?.Behaviors.Select(b => b.Name) ?? Enumerable.Empty<string>());

            // Read-only view: each reference on the component, with orphan flag so the
            // missing-behavior styling shows up without the user having to enter Edit.
            AddedBehaviors.Clear();
            foreach (var reference in component.Behaviors)
            {
                AddedBehaviors.Add(new CheckListBehaviorItem
                {
                    Name = reference.BehaviorName,
                    IsChecked = true,
                    IsOrphaned = reference.BehaviorName is not { } behaviorName || !projectBehaviorNames.Contains(behaviorName),
                });
            }

            // Edit view: project behaviors first (checked iff referenced), then orphan
            // references on the component that no longer exist in the project. Orphans
            // are still shown so the user can uncheck them; otherwise the stale
            // reference (and its error icon) is invisible.
            AllBehaviors.Clear();

            HashSet<string?> componentBehaviorNames = new HashSet<string?>(
                component.Behaviors.Select(b => b.BehaviorName));

            foreach (var name in projectBehaviorNames)
            {
                AllBehaviors.Add(new CheckListBehaviorItem
                {
                    Name = name,
                    IsChecked = componentBehaviorNames.Contains(name),
                    IsOrphaned = false,
                });
            }

            foreach (var reference in component.Behaviors)
            {
                if (reference.BehaviorName is not { } behaviorName || !projectBehaviorNames.Contains(behaviorName))
                {
                    AllBehaviors.Add(new CheckListBehaviorItem
                    {
                        Name = reference.BehaviorName,
                        IsChecked = true,
                        IsOrphaned = true,
                    });
                }
            }
        }
    }
}
