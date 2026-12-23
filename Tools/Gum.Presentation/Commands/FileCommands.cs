using Gum.Diagnostics;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Localization;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Commands;

public class FileCommands : IFileCommands
{
    private readonly ILocalizationService _localizationService;
    private readonly IFileWatchIgnoreList _fileWatchIgnoreList;
    private readonly ISelectedState _selectedState;
    private readonly Lazy<IUndoManager> _undoManager;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IOutputManager _outputManager;
    private readonly IProjectManager _projectManager;
    private readonly IProjectState _projectState;
    private readonly IPluginManager _pluginManager;
    private readonly IRecycleBinService _recycleBinService;
    private readonly IPathCaseSensitivity _pathCaseSensitivity;
    private readonly IUnsavedChangesTracker _unsavedChangesTracker;
    // Lazy: NewProjectLogic saves through IFileCommands, so a direct reference would be a
    // construction cycle.
    private readonly Lazy<INewProjectLogic> _newProjectLogicLazy;

    private INewProjectLogic _newProjectLogic => _newProjectLogicLazy.Value;

    public FileCommands(ISelectedState selectedState,
        Lazy<IUndoManager> undoManager,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        ILocalizationService localizationService,
        IOutputManager outputManager,
        IFileWatchIgnoreList fileWatchIgnoreList,
        IProjectManager projectManager,
        IProjectState projectState,
        IPluginManager pluginManager,
        IRecycleBinService recycleBinService,
        Lazy<INewProjectLogic> newProjectLogic,
        IPathCaseSensitivity pathCaseSensitivity,
        IUnsavedChangesTracker unsavedChangesTracker)
    {
        _unsavedChangesTracker = unsavedChangesTracker;
        _newProjectLogicLazy = newProjectLogic;
        _pathCaseSensitivity = pathCaseSensitivity;
        _selectedState = selectedState;
        _undoManager = undoManager;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _localizationService = localizationService;
        _fileWatchIgnoreList = fileWatchIgnoreList;
        _outputManager = outputManager;
        _projectManager = projectManager;
        _projectState = projectState;
        _pluginManager = pluginManager;
        _recycleBinService = recycleBinService;

    }

    /// <summary>
    /// Saves the current Behavior or Element
    /// </summary>

    public FilePath ProjectDirectory => FileManager.RelativeDirectory;

    public void DeleteDirectory(FilePath directory) =>
        FileManager.DeleteDirectory(directory.FullPath);

    public void ClearDirectoryContents(FilePath directory) =>
        FileManager.ClearDirectoryContents(directory.FullPath);

    public void MoveToRecycleBin(FilePath filePath) => MoveToRecycleBin(new[] { filePath }, isOneFile: true);

    public void MoveToRecycleBin(IReadOnlyList<FilePath> filePaths) => MoveToRecycleBin(filePaths, isOneFile: false);

    // Where each recycled file's undo change goes and which files stay where they are, innermost scope last.
    private readonly List<(Action<ProjectUndoChange> Sink, Func<FilePath, bool> LeaveInPlace)> _recycleSinks =
        new List<(Action<ProjectUndoChange> Sink, Func<FilePath, bool> LeaveInPlace)>();

    public IDisposable RecordRecyclesForUndo() =>
        CollectRecycles(change => _undoManager.Value.RecordProjectChange(change.Undo, change.Redo), _ => false);

    public IDisposable CollectRecycles(ICollection<ProjectUndoChange> recycled, Func<FilePath, bool> leaveInPlace) =>
        CollectRecycles(recycled.Add, leaveInPlace);

    private IDisposable CollectRecycles(Action<ProjectUndoChange> sink, Func<FilePath, bool> leaveInPlace)
    {
        (Action<ProjectUndoChange> Sink, Func<FilePath, bool> LeaveInPlace) scope = (sink, leaveInPlace);
        _recycleSinks.Add(scope);
        return new UndoLock(() => _recycleSinks.Remove(scope));
    }

