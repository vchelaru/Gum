using Gum.Diagnostics;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Messages;
using Gum.Plugins.BaseClasses;
using Gum.Reflection;
using Gum.Services;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel.Composition;

namespace Gum.Plugins.Errors;

/// <summary>
/// The Errors tab, shared by both heads: keeps <see cref="AllErrorsViewModel"/> in step with the
/// selected element. Each head supplies the tab's view and its error-count header (TabViewRegistry).
/// </summary>
[Export(typeof(PluginBase))]
public class MainErrorsPlugin : CorePriorityPlugin
{
    #region Fields/Properties

    private readonly IErrorChecker _errorChecker;
    private readonly IMessenger _messenger;
    private readonly ISelectedState _selectedState;
    private readonly IClipboardService _clipboardService;
    private readonly IFileSystemRevealService _fileSystemRevealService;
    private readonly IProjectState _projectState;
    private readonly IDispatcher _dispatcher;
    private readonly IProjectFontWarmUp? _fontWarmUp;
    // Null when built without a change version (tests): the check then runs in one block.
    private readonly BackgroundProjectErrorCheck? _backgroundCheck;
    private readonly Gum.Logic.FileWatch.IFileWatchManager _fileWatchManager;
    private AllErrorsViewModel _viewModel = null!;

    // The project-level rows (#5262), listed whatever is selected. Finding them walks the whole
    // project, so they are cached here and refreshed only on load, save and file changes.
    private ErrorViewModel[] _projectErrors = [];
    private bool _isProjectErrorRefreshPending;

    // Elements other than the selected one whose variables changed through a variable reference
    // (#5541), checked once after the commit so the tree's "!" follows without replacing the tab.
    private readonly HashSet<ElementSave> _pendingUnselectedElements;

    /// <summary>The project check that runs partly off the UI thread; null when it runs in one block.</summary>
    internal BackgroundProjectErrorCheck? BackgroundCheck => _backgroundCheck;

    #endregion

    [ImportingConstructor]
    public MainErrorsPlugin(IErrorChecker errorChecker, IMessenger messenger, ISelectedState selectedState,
        IClipboardService clipboardService, IFileSystemRevealService fileSystemRevealService, IProjectState projectState,
        IDispatcher dispatcher, Gum.Logic.FileWatch.IFileWatchManager fileWatchManager,
        IProjectFontWarmUp? fontWarmUp = null, IProjectChangeVersion? changeVersion = null)
    {
        _fontWarmUp = fontWarmUp;
        _backgroundCheck = changeVersion == null
            ? null
            : new BackgroundProjectErrorCheck(errorChecker, changeVersion, dispatcher, () => projectState.GumProjectSave);
        _fileWatchManager = fileWatchManager;
        _errorChecker = errorChecker;
        _messenger = messenger;
        _selectedState = selectedState;
        _clipboardService = clipboardService;
        _fileSystemRevealService = fileSystemRevealService;
        _projectState = projectState;
        _dispatcher = dispatcher;
        _pendingUnselectedElements = new HashSet<ElementSave>();
    }

    public override void StartUp()
    {
        _viewModel = new AllErrorsViewModel(_clipboardService, _fileSystemRevealService);

        _messenger.Register<RequestErrorRefreshMessage>(
            this,
            (_, message) => HandleErrorRefreshRequest(message));

        // Each head resolves the view model to its own view and count header (TabViewRegistry).
        _tabManager.AddControl(_viewModel, "Errors", TabLocation.RightBottom);

        AssignEvents();
    }

    private void HandleErrorRefreshRequest(RequestErrorRefreshMessage message)
    {
        if (message.RequestingPlugin != null)
        {
            // Plugin rows are project-wide, so they refresh whatever is selected (#5272).
            _viewModel.Errors.RemoveAll(item => item.OwnerPlugin == message.RequestingPlugin);
            _viewModel.Errors.AddRange(_errorChecker.GetPluginErrors(message.RequestingPlugin));
        }
        else
        {
            UpdateErrorsForElement(_selectedState.SelectedElement);
            if (message.IncludesProject)
            {
                ScheduleProjectErrorRefresh();
            }
        }
    }

