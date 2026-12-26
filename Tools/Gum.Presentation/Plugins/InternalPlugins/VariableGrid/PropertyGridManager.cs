using System;
using CommunityToolkit.Mvvm.Messaging;
using Gum.ViewModels;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.PropertyGridHelpers;
using WpfDataUi.DataTypes;
using System.Collections.ObjectModel;
using Gum.Plugins.VariableGrid;
using Gum.DataTypes.Behaviors;
using System.ComponentModel;
using Gum.Plugins.InternalPlugins.VariableGrid;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Gum.Logic;
using Gum.Services;
using Gum.Undo;
using Gum.Commands;
using Gum.Plugins.InternalPlugins.VariableGrid.ViewModels;
using Gum.Services.Dialogs;
using Gum.Wireframe;
using Gum.Localization;
using Gum.Reflection;
using Gum.Plugins;
using Gum.Diagnostics;
using Gum.ProjectServices;
using Gum.ProjectServices.FontGeneration;
using WpfDataUi;
using Gum.Plugins.InternalPlugins.StatePlugin;

namespace Gum.Managers;

/// <summary>
/// The Variables tab's controller: builds the categories for the selected element, instance, state,
/// or behavior, keeps the grid in sync with selection and edits, and owns the tab's view model. The
/// view and its editor controls come from the head through <see cref="IVariableGridHead"/>.
/// </summary>
public partial class PropertyGridManager : IBehaviorVariablePropertyGridSink
{
    #region Fields

    private readonly ISelectedState _selectedState;
    private readonly IExposeVariableService _exposeVariableService;
    private readonly IUndoManager _undoManager;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ObjectFinder _objectFinder;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly ReferencedFileChoices _referencedFileChoices;
    private readonly IBuiltInShaderFiles _builtInShaderFiles;
    private readonly Gum.Managers.IProjectRestrictions _projectRestrictions;
    private readonly ICanvasValuePreviewService _canvasValuePreviewService;
    private readonly IDialogService _dialogService;
    private readonly LocalizationService _localizationService;
    private readonly ITabManager _tabManager;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly TypeManager _typeManager;
    private readonly IPluginManager _pluginManager;
    private readonly IProjectState _projectState;
    private readonly IOperatingSystemInfo _operatingSystem;
    private readonly ICompositeMemberRegistry _compositeMemberRegistry;
    private readonly INameVerifier _nameVerifier;
    private readonly IDeleteVariableService _deleteVariableService;
    private readonly IEditVariableService _editVariableService;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly IVariableSaveLogic _variableSaveLogic;
    private readonly IClipboardService _clipboardService;
    private readonly IStateEditingIndicatorService _stateEditingIndicatorService;
    private readonly IVariableGridHead _variableGridHead;
    private readonly IVariableFilterService _variableFilterService;
    private readonly IMultiSelectCommitLogic _multiSelectCommitLogic;

    // The view is created by InitializeEarly, which runs before any refresh.
    IDataUiGrid mVariablesDataGrid = null!;
    IVariablesTabView mainControl = null!;
    private IPluginTab? _variablesTab;

    readonly ElementSaveDisplayer mPropertyGridDisplayer;

    //ToolStripMenuItem mExposeVariable;
    //ToolStripMenuItem mResetToDefault;
    //ToolStripMenuItem mUnExposeVariable;

    ElementSave? mLastElement;

    List<InstanceSave> mLastInstanceSaves = new List<InstanceSave>();
    //InstanceSave mLastInstance;
    StateSave? mLastState;
    StateSaveCategory? mLastCategory;
    BehaviorSave? mLastBehaviorSave;

    // Making this public allows the plugin to access it. Eventually we will want to migrate
    // this whole class to a plugin to work more like Glue, but that will take time
    public MainControlViewModel VariableViewModel { get; private set; }

    /// <summary>
    /// This is a list of objects which callers can add themselves to. By doing so, property grid
    /// refreshes are suppressed. The reason for this is because the property grid refreshes when
    /// certain calls are made, but this can cause double-refreshes. We can improve performance by
    /// suppressing and then explicitly refreshing.
    /// </summary>
    public List<object> ObjectsSuppressingRefresh { get; private set; } = new List<object>();

    private readonly CompositeMemberLogic _compositeMemberLogic;
    private readonly Lazy<IDesignTokenPicker> _designTokenPicker;
    private readonly ShaderVectorRow _shaderVectorRow;
    private readonly IVariableReferenceLinkLogic _referenceLinkLogic;
    private readonly IVariableReferenceStatusLogic _referenceStatusLogic;
    private StateSaveCategoryDisplayer _stateSaveCategoryDisplayer;
    private BehaviorShowingLogic _behaviorShowingLogic;
    private readonly IVariableCategoryCopyPasteService _variableCategoryCopyPasteService;
    private readonly IVariableCategoryRowAdapter _variableCategoryRowAdapter;
    private readonly IVariableGridScrollMemory _scrollMemory;
    private string? _scrollTarget;

    #endregion

    #region Properties

    public VariableSave? SelectedBehaviorVariable
    {
        get
        {
            return this.VariableViewModel.EffectiveSelectedBehaviorVariable;
        }
        set
        {
            this.VariableViewModel.SelectedBehaviorVariable = value;
        }
    }

    #endregion

    public PropertyGridManager(
        ISelectedState selectedState,
        IExposeVariableService exposeVariableService,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IDialogService dialogService,
        LocalizationService localizationService,
        ITabManager tabManager,
        IWireframeObjectManager wireframeObjectManager,
        TypeManager typeManager,
        IPluginManager pluginManager,
        IProjectState projectState,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        ICompositeMemberRegistry compositeMemberRegistry,
        INameVerifier nameVerifier,
        IDeleteVariableService deleteVariableService,
        IEditVariableService editVariableService,
        IHotkeyManager hotkeyManager,
        IVariableSaveLogic variableSaveLogic,
        IClipboardService clipboardService,
        IStateEditingIndicatorService stateEditingIndicatorService,
        IVariableGridHead variableGridHead,
        IBuiltInShaderFiles builtInShaderFiles,
        IVariableReferenceLogic variableReferenceLogic,
        IProjectRestrictions projectRestrictions,
        Lazy<IDesignTokenPicker> designTokenPicker,
        ICanvasValuePreviewService canvasValuePreviewService,
        ReferencedFileChoices referencedFileChoices,
        IMessenger messenger,
        IOperatingSystemInfo operatingSystem)
    {
        _operatingSystem = operatingSystem;
        _canvasValuePreviewService = canvasValuePreviewService;
        _projectRestrictions = projectRestrictions;
        _designTokenPicker = designTokenPicker;
        _builtInShaderFiles = builtInShaderFiles;
        _selectedState = selectedState;
        _exposeVariableService = exposeVariableService;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _objectFinder = ObjectFinder.Self;
        _setVariableLogic = setVariableLogic;
        _dialogService = dialogService;
        _fileCommands = fileCommands;
        _localizationService = localizationService;
        _tabManager = tabManager;
        _wireframeObjectManager = wireframeObjectManager;
        _typeManager = typeManager;
        _pluginManager = pluginManager;
        _projectState = projectState;
        _referencedFileChoices = referencedFileChoices;
        _compositeMemberRegistry = compositeMemberRegistry;
        _nameVerifier = nameVerifier;
        _deleteVariableService = deleteVariableService;
        _editVariableService = editVariableService;
        _hotkeyManager = hotkeyManager;
        _variableSaveLogic = variableSaveLogic;
        _clipboardService = clipboardService;
        _stateEditingIndicatorService = stateEditingIndicatorService;
        _variableGridHead = variableGridHead;
        // Plugin-scoped and dependency-free, so it is created here rather than registered app-wide.
        _variableFilterService = new VariableFilterService();
        // Created here, not in InitializeEarly, so SelectedBehaviorVariable works before the view exists.
        VariableViewModel = new MainControlViewModel(_deleteVariableService, _editVariableService);
        VariableViewModel.IsAddVariableButtonVisible = false;
        _stateSaveCategoryDisplayer = new StateSaveCategoryDisplayer(variableInCategoryPropagationLogic, compositeMemberRegistry, _objectFinder);
        _behaviorShowingLogic = new BehaviorShowingLogic(fileCommands, projectState, messenger);
        _variableCategoryCopyPasteService = new VariableCategoryCopyPasteService(_undoManager);
        _variableCategoryRowAdapter = new VariableCategoryRowAdapter();
        _scrollMemory = new VariableGridScrollMemory();
        _multiSelectCommitLogic = new MultiSelectCommitLogic(_undoManager, _setVariableLogic, _pluginManager, _fileCommands, variableReferenceLogic);
        _shaderVectorRow = new ShaderVectorRow(_undoManager, _selectedState, _exposeVariableService, _dialogService, _nameVerifier);
        _referenceLinkLogic = new VariableReferenceLinkLogic(_selectedState, _objectFinder, _setVariableLogic, FocusVariableRow);
        _referenceStatusLogic = new VariableReferenceStatusLogic();
        _compositeMemberLogic = new CompositeMemberLogic(_selectedState,
            _exposeVariableService,
            _undoManager,
            _guiCommands,
            _objectFinder,
            _compositeMemberRegistry,
            _dialogService,
            _nameVerifier,
            _clipboardService,
            designTokenPicker,
            _referenceLinkLogic);

        mPropertyGridDisplayer = new ElementSaveDisplayer(
            new SubtextLogic(),
            _typeManager,
            _selectedState,
            _undoManager,
            _pluginManager,
            _variableSaveLogic,
            _editVariableService,
            _exposeVariableService,
            _hotkeyManager,
            _deleteVariableService,
            _guiCommands,
            _fileCommands,
            _setVariableLogic,
            _wireframeObjectManager,
            _clipboardService,
            _projectState,
            _referenceLinkLogic,
            _referenceStatusLogic,
            _projectRestrictions);
    }

    // Normally plugins will initialize through the PluginManager. This needs to happen earlier (see where it's called for info)
    // so some of it will happen here:
    public void InitializeEarly()
    {
        mainControl = _variableGridHead.CreateVariablesTabView(VariableViewModel);

        _variablesTab = _tabManager.AddControl(mainControl.Control, "Variables", TabLocation.CenterBottom);

        mVariablesDataGrid = mainControl.VariablesGrid;
        // Every refresh supplies its own categories, so reflecting the shown StateSave or
        // BehaviorSave into rows would only build rows that are replaced at once.
        mVariablesDataGrid.Model.IsAutoPopulateCategoriesEnabled = false;

        mainControl.SelectedBehaviorVariableChanged += HandleBehaviorVariableSelected;
        mainControl.AddVariableClicked += HandleAddVariable;
        mainControl.UserScrolled += HandleUserScrolled;
        VariableViewModel.PropertyChanged += HandleVariableViewModelPropertyChanged;
        RefreshVariableFilter();
    }