    // A head's trash can fail with any exception type (e.g. Win32Exception when Linux has no gio), so
    // failures are reported here and surfaced as IOException, the one type callers handle.
    private void MoveToRecycleBin(IReadOnlyList<FilePath> filePaths, bool isOneFile)
    {
        Action<ProjectUndoChange>? sink = null;
        if (_recycleSinks.Count > 0)
        {
            (sink, Func<FilePath, bool> leaveInPlace) = _recycleSinks[^1];
            filePaths = filePaths.Where(filePath => !leaveInPlace(filePath)).ToList();
            if (filePaths.Count == 0)
            {
                return;
            }
        }
        List<RecycledFile> recycled = sink != null
            ? filePaths.Select(RecycledFile.Capture).OfType<RecycledFile>().ToList()
            : new List<RecycledFile>();
        try
        {
            if (isOneFile)
            {
                _recycleBinService.MoveToRecycleBin(filePaths[0]);
            }
            else
            {
                _recycleBinService.MoveToRecycleBin(filePaths);
            }
            foreach (RecycledFile file in recycled)
            {
                sink!(new ProjectUndoChange(
                    () => file.Restore(_fileWatchIgnoreList, _outputManager),
                    () => file.RecycleAgain(MoveToRecycleBin)));
            }
        }
        catch (Exception exception)
        {
            string files = string.Join(", ", filePaths.Select(filePath => filePath.FullPath));
            _outputManager.AddError($"Could not move to the recycle bin: {files}\n{exception.Message}");
            if (exception is IOException)
            {
                throw;
            }
            throw new IOException(exception.Message, exception);
        }
    }

    public string[] GetFiles(string path) => System.IO.Directory.GetFiles(path);

    public string[] GetFiles(string path, string searchPattern, SearchOption searchOption) =>
        System.IO.Directory.GetFiles(path, searchPattern, searchOption);

    public string ReadAllText(string path) => System.IO.File.ReadAllText(path);

    public void MoveDirectory(string source, string destination)
    {
        // A rename that only changes casing (e.g. "GameMenuScreens" -> "gamemenuscreens") points
        // source and destination at the same physical directory on a case-insensitive filesystem
        // (Windows/macOS). The general merge-into-destination logic below no-ops the "create" and
        // "move each file into itself" steps, then throws on the final Directory.Delete(source)
        // because the directory is still non-empty. Directory.Move handles this case correctly.
        // On a case-sensitive file system the two are separate folders and merge like any other.
        bool isSameDirectoryDifferentCase =
            string.Equals(NormalizeDirectoryPath(source), NormalizeDirectoryPath(destination), _pathCaseSensitivity.GetComparison(source));

        if (isSameDirectoryDifferentCase)
        {
            Directory.Move(source, destination);
            return;
        }

        Directory.CreateDirectory(destination);

        // Move files
        foreach (string file in Directory.GetFiles(source))
        {
            string destFile = Path.Combine(destination, Path.GetFileName(file));
            File.Move(file, destFile, overwrite: true); // .NET 6+
        }

        // Move subdirectories recursively
        foreach (string dir in Directory.GetDirectories(source))
        {
            string destDir = Path.Combine(destination, Path.GetFileName(dir));
            MoveDirectory(dir, destDir);
        }

        // Clean up empty source directory
        Directory.Delete(source);
    }

    private static string NormalizeDirectoryPath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public void SaveEmbeddedResource(Assembly assembly, string resourceName, string targetFileName) =>
                FileManager.SaveEmbeddedResource(assembly, resourceName, targetFileName);

    public void TryAutoSaveCurrentObject()
    {
        if(_selectedState.SelectedBehavior != null)
        {
            TryAutoSaveBehavior(_selectedState.SelectedBehavior);
        }
        else
        {
            TryAutoSaveCurrentElement();
        }
    }

    public void TryAutoSaveCurrentElement()
    {
        TryAutoSaveElement(_selectedState.SelectedElement);
    }


    public void TryAutoSaveElement(ElementSave? elementSave)
    {
        if (elementSave == null || _projectManager.IsNotifyingProjectLoad)
        {
            return;
        }
        _undoManager.Value.CompleteEditedCategories(elementSave);
        // A successful save clears the mark; a failed one (read-only file, missing source) keeps it.
        _unsavedChangesTracker.MarkUnsaved(elementSave);
        if (_projectManager.AutoSave)
        {
            if (_deferredAutoSaves != null)
            {
                DeferAutoSave(_deferredAutoSaves, elementSave);
                return;
            }
            SaveElement(elementSave);
        }
    }

    // Elements and behaviors.
    private HashSet<IInstanceContainer>? _deferredAutoSaves;
    // Those of _deferredAutoSaves that were in the project when an edit asked for the save.
    private readonly HashSet<IInstanceContainer> _deferredInProject = new HashSet<IInstanceContainer>();