    private void AssignEvents()
    {
        this.ElementSelected += HandleElementSelected;
        this.ElementReloaded += HandleElementReloaded;
        this.ElementImported += HandleElementImported;
        this.InstanceSelected += HandleInstanceSelected;

        this.InstanceAdd += HandleInstanceAdd;
        this.InstanceDelete += HandleInstanceDelete;
        this.VariableSet += HandleVariableSet;
        this.VariableSetThroughReference += HandleVariableSetThroughReference;
        this.VariableSetBatchCompleted += CheckChangedElement;
        this.VariableRemovedFromCategory += HandleVariableRemovedFromCategory;
        this.BehaviorReferencesChanged += HandleBehaviorReferencesChanged;
        // A line can name the deleted state or category.
        this.StateDelete += _ => UpdateErrorsForElement(_selectedState.SelectedElement);
        this.CategoryDelete += _ => UpdateErrorsForElement(_selectedState.SelectedElement);
        // An undo restores variables without a VariableSet for the selected element, so the rows
        // an edit added (a missing file) would stay until some other refresh.
        this.AfterUndo += HandleAfterUndo;

        this.ProjectLoad += HandleProjectLoad;
        this.AfterProjectSave += _ => ScheduleProjectErrorRefresh();
        // The pass walks the whole project (most of a second on a large one), so a file the project cannot be
        // affected by (the tool's own event export, a build's output) does not queue it.
        this.ReactToFileChanged += file =>
        {
            if (_fileWatchManager.IsRelevantToProject(file))
            {
                ScheduleProjectErrorRefresh();
            }
        };
    }

    private void HandleProjectLoad(GumProjectSave project)
    {
        // The previous project's rows must not show while the new project's pass is queued.
        _projectErrors = [];
        // A load deselects everything.
        UpdateErrorsForElement(null);
        ScheduleProjectErrorRefresh();
    }

    /// <summary>
    /// Queues one project-level pass on the UI thread; a burst of notifications (a branch switch
    /// changes many files in one flush) runs it once. Element edits don't queue one: a pass walks
    /// the whole project on the UI thread (hundreds of milliseconds for an 80-element project), so a
    /// row an element edit adds or clears (a font's page files, an .achx's frames) updates on the
    /// next project save, file change or load. That row is rare enough not to justify the cost.
    /// </summary>
    private void ScheduleProjectErrorRefresh()
    {
        if (_isProjectErrorRefreshPending)
        {
            return;
        }
        _isProjectErrorRefreshPending = true;
        // After a load, once the project's fonts are collected, so this pass doesn't collect them itself.
        if (_fontWarmUp != null)
        {
            _fontWarmUp.PostAfterWarmUp(RefreshProjectErrors);
        }
        else
        {
            _dispatcher.Post(RefreshProjectErrors);
        }
    }

    private void RefreshProjectErrors()
    {
        _isProjectErrorRefreshPending = false;
        if (_backgroundCheck != null)
        {
            // The disk half runs off the UI thread; the rows apply only if the project is unchanged by then.
            _backgroundCheck.Start(ApplyProjectErrors);
            return;
        }

        using IDisposable timing = StartupTiming.Time("MainErrorsPlugin RefreshProjectErrors (total)");
        ApplyProjectErrors(_projectState.GumProjectSave is { } project
            ? _errorChecker.GetProjectErrors(project)
            : []);
    }

    private void ApplyProjectErrors(ErrorViewModel[] projectErrors)
    {
        _projectErrors = projectErrors;
        UpdateErrorsForElement(_selectedState.SelectedElement);
    }

    private void HandleAfterUndo()
    {
        UpdateErrorsForElement(_selectedState.SelectedElement);
        // A step that changed only a behavior doesn't save the project, which queues the pass for every other step.
        if (_selectedState.SelectedBehavior != null)
        {
            ScheduleProjectErrorRefresh();
        }
    }