    private void HandleVariableViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainControlViewModel.VariableFilterText))
        {
            RefreshVariableFilter();
        }
    }

    /// <summary>
    /// Turns what the user typed in the filter box into a row predicate on the variables grid; an
    /// empty box clears the filter.
    /// </summary>
    private void RefreshVariableFilter()
    {
        string? filterText = VariableViewModel.VariableFilterText;

        if (!_variableFilterService.HasFilter(filterText))
        {
            mVariablesDataGrid.ApplyMemberFilter(null);
            return;
        }

        mVariablesDataGrid.ApplyMemberFilter(member =>
            _variableFilterService.IsMatch(filterText, member.Name ?? "", member.DisplayName));
    }

    /// <summary>
    /// Brings the Variables tab forward and puts the caret in its filter box, so the hotkey works
    /// from anywhere in the app rather than only when the tab already happens to be showing.
    /// </summary>
    public void FocusVariableFilter()
    {
        if (_variablesTab != null)
        {
            // Show as well as select: the tab may have been closed rather than merely unselected.
            _variablesTab.Show();
            _variablesTab.IsSelected = true;
        }

        mainControl?.FocusVariableFilter();
    }

    /// <summary>
    /// Scrolls to and focuses the row named <paramref name="memberName"/> (<c>Instance.X</c> on an instance)
    /// once the grid shows the current selection; a channel such as <c>Instance.Red</c> focuses the row it is part of.
    /// </summary>
    public void FocusVariableRow(string memberName)
    {
        // Forward for a jump from another tab, such as the Tokens tab's Show usages; a Set by link is already on it.
        if (_variablesTab != null)
        {
            _variablesTab.Show();
            _variablesTab.IsSelected = true;
        }
        mainControl?.FocusVariableRow(() =>
        {
            List<InstanceMember> members = mVariablesDataGrid.Categories.SelectMany(category => category.Members).ToList();
            return members.FirstOrDefault(member => member.Name == memberName)
                ?? members.OfType<CompositeInstanceMember>()
                    .FirstOrDefault(composite => composite.ChannelMembers.Any(channel => channel.Name == memberName));
        });
    }

    private void HandleBehaviorVariableSelected(object? sender, EventArgs e)
    {
        _selectedState.SelectedBehaviorVariable = this.SelectedBehaviorVariable;
    }

    private void HandleAddVariable(object? sender, EventArgs e)
    {
        var canShow = _selectedState.SelectedBehavior != null || _selectedState.SelectedElement != null;

        /////////////// Early Out///////////////
        if (!canShow)
        {
            return;
        }
        //////////////End Early Out/////////////

        _dialogService.Show<AddVariableViewModel>(vm =>
        {
            vm.RenameType = RenameType.NormalName;
            vm.Element = _selectedState.SelectedElement;
            vm.Variable = null;
        });
    }

    bool isInRefresh = false;


    public void RefreshEntireGrid(bool force = false)
    {
        if (isInRefresh || ObjectsSuppressingRefresh.Count > 0)
            return;


        isInRefresh = true;
        try
        {

            bool showVariableGrid = 
                (_selectedState.SelectedElement != null ||
                _selectedState.SelectedInstance != null) && 
                _selectedState.CustomCurrentStateSave == null;
            VariableViewModel.ShowVariableGrid = showVariableGrid;

            //if (_selectedState.SelectedInstances.GetCount() > 1)
            //{
                // I don't know if we want to eventually show these
                // but for now we'll hide the PropertyGrid:
            //    mainControl.Visibility = System.Windows.Visibility.Hidden;
            //}
            //else
            {
                //mPropertyGrid.SelectedObject = mPropertyGridDisplayer;
                //mPropertyGrid.Refresh();

                var element = _selectedState.SelectedElement;
                var state = _selectedState.SelectedStateSave;
                var instance = _selectedState.SelectedInstances.ToList();
                var behaviorSave = _selectedState.SelectedBehavior;
                var category = _selectedState.SelectedStateCategorySave;

                RefreshDataGrid(element, state, category, instance, behaviorSave, force);
            }

        }
        finally
        {
            isInRefresh = false;
        }
    }


    static object lockObject = new object();
    static List<string> records = new List<string>();

    static int SimultaneousCalls = 0;

    /// <summary>
    /// Refreshes the property grid for the argument element, state, and instance. This will only refresh the grid
    /// if the element, state, or instance values have changed since the last time this function was called, or if
    /// force is true.
    /// </summary>
    /// <param name="element">The element to display. The properties on this element may not be displayed if the instance is not null.</param>
    /// <param name="state">The state to display.</param>
    /// <param name="instance">The instance to display. May be null.</param>
    /// <param name="force">Whether to refresh even if the element, state, and instance have not changed.</param>
    private void RefreshDataGrid(ElementSave? element, 
        StateSave? state, 
        StateSaveCategory? stateCategory, 
        List<InstanceSave> newInstances, 
        BehaviorSave? behaviorSave, bool force = false)
    {
        StartupTiming.MarkOnce("First RefreshDataGrid - start");
        ObjectFinder.Self.EnableCache();
        try
        {

            bool structuralChange =
                element != mLastElement ||
                state != mLastState ||
                stateCategory != mLastCategory ||
                behaviorSave != mLastBehaviorSave ||
                // The value refresh below reads one list of categories, so several instances always come from fresh ones.
                newInstances.Count > 1 ||
                force;

            (bool hasChangedObjectShowing, bool instanceIdentityChanged) =
                DetermineRefreshFlags(structuralChange, newInstances, mLastInstanceSaves);

            // A forced refresh of what is already shown (a value that adds or hides rows, a reference
            // note to recompute, an undo's copy of the element) keeps each row that still exists, so an
            // editor open on it (a color picker, a focused field) stays open.
            bool isSameTargetShowing = hasChangedObjectShowing &&
                IsSameTarget(element, state, stateCategory, behaviorSave, newInstances);

            var hasCustomState = _selectedState.CustomCurrentStateSave != null;

            if (hasCustomState)
            {
                hasChangedObjectShowing = false;
            }

            mVariablesDataGrid.IsEnabled = !hasCustomState;

            List<List<MemberCategory>> listOfCategories = new List<List<MemberCategory>>();

            if (newInstances.Count > 0)
            {
                foreach (var instance in newInstances)
                {
                    List<MemberCategory> categories = GetInstanceCategories(instance, element, state, stateCategory);

                    if (newInstances.Count > 1)
                    {
                        RemoveMembersNotAllowedInMultiEdit(categories);
                    }


                    listOfCategories.Add(categories);
                }
                if (newInstances.Count > 1)
                {
                    // Building each instance's rows recorded that instance alone.
                    mLastElement = element;
                    mLastState = state;
                    mLastCategory = stateCategory;
                    mLastInstanceSaves.Clear();
                    mLastInstanceSaves.AddRange(newInstances);
                }
            }
            else
            {
                List<MemberCategory> categories = new List<MemberCategory>();
                if (element == null)
                {
                    // do nothing....
                    mLastInstanceSaves.Clear();
                    mLastInstanceSaves.AddRange(newInstances);
                }
                else
                {

                    categories = GetMemberCategories(element, state, stateCategory, null);
                }
                listOfCategories.Add(categories);

            }

            if (element == null)
            {
                mLastElement = null;
            }

            mLastBehaviorSave = behaviorSave;

            KeepScrollPositionPerSelection(element, state, stateCategory, newInstances, behaviorSave);

            if (isSameTargetShowing && !hasCustomState)
            {
                mVariablesDataGrid.Instance = (object?)behaviorSave ?? _selectedState.SelectedStateSave;
                // The filter narrows each category's members; rows are matched against the full lists.
                mVariablesDataGrid.ApplyMemberFilter(null);
                KeepExistingRows(mVariablesDataGrid.Categories,
                    listOfCategories.Count == 1 ? listOfCategories[0] : BuildMultiSelectCategories(listOfCategories));
                RefreshVariableFilter();
            }
            else if (hasChangedObjectShowing)
            {
                // UI is fast, I dont' think we need this....
                //Application.DoEvents();
                SimultaneousCalls++;
                lock (lockObject)
                {
                    if (SimultaneousCalls > 1)
                    {
                        SimultaneousCalls--;
                        return;
                    }
                    records.Add("in");

                    mVariablesDataGrid.Instance = (object?)behaviorSave ?? _selectedState.SelectedStateSave;

                    // April 10, 2023
                    // I am adding multi-select
                    // editing support. To do this,
                    // we call SetMultipleCategoryLists
                    // which creates wrappers for multi-select
                    // editing. Currently I do this only if more
                    // than one object is selected, in case there
                    // are bugs in multi-select editing which would
                    // cause problems. We may consider having even single
                    // edits use the same code path in the future, but I don't
                    // feel confident in doing that just yet.
                    if (listOfCategories.Count == 1)
                    {
                        if (SimultaneousCalls > 1)
                        {
                            SimultaneousCalls--;
                            // EARLY OUT!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!
                            return;
                        }
                        mVariablesDataGrid.SetCategories(listOfCategories[0]);
                    }
                    else
                    {
                        mVariablesDataGrid.SetCategories(BuildMultiSelectCategories(listOfCategories));
                    }

                }

                SimultaneousCalls--;
            }
            else
            {
                // todo: handle multiselect
                ReconcileCategories(mVariablesDataGrid.Categories, listOfCategories[0], instanceIdentityChanged);
            }

            RefreshCategoryContextMenus();

            RefreshErrors(element);

            RefreshStateLabel();

            RefreshCategoryNotification(stateCategory, state);

            RefreshBehaviorUi(behaviorSave, newInstances, state, stateCategory);

            // When a structural rebuild happened (hasChangedObjectShowing = true), each control's
            // InstanceMember setter already called Refresh(). Calling mVariablesDataGrid.Refresh()
            // here would trigger a second Refresh() on every control via SimulateValueChanged →
            // PropertyChanged → HandlePropertyChange. Skip it in that case - and also when only the
            // instance changed (instanceIdentityChanged), since every category was just replaced
            // with a freshly-built one above for the same reason.
            // Otherwise, existing InstanceMember objects stay in place and their values may have
            // changed (e.g. after undo), so Refresh() is still needed.
            if (!hasChangedObjectShowing && !instanceIdentityChanged)
            {
                mVariablesDataGrid.Refresh();
            }
            RememberShownValues();
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
            StartupTiming.MarkOnce("First RefreshDataGrid - end");
        }
    }

    private List<MemberCategory> BuildMultiSelectCategories(List<List<MemberCategory>> listOfCategories)
    {
        List<MemberCategory> categories = DataUiGridModel.BuildMultipleCategoryLists(listOfCategories, out IReadOnlyList<string> leftOut);
        if (ToolLog.IsEnabled && leftOut.Count > 0)
        {
            ToolLog.Write("variables.multiSelect", count: listOfCategories.Count,
                detail: "hidden, the instances offer different choices: " + string.Join(", ", leftOut));
        }

        foreach (MultiSelectInstanceMember member in categories.SelectMany(category => category.Members).Cast<MultiSelectInstanceMember>())
        {
            _multiSelectCommitLogic.Attach(member);
        }
        return categories;
    }

    // A kind of selection the user scrolled before goes back to the same row by name, so any two
    // instances show the same variables; when the new selection lacks that row, or nothing is stored,
    // the grid keeps the offset it already has. The restore is posted by the view, so it lands after
    // the new rows are laid out. With nothing selected the grid is hidden and so never laid out, which
    // would keep the offset of the rows it no longer has.
    private void KeepScrollPositionPerSelection(ElementSave? element, StateSave? state, StateSaveCategory? stateCategory,
        List<InstanceSave> instances, BehaviorSave? behaviorSave)
    {
        string target = string.Join("|", element?.Name, state?.Name, stateCategory?.Name, behaviorSave?.Name,
            string.Join(",", instances.Select(item => item.Name)));
        if (target == _scrollTarget)
        {
            return;
        }
        _scrollTarget = target;

        string? key = _scrollMemory.KeyFor(element, state, stateCategory, instances, behaviorSave);
        InstanceSave? instance = instances.Count == 1 ? instances[0] : null;
        if (_scrollMemory.SwitchTo(key, instance) is VariableGridScrollPosition position)
        {
            mainControl.RestoreScrollPosition(position);
        }
        else if (element == null && behaviorSave == null && instances.Count == 0)
        {
            mainControl.ScrollToTop();
        }
    }

    /// <summary>Forgets every remembered scroll position, for tests that share this singleton.</summary>
    internal void ForgetScrollPositions()
    {
        _scrollMemory.Clear();
        _scrollTarget = null;
    }

    private void HandleUserScrolled(object? sender, EventArgs e)
    {
        InstanceSave? instance = mLastInstanceSaves.Count == 1 ? mLastInstanceSaves[0] : null;
        _scrollMemory.Remember(mainControl.CaptureScrollPosition(), instance);
    }

    private void RemoveMembersNotAllowedInMultiEdit(List<MemberCategory> categories)
    {
        foreach(var category in categories)
        {
            category.Members.RemoveAll(item => item.DisplayName == "Name" );
        }
    }

    #region Category Copy/Paste

    /// <summary>
    /// Adds the copy/paste entries to any category header that does not have them yet. This runs after
    /// each grid refresh rather than when the categories are built, because the multi-select path
    /// (<c>DataUiGrid.SetMultipleCategoryLists</c>) creates its own <see cref="MemberCategory"/> objects
    /// and copies only their name and header color. Categories the refresh reused keep their existing
    /// items, so a value-only refresh churns nothing.
    /// </summary>
    private void RefreshCategoryContextMenus()
    {
        foreach (MemberCategory category in mVariablesDataGrid.Categories)
        {
            if (category.ContextMenuItems.Count > 0)
            {
                continue;
            }

            category.ContextMenuItems.Add(new MemberCategoryContextMenuItem(
                "Copy Values",
                () => CopyCategoryValues(category)) { IconKey = ContextMenuIconKeys.Copy });

            // Enabled only on the category the values came from - Font values only paste onto Font, even
            // where variable names happen to overlap with another category.
            category.ContextMenuItems.Add(new MemberCategoryContextMenuItem(
                "Paste Values",
                () => PasteCategoryValues(category),
                () => _variableCategoryCopyPasteService.CopiedCategory?.CategoryName == category.Name) { IconKey = ContextMenuIconKeys.Paste });
        }
    }

    private void CopyCategoryValues(MemberCategory category)
    {
        CopiedVariableCategory copied;

        // The rows' effective-value reads walk the inheritance chain per variable; cache element lookups
        // for the duration, mirroring RefreshDataGrid.
        _objectFinder.EnableCache();
        try
        {
            copied = _variableCategoryCopyPasteService.Copy(
                category.Name, _variableCategoryRowAdapter.CreateRows(category.Members));
        }
        finally
        {
            _objectFinder.DisableCache();
        }

        string message = $"Copied {copied.Values.Count} value(s) from \"{copied.CategoryName}\"";
        if (copied.IndeterminateVariableNames.Count > 0)
        {
            message += $". Not copied (differs across selection): {string.Join(", ", copied.IndeterminateVariableNames)}";
        }
        _guiCommands.PrintOutput(message);
    }

    private void PasteCategoryValues(MemberCategory category)
    {
        VariableCategoryPasteResult result;

        _objectFinder.EnableCache();
        try
        {
            result = _variableCategoryCopyPasteService.Paste(
                category.Name, _variableCategoryRowAdapter.CreateRows(category.Members));
        }
        finally
        {
            _objectFinder.DisableCache();
        }

        string sourceName = _variableCategoryCopyPasteService.CopiedCategory?.CategoryName ?? "?";
        string message = $"Pasted {result.AppliedVariableNames.Count} {sourceName} value(s) into \"{category.Name}\"";
        if (result.AlreadyMatchedVariableNames.Count > 0)
        {
            message += $", {result.AlreadyMatchedVariableNames.Count} already matched";
        }
        if (result.SkippedVariableNames.Count > 0)
        {
            message += $". Skipped {string.Join(", ", result.SkippedVariableNames)}";
        }
        _guiCommands.PrintOutput(message);

        if (result.AppliedVariableNames.Count > 0)
        {
            RefreshEntireGrid(force: true);
        }
    }

    #endregion

    private void RefreshStateLabel()
    {
        var info = _stateEditingIndicatorService.GetInfo();
        VariableViewModel.HasStateInformation = info.HasStateInformation;
        VariableViewModel.StateInformation = info.StateInformation;
        VariableViewModel.StateBackground = info.StateBackground;
        VariableViewModel.StateCategoryColorName = info.CategoryColorName;
    }

    private void RefreshCategoryNotification(StateSaveCategory? stateCategory, StateSave? state)
    {
        if (stateCategory == null || state != null)
        {
            VariableViewModel.HasCategoryNotification = false;
            return;
        }

        if (stateCategory.States.Count == 0)
        {
            VariableViewModel.CategoryNotification = "This category has no states.";
            VariableViewModel.HasCategoryNotification = true;
        }
        else
        {
            var hasVariables = stateCategory.States.Any(item => item.Variables.Any() || item.VariableLists.Any());

            if (!hasVariables)
            {
                VariableViewModel.CategoryNotification =
                    "This category does not set any variables. To set a variable, select a state and change the desired variable.";
                VariableViewModel.HasCategoryNotification = true;
            }
            else
            {
                VariableViewModel.HasCategoryNotification = false;
            }
        }
    }

    private bool _isValueRefreshDeferred;

    /// <summary>
    /// Runs the value refresh a multi-select batch postponed (see <see cref="RefreshVariablesDataGridValues"/>);
    /// does nothing when none was asked for.
    /// </summary>
    internal void FlushDeferredValueRefresh()
    {
        if (_isValueRefreshDeferred)
        {
            _isValueRefreshDeferred = false;
            RefreshVariablesDataGridValues();
        }
        if (_isChangedValueRefreshDeferred)
        {
            _isChangedValueRefreshDeferred = false;
            RefreshChangedVariableValues();
        }
    }

    public void RefreshVariablesDataGridValues()
    {
        // One per selected instance in a multi-select batch repeats the same refresh; the batch's
        // completion does it once.
        if (_pluginManager.IsInVariableSetBatch)
        {
            _isValueRefreshDeferred = true;
            return;
        }

        ObjectFinder.Self.EnableCache();
        try
        {
            mVariablesDataGrid.Refresh();
            RememberShownValues();
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private bool _isChangedValueRefreshDeferred;

    // The selected state's values, by variable name, when the grid last refreshed.
    private StateSave? _shownState;
    private Dictionary<string, object?> _shownValues = new Dictionary<string, object?>();

    /// <inheritdoc cref="IGuiCommands.RefreshChangedVariableValues"/>
    public void RefreshChangedVariableValues()
    {
        if (_pluginManager.IsInVariableSetBatch)
        {
            _isChangedValueRefreshDeferred = true;
            return;
        }

        if (_selectedState.SelectedStateSave is not { } state || state != _shownState)
        {
            RefreshVariablesDataGridValues();
            return;
        }

        Dictionary<string, object?> values = GetValues(state);
        HashSet<string> changed = values.Keys.Union(_shownValues.Keys)
            .Where(name => !Equals(values.GetValueOrDefault(name), _shownValues.GetValueOrDefault(name)))
            .ToHashSet();
        // A state or a base type also decides what other rows show.
        if (changed.Any(name => (values.GetValueOrDefault(name) ?? _shownValues.GetValueOrDefault(name)) is string))
        {
            RefreshVariablesDataGridValues();
            return;
        }

        _shownValues = values;
        if (changed.Count == 0)
        {
            return;
        }

        ObjectFinder.Self.EnableCache();
        try
        {
            foreach (InstanceMember member in mVariablesDataGrid.Categories.SelectMany(category => category.Members).ToList())
            {
                if (ShowsAny(member, changed))
                {
                    member.SimulateValueChanged();
                }
            }
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private void RememberShownValues()
    {
        _shownState = _selectedState.SelectedStateSave;
        _shownValues = _shownState == null ? new Dictionary<string, object?>() : GetValues(_shownState);
    }

    // An exposed variable's row has either name.
    private static Dictionary<string, object?> GetValues(StateSave state)
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        foreach (VariableSave variable in state.Variables)
        {
            object? value = variable.SetsValue ? variable.Value : null;
            values.TryAdd(variable.Name, value);
            if (!string.IsNullOrEmpty(variable.ExposedAsName))
            {
                values.TryAdd(variable.ExposedAsName, value);
            }
        }
        return values;
    }

    private static bool ShowsAny(InstanceMember member, HashSet<string> variableNames) => member switch
    {
        MultiSelectInstanceMember multiSelect => multiSelect.InstanceMembers.Any(inner => ShowsAny(inner, variableNames)),
        CompositeInstanceMember composite => composite.ChannelMembers.Any(channel => ShowsAny(channel, variableNames)),
        StateReferencingInstanceMember row => variableNames.Contains(row.Entry.Name),
        _ => true
    };

    private void RefreshBehaviorUi(BehaviorSave? behaviorSave, List<InstanceSave> instances, StateSave? state, StateSaveCategory? category)
    {

        this.VariableViewModel.BehaviorVariables.Clear();

        var isShown = behaviorSave != null && instances.Count == 0;

        if(behaviorSave != null && isShown)
        {
            this.VariableViewModel.BehaviorVariables.AddRange(behaviorSave.RequiredVariables.Variables);
        }

        this.VariableViewModel.BehaviorSave = behaviorSave;
        this.VariableViewModel.ShowBehaviorUi = isShown;

        if(behaviorSave != null && isShown)
        {
            mainControl.BehaviorGrid.Instance = behaviorSave;
            mainControl.BehaviorGrid.Categories.Clear();
            mainControl.BehaviorGrid.Categories.AddRange(
                ToWpfSynthetic(_behaviorShowingLogic.GetCategoriesFor(behaviorSave)));

            if(category != null &&
                // For now let's require explicitly selecting the catgory:
                state == null)
            {
                mainControl.BehaviorGrid.Categories.AddRange(
                    ToWpfSynthetic(StateSaveCategoryDisplayer.GetCategoriesFor(behaviorSave, category)));
            }


            mainControl.BehaviorGrid.InsertSpacesInCamelCaseMemberNames();
        }
        else
        {
            mainControl.BehaviorGrid.Categories.Clear();
        }

    }

    private void RefreshErrors(ElementSave? element)
    {
        string? message = null;

        if (element is ComponentSave asComponent && _projectState.GumProjectSave is { } project)
        {
            var behaviors = project.Behaviors;
            var behaviorReferences = asComponent.Behaviors;

            foreach(var behaviorReference in behaviorReferences)
            {
                var foundBehavior = behaviors.FirstOrDefault(item => item.Name == behaviorReference.BehaviorName);

                if(foundBehavior != null)
                {
                    var requiredVariables = foundBehavior.RequiredVariables.Variables;

                    foreach(var requiredVariable in requiredVariables)
                    {
                        if(!BehaviorVariableRequirement.IsMet(asComponent, requiredVariable, out _))
                        {
                            message += $"Variable \"{requiredVariable.Name}\" of type {requiredVariable.Type} is required.\n";
                        }
                    }
                }
            }
        }

        // Cleared for every other selection too, or a component's error stays on screen after
        // selecting a screen, standard element, or behavior.
        this.VariableViewModel.HasErrors = !string.IsNullOrEmpty(message);
        this.VariableViewModel.ErrorInformation = message;
    }

    /// <summary>
    /// Reconciles <paramref name="gridCategories"/> (the categories currently shown in the grid) against
    /// <paramref name="newCategories"/> (the categories for the newly selected instance), retargeting
    /// members in place where possible instead of rebuilding containers, and leaving
    /// <paramref name="gridCategories"/> in <paramref name="newCategories"/>' order.
    /// </summary>
    public static void ReconcileCategories(
        IList<MemberCategory> gridCategories,
        IReadOnlyList<MemberCategory> newCategories,
        bool instanceIdentityChanged)
    {
        // Categories left over from the previously-shown instance with no counterpart in
        // newCategories (e.g. "Text" from a previously-selected Text instance, when the newly-selected
        // instance isn't text) must be removed first - otherwise they'd stay stuck in the grid, and the
        // loop below would have to skip over them when placing the surviving categories in order.
        for (int i = gridCategories.Count - 1; i >= 0; i--)
        {
            var existingCategory = gridCategories[i];
            if (!newCategories.Any(newCategory => newCategory.Name == existingCategory.Name))
            {
                gridCategories.RemoveAt(i);
            }
        }

        for (int newIndex = 0; newIndex < newCategories.Count; newIndex++)
        {
            var newCategory = newCategories[newIndex];

            // let's see if any variables have changed
            var oldCategory = gridCategories.FirstOrDefault(item => item.Name == newCategory.Name);

            // A previous category's InstanceMember objects capture their target instance at
            // construction (see StateReferencingInstanceMember), so they can only be reused
            // when the same instance is still shown - an instance identity change always
            // needs at least a per-member retarget, even when the member names match.
            bool namesMatch = oldCategory != null && !DoCategoriesDiffer(oldCategory.Members, newCategory.Members);

            bool canRetargetInPlace = oldCategory != null && instanceIdentityChanged && namesMatch &&
                CanRetargetAllMembers(oldCategory.Members, newCategory.Members);

            MemberCategory resultCategory;
            if (canRetargetInPlace)
            {
                RetargetAllMembers(oldCategory!.Members, newCategory.Members);
                resultCategory = oldCategory;
            }
            else if (oldCategory != null && !instanceIdentityChanged && namesMatch)
            {
                // Same instance, same members already shown - leave the existing category object alone.
                resultCategory = oldCategory;
            }
            else
            {
                // Either there's no counterpart in the grid yet (a category the previously-shown
                // instance didn't have), or the existing one can't be reused in place - either way
                // the newly-built category object is used.
                resultCategory = newCategory;
            }

            // Already in place: leave the collection untouched. A remove+insert would make the view
            // rebuild every row in the category, closing any editor flyout open on it (#4943).
            if (newIndex < gridCategories.Count && ReferenceEquals(gridCategories[newIndex], resultCategory))
            {
                continue;
            }

            // Move resultCategory (reused or new) to its correct position - it may currently be
            // missing from gridCategories entirely, or present at the wrong index.
            if (oldCategory != null)
            {
                gridCategories.Remove(oldCategory);
            }
            gridCategories.Insert(newIndex, resultCategory);
        }
    }

    // Compared by name as well as identity, so a copy of what is shown still counts as the same target.
    // Another state of the element or instance already shown counts too: its rows are the same
    // variables, so they are re-pointed at the new state rather than rebuilt.
    private bool IsSameTarget(ElementSave? element, StateSave? state, StateSaveCategory? stateCategory,
        BehaviorSave? behaviorSave, List<InstanceSave> newInstances)
    {
        bool isStateClick = mLastState != null && state != null;
        return IsSame(mLastElement, element, item => item.Name) &&
            (isStateClick || (IsSame(mLastState, state, item => item.Name) &&
                IsSame(mLastCategory, stateCategory, item => item.Name))) &&
            IsSame(mLastBehaviorSave, behaviorSave, item => item.Name) &&
            mLastInstanceSaves.Count == newInstances.Count &&
            mLastInstanceSaves.Zip(newInstances).All(pair => IsSame(pair.First, pair.Second, item => item.Name));
    }

    private static bool IsSame<T>(T? last, T? current, Func<T, string?> name) where T : class =>
        ReferenceEquals(last, current) || (last != null && current != null && name(last) == name(current));

    /// <summary>
    /// Brings <paramref name="gridCategories"/> to <paramref name="newCategories"/> for the object already
    /// shown, row by row: a row that still exists (same name and editor) keeps its member object, re-pointed
    /// at the fresh one's data, so its editor is never recreated; rows and categories that appear or leave
    /// are added or removed.
    /// </summary>
    public static void KeepExistingRows(IList<MemberCategory> gridCategories, IReadOnlyList<MemberCategory> newCategories)
    {
        for (int i = gridCategories.Count - 1; i >= 0; i--)
        {
            if (!newCategories.Any(newCategory => newCategory.Name == gridCategories[i].Name))
            {
                gridCategories.RemoveAt(i);
            }
        }

        for (int newIndex = 0; newIndex < newCategories.Count; newIndex++)
        {
            MemberCategory newCategory = newCategories[newIndex];
            MemberCategory? oldCategory = gridCategories.FirstOrDefault(item => item.Name == newCategory.Name);
            MemberCategory resultCategory = newCategory;
            if (oldCategory != null)
            {
                List<InstanceMember> desired = newCategory.Members
                    .Select(newMember => TryKeep(oldCategory.Members, newMember) ?? newMember)
                    .ToList();
                SyncMembers(oldCategory.Members, desired);
                resultCategory = oldCategory;
            }

            if (newIndex < gridCategories.Count && ReferenceEquals(gridCategories[newIndex], resultCategory))
            {
                continue;
            }
            if (oldCategory != null)
            {
                gridCategories.Remove(oldCategory);
            }
            gridCategories.Insert(newIndex, resultCategory);
        }
    }

    // The old member re-pointed at newMember's data, or null when the row must be replaced.
    private static InstanceMember? TryKeep(IList<InstanceMember> oldMembers, InstanceMember newMember)
    {
        InstanceMember? oldMember = oldMembers.FirstOrDefault(member => member.Name == newMember.Name);
        if (oldMember == null || !CanKeep(oldMember, newMember))
        {
            return null;
        }
        Keep(oldMember, newMember);
        return oldMember;
    }

    private static bool CanKeep(InstanceMember oldMember, InstanceMember newMember) => (oldMember, newMember) switch
    {
        (StateReferencingInstanceMember oldSrim, StateReferencingInstanceMember newSrim) => oldSrim.CanRetargetTo(newSrim),
        (CompositeInstanceMember oldComposite, CompositeInstanceMember newComposite) => CanRetargetComposite(oldComposite, newComposite),
        (MultiSelectInstanceMember oldMulti, MultiSelectInstanceMember newMulti) =>
            oldMulti.InstanceMembers.Count == newMulti.InstanceMembers.Count &&
            oldMulti.InstanceMembers.Zip(newMulti.InstanceMembers).All(pair =>
                pair.First.Name == pair.Second.Name && CanKeep(pair.First, pair.Second)),
        _ => false,
    };

    // Re-points a member CanKeep accepted.
    private static void Keep(InstanceMember oldMember, InstanceMember newMember)
    {
        if (oldMember is StateReferencingInstanceMember oldSrim)
        {
            oldSrim.Retarget(((StateReferencingInstanceMember)newMember).Entry);
        }
        else if (oldMember is MultiSelectInstanceMember oldMulti)
        {
            MultiSelectInstanceMember newMulti = (MultiSelectInstanceMember)newMember;
            oldMulti.RaiseRetargeting();
            for (int i = 0; i < oldMulti.InstanceMembers.Count; i++)
            {
                Keep(oldMulti.InstanceMembers[i], newMulti.InstanceMembers[i]);
            }
            oldMulti.CopyDisplayFrom(newMulti);
        }
        else if (oldMember is CompositeInstanceMember oldComposite)
        {
            CompositeInstanceMember newComposite = (CompositeInstanceMember)newMember;
            // The row's editor refreshes from the new data as a new editor would, focused fields included.
            oldComposite.RaiseRetargeting();
            for (int i = 0; i < oldComposite.ChannelMembers.Count; i++)
            {
                ((StateReferencingInstanceMember)oldComposite.ChannelMembers[i])
                    .Retarget(((StateReferencingInstanceMember)newComposite.ChannelMembers[i]).Entry);
            }
            oldComposite.CopyDisplayFrom(newComposite);
        }
    }

    private static bool CanRetargetComposite(CompositeInstanceMember oldComposite, CompositeInstanceMember newComposite) =>
        oldComposite.PreferredDisplayer == newComposite.PreferredDisplayer &&
        oldComposite.ChannelMembers.Count == newComposite.ChannelMembers.Count &&
        oldComposite.ChannelMembers.Zip(newComposite.ChannelMembers).All(pair =>
            pair.First is StateReferencingInstanceMember oldChannel &&
            pair.Second is StateReferencingInstanceMember newChannel &&
            oldChannel.Name == newChannel.Name &&
            oldChannel.CanRetargetTo(newChannel));

    // Moves members toward desired one change at a time, so rows that stay keep their editors.
    private static void SyncMembers(ObservableCollection<InstanceMember> members, List<InstanceMember> desired)
    {
        for (int i = members.Count - 1; i >= 0; i--)
        {
            if (!desired.Contains(members[i]))
            {
                members.RemoveAt(i);
            }
        }

        for (int i = 0; i < desired.Count; i++)
        {
            if (i >= members.Count)
            {
                members.Add(desired[i]);
            }
            else if (!ReferenceEquals(members[i], desired[i]))
            {
                int existing = members.IndexOf(desired[i]);
                if (existing > i)
                {
                    members.Move(existing, i);
                }
                else
                {
                    members.Insert(i, desired[i]);
                }
            }
        }
    }

    public static bool DoCategoriesDiffer(IEnumerable<InstanceMember> first, IEnumerable<InstanceMember> second)
    {
        foreach (var item in first)
        {
            if (!second.Any(other => AreSameVariable(other, item)))
            {
                return true;
            }
        }

        foreach (var item in second)
        {
            if (!first.Any(other => AreSameVariable(other, item)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Compares two members by their unqualified variable name rather than <see cref="InstanceMember.Name"/>,
    /// which is instance-prefixed (see <c>ElementSaveDisplayer</c>'s <c>instance.Name + "." + variable</c>) and
    /// so never matches across two different instances even when the underlying variable is the same.
    /// </summary>
    private static bool AreSameVariable(InstanceMember first, InstanceMember second)
    {
        if (first is StateReferencingInstanceMember firstSrim && second is StateReferencingInstanceMember secondSrim)
        {
            return firstSrim.RootVariableName == secondSrim.RootVariableName;
        }

        return first.Name == second.Name;
    }

    /// <summary>
    /// Whether every member in <paramref name="oldMembers"/> can be retargeted in place onto its
    /// matching member in <paramref name="newMembers"/> (see <see cref="StateReferencingInstanceMember.CanRetargetTo"/>)
    /// instead of the whole category being rebuilt.
    /// </summary>
    private static bool CanRetargetAllMembers(IEnumerable<InstanceMember> oldMembers, IEnumerable<InstanceMember> newMembers)
    {
        foreach (var oldMember in oldMembers)
        {
            if (oldMember is not StateReferencingInstanceMember oldSrim)
            {
                return false;
            }

            var newSrim = newMembers
                .OfType<StateReferencingInstanceMember>()
                .FirstOrDefault(m => m.RootVariableName == oldSrim.RootVariableName);

            if (newSrim == null || !oldSrim.CanRetargetTo(newSrim))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Retargets every member in <paramref name="oldMembers"/> onto its matching member in
    /// <paramref name="newMembers"/>. Callers must have already verified <see cref="CanRetargetAllMembers"/>.
    /// </summary>
    private static void RetargetAllMembers(IEnumerable<InstanceMember> oldMembers, IEnumerable<InstanceMember> newMembers)
    {
        foreach (var oldMember in oldMembers)
        {
            var oldSrim = (StateReferencingInstanceMember)oldMember;
            var newSrim = newMembers
                .OfType<StateReferencingInstanceMember>()
                .First(m => m.RootVariableName == oldSrim.RootVariableName);

            oldSrim.Retarget(newSrim.Entry);
        }
    }

    /// <summary>
    /// Decides whether <see cref="RefreshDataGrid"/> needs a full category rebuild, and whether
    /// the shown instance changed identity even when no rebuild is needed. A single selected
    /// instance changing identity (same element/state/category/behavior, same count) can go
    /// through the cheaper per-category diff path instead of a full rebuild; multi-select changes
    /// always force a full rebuild since the diff path only patches a single category list.
    /// </summary>
    public static (bool HasChangedObjectShowing, bool InstanceIdentityChanged) DetermineRefreshFlags(
        bool structuralChange,
        IReadOnlyList<InstanceSave> newInstances,
        IReadOnlyList<InstanceSave> lastInstances)
    {
        if (structuralChange || newInstances.Count != lastInstances.Count)
        {
            return (true, false);
        }

        for (int i = 0; i < newInstances.Count; i++)
        {
            if (newInstances[i] != lastInstances[i])
            {
                return newInstances.Count == 1 ? (false, true) : (true, false);
            }
        }

        return (false, false);
    }

    // A selection can hold instances of several elements and behaviors, so each one's rows come from its own
    // container. The selected state belongs to the selected element; another element's instances show its default state.
    private List<MemberCategory> GetInstanceCategories(InstanceSave instance, ElementSave? selectedElement,
        StateSave? selectedStateSave, StateSaveCategory? selectedCategory)
    {
        if (instance is BehaviorInstanceSave)
        {
            BehaviorSave? behavior = _objectFinder.GetBehaviorContainerOf(instance);
            return behavior == null ? new List<MemberCategory>() : GetMemberCategories(behavior, instance);
        }

        ElementSave? owner = selectedElement?.Instances.Contains(instance) == true
            ? selectedElement
            : _objectFinder.GetElementContainerOf(instance) ?? instance.ParentContainer ?? selectedElement;
        if (owner == null)
        {
            return new List<MemberCategory>();
        }
        return owner == selectedElement
            ? GetMemberCategories(owner, selectedStateSave, selectedCategory, instance)
            : GetMemberCategories(owner, owner.DefaultState, null, instance);
    }

    private List<MemberCategory> GetMemberCategories(BehaviorSave behavior, InstanceSave? instance)
    {
        mLastElement = null;
        mLastState = null;
        mLastInstanceSaves.Clear();
        if (instance != null)
        {
            mLastInstanceSaves.Add(instance);
        }
        mLastCategory = null;

        var descriptors = mPropertyGridDisplayer.GetCategories(behavior, instance);

        return ToWpf(descriptors);
    }

    private List<MemberCategory> GetMemberCategories(ElementSave instanceOwner, StateSave? state, StateSaveCategory? stateCategory, InstanceSave? instance)
    {
        List<MemberCategory> categories = new List<MemberCategory>();

        mLastElement = instanceOwner;
        mLastState = state;
        mLastInstanceSaves.Clear();
        if(instance != null)
        {
            mLastInstanceSaves.Add(instance);
        }
        mLastCategory = stateCategory;

        if (state != null)
        {
            categories = GetMemberCategoriesForState(instanceOwner, instance, state, stateCategory);
        }
        else if(stateCategory != null)
        {
            var descriptor = _stateSaveCategoryDisplayer.BuildCommonMembersCategory(instanceOwner, instance, stateCategory);
            if (descriptor != null)
            {
                categories = ToWpfSynthetic(new List<SyntheticCategoryDescriptor> { descriptor });
            }
        }
        return categories;

    }

    /// <summary>
    /// Materializes headless <see cref="VariableCategoryDescriptor"/>s (built by the relocated,
    /// WPF-free <see cref="ElementSaveDisplayer"/>) into the real WPF <see cref="MemberCategory"/>/
    /// <see cref="StateReferencingInstanceMember"/> rows the live grid needs. See ADR-0005 and the
    /// "ui-decoupling-plan.md" known-gotchas list.
    /// </summary>
    private List<MemberCategory> ToWpf(List<VariableCategoryDescriptor> descriptors)
    {
        var categories = new List<MemberCategory>();
        foreach (var descriptor in descriptors)
        {
            var category = new MemberCategory(descriptor.Name);
            category.HeaderColor = descriptor.GetHeaderColor();

            foreach (var entry in descriptor.Members)
            {
                StateReferencingInstanceMember member = new StateReferencingInstanceMember(entry, SaveAsTokenActions);
                // Go-to-definition in the VariableReferences editor; the head only attaches to its
                // string-list editor, and the entry ignores every other variable.
                member.UiCreated += displayer =>
                    _variableGridHead.AttachReferenceTextEditor(displayer, member.HandleReferenceTextEditKeyDown);
                if (entry.RootVariableName == "VariableReferences")
                {
                    member.UiCreated += displayer =>
                        _variableGridHead.AttachReferenceSuggestions(displayer, () => entry.ElementSave, () => entry.InstanceSave?.Name);
                }
                category.Members.Add(member);
            }

            categories.Add(category);
        }
        return categories;
    }

    // Save as Token on the right-click menu of every row that takes tokens and is not bound to one (#9016).
    private IEnumerable<VariableContextMenuAction> SaveAsTokenActions(StateReferencingInstanceMember member)
    {
        IDesignTokenPicker picker = _designTokenPicker.Value;
        if (picker.GetRow(member) is not DesignTokenRow row)
        {
            yield break;
        }
        if (picker.CanSaveAsToken(row))
        {
            yield return new VariableContextMenuAction(DesignTokenPicker.SaveAsTokenHeader, () => picker.SaveAsToken(row), ContextMenuIconKeys.SaveAsToken);
        }
        // The Font row, where typography tokens are picked, also saves the whole text style (#9019).
        if (picker.CanSaveTextStyleAsToken(row))
        {
            yield return new VariableContextMenuAction(DesignTokenPicker.SaveTextStyleAsTokenHeader, () => picker.SaveTextStyleAsToken(row), ContextMenuIconKeys.SaveAsToken);
        }
    }

    /// <summary>
    /// Materializes headless <see cref="SyntheticCategoryDescriptor"/>s (built by the relocated
    /// <see cref="StateSaveCategoryDisplayer"/>/<see cref="BehaviorShowingLogic"/>) into real WPF
    /// <see cref="MemberCategory"/>/<see cref="InstanceMember"/> rows. Unlike <see cref="ToWpf"/>,
    /// these rows aren't backed by a real <see cref="StateReferencingInstanceMember"/> - they're
    /// ad hoc synthetic rows (a category's "remove from category" button, a behavior's synthetic
    /// property), so a plain <see cref="InstanceMember"/> wired to the descriptor's delegates is
    /// enough.
    /// </summary>
    private List<MemberCategory> ToWpfSynthetic(List<SyntheticCategoryDescriptor> descriptors)
    {
        var categories = new List<MemberCategory>();
        foreach (var descriptor in descriptors)
        {
            var category = new MemberCategory(descriptor.Name);

            foreach (var row in descriptor.Members)
            {
                category.Members.Add(CreateInstanceMember(row));
            }

            categories.Add(category);
        }
        return categories;
    }

    /// <summary>Materializes one headless <see cref="SyntheticVariableRow"/> into a plain <see cref="InstanceMember"/>.</summary>
    private static InstanceMember CreateInstanceMember(SyntheticVariableRow row)
    {
        var instanceMember = new SyntheticInstanceMember(row.IsDefault, row.ResetToDefault)
        {
            Name = row.Name,
            DetailText = row.DetailText
        };
        if (row.IsReadOnly)
        {
            instanceMember.IsReadOnly = true;
        }
        instanceMember.CustomGetTypeEvent += (_) => row.ValueType;
        instanceMember.CustomGetEvent += (_) => row.Get();
        if (row.Set != null)
        {
            instanceMember.CustomSetPropertyEvent += (_, args) => row.Set(args.Value);
        }
        if (row.CustomOptions != null)
        {
            instanceMember.CustomOptions = row.CustomOptions;
        }
        if (row.PreferredDisplayerKindOverride == VariableDisplayerKind.RemoveButton)
        {
            instanceMember.PreferredDisplayer = typeof(GumDisplayers.RemoveButton);
        }

        return instanceMember;
    }

    private List<MemberCategory> GetMemberCategoriesForState(ElementSave instanceOwner, InstanceSave? instance, StateSave stateSave, StateSaveCategory? stateSaveCategory)
    {
        var descriptors = mPropertyGridDisplayer.GetCategories(instanceOwner, instance, stateSave, stateSaveCategory);
        var categories = ToWpf(descriptors);

        foreach (var category in categories)
        {
            var enumerable = category.Members.OrderBy(item => ((StateReferencingInstanceMember)item).SortValue).ToList();
            category.Members.Clear();

            foreach (var value in enumerable)
            {
                category.Members.Add(value);
            }
        }

        CustomizeVariables(categories, stateSave, instanceOwner, instance);

        return categories;
    }

    private void CustomizeVariables(List<MemberCategory> categories, StateSave stateSave, ElementSave element, InstanceSave? instance)
    {
        // Hack! I would like to have this set by variables, but that's going to require a ton
        // of refatoring. We need to move off of the intermediate PropertyDescriptor class.
        AdjustStringPreferredDisplayer(categories, stateSave, instance);

        _compositeMemberLogic.Apply(categories, element, instance);

        UpdateFileFilters(categories, element, instance);

        AdjustFontSourceToggle(categories, stateSave, instance);

        AdjustDropshadowFontGeneratorWarning(categories, element, instance);

        AdjustShaderParameters(categories, instance);
    }

    /// <summary>
    /// Replaces the saved <c>ShaderParameters</c> text row with one row per parameter the container's
    /// shader declares, read from the effect the editor compiled for it. With no shader, or one that
    /// failed to compile, no rows are shown and the saved values are kept.
    /// </summary>
    internal void AdjustShaderParameters(List<MemberCategory> categories, InstanceSave? instance)
    {
        IReadOnlyList<ShaderParameterInfo> parameters = GetShaderParameters(instance);
        _shaderParametersSignature = GetShaderParametersSignature(parameters);

        MemberCategory? category = categories.FirstOrDefault(item => item.Name == "Rendering");
        StateReferencingInstanceMember? textMember = category?.Members
            .OfType<StateReferencingInstanceMember>()
            .FirstOrDefault(item => item.RootVariableName == "ShaderParameters");
        if (category == null || textMember == null)
        {
            return;
        }

        int index = category.Members.IndexOf(textMember);
        category.Members.RemoveAt(index);

        ElementSave? element = instance?.ParentContainer ?? _selectedState.SelectedElement;
        StateSave? stateSave = (element == _selectedState.SelectedElement ? _selectedState.SelectedStateSave : null) ?? element?.DefaultState;
        string? shaderFile = instance == null ? null : stateSave?.GetValueRecursive(instance.Name + ".SourceShaderFile") as string;

        foreach (ShaderParameterInfo parameter in parameters)
        {
            List<InstanceMember> variableMembers = instance != null && stateSave != null && element != null
                ? CreateShaderParameterVariableMembers(parameter, shaderFile, instance, element, stateSave, textMember.Entry)
                : new List<InstanceMember>();

            if (variableMembers.Count > 0)
            {
                foreach (InstanceMember variableMember in variableMembers)
                {
                    category.Members.Insert(index, variableMember);
                    index++;
                }
                continue;
            }

            // A parameter no variable name can stand for stays on the saved text.
            // Written through the entry: a read-only text member has no setter, and Make Default can still shorten the text.
            foreach (SyntheticVariableRow row in ShaderParameterRows.Build(
                new[] { parameter }, () => textMember.Value as string,
                text => textMember.Entry.SetValue(textMember.Entry.Instance, text, VariablePropertyCommitType.Full)))
            {
                InstanceMember member = CreateInstanceMember(row);
                member.IsReadOnly = textMember.IsReadOnly;
                member.SupportsMakeDefault = textMember.SupportsMakeDefault;
                category.Members.Insert(index, member);
                index++;
            }
        }
    }

    /// <summary>
    /// The rows for a shader parameter, each backed by a real saved variable: one row for a single valued parameter
    /// (<c>Instance.&lt;shader file&gt;_&lt;Parameter&gt;</c>), one per component for a float vector
    /// (<c>Instance.&lt;shader file&gt;_&lt;Parameter&gt;__X</c>). Empty when Gum fills the parameter in itself, no
    /// variable name can stand for it (no shader file, or an unsupported parameter name), or it is a vector that is not
    /// a float.
    /// </summary>
    private List<InstanceMember> CreateShaderParameterVariableMembers(ShaderParameterInfo parameter, string? shaderFile,
        InstanceSave instance, ElementSave element, StateSave stateSave, VariableGridEntry textEntry)
    {
        List<InstanceMember> members = new List<InstanceMember>();
        bool isVector = parameter.Count > 1;
        if (parameter.Count < 1 || ShaderParameterRows.IsHiddenParameter(parameter) || string.IsNullOrEmpty(shaderFile) ||
            !ShaderVariableNaming.IsSupportedParameterName(parameter.Name) ||
            (isVector && (parameter.Kind != ShaderParameterKind.Float || parameter.Count > ShaderParameterMarker.MaximumComponentCount)))
        {
            return members;
        }

        string legacyTextName = instance.Name + ".ShaderParameters";
        // Which of the instance's variables a reference sets, keyed by the instance relative name, as for ordinary rows.
        ElementSave? instanceElement = _objectFinder.GetElementSave(instance);
        Dictionary<string, string> setByReference = instanceElement == null
            ? new Dictionary<string, string>()
            : ElementSaveDisplayer.GetVariablesSetThroughReferences(instanceElement, stateSave, instance.Name + ".VariableReferences");
        if (!isVector)
        {
            members.Add(CreateShaderParameterVariableMember(
                new ShaderParameterVariableBinding(parameter, legacyTextName),
                ShaderVariableNaming.GetVariableName(shaderFile, parameter.Name),
                parameter.Name, instance, element, stateSave, textEntry, setByReference));
            return members;
        }

        Func<int, string> getComponentName = componentIndex => instance.Name + "." +
            ShaderVariableNaming.GetVariableName(shaderFile, parameter.Name, componentIndex, parameter.Count);
        List<InstanceMember> components = new List<InstanceMember>();
        List<ShaderParameterVariableBinding> bindings = new List<ShaderParameterVariableBinding>();
        List<string> rootNames = new List<string>();
        for (int i = 0; i < parameter.Count; i++)
        {
            ShaderParameterVariableBinding binding = new ShaderParameterVariableBinding(parameter, legacyTextName, i, getComponentName);
            bindings.Add(binding);
            rootNames.Add(ShaderVariableNaming.GetVariableName(shaderFile, parameter.Name, i, parameter.Count));
            components.Add(CreateShaderParameterVariableMember(
                binding, rootNames[i], ShaderParameterRows.GetComponentRowName(parameter, i), instance, element, stateSave, textEntry,
                setByReference, displayName: ShaderParameterRows.GetComponentLabel(i), showDetail: false));
        }

        // One row for the whole parameter; the components keep their own members for the fields inside it.
        CompositeInstanceMember row = _shaderVectorRow.Create(parameter.Name, components, bindings, rootNames, instance);
        // The row says once what sets any component, like the color and corner radius rows do.
        List<ShaderRowDetail> details = rootNames
            .Select(rootName => GetShaderRowDetail(rootName, setByReference.GetValueOrDefault(rootName), instance, element, stateSave))
            .ToList();
        List<string> referenceLines = details
            .SelectMany(detail => detail.ReferenceLines)
            .Distinct()
            .ToList();
        List<ShaderRowDetail> referenced = details.Where(detail => detail.ReferenceLines.Count > 0).ToList();
        // Each category links to its first state, in category order, that sets any component.
        List<CategorySetting> settings = InheritedCategories.GetCategories(element)
            .Select(category => details.SelectMany(detail => detail.Settings)
                .Where(setting => setting.Category == category)
                .OrderBy(setting => category.States.IndexOf(setting.FirstState))
                .FirstOrDefault())
            .OfType<CategorySetting>()
            .ToList();
        List<StateSaveCategory> settingCategories = settings.Select(setting => setting.Category).ToList();
        string? text = SubtextLogic.AppendSetBy(referenceLines.Count > 0 ? string.Join("\n", referenceLines) : null, settingCategories);
        row.DetailText = text;
        row.MoreDetailLinks = _referenceLinkLogic.GetCategoryLinks(settings, row.Name, text);
        row.MarkerColorName = CategoryColors.GetFirstName(settingCategories);
        if (referenced.Count == 1)
        {
            row.DetailLink = referenced[0].Link;
            row.DetailAction = referenced[0].Action;
        }
        members.Add(row);
        return members;
    }

    /// <summary>What a shader parameter row's detail says about the variable that backs it.</summary>
    /// <param name="ReferenceLines">"Set by &lt;source&gt;" and the reference status note, when a reference sets the variable.</param>
    /// <param name="Settings">The categories with a state that sets the variable, each with the first such state.</param>
    private sealed record ShaderRowDetail(List<string> ReferenceLines, DetailTextLink? Link, DetailTextLink? Action,
        List<CategorySetting> Settings)
    {
        public List<StateSaveCategory> SettingCategories => Settings.Select(setting => setting.Category).ToList();
    }

    // The same lines, link and unlink action an ordinary row gets (ElementSaveDisplayer): the reference first, then the
    // categories setting the variable.
    private ShaderRowDetail GetShaderRowDetail(string rootName, string? referenceSource, InstanceSave instance,
        ElementSave element, StateSave stateSave)
    {
        List<string> referenceLines = new List<string>();
        DetailTextLink? link = null;
        DetailTextLink? action = null;
        if (referenceSource != null)
        {
            string? caption = ElementSaveDisplayer.SetByCaption(referenceSource);
            if (caption != null)
            {
                referenceLines.Add(caption);
                link = _referenceLinkLogic.GetLink(referenceSource, element);
                action = _referenceLinkLogic.GetUnlinkAction(rootName, instance, element, stateSave);
            }
            string? note = _referenceStatusLogic.GetNote(rootName, instance, element, stateSave);
            if (!string.IsNullOrEmpty(note))
            {
                referenceLines.Add(note);
            }
        }
        return new ShaderRowDetail(referenceLines, link, action,
            SubtextLogic.GetCategorySettings(rootName, element, instance));
    }

    /// <param name="rootName">The instance relative variable name (<c>Outline_Thickness</c>).</param>
    /// <param name="textEntry">The row of the <c>ShaderParameters</c> text, whose lock the parameter's row shares.</param>
    /// <param name="setByReference">The right side of the reference setting each instance relative variable.</param>
    /// <param name="showDetail">False for a vector component, whose row shows the detail once for every component.</param>
    private InstanceMember CreateShaderParameterVariableMember(ShaderParameterVariableBinding binding, string rootName,
        string rowName, InstanceSave instance, ElementSave element, StateSave stateSave, VariableGridEntry textEntry,
        Dictionary<string, string> setByReference, string? displayName = null, bool showDetail = true)
    {
        // Like an ordinary row, a reference makes the row read only.
        bool isSetByReference = setByReference.TryGetValue(rootName, out string? referenceSource);
        VariableGridEntry entry = new VariableGridEntry(
            attributes: null,
            converter: null,
            componentType: binding.ValueType,
            isReadOnly: textEntry.IsReadOnly || isSetByReference,
            isAssignedByReference: isSetByReference,
            isVariable: true,
            stateSave,
            stateSaveCategory: null,
            instance.Name + "." + rootName,
            instance,
            element,
            _selectedState,
            _undoManager,
            _guiCommands,
            _fileCommands,
            _setVariableLogic,
            _wireframeObjectManager,
            _pluginManager,
            _hotkeyManager,
            _deleteVariableService,
            _exposeVariableService,
            _editVariableService,
            _typeManager,
            _clipboardService)
        {
            Lock = textEntry.Lock,
            ShaderBinding = binding,
            GridName = rowName,
            DisplayName = displayName ?? rowName,
        };
        entry.DefaultValueFallback = () => binding.GetFallbackValue(stateSave);

        if (showDetail)
        {
            ShaderRowDetail detail = GetShaderRowDetail(rootName, referenceSource, instance, element, stateSave);
            entry.DetailText = SubtextLogic.AppendSetBy(
                detail.ReferenceLines.Count > 0 ? string.Join("\n", detail.ReferenceLines) : null, detail.SettingCategories);
            entry.DetailLink = detail.Link;
            entry.DetailAction = detail.Action;
            entry.MoreDetailLinks = _referenceLinkLogic.GetCategoryLinks(detail.Settings, rowName, entry.DetailText);
            entry.CategoryColorName = CategoryColors.GetFirstName(detail.SettingCategories);
        }

        return new StateReferencingInstanceMember(entry);
    }

    // The parameters the last-built rows were made from, so a shader that finishes compiling after the
    // grid was built (the editor creates its objects after the selection event) is noticed.
    private string _shaderParametersSignature = "";

    private IReadOnlyList<ShaderParameterInfo> GetShaderParameters(InstanceSave? instance)
    {
        GraphicalUiElement? representation = instance == null ? null : _wireframeObjectManager.GetRepresentation(instance);
        object? effect = (representation?.RenderableComponent as IRenderTargetRenderable)?.RenderTargetEffect;
        return ShaderParameterReader.Read(effect);
    }

    // Includes each default, so a recompiled effect with the same parameters but a new default is noticed.
    // Formatted invariantly so the comparison never depends on the user's culture.
    private static string GetShaderParametersSignature(IReadOnlyList<ShaderParameterInfo> parameters) =>
        string.Join(";", parameters.Select(parameter =>
        {
            ShaderParameterValue value = parameter.DefaultValue;
            return string.Create(CultureInfo.InvariantCulture,
                $"{parameter.Name}:{parameter.Kind}:{parameter.Count}={value.Kind}:{value.Count}:{value.X}:{value.Y}:{value.Z}:{value.W}");
        }));

    /// <summary>
    /// True when the selected instance's compiled shader declares different parameters than the rows
    /// currently shown were built from, so the grid should be rebuilt. Always false for a
    /// multi-selection, which has no shader rows.
    /// </summary>
    public bool HaveShaderParametersChanged()
    {
        if (_selectedState.SelectedInstances.Count() != 1)
        {
            return false;
        }

        string current = GetShaderParametersSignature(GetShaderParameters(_selectedState.SelectedInstance));
        return current != _shaderParametersSignature;
    }

    // The saved generator, or KernSmith where bmfont.exe cannot run.
    private FontGeneratorType FontGeneratorThatRuns => FontGeneratorResolver.Resolve(
        _projectState.GumProjectSave?.FontGenerator ?? FontGeneratorType.BmFont, _operatingSystem.IsWindows);

    private readonly TextDropshadowFontGeneratorWarningLogic _textDropshadowFontGeneratorWarningLogic = new();

    internal void AdjustDropshadowFontGeneratorWarning(List<MemberCategory> categories, ElementSave element, InstanceSave? instance)
    {
        var dropshadowCategory = categories.FirstOrDefault(c => c.Name == "Dropshadow");
        if (dropshadowCategory == null)
        {
            return;
        }

        var hasDropshadowMember = dropshadowCategory.Members
            .OfType<StateReferencingInstanceMember>()
            .FirstOrDefault(m => m.RootVariableName == "HasDropshadow");
        if (hasDropshadowMember == null)
        {
            return;
        }

        var rootStandardTypeName = (instance != null
            ? _objectFinder.GetRootStandardElementSave(instance)
            : _objectFinder.GetRootStandardElementSave(element))?.Name;

        var warning = _textDropshadowFontGeneratorWarningLogic.GetWarningIfApplicable(rootStandardTypeName, FontGeneratorThatRuns);
        if (warning != null)
        {
            hasDropshadowMember.DetailText = warning;
        }
    }

    internal void UpdateFileFilters(List<MemberCategory> categories, ElementSave element, InstanceSave? instance)
    {
        foreach (var category in categories)
        {
            foreach (var member in category.Members)
            {
                var rootVariableName = (member as StateReferencingInstanceMember)?.RootVariableName;
                var filter = GetFileFilterForRootVariableName(rootVariableName);
                if (filter != null)
                {
                    SetDisplayerProperty(member, "Filter", filter);
                    SetFileChoices(member, ReferencedFileChoices.AcceptingExtensions(filter));
                    if (rootVariableName == "SourceShaderFile")
                    {
                        // The shipped shaders are listed after the project's own; picking one copies it in.
                        // Only a copy the project uses hides its shipped shader: an unused copy found in the
                        // folder stays beside it, so picking the shipped one can still offer to replace it.
                        SetDisplayerProperty(member, "BuiltInChoices", (Func<IReadOnlyList<string>, IReadOnlyList<string>>)(shown =>
                            _builtInShaderFiles.GetOffered(shown.Where(_referencedFileChoices.IsReferenced).ToList())));
                        SetDisplayerProperty(member, "ImportBuiltIn", (Func<string, string?>)_builtInShaderFiles.CopyIntoProject);
                    }
                }
                else if (rootVariableName == "SourceFile")
                {
                    // The picker has no filter here; the list offers what a committed SourceFile accepts.
                    SetFileChoices(member, file => _setVariableLogic.GetWhySourcefileIsInvalid(file, element, instance, "SourceFile") == null);
                }
            }
        }
    }

    /// <summary>
    /// Turns a file row's text box into a drop-down of the files the project already references
    /// that <paramref name="isAccepted"/> allows. The list is read when the drop-down opens.
    /// </summary>
    private void SetFileChoices(InstanceMember member, Func<string, bool> isAccepted)
    {
        SetDisplayerProperty(member, "FileChoices",
            (Func<string?, IReadOnlyList<string>>)(current => _referencedFileChoices.GetChoices(isAccepted, current)));
    }

    // A row shown for one instance is retargeted onto the next instance's entry (see
    // StateReferencingInstanceMember.Retarget), which carries its own displayer properties; setting
    // them on the member alone would lose them as soon as another instance is selected.
    private static void SetDisplayerProperty(InstanceMember member, string key, object value)
    {
        member.PropertiesToSetOnDisplayer[key] = value;
        if (member is StateReferencingInstanceMember row)
        {
            row.Entry.PropertiesToSetOnDisplayer[key] = value;
        }
    }

    private static void RemoveDisplayerProperty(InstanceMember member, string key)
    {
        member.PropertiesToSetOnDisplayer.Remove(key);
        if (member is StateReferencingInstanceMember row)
        {
            row.Entry.PropertiesToSetOnDisplayer.Remove(key);
        }
    }

    /// <summary>
    /// The file-picker <c>Filter</c> string for a variable's root name, or null if that variable
    /// has no file-browser filter to apply. <c>SourceShaderFile</c> accepts both ShadowDusk input
    /// formats (issues #4677/#4679): raw HLSL <c>.fx</c> and the lower-boilerplate <c>.slang</c>.
    /// </summary>
    internal static string? GetFileFilterForRootVariableName(string? rootVariableName) =>
        rootVariableName switch
        {
            "CustomFontFile" => "Bitmap Font Generator Font|*.fnt",
            "SourceShaderFile" => "Effect File (*.fx;*.slang;*.sksl)|*.fx;*.slang;*.sksl",
            _ => null
        };

    private static readonly string FontFileFilter = BuildFontFileFilter();

    private static string BuildFontFileFilter()
    {
        string patterns = string.Join(";", BmfcSave.FontFileExtensions.Select(extension => "*" + extension));
        return $"Font Files ({patterns})|{patterns}";
    }

    internal void AdjustFontSourceToggle(List<MemberCategory> categories, StateSave stateSave, InstanceSave? instance)
    {
        var fontCategory = categories.FirstOrDefault(c => c.Name == "Font");
        if (fontCategory == null)
        {
            return;
        }

        var fontMember = fontCategory.Members
            .OfType<StateReferencingInstanceMember>()
            .FirstOrDefault(m => m.RootVariableName == "Font");
        if (fontMember == null)
        {
            return;
        }

        // Determine current mode from the Font value
        string prefix = instance != null ? instance.Name + "." : "";
        string currentFontValue = stateSave.GetValueRecursive(prefix + "Font") as string ?? "Arial";
        bool isTtfMode = BmfcSave.IsFontFilePath(currentFontValue);

        // If currently in TTF mode, swap the Font row to FileSelectionDisplay
        if (isTtfMode)
        {
            fontMember.PreferredDisplayer = typeof(StandardDisplayers.FileSelection);
            SetDisplayerProperty(fontMember, "Filter", FontFileFilter);
            SetFileChoices(fontMember, ReferencedFileChoices.AcceptingExtensions(FontFileFilter));

            // Warn if project uses bmfont.exe, which can't handle .ttf file fonts
            if (FontGeneratorThatRuns == FontGeneratorType.BmFont)
            {
                fontMember.DetailText = FontGeneratorWarningText.CannotGenerateFromFontFiles;
            }
        }

        // Font Source only shows how Font is set, so its set marker and Make Default are Font's.
        var toggleMember = new SyntheticInstanceMember(
            isDefault: () => fontMember.IsDefault,
            resetToDefault: () => fontMember.IsDefault = true)
        {
            Name = "Font Source",
            Instance = stateSave,
            SupportsMakeDefault = fontMember.SupportsMakeDefault
        };
        toggleMember.PreferredDisplayer = typeof(StandardDisplayers.ComboBox);
        toggleMember.CustomOptions = new List<object> { "System Font", "From File" };
        toggleMember.CustomGetTypeEvent += (_) => typeof(string);
        toggleMember.CustomGetEvent += (_) => isTtfMode ? "From File" : "System Font";
        // A Font set through a variable reference (or on a locked instance) has no setter, so the
        // toggle that rewrites it must be read-only too.
        toggleMember.IsReadOnly = fontMember.IsReadOnly;
        toggleMember.CustomSetPropertyEvent += (_, args) =>
        {
            if (fontMember.IsReadOnly)
            {
                return;
            }

            string? newValue = args.Value as string;
            if (newValue == "From File" && !isTtfMode)
            {
                isTtfMode = true;
                // Swap Font row to FileSelectionDisplay
                fontMember.PreferredDisplayer = typeof(StandardDisplayers.FileSelection);
                SetDisplayerProperty(fontMember, "Filter", FontFileFilter);
                SetFileChoices(fontMember, ReferencedFileChoices.AcceptingExtensions(FontFileFilter));

                // Warn if project uses bmfont.exe
                if (FontGeneratorThatRuns == FontGeneratorType.BmFont)
                {
                    fontMember.DetailText = FontGeneratorWarningText.CannotGenerateFromFontFiles;
                }

                // Force container recreation by remove + reinsert
                int idx = fontCategory.Members.IndexOf(fontMember);
                if (idx >= 0)
                {
                    fontCategory.Members.RemoveAt(idx);
                    fontCategory.Members.Insert(idx, fontMember);
                }
            }
            else if (newValue == "System Font" && isTtfMode)
            {
                isTtfMode = false;
                // Reset Font value to a system font default
                fontMember.Value = "Arial";
                // Swap Font row back to ComboBox
                fontMember.PreferredDisplayer = null;
                RemoveDisplayerProperty(fontMember, "Filter");
                RemoveDisplayerProperty(fontMember, "FileChoices");
                fontMember.DetailText = null;

                // Force container recreation
                int idx = fontCategory.Members.IndexOf(fontMember);
                if (idx >= 0)
                {
                    fontCategory.Members.RemoveAt(idx);
                    fontCategory.Members.Insert(idx, fontMember);
                }
            }
        };

        // Insert toggle before Font member
        int fontIndex = fontCategory.Members.IndexOf(fontMember);
        fontCategory.Members.Insert(fontIndex, toggleMember);
    }

    private void AdjustStringPreferredDisplayer(List<MemberCategory> categories, StateSave stateSave, InstanceSave? instanceSave)
    {
        foreach (var category in categories)
        {
            foreach (var member in category.Members)
            {
                var isStringMember = member.PropertyType == typeof(string) &&
                    (member.CustomOptions?.Count > 0) == false;

                if (!isStringMember)
                {
                    continue;
                }

                // Standard variables resolve through ObjectFinder. Behavior FormsProperties
                // (e.g. ToolTip) aren't a project-defined variable, so the lookup returns
                // null — fall back to the trailing identifier of the member's qualified name.
                var baseVariable = stateSave.ParentContainer is { } stateOwner
                    ? ObjectFinder.Self.GetRootVariable(member.Name, stateOwner)
                    : null;
                var rootName = baseVariable?.Name ?? GetTrailingName(member.Name);

                if (member.PreferredDisplayer == null && IsEligibleStringDisplayerRootName(rootName))
                {
                    ApplyLocalizedOrMultilineStringDisplayer(
                        member,
                        _localizationService.HasDatabase,
                        _localizationService.Keys.OrderBy(item => item).ToArray());
                }

                // Text previews on the canvas while it is typed, also through an exposed alias.
                if (rootName == "Text" && member.PreferredDisplayer == typeof(StandardDisplayers.MultiLineTextBox)
                    && member is StateReferencingInstanceMember { Entry: { } entry })
                {
                    entry.ValuePreview = _canvasValuePreviewService.CreatePreview(entry);
                }
            }
        }
    }

    private static string? GetTrailingName(string? qualifiedName)
    {
        if (string.IsNullOrEmpty(qualifiedName))
        {
            return qualifiedName;
        }
        int lastDot = qualifiedName.LastIndexOf('.');
        return lastDot < 0 ? qualifiedName : qualifiedName.Substring(lastDot + 1);
    }

    // Variables eligible for the localization-key dropdown / multi-line editor pair.
    // Both code paths share the same UX: a project with a localization database surfaces
    // a sorted, editable combo of keys; without one, authors get a multi-line text box.
    internal static bool IsEligibleStringDisplayerRootName(string? rootName)
    {
        return rootName == "Text" || rootName == "ToolTip";
    }

    internal static void ApplyLocalizedOrMultilineStringDisplayer(
        InstanceMember member,
        bool hasLocalizationDatabase,
        IEnumerable<string> sortedKeys)
    {
        if (hasLocalizationDatabase)
        {
            member.PreferredDisplayer = typeof(StandardDisplayers.ComboBox);
            member.PropertiesToSetOnDisplayer["IsEditable"] = true;
            // string[] -> IList<object> via array covariance (matches the prior
            // _localizationService.Keys.OrderBy(...).ToArray() assignment).
            member.CustomOptions = sortedKeys.ToArray();
        }
        else
        {
            member.PreferredDisplayer = typeof(StandardDisplayers.MultiLineTextBox);
        }
    }



    private static bool HasReferenceLines(ElementSave? element, InstanceSave? instance)
    {
        return element?.DefaultState is { } state && ReferenceListDeclaration.FindAll(
            state, instance?.Name, instance == null ? null : ObjectFinder.Self.GetElementSave(instance), ObjectFinder.Self).Count > 0;
    }

    internal void HandleVariableSet(ElementSave? element, InstanceSave? instance, string strippedName, object? oldValue,
        bool isFullCommit)
    {
        if (NeedsRebuildAfter(element, instance, strippedName, isFullCommit))
        {
            RefreshEntireGrid(force: true);
        }
    }

    /// <summary>
    /// Whether setting this variable changes more of the grid than its values: which rows there are, or what their
    /// notes say.
    /// </summary>
    internal bool NeedsRebuildAfter(ElementSave? element, InstanceSave? instance, string strippedName, bool isFullCommit)
    {
        if (strippedName == "VariableReferences")
        {
            return true;
        }
        if (isFullCommit && HasReferenceLines(element, instance))
        {
            // A reference row's note depends on the values it reads, so a commit on an element
            // with references rebuilds the grid to recompute it (#7512). Only the full commit: a
            // rebuild on a drag tick destroys the row being dragged.
            return true;
        }
        // Rebuilding the grid on an intermediate tick of a drag destroys the row being dragged,
        // breaking its mouse capture. The full commit that ends the drag does the rebuild.
        if (isFullCommit && _selectedState.SelectedStateCategorySave != null && _selectedState.SelectedStateSave != null)
        {
            // If setting a value on a variable in a category, the variable may be newly-added to the state.
            // If we don't already indicate that this is set by this category, we should update the grid immediately:
            var nameToSearchFor = strippedName;
            if(instance != null)
            {
                nameToSearchFor = instance.Name + "." + strippedName;
            }

            var existingSrim = mVariablesDataGrid.GetInstanceMember(nameToSearchFor);

            if(existingSrim != null)
            {
                var alreadyShowsSetBy = 
                    // We could get even more specific here, but doing so may
                    // result in the app breaking if we change how we display it
                    // so...this is good enough for now, should handle the most common cases:
                    existingSrim.DetailText?.Contains("Set by") == true;
                return !alreadyShowsSetBy;
            }
        }
        return false;
    }

    //private void ReactIfChangedMemberIsAnimation(ElementSave parentElement, string changedMember, object oldValue, out bool saveProject)
    //{
    //    const string sourceFileString = "SourceFile";
    //    if (changedMember == sourceFileString)
    //    {
    //        StateSave stateSave = _selectedState.SelectedStateSave;

    //        string value = (string)stateSave.GetValueRecursive(sourceFileString);

    //        if (!FileManager.IsRelative)
    //        {

    //        }

    //        saveProject = true;
    //    }

    //    saveProject = false;
    //}

    /// <summary>
    /// Called when the user clicks the "Make Default" menu item
    /// </summary>
    /// <param name="variableName">The variable to make default.</param>
}