    public IDisposable BeginAutoSaveBatch()
    {
        if (_deferredAutoSaves != null)
        {
            // Nested: the outermost scope saves.
            return new BatchScope(() => { });
        }

        _deferredAutoSaves = new HashSet<IInstanceContainer>();
        return new BatchScope(() =>
        {
            HashSet<IInstanceContainer> pending = _deferredAutoSaves;
            _deferredAutoSaves = null;
            HashSet<IInstanceContainer> wereInProject = _deferredInProject.ToHashSet();
            _deferredInProject.Clear();
            foreach (IInstanceContainer container in pending)
            {
                // Deleted during the batch: writing it would bring its file back.
                if (!wereInProject.Contains(container) || IsInProject(container))
                {
                    TryAutoSaveObject(container);
                }
            }
        });
    }

    private void DeferAutoSave(HashSet<IInstanceContainer> deferred, IInstanceContainer container)
    {
        if (deferred.Add(container) && IsInProject(container))
        {
            _deferredInProject.Add(container);
        }
    }

    private bool IsInProject(IInstanceContainer container) => _projectState.GumProjectSave is { } project && container switch
    {
        ElementSave element => project.AllElements.Contains(element),
        BehaviorSave behavior => project.Behaviors.Contains(behavior),
        _ => false,
    };

    private sealed class BatchScope : IDisposable
    {
        private Action? _onDispose;

        public BatchScope(Action onDispose) => _onDispose = onDispose;

        public void Dispose()
        {
            Action? onDispose = _onDispose;
            _onDispose = null;
            onDispose?.Invoke();
        }
    }

    public void TryAutoSaveBehavior(BehaviorSave behavior)
    {
        if (behavior == null || _projectManager.IsNotifyingProjectLoad)
        {
            return;
        }
        // As for elements, a successful save clears the mark.
        _unsavedChangesTracker.MarkUnsaved(behavior);
        if (_projectManager.AutoSave)
        {
            if (_deferredAutoSaves != null)
            {
                DeferAutoSave(_deferredAutoSaves, behavior);
                return;
            }
            _undoManager.Value.RecordUndo();
            ForceSaveBehavior(behavior);
        }
        else
        {
            ToolLog.Write("SaveBehavior.skipped", detail: $"{behavior.Name}: Auto Save is off");
        }
    }

    // object could be an IStateContainer or IInstanceContainer,
    // and if we have 2 functions, one for each, this causes ambiguous references
    public void TryAutoSaveObject(object objectToSave)
    {
        if(objectToSave is ElementSave elementSave)
        {
            TryAutoSaveElement(elementSave);
        }
        if(objectToSave is BehaviorSave behaviorSave)
        {
            TryAutoSaveBehavior(behaviorSave);
        }
    }


    public async Task NewProjectAsync()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        await _newProjectLogic.CreateNewProjectAsync();