    private void HandleVariableRemovedFromCategory(string variableName, StateSaveCategory category)
    {
        // Removing a variable from a category's states can clear an error (e.g. a GUM0003
        // self-referential category state), so the Errors tab must refresh. The category
        // belongs to the currently selected element.
        UpdateErrorsForElement(_selectedState.SelectedElement);
    }

    private void HandleInstanceSelected(ElementSave? element, InstanceSave? instance)
    {
        UpdateErrorsForElement(element);
    }

    private void HandleBehaviorReferencesChanged(ElementSave element)
    {
        UpdateErrorsForElement(element);
        // GUM0054 is reported only for a behavior that some component has.
        ScheduleProjectErrorRefresh();
    }

    private void HandleVariableSet(ElementSave? element, InstanceSave? instance, string variableName, object? oldValue,
        bool isFullCommit)
    {
        // Checking an element walks its file references and reads the disk, so it waits for a
        // committed value rather than running on every tick of a drag (issue #4946).
        if (!isFullCommit)
        {
            return;
        }

        // A multi-select edit sets one variable per instance; the check covers the whole element,
        // so it runs once when the batch completes.
        if (IsVariableSetBatchOpen)
        {
            return;
        }

        UpdateErrorsForElement(element);
    }

    private void HandleVariableSetThroughReference(ElementSave? element, InstanceSave? instance, string variableName,
        object? oldValue, bool isFullCommit)
    {
        if (!isFullCommit)
        {
            return;
        }

        if (element == null || element == _selectedState.SelectedElement)
        {
            // The check runs once when the batch completes.
            if (IsVariableSetBatchOpen)
            {
                return;
            }
        }

        CheckChangedElement(element);
    }

    // The tab lists the selected element's errors; another element is checked once, later.
    private void CheckChangedElement(ElementSave? element)
    {
        if (element == null || element == _selectedState.SelectedElement)
        {
            UpdateErrorsForElement(element);
            return;
        }

        if (_pendingUnselectedElements.Add(element) && _pendingUnselectedElements.Count == 1)
        {
            _dispatcher.Post(CheckPendingUnselectedElements);
        }
    }

    private void CheckPendingUnselectedElements()
    {
        ElementSave[] elements = _pendingUnselectedElements.ToArray();
        _pendingUnselectedElements.Clear();

        if (_projectState.GumProjectSave is not { } project)
        {
            return;
        }

        // The tab lists the selected element; the check still raises ErrorsChecked for the tree.
        foreach (ElementSave element in elements)
        {
            _errorChecker.GetErrorsFor(element, project);
        }
    }

    private void HandleInstanceDelete(ElementSave? element, InstanceSave instance)
    {
        UpdateErrorsForElement(element);
    }

    private void HandleInstanceAdd(ElementSave element, InstanceSave instance)
    {
        UpdateErrorsForElement(element);
    }

    private void HandleElementReloaded(ElementSave element)
    {
        UpdateErrorsForElement(element);
    }

    private void HandleElementImported(ElementSave element)
    {
        UpdateErrorsForElement(element);
    }

    private void HandleElementSelected(ElementSave? element)
    {
        UpdateErrorsForElement(element);
    }

    private void UpdateErrorsForElement(ElementSave? element)
    {
        using ToolLog.Scope log = ToolLog.Begin("UpdateErrorsForElement");
        _viewModel.Errors.Clear();

        // Nothing to check before a project is loaded.
        if (_projectState.GumProjectSave is not { } project)
        {
            return;
        }

        var errors = _errorChecker.GetErrorsFor(element, project);

        foreach (var item in errors)
        {
            _viewModel.Errors.Add(item);
        }
        foreach (var item in _projectErrors)
        {
            _viewModel.Errors.Add(item);
        }
        foreach (var item in _errorChecker.GetPluginErrors())
        {
            _viewModel.Errors.Add(item);
        }
    }
}