        _guiCommands.RefreshStateTreeView();
        _guiCommands.RefreshVariables();
    }

    public async Task CloseProjectAsync()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        await _newProjectLogic.CloseProjectAsync();

        _guiCommands.RefreshStateTreeView();
        _guiCommands.RefreshVariables();
    }

    /// <summary>
    /// Attempts to save the project (gumx) and optionally all contained elements.
    /// Does not save if auto save is turned off, or if there were errors loading the
    /// project.
    /// </summary>
    /// <param name="forceSaveContainedElements">Whether to also save all elements.</param>
    /// <returns>Whether a save occurred.</returns>
    public bool TryAutoSaveProject(bool forceSaveContainedElements = false)
    {
        // What a plugin fills in while the project opens is written by the next real save (#5412).
        if (_projectManager.IsNotifyingProjectLoad)
        {
            LogProjectSave("skipped, the project is still opening");
            return false;
        }
        // A successful save clears the mark (ProjectManager.SaveProject).
        if (_projectState.GumProjectSave is { } project)
        {
            _unsavedChangesTracker.MarkUnsaved(project);
        }
        if (_projectManager.AutoSave && !_projectManager.HaveErrorsOccurredLoadingProject)
        {
            return SaveProjectAndReport(forceSaveContainedElements);
        }
        LogProjectSave(_projectManager.AutoSave ? "skipped, the project loaded with errors" : "skipped, Auto Save is off");
        return false;
    }

    private void LogProjectSave(string outcome)
    {
        if (ToolLog.IsEnabled)
        {
            ToolLog.Write("project.save", detail: $"{outcome}: {_projectState.GumProjectSave?.FullFileName ?? "(never saved)"}");
        }
    }

    public void ForceSaveProject(bool forceSaveContainedElements = false) => SaveProjectAndReport(forceSaveContainedElements);

    // Whether the project was saved. A failure is shown in a dialog.
    private bool SaveProjectAndReport(bool forceSaveContainedElements)
    {
        _undoManager.Value.FinishOpenGesture("project save");
        if (_projectManager.HaveErrorsOccurredLoadingProject)
        {
            _dialogService.ShowMessage("Cannot save project because of earlier errors");
            return false;
        }

        var succeeded = _projectManager.SaveProject(forceSaveContainedElements);
        LogProjectSave(succeeded ? "saved" : "failed or canceled");

        if (string.IsNullOrEmpty(_projectState.GumProjectSave?.FullFileName))
        {
            // The user most likely canceled the save, as such, we have no filename
            // Do nothing, do not error.
            return false;
        }

        if (!succeeded)
        {
            _dialogService.ShowMessage("Cannot save project because of earlier errors");
            return false;
        }

        _outputManager.AddOutput("Saved Gum project to " + _projectState.GumProjectSave.FullFileName);

        if (forceSaveContainedElements)
        {
            // The project save writes no behaviors, so with Auto Save off a behavior edit would
            // otherwise never reach disk (#5387). Only here, where the user saves everything: the
            // re-save a project gets on load must not rewrite behavior files other projects share.
            // A linked behavior's save re-saves the project, so iterate a copy.
            foreach (BehaviorSave behavior in _projectState.GumProjectSave.Behaviors.ToList())
            {
                if (behavior != null && !behavior.IsSourceFileMissing)
                {
                    ForceSaveBehavior(behavior);
                }
            }
        }

        CreateDefaultFontCharacterFile();
        return true;
    }

    /// <summary>Shown when Save Project or Save All is asked for with no project loaded.</summary>
    public const string NoProjectToSaveMessage =
        "There is no project loaded.  Either load a project or create a new project before saving";

    /// <inheritdoc/>
    public void SaveAll()
    {
        if (_projectState.GumProjectSave == null)
        {
            _dialogService.ShowMessage(NoProjectToSaveMessage);
            return;
        }

        ForceSaveProject(forceSaveContainedElements: true);
    }

    /// <inheritdoc/>
    public bool ConfirmDiscardUnsavedChanges()
    {
        // Its change is one of those asked about, and the project it edits is about to go.
        _undoManager.Value.FinishOpenGesture("project close");
        if (_projectState.GumProjectSave is not { } project || !_unsavedChangesTracker.HasAnyUnsavedChanges(project))
        {
            return true;
        }

        string projectName = string.IsNullOrEmpty(project.FullFileName)
            ? "the new project"
            : Path.GetFileNameWithoutExtension(project.FullFileName);
        MessageDialogResult result = _dialogService.ShowMessage(
            $"Save changes to \"{projectName}\"?\n\nChanges that are not saved will be lost.",
            UnsavedChangesTitle,
            new MessageDialogStyle { AffirmativeText = "Save", AlternativeText = "Don't Save", NegativeText = "Cancel" });

        switch (result)
        {
            case MessageDialogResult.Affirmative:
                SaveAll();
                // A canceled location picker, a read-only file, a load error or a missing source file leaves
                // something unsaved. Say what, and let the user go on without it instead of being stuck.
                if (!_unsavedChangesTracker.HasAnyUnsavedChanges(project))
                {
                    return true;
                }
                return _dialogService.ShowMessage(
                    BuildSaveFailedMessage(project),
                    UnsavedChangesTitle,
                    new MessageDialogStyle { AffirmativeText = "Don't Save", NegativeText = "Cancel" }) == MessageDialogResult.Affirmative;
            case MessageDialogResult.Alternative:
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc/>
    public bool SaveUnsavedChangesBefore(string actionName)
    {
        if (_projectState.GumProjectSave is not { } project || !_unsavedChangesTracker.HasAnyUnsavedChanges(project))
        {
            return true;
        }

        MessageDialogResult result = _dialogService.ShowMessage(
            $"{actionName} works from the saved files, so your unsaved changes are saved first.\n\nSave them now?",
            UnsavedChangesTitle,
            new MessageDialogStyle { AffirmativeText = "Save", NegativeText = "Cancel" });
        if (result != MessageDialogResult.Affirmative)
        {
            return false;
        }

        SaveAll();
        if (!_unsavedChangesTracker.HasAnyUnsavedChanges(project))
        {
            return true;
        }
        _dialogService.ShowMessage($"{BuildSaveFailedList(project)}\n\n{actionName} was not started.", UnsavedChangesTitle);
        return false;
    }

    /// <summary>The title of the Save / Don't Save / Cancel prompt.</summary>
    public const string UnsavedChangesTitle = "Unsaved Changes";

    /// <summary>The first line of the follow-up shown when Save in the prompt leaves something unsaved.</summary>
    public const string SaveFailedHeading = "Some changes could not be saved:";

    private string BuildSaveFailedMessage(GumProjectSave project) =>
        $"{BuildSaveFailedList(project)}\n\nThey stay unsaved. Continue without saving them?";

    private string BuildSaveFailedList(GumProjectSave project)
    {
        List<string> names = project.AllElements.Where(_unsavedChangesTracker.HasUnsavedChanges).Select(element => element.Name)
            .Concat(project.Behaviors.Where(behavior => behavior != null && _unsavedChangesTracker.HasUnsavedChanges(behavior)).Select(behavior => behavior.Name))
            .ToList();
        if (names.Count == 0)
        {
            names.Add("the project file");
        }
        const int shown = 10;
        string list = string.Join("\n", names.Take(shown).Select(name => "  " + name));
        if (names.Count > shown)
        {
            list += $"\n  and {names.Count - shown} more";
        }
        return $"{SaveFailedHeading}\n{list}";
    }

    /// <summary>
    /// This will copy the ascii character file ".gumfcs" that contains the default characters that match the BmfcSave.DefaultRanges.
    /// The file contains all the actual characters like "abcde..." etc, not the numerical range.
    /// This file is used in the project properties for the optional "Use Font Character File" checkbox.
    /// Method is non-destructive by default, it will not overwrite an existing .gumfcs file.
    /// </summary>
    public void CreateDefaultFontCharacterFile(bool forceOverwrite = false)
    {
        // A project that was never saved has no folder to put the file in.
        if (ObjectFinder.Self.GumProjectSave?.FullFileName is not { } projectFileName)
            return;

        var sourceFile = System.IO.Path.Combine(GetExecutingDirectory(), "Content", ".gumfcs");
        var destinationFile = FileManager.GetDirectory(projectFileName) + ".gumfcs";

        // Exit early if the destination file already exists and we are not forcing an overwrite
        if (System.IO.File.Exists(destinationFile) && !forceOverwrite)
        {
            return;
        }

        // Copy the file from Content to the saved Project folder
        try
        {
            System.IO.File.Copy(sourceFile, destinationFile);
        }
        catch (Exception e)
        {
            _guiCommands.PrintOutput($"Error copying .gumfcs: {e}");
        }
    }

    // Method copied from MineNineSlicePlugin.cs, potential candidate for DRY refactor
    static string GetExecutingDirectory()
    {
        // Assembly.GetExecutingAssembly().Location returns empty string in single-file published apps.
        return AppContext.BaseDirectory;
    }

    public void ForceSaveElement(ElementSave element)
    {
        SaveElement(element);
    }

    private void SaveElement(ElementSave elementSave)
    {
        if (elementSave.IsSourceFileMissing)
        {
            _dialogService.ShowMessage("Cannot save " + elementSave + " because its source file is missing");
        }
        else
        {
            bool succeeded = true;

            bool doesProjectNeedToSave = false;
            bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out doesProjectNeedToSave);

            if (doesProjectNeedToSave)
            {
                _projectManager.SaveProject();
            }

            if (shouldSave)
            {
                using ToolLog.Scope saveLog = ToolLog.Begin("SaveElement", detail: elementSave.Name);
                _pluginManager.BeforeSavingElementSave(elementSave);
                // As a project save does, so an auto-save writes the bytes Save All would.
                ElementCommands.SortStateVariables(elementSave);

                // shouldSave means the project has a file name, and so a path for the element.
                var fileName = GetFullPathXmlFileForElement(elementSave, elementSave.Name)!;

                // if it's readonly, let's warn the user
                bool isReadOnly = IsFileReadOnly(fileName.FullPath);

                if (isReadOnly)
                {
                    _projectManager.ShowReadOnlyDialog(fileName.FullPath);
                    succeeded = false;
                }
                else
                {
                    _fileWatchIgnoreList.IgnoreNextChangeUntil(fileName.FullPath);

                    const int maxNumberOfTries = 5;
                    const int msBetweenSaves = 100;
                    int numberOfTimesTried = 0;

                    succeeded = false;
                    Exception? exception = null;

                    while (numberOfTimesTried < maxNumberOfTries)
                    {
                        try
                        {
                            bool useCompact = _projectState.GumProjectSave?.Version >= (int)GumProjectSave.GumxVersions.AttributeVersion;
                            byte[] written = elementSave.SaveAndGetBytes(fileName.FullPath, useCompact);
                            _fileWatchIgnoreList.RecordWrittenContent(fileName, written);
                            succeeded = true;
                            break;
                        }
                        catch (Exception e)
                        {
                            exception = e;
                            System.Threading.Thread.Sleep(msBetweenSaves);
                            numberOfTimesTried++;
                        }
                    }


                    if (succeeded == false)
                    {
                        _dialogService.ShowMessage("Unknown error trying to save the file\n\n" + fileName + "\n\n" + exception?.ToString());
                        succeeded = false;
                    }
                }
                if (succeeded)
                {
                    _outputManager.AddOutput("Saved " + elementSave + " to " + fileName);
                    _unsavedChangesTracker.MarkSaved(elementSave);
                    _pluginManager.AfterSavingElementSave(elementSave);
                }
            }

            _pluginManager.Export(elementSave);
        }
    }

    public Task LoadProjectAsync(string fileName)
    {
        // A path handed in from outside (the command line, the OS) is relative to the process's
        // working directory. FilePath would resolve it against the tool's own folder instead (#7134).
        if (!string.IsNullOrEmpty(fileName) && !Path.IsPathRooted(fileName))
        {
            fileName = Path.GetFullPath(fileName);
        }

        // Every load replaces the open project, so its unsaved changes are asked about first.
        // Asked before anything changes, so Cancel leaves the project and its selection as they were.
        if (!ConfirmDiscardUnsavedChanges())
        {
            return Task.CompletedTask;
        }

        return ReplaceOpenProjectAsync(fileName);
    }

    /// <inheritdoc/>
    public Task ReloadSavedProjectAsync() =>
        _projectState.GumProjectSave?.FullFileName is { Length: > 0 } fileName ? ReplaceOpenProjectAsync(fileName) : Task.CompletedTask;

    private Task ReplaceOpenProjectAsync(string fileName)
    {
        _selectedState.SelectedInstance = null;
        _selectedState.SelectedElement = null;

        return _projectManager.LoadProjectAsync(fileName);
    }

    public FilePath? GetFullFileName(ElementSave element)
    {
        return GetFullPathXmlFileForElement(element, element.Name);
    }

    public FilePath? GetFullPathXmlFile(ElementSave element, string elementName)
    {
        return GetFullPathXmlFileForElement(element, elementName);
    }

    /// <summary>
    /// Computes the full path to <paramref name="elementSave"/>'s file, using
    /// <paramref name="elementSaveName"/> for the file name and Subfolder path. Inlined from the
    /// (Locator-based) <c>ElementSave.GetFullPathXmlFile(string)</c> extension method - that method
    /// resolves <see cref="IProjectManager"/> via <c>Locator</c>, which is a WinForms-tool-only
    /// static and can't be referenced from this headless assembly, so this uses the already-injected
    /// <see cref="_projectManager"/> instead. Behavior is identical. Mirrors the private duplicate in
    /// <c>DragDropManager</c>.
    /// <para>
    /// The extension follows the open project's own format, so a .gumj project resolves
    /// .gusj/.gucj/.gutj. Hardcoding the XML extension here silently wrote element edits to a file
    /// the project never loads back (issue #4595).
    /// </para>
    /// </summary>
    private FilePath? GetFullPathXmlFileForElement(ElementSave elementSave, string elementSaveName)
    {
        var gumProject = _projectManager.GumProjectSave;
        if (string.IsNullOrEmpty(gumProject?.FullFileName))
        {
            return null;
        }

        var extension = elementSave.GetFileExtension(GumProjectSave.IsJsonFormat(gumProject.FullFileName));

        var reference =
            gumProject.ScreenReferences.FirstOrDefault(item => item.Name == elementSave.Name) ??
            gumProject.ComponentReferences.FirstOrDefault(item => item.Name == elementSave.Name) ??
            gumProject.StandardElementReferences.FirstOrDefault(item => item.Name == elementSave.Name);

        FilePath gumDirectory = FileManager.GetDirectory(gumProject.FullFileName);
        if (!string.IsNullOrWhiteSpace(reference?.Link))
        {
            return gumDirectory.Original + reference.Link;
        }
        else
        {
            return gumDirectory.Original + elementSave.Subfolder + "\\" + elementSaveName + "." + extension;
        }
    }

    /// <summary>
    /// Inlined from the static <c>ProjectManager.IsFileReadOnly</c> helper - a pure, stateless
    /// check that doesn't need DI, so it's duplicated here rather than referencing the concrete
    /// (still tool-side) <c>ProjectManager</c> class from this headless assembly.
    /// </summary>
    private static bool IsFileReadOnly(string fileName) =>
        File.Exists(fileName) && new FileInfo(fileName).IsReadOnly;


    public void LoadLocalizationFile()
    {
        _localizationService.Clear();

        var gumProject = _projectState.GumProjectSave;
        string? projectDirectory = _projectState.ProjectDirectory;
        if (gumProject != null && projectDirectory != null
            && gumProject.LocalizationFiles.Any(file => !string.IsNullOrEmpty(file)))
        {
            try
            {
                // The policy and parsers are shared with gumcli and the runtime; skipped files are
                // errors in the Output tab and string ID collisions are output.
                ProjectLocalizationLoader.Load(gumProject, projectDirectory, _localizationService,
                    new ProjectLocalizationLoadOptions
                    {
                        OnSkipped = _outputManager.AddError,
                        OnWarning = _outputManager.AddOutput,
                    });

                _localizationService.CurrentLanguage = gumProject.CurrentLanguageIndex;
            }
            catch (Exception e)
            {
                var joined = string.Join(", ", gumProject.LocalizationFiles);
                _dialogService.ShowMessage($"Error loading localization file(s) {joined}\n\n{e}");
            }
        }

        // Forced: the database decides whether Text rows are a text box or a combo of string
        // IDs, and an unforced refresh keeps the rows of an unchanged selection.
        _guiCommands.RefreshVariables(force: true);
        LocalizationLoaded?.Invoke();
    }

    public event Action? LocalizationLoaded;

    private void ForceSaveBehavior(BehaviorSave behavior)
    {
        if (behavior.IsSourceFileMissing)
        {
            ToolLog.Write("SaveBehavior.skipped", detail: $"{behavior.Name}: its source file is missing");
            _dialogService.ShowMessage("Cannot save " + behavior + " because its source file is missing");
        }
        else
        {
            bool succeeded = true;

            bool doesProjectNeedToSave = false;
            bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out doesProjectNeedToSave);

            if (doesProjectNeedToSave)
            {
                _projectManager.SaveProject();
            }

            if (shouldSave)
            {
                using ToolLog.Scope saveLog = ToolLog.Begin("SaveBehavior", detail: behavior.Name);

                // shouldSave means the project has a file name, and so a path for the behavior.
                GumProjectSave project = _projectManager.GetLoadedProject();
                string fileName = GetFullPathXmlFile( behavior)!.FullPath;

                // A SourcePath-linked behavior's DefaultImplementation is per-project (each theme
                // has its own default visual) even though the rest of the behavior is shared.
                // Never let one project's save write its DefaultImplementation into the shared
                // file - capture it as a reference-level override instead, and restore whatever
                // DefaultImplementation is already on disk before writing.
                var matchingReference = project.BehaviorReferences
                    ?.FirstOrDefault(item => item.Name == behavior.Name);
                var linkedReference = !string.IsNullOrEmpty(matchingReference?.SourcePath) ? matchingReference : null;
                bool isLinkedBehavior = linkedReference != null;
                string? userIntendedDefaultImplementation = behavior.DefaultImplementation;

                // An override also wins on load when the behavior is not linked (a project made from a theme).
                bool didOverrideChange = matchingReference != null && !isLinkedBehavior
                    && !string.IsNullOrEmpty(matchingReference.DefaultImplementationOverride)
                    && matchingReference.DefaultImplementationOverride != userIntendedDefaultImplementation;
                if (didOverrideChange)
                {
                    matchingReference!.DefaultImplementationOverride = userIntendedDefaultImplementation;
                }

                if (linkedReference != null)
                {
                    linkedReference.DefaultImplementationOverride = userIntendedDefaultImplementation;

                    string? sharedDefaultImplementationOnDisk = null;
                    if (FileManager.FileExists(fileName))
                    {
                        sharedDefaultImplementationOnDisk = BehaviorReference
                            .DeserializeBehavior(fileName, project.Version)
                            .DefaultImplementation;
                    }
                    behavior.DefaultImplementation = sharedDefaultImplementationOnDisk;
                }

                _fileWatchIgnoreList.IgnoreNextChangeUntil(fileName);
                // if it's readonly, let's warn the user
                bool isReadOnly = IsFileReadOnly(fileName);

                if (isReadOnly)
                {
                    ToolLog.Write("SaveBehavior.skipped", detail: $"{behavior.Name}: {fileName} is read-only");
                    _projectManager.ShowReadOnlyDialog(fileName);
                    succeeded = false;
                }
                else
                {
                    const int maxNumberOfTries = 5;
                    const int msBetweenSaves = 100;
                    int numberOfTimesTried = 0;

                    succeeded = false;
                    Exception? exception = null;

                    while (numberOfTimesTried < maxNumberOfTries)
                    {
                        try
                        {
                            bool useCompact = _projectState.GumProjectSave?.Version >= (int)GumProjectSave.GumxVersions.AttributeVersion;
                            byte[] written = behavior.SaveAndGetBytes(fileName, useCompact);
                            _fileWatchIgnoreList.RecordWrittenContent(new FilePath(fileName), written);

                            succeeded = true;
                            break;
                        }
                        catch (Exception e)
                        {
                            exception = e;
                            System.Threading.Thread.Sleep(msBetweenSaves);
                            numberOfTimesTried++;
                        }
                    }


                    if (succeeded == false)
                    {
                        ToolLog.Write("SaveBehavior.failed", detail: $"{behavior.Name}: {exception?.Message}");
                        _dialogService.ShowMessage("Unknown error trying to save the file\n\n" + fileName + "\n\n" + exception?.ToString());
                        succeeded = false;
                    }
                }

                if (isLinkedBehavior)
                {
                    behavior.DefaultImplementation = userIntendedDefaultImplementation;
                }

                if (succeeded)
                {
                    _outputManager.AddOutput("Saved " + behavior + " to " + fileName);
                    _unsavedChangesTracker.MarkSaved(behavior);

                    if (isLinkedBehavior || didOverrideChange)
                    {
                        _projectManager.SaveProject();
                    }
                }
            }

            //PluginManager.Self.Export(elementSave);
        }

    }

    public FilePath? GetFullPathXmlFile(BehaviorSave behaviorSave)
    {
        return GetFullPathXmlFile(behaviorSave, behaviorSave.Name) is { } path ? new FilePath(path) : null;
    }

    string? GetFullPathXmlFile(BehaviorSave behaviorSave, string behaviorName)
    {
        var gumProject = _projectManager.GumProjectSave;
        if (gumProject == null || string.IsNullOrEmpty(gumProject.FullFileName))
        {
            return null;
        }

        string directory = FileManager.GetDirectory(gumProject.FullFileName);

        var matchingReference = gumProject.BehaviorReferences
            ?.FirstOrDefault(item => item.Name == behaviorName);

        // Same project-format routing as the element overload above (issue #4595): a .gumj project
        // stores behaviors as .behj, and saving to .behx would write content it never loads back.
        bool isJsonFormat = GumProjectSave.IsJsonFormat(gumProject.FullFileName);

        string relativeFilePath = matchingReference != null
            ? matchingReference.GetRelativeFilePath(isJsonFormat)
            : BehaviorReference.Subfolder + "\\" + behaviorName + "." +
                (isJsonFormat ? BehaviorReference.JsonExtension : BehaviorReference.Extension);

        return directory + relativeFilePath;
    }

    public void SaveGeneralSettings()
    {
        _projectManager.SaveGeneralSettings();
    }

    public void SaveIfDiffers(FilePath filePath, string contents)
    {
        if (filePath.Exists() == false)
        {
            FileManager.SaveText(contents, filePath.FullPath);
        }
        else
        {
            string existingContents = FileManager.FromFileText(filePath.FullPath);
            if (existingContents != contents)
            {
                FileManager.SaveText(contents, filePath.FullPath);
            }
        }
    }
}
