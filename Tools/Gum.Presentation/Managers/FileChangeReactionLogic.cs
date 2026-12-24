using Gum.ProjectServices.Editing;
using Gum.Services.Fonts;
using RenderingLibrary.Graphics.Fonts;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Managers
{
    public class FileChangeReactionLogic
    {
        private readonly ISelectedState _selectedState;
        private readonly IWireframeCommands _wireframeCommands;
        private readonly IGuiCommands _guiCommands;
        private readonly IFileCommands _fileCommands;
        private readonly IOutputManager _outputManager;
        private readonly IWireframeObjectManager _wireframeObjectManager;
        private readonly IProjectState _projectState;
        private readonly IStandardElementsManagerGumTool _standardElementsManagerGumTool;
        private readonly IPluginManager _pluginManager;
        private readonly IDialogService _dialogService;
        private readonly IUnsavedChangesTracker _unsavedChangesTracker;
        private readonly IVariableReferenceLogic _variableReferenceLogic;
        private readonly IUndoManager _undoManager;
        private readonly IProjectRestrictions? _projectRestrictions;
        private readonly IFontManager? _fontManager;

        /// <summary>
        /// Names of the elements reloaded while a <see cref="DeferDependentUpdates"/> scope is open;
        /// null when no scope is open.
        /// </summary>
        private Dictionary<string, ElementSave>? _reloadedWhileDeferring;

        // A reload of a file that is gone gives an empty element: the last loaded copy, by that element.
        private readonly ConditionalWeakTable<ElementSave, ElementSave> _copiesOfMissingElements = new();

        /// <summary>
        /// The behaviors reloaded in the same scope, by name, each with the copy it replaced (the first, when
        /// reloaded twice); null exactly when <see cref="_reloadedWhileDeferring"/> is.
        /// </summary>
        private Dictionary<string, BehaviorSave>? _behaviorsReloadedWhileDeferring;

        private readonly IProjectReferencedFiles _referencedFiles;
        private readonly IShaderIncludeMap _shaderIncludes;

        /// <summary>A referenced file changed while a scope was open, so closing it reloads the canvas once.</summary>
        private bool _contentReloadPending;

        /// <summary>
        /// Files that changed or were deleted while a scope was open, whose check against the project's references
        /// waits until it closes. An element reloaded earlier in the same flush forgets what the project references, so
        /// asking per file would walk the project again after each reload; asking once the whole batch is back in
        /// memory walks it once. Null exactly when <see cref="_reloadedWhileDeferring"/> is.
        /// </summary>
        private List<FilePath>? _referencedFileChecksWhileDeferring;
        private HashSet<FilePath>? _shaderFiles;

        /// <summary>
        /// The project file changed while a scope was open and the project is reloading, which replaces every element
        /// and behavior, so the element and behavior files later in the same batch are not reloaded one by one.
        /// </summary>
        private bool _projectReloadedWhileDeferring;

        /// <summary>
        /// Elements or behaviors were reloaded while a scope was open, so closing it initializes the project and
        /// refreshes the tree once instead of once per file (#8445).
        /// </summary>
        private bool _projectRefreshPending;

        /// <summary>Names of the elements whose ElementReloaded event waits for the scope to close; null outside a scope.</summary>
        private List<string>? _elementReloadedEventsWhileDeferring;

        /// <summary>What each reaction in the scope did, printed when it closes; null outside a scope.</summary>
        private List<(string WhatHappened, FilePath File)>? _outputWhileDeferring;

        /// <summary>A batch with more reactions than this prints one summary line for its plain reloads.</summary>
        private const int MaxReloadLinesPerBatch = 10;

        public FileChangeReactionLogic(
            ISelectedState selectedState,
            IWireframeCommands wireframeCommands,
            IGuiCommands guiCommands,
            IFileCommands fileCommands,
            IOutputManager outputManager,
            IWireframeObjectManager wireframeObjectManager,
            IProjectState projectState,
            IStandardElementsManagerGumTool standardElementsManagerGumTool,
            IPluginManager pluginManager,
            IDialogService dialogService,
            IUnsavedChangesTracker unsavedChangesTracker,
            IVariableReferenceLogic variableReferenceLogic,
            IUndoManager undoManager,
            IProjectReferencedFiles? referencedFiles = null,
            IShaderIncludeMap? shaderIncludes = null,
            IProjectRestrictions? projectRestrictions = null,
            IFontManager? fontManager = null)
        {
            _fontManager = fontManager;
            _projectRestrictions = projectRestrictions;
            _referencedFiles = referencedFiles ?? new ProjectReferencedFiles();
            _shaderIncludes = shaderIncludes ?? new ShaderIncludeMap();
            _variableReferenceLogic = variableReferenceLogic;
            _undoManager = undoManager;
            _dialogService = dialogService;
            _unsavedChangesTracker = unsavedChangesTracker;
            _selectedState = selectedState;
            _wireframeCommands = wireframeCommands;
            _guiCommands = guiCommands;
            _fileCommands = fileCommands;
            _outputManager = outputManager;
            _wireframeObjectManager = wireframeObjectManager;
            _projectState = projectState;
            _standardElementsManagerGumTool = standardElementsManagerGumTool;
            _pluginManager = pluginManager;
        }

        /// <summary>
        /// While the returned scope is open, an element reloaded from disk does not update the elements whose
        /// variable references read it; disposing the scope does that once for everything reloaded. A flush of
        /// several changed files (a git checkout or merge) opens one so a reader that is itself in the batch
        /// is reloaded before any save of it, instead of being written over the external edit still queued.
        /// </summary>
        public IDisposable DeferDependentUpdates()
        {
            _reloadedWhileDeferring ??= new Dictionary<string, ElementSave>();
            _referencedFileChecksWhileDeferring ??= new List<FilePath>();
            _behaviorsReloadedWhileDeferring ??= new Dictionary<string, BehaviorSave>();
            _elementReloadedEventsWhileDeferring ??= new List<string>();
            _outputWhileDeferring ??= new List<(string, FilePath)>();
            return new DeferredDependentUpdates(this);
        }

        private sealed class DeferredDependentUpdates : IDisposable
        {
            private readonly FileChangeReactionLogic _owner;

            public DeferredDependentUpdates(FileChangeReactionLogic owner) => _owner = owner;

            public void Dispose()
            {
                Dictionary<string, ElementSave>? reloaded = _owner._reloadedWhileDeferring;
                Dictionary<string, BehaviorSave>? reloadedBehaviors = _owner._behaviorsReloadedWhileDeferring;
                List<FilePath>? filesToCheck = _owner._referencedFileChecksWhileDeferring;
                bool shouldRefresh = _owner._contentReloadPending;
                bool projectRefreshPending = _owner._projectRefreshPending;
                List<string>? elementReloadedEvents = _owner._elementReloadedEventsWhileDeferring;
                List<(string WhatHappened, FilePath File)>? output = _owner._outputWhileDeferring;
                _owner._reloadedWhileDeferring = null;
                _owner._behaviorsReloadedWhileDeferring = null;
                _owner._referencedFileChecksWhileDeferring = null;
                _owner._contentReloadPending = false;
                _owner._projectRefreshPending = false;
                _owner._projectReloadedWhileDeferring = false;
                _owner._elementReloadedEventsWhileDeferring = null;
                _owner._outputWhileDeferring = null;
                try
                {
                    if (output != null)
                    {
                        _owner.PrintBatchOutput(output);
                    }
                    if (projectRefreshPending)
                    {
                        // Before anything below reads the reloaded elements: they are not initialized yet.
                        _owner.InitializeProject();
                        _owner._guiCommands.RefreshElementTreeView();
                    }
                    if (elementReloadedEvents != null)
                    {
                        foreach (string name in elementReloadedEvents)
                        {
                            if (ObjectFinder.Self.GetElementSave(name) is { } element)
                            {
                                _owner._pluginManager.ElementReloaded(element);
                            }
                        }
                    }
                    foreach (string name in reloadedBehaviors?.Keys ?? Enumerable.Empty<string>())
                    {
                        if (_owner.FindBehavior(name) is { } behavior)
                        {
                            _owner._undoManager.HandleBehaviorReloaded(behavior);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _owner._outputManager.AddError("Could not refresh the elements reloaded from disk: " + ex.Message);
                }
                try
                {
                    if (filesToCheck != null && _owner.AnyIsReferencedFileAndForgetWhatTheyList(filesToCheck))
                    {
                        shouldRefresh = true;
                        _owner.PrintCanvasReloadFor(filesToCheck.Where(_owner.IsReferencedFile).ToList());
                    }
                }
                catch (Exception ex)
                {
                    // A file that can't be judged (an unreadable animation chain) must not skip the update below.
                    _owner._outputManager.AddError("Could not check which changed files the project references: " + ex.Message);
                }

                try
                {
                    if (reloaded != null && _owner.UpdateDependentsOf(reloaded, reloadedBehaviors ?? new Dictionary<string, BehaviorSave>()))
                    {
                        shouldRefresh = true;
                    }

                    if (shouldRefresh)
                    {
                        _owner.RefreshCanvasAndVariables();
                    }
                }
                catch (Exception ex)
                {
                    // A flush calls this from a using block; one failure must not skip the rest of the flush.
                    _owner._outputManager.AddError("Could not update the elements that read a file reloaded from disk: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Re-evaluates the references that read the just-reloaded <paramref name="reloaded"/> elements, the same
        /// cascade an in-tool edit of their variables runs: readers (and readers of readers) get the new values
        /// and are saved when Auto Save is on. Elements are looked up by name because a reload replaces the object.
        /// The reloaded elements themselves are not saved, so the watcher has nothing new to see.
        /// The tool-only references of the behaviors involved are re-applied first, to the reloaded elements, the
        /// elements inheriting from them, the components implementing a reloaded behavior, and the elements holding instances of them, so the
        /// values the references materialize follow the outside edit.
        /// Files that were rewritten with the contents they had (a git checkout and back) update nothing.
        /// </summary>
        /// <returns>True when some stored value changed.</returns>
        private bool UpdateDependentsOf(IReadOnlyDictionary<string, ElementSave> reloaded, IReadOnlyDictionary<string, BehaviorSave> reloadedBehaviors)
        {
            // One changed file can reach the elements of the unchanged ones, so the batch is judged as a whole.
            bool isUnchanged =
                reloadedBehaviors.All(pair => FindBehavior(pair.Key) is { } behavior && BehaviorUndoStrategy.AreEqual(pair.Value, behavior)) &&
                reloaded.All(pair => ObjectFinder.Self.GetElementSave(pair.Key) is { } element && ElementUndoStrategy.AreEqual(pair.Value, element));
            if (isUnchanged)
            {
                return false;
            }

            Dictionary<BehaviorSave, BehaviorSave> previousBehaviors = new Dictionary<BehaviorSave, BehaviorSave>();
            foreach (KeyValuePair<string, BehaviorSave> pair in reloadedBehaviors)
            {
                if (FindBehavior(pair.Key) is { } behavior)
                {
                    previousBehaviors.TryAdd(behavior, pair.Value);
                }
            }
            Dictionary<ElementSave, ElementSave> previousElements = new Dictionary<ElementSave, ElementSave>();
            foreach (KeyValuePair<string, ElementSave> pair in reloaded)
            {
                if (ObjectFinder.Self.GetElementSave(pair.Key) is { } element)
                {
                    // The lines wrote their values with the copy from before the file went missing.
                    previousElements.TryAdd(element, _copiesOfMissingElements.TryGetValue(pair.Value, out ElementSave? copy) ? copy : pair.Value);
                }
            }
            List<StoredValueChange> changes = new List<StoredValueChange>(
                _variableReferenceLogic.ReapplyToolOnlyReferences(previousElements, previousBehaviors, trySave: true));
            foreach (ElementSave element in ElementOrder.SourcesFirst(previousElements.Keys))
            {
                changes.AddRange(_variableReferenceLogic.ApplyReferencesToElement(element, trySave: true));
            }

            // The readers keep their undo history, whose snapshots hold the values just replaced.
            // The outside edit is not an undoable action, so the snapshots take the new values instead.
            _undoManager.RebaseStoredValues(changes);
            return changes.Count > 0;
        }

        // It's somehow possible for behaviors with no name to make it in the project. Tolerate them.
        private BehaviorSave? FindBehavior(string name) => _projectState.GumProjectSave?.Behaviors.FirstOrDefault(item =>
            string.Equals(item?.Name, name, StringComparison.OrdinalIgnoreCase));

        private void RefreshCanvasAndVariables()
        {
            _wireframeObjectManager.RefreshAll(true, true);
            _guiCommands.RefreshVariables(force: true);
        }

        public void ReactToFileChanged(FilePath file)
        {
            if (BmfcSave.IsFontFilePath(file.FullPath))
            {
                // Before the canvas reloads, which is when it asks for the font again.
                _fontManager?.ForgetFailedFonts();
            }

            // What the reaction did, for one Output line: a reload replaces objects and can change the
            // selection, so it is never silent (#8414).
            string? whatHappened = ReactToFileChangedInCore(file);

            _pluginManager.ReactToFileChanged(file);

            if (whatHappened == null && HasItsOwnReaction(file.Extension))
            {
                // A plugin owns these (animations, font ranges, code settings) and reports nothing back.
                whatHappened = "Passed to plugins";
            }
            if (whatHappened == null)
            {
                return;
            }
            if (_outputWhileDeferring != null)
            {
                _outputWhileDeferring.Add((whatHappened, file));
            }
            else
            {
                PrintChangedOnDisk(whatHappened, file);
            }
        }

        /// <summary>
        /// Prints what a scope's reactions did: a line each for a small batch, and for a large one (a CLI edit or a
        /// git checkout) one summary line for its plain reloads plus a line each for the rest (kept unsaved
        /// changes, the project, plugins).
        /// </summary>
        private void PrintBatchOutput(List<(string WhatHappened, FilePath File)> output)
        {
            const int maxNamed = 3;
            if (output.Count <= MaxReloadLinesPerBatch)
            {
                foreach ((string whatHappened, FilePath file) in output)
                {
                    PrintChangedOnDisk(whatHappened, file);
                }
                return;
            }
            List<FilePath> reloaded = new List<FilePath>();
            foreach ((string whatHappened, FilePath file) in output)
            {
                if (whatHappened.StartsWith(ReloadedPrefix, StringComparison.Ordinal) && whatHappened != Reloaded(ProjectPromptName))
                {
                    reloaded.Add(file);
                }
                else
                {
                    PrintChangedOnDisk(whatHappened, file);
                }
            }
            if (reloaded.Count > 0)
            {
                string named = string.Join(", ", reloaded.Take(maxNamed).Select(RelativeToProject));
                string more = reloaded.Count > maxNamed ? $" and {reloaded.Count - maxNamed} more" : "";
                _outputManager.AddOutput($"Reloaded {reloaded.Count} files changed on disk: {named}{more}");
            }
        }

        private void InitializeProject()
        {
            GumProjectSave gumProject = _projectState.GetLoadedProject();
            gumProject.Initialize();
            _standardElementsManagerGumTool.FixCustomTypeConverters(gumProject);
        }

        private void PrintChangedOnDisk(string whatHappened, FilePath file) =>
            _outputManager.AddOutput($"{whatHappened}: {RelativeToProject(file)} changed on disk");

        // One line for a whole flush, so a build touching many referenced files stays readable.
        private void PrintCanvasReloadFor(List<FilePath> files)
        {
            const int maxNamed = 3;
            if (files.Count == 0)
            {
                return;
            }
            string named = string.Join(", ", files.Take(maxNamed).Select(RelativeToProject));
            string more = files.Count > maxNamed ? $" and {files.Count - maxNamed} more" : "";
            _outputManager.AddOutput($"Reloaded the canvas: {named}{more} changed on disk");
        }

        private string RelativeToProject(FilePath file) =>
            _fileCommands.ProjectDirectory is { } projectDirectory
                ? file.RelativeTo(projectDirectory).Replace("\\", "/")
                : file.FullPath;

        private const string ReloadedPrefix = "Reloaded ";

        private static string Reloaded(string name) => ReloadedPrefix + name;

        private static string KeptUnsavedChangesTo(string name) => "Kept unsaved changes to " + name;

        /// <summary>Runs the core reaction for <paramref name="file"/> and returns what it did, or null when nothing reacted.</summary>
        private string? ReactToFileChangedInCore(FilePath file)
        {
            var extension = file.Extension;

            if (_projectReloadedWhileDeferring &&
                (IsElementExtension(extension) || extension == BehaviorReference.Extension || extension == BehaviorReference.JsonExtension))
            {
                // The project reload earlier in this batch reads this file along with every other one.
                return null;
            }

            if(IsElementExtension(extension))
            {
                return ReactToElementSaveChanged(file);
            }
            if(extension == GumProjectSave.ProjectExtension || extension == GumProjectSave.ProjectJsonExtension)
            {
                var isCurrentProject = _projectState.GumProjectSave?.FullFileName is { } projectFileName && file == projectFileName;
                return isCurrentProject ? ReactToProjectChanged(file) : null;
            }
            // .ganx/.ganj (animation collection) reload is handled by the StateAnimationPlugin via the
            // _pluginManager.ReactToFileChanged call. The animation data is a per-element sidecar owned
            // by that plugin (not part of GumProjectSave), so there is no core-side reload to perform
            // here (issue #3410).
            if(extension == BehaviorReference.Extension || extension == BehaviorReference.JsonExtension)
            {
                return ReactToBehaviorChanged(file);
            }
            if(extension == "csv" || extension == "resx")
            {
                return ReactToLocalizationFileChanged(file) ? "Reloaded localization" : null;
            }
            if(IsEngineProfile(file))
            {
                ReactToEngineProfileChanged();
                return "Reloaded the engine profile";
            }
            if(IsDesignTokenFile(file))
            {
                return ReactToDesignTokenFileChanged();
            }
            if(IsShaderFile(file) || _shaderIncludes.IsIncluded(file))
            {
                return ReactToShaderFileChanged(file) ? "Rebuilt the canvas" : null;
            }
            // Images, svg, lottie, animation chains, fonts and any other file a variable names: no list of
            // extensions, the project's references decide (#7027). Inside a flush the decision waits for
            // the flush to end, which prints it then.
            return ReactToReferencedFileChanged(file) ? "Reloaded the canvas" : null;
        }

        /// <summary>
        /// Reacts to an element file (.gusx/.gucx/.gutx, or their JSON siblings .gusj/.gucj/.gutj)
        /// that was deleted on disk while the tool is running. The flush routes here (instead of the
        /// change path) only once the file is confirmed gone, so a delete-then-recreate within the
        /// debounce window is handled as a normal reload instead. See
        /// <see cref="ReactToElementSaveDeleted"/> for why the element is flagged rather than reloaded.
        /// </summary>
        public void ReactToFileDeleted(FilePath file)
        {
            var extension = file.Extension;
            if (IsElementExtension(extension))
            {
                ReactToElementSaveDeleted(file);
            }
            else if (IsEngineProfile(file))
            {
                ReactToEngineProfileChanged();
            }
            else if (IsShaderFile(file) || _shaderIncludes.IsIncluded(file))
            {
                // The refresh makes the canvas look the shader up again; a missing file is reported
                // the way a missing shader is when it is picked.
                ReactToShaderFileChanged(file);
            }
            else
            {
                // The rebuilt canvas reports the missing file the way it does when the file is picked.
                ReactToReferencedFileChanged(file);
            }
        }

        /// <summary>
        /// True when a change to <paramref name="file"/> can change what the project reports or shows: a Gum file
        /// (project, element, behavior), a localization, animation or font-range file, the engine profile, or a
        /// file an element references or the canvas cached. False for anything else in a watched folder, such as
        /// the tool's own event export or a build's output.
        /// </summary>
        public bool IsRelevantToProject(FilePath file)
        {
            string extension = file.Extension;
            return IsElementExtension(extension)
                || extension == GumProjectSave.ProjectExtension || extension == GumProjectSave.ProjectJsonExtension
                || extension == BehaviorReference.Extension || extension == BehaviorReference.JsonExtension
                || extension is "csv" or "resx" or "ganx" or "ganj" or "gumfcs" or "codsj"
                || IsEngineProfile(file)
                || IsDesignTokenFile(file)
                || IsReferencedFile(file);
        }

        private static Dictionary<string, VariableSave> CloneByName(StateSave state)
        {
            Dictionary<string, VariableSave> byName = new Dictionary<string, VariableSave>();
            foreach (VariableSave variable in state.Variables)
            {
                byName[variable.Name] = variable.Clone();
            }
            return byName;
        }

        // A variable the re-bake added or whose value it changed, as an undoable change on another element.
        private static void AddChangedVariables(ElementSave element, StateSave state, Dictionary<string, VariableSave> before,
            List<CrossElementVariableChange> changes)
        {
            foreach (VariableSave variable in state.Variables)
            {
                before.TryGetValue(variable.Name, out VariableSave? old);
                if (old != null && Equals(old.Value, variable.Value))
                {
                    continue;
                }
                CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(element, state, variable);
                change.Before = old;
                change.CaptureAfter(variable);
                changes.Add(change);
            }
        }

        /// <summary>
        /// True when <paramref name="file"/> is a design token file the loaded project lists, or a <c>*.tokens.json</c> in its
        /// folder, which the token picker lists too (#8975).
        /// </summary>
        public bool IsDesignTokenFile(FilePath file)
        {
            GumProjectSave? project = _projectState.GumProjectSave;
            if (project == null || _projectState.ProjectDirectory is not { } projectDirectory)
            {
                return false;
            }
            if (file.FullPath.EndsWith(".tokens.json", StringComparison.OrdinalIgnoreCase) && new FilePath(projectDirectory).IsRootOf(file))
            {
                return true;
            }
            foreach (DesignTokenFileReference tokenFile in project.DesignTokenFiles)
            {
                if (!string.IsNullOrEmpty(tokenFile.Path)
                    && new FilePath(FileManager.IsRelative(tokenFile.Path) ? projectDirectory + tokenFile.Path : tokenFile.Path) == file)
                {
                    return true;
                }
            }
            return false;
        }

        // Re-reads the token files and re-applies every element with a token row, and the elements reading those
        // through an element path, as ONE undo step (#8975): the selected element's own change is in its snapshot, every
        // other element's is a cross-element change (ADR 0016). With the selected element unchanged, or nothing selected,
        // it is a project-only step.
        private string? ReactToDesignTokenFileChanged()
        {
            GumProjectSave? project = _projectState.GumProjectSave;
            if (project == null)
            {
                return null;
            }
            Gum.ProjectServices.DesignTokenResolution.Invalidate();
            ElementSave? selected = _selectedState.SelectedElement;
            IReadOnlyList<ElementSave> changed;
            using (_undoManager.RequestLock())
            {
                // Any element may read a token row, so every element's values are taken before; the re-bake says which changed.
                Dictionary<ElementSave, List<(StateSave State, Dictionary<string, VariableSave> Before)>> before = project.AllElements.Distinct()
                    .ToDictionary(element => element, element => element.AllStates.Select(state => (state, CloneByName(state))).ToList());
                changed = Gum.ProjectServices.DesignTokenReapplier.Reapply(project, _wireframeObjectManager.GetRepresentation);
                List<CrossElementVariableChange> crossElementChanges = new List<CrossElementVariableChange>();
                foreach (ElementSave element in changed.Where(element => element != selected && before.ContainsKey(element)))
                {
                    foreach ((StateSave state, Dictionary<string, VariableSave> stateBefore) in before[element])
                    {
                        AddChangedVariables(element, state, stateBefore, crossElementChanges);
                    }
                }
                _undoManager.RecordCrossElementVariableChanges(crossElementChanges);
            }
            foreach (ElementSave element in changed)
            {
                _fileCommands.TryAutoSaveElement(element);
            }
            if (changed.Count > 0)
            {
                RefreshCanvasAndVariables();
            }
            else
            {
                // A BBCode tag can read a token no row holds ([Color={Brand:color}]), so the canvas is rebuilt anyway.
                _wireframeObjectManager.RefreshAll(forceLayout: true);
            }
            return changed.Count == 0 ? "Design token rows unchanged" : $"Re-applied design tokens in {changed.Count} element(s)";
        }

        /// <summary>
        /// True when <paramref name="file"/> is the engine profile the loaded project references.
        /// </summary>
        public bool IsEngineProfile(FilePath file) =>
            _projectRestrictions?.ProfileFilePath is { } profilePath && profilePath == file;

        // Re-reads the profile (a deleted or broken one makes the project unrestricted with a warning); the
        // restrictions' Changed event refreshes the tree, and the canvas and Variables tab refresh here.
        private void ReactToEngineProfileChanged()
        {
            _projectRestrictions?.Reload();
            RefreshCanvasAndVariables();
        }

        /// <summary>
        /// True for a Screen/Component/StandardElement file's extension, XML or JSON (issue #4182).
        /// </summary>
        private static bool IsElementExtension(string extension) =>
            extension == GumProjectSave.ScreenExtension || extension == GumProjectSave.ScreenJsonExtension ||
            extension == GumProjectSave.ComponentExtension || extension == GumProjectSave.ComponentJsonExtension ||
            extension == GumProjectSave.StandardExtension || extension == GumProjectSave.StandardJsonExtension;

        private static bool IsJsonElementExtension(string extension) =>
            extension == GumProjectSave.ScreenJsonExtension ||
            extension == GumProjectSave.ComponentJsonExtension ||
            extension == GumProjectSave.StandardJsonExtension;

        private void ReactToElementSaveDeleted(FilePath file)
        {
            // Defensive: the flush already gates on the file being gone, but if a delete event was
            // really a transient delete-then-recreate (atomic save) the file is back by now - in
            // which case the change path, not this one, should handle it.
            if (file.Exists()) return;

            var element = FlagElementForDeletedFile(file, _fileCommands.ProjectDirectory);
            if (element == null) return;

            _guiCommands.RefreshElementTreeView();
            _pluginManager.ElementReloaded(element);
        }

        /// <summary>
        /// Maps an element file path (.gusx/.gucx/.gutx) to the name ObjectFinder uses - the path
        /// relative to its type folder, e.g. "MyButton" or "Sub/MyButton". Returns null when the
        /// file isn't under the project directory (the same early-out the change path applied), or
        /// when the file is in the other format than the open project, e.g. a leftover .gucx next
        /// to a JSON project - that file does not back any loaded element (issue #4926).
        /// </summary>
        internal static string? GetElementNameForElementFile(FilePath file, FilePath projectDirectory)
        {
            if (projectDirectory == null) return null;
            if (!projectDirectory.IsRootOf(file)) return null;
            bool isJsonProject = GumProjectSave.IsJsonFormat(ObjectFinder.Self.GumProjectSave?.FullFileName ?? "");
            if (IsJsonElementExtension(file.Extension) != isJsonProject) return null;

            FilePath standardized = file.RemoveExtension().StandardizedCaseSensitive;
            var relativeToFolderForType = standardized.RelativeTo(projectDirectory).Replace("\\", "/");

            foreach (var subfolder in new[] { ElementReference.ScreenSubfolder, ElementReference.ComponentSubfolder, ElementReference.StandardSubfolder })
            {
                var prefix = subfolder + "/";
                // macOS volumes are case-insensitive, so the folder may be reported as "components/".
                if (relativeToFolderForType.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return relativeToFolderForType.Substring(prefix.Length);
                }
            }
            return relativeToFolderForType;
        }

        /// <summary>
        /// Finds the loaded element whose source file was deleted and flags it
        /// <see cref="ElementSave.IsSourceFileMissing"/> so the tree shows the red "!" and the
        /// Errors tab lists GUM0004 (issue #3367). The element is deliberately NOT reloaded or
        /// removed: the in-memory copy is authoritative and may hold unsaved edits, and saving it
        /// re-creates the file (clearing the flag). Returns the flagged element, or null when the
        /// path maps to no loaded element or it was already flagged (so the caller can skip the
        /// UI refresh).
        /// </summary>
        public static ElementSave? FlagElementForDeletedFile(FilePath deletedFile, FilePath projectDirectory)
        {
            var elementName = GetElementNameForElementFile(deletedFile, projectDirectory);
            if (elementName == null) return null;

            var element = ObjectFinder.Self.GetElementSave(elementName);
            if (element != null && !element.IsSourceFileMissing)
            {
                element.IsSourceFileMissing = true;
                return element;
            }
            return null;
        }

        /// <summary>
        /// True when <paramref name="file"/> is a Gum file the open project already contains: a loaded
        /// element's file (or its animation sidecar), a loaded behavior, or the project file itself.
        /// A watcher event for such a file is a real edit even when it arrives as Created alone, which
        /// is how macOS reports an atomic swap over the file. A Gum file nothing has loaded (a brand-new
        /// file dropped into the folder) is not known, and a Created for it is not a reload.
        /// </summary>
        public bool IsKnownToProject(FilePath file)
        {
            string extension = file.Extension;
            FilePath projectDirectory = _fileCommands.ProjectDirectory;

            if (IsElementExtension(extension))
            {
                string? elementName = GetElementNameForElementFile(file, projectDirectory);
                return elementName != null && ObjectFinder.Self.GetElementSave(elementName) != null;
            }

            if (extension == GumProjectSave.ProjectExtension || extension == GumProjectSave.ProjectJsonExtension)
            {
                return _projectState.GumProjectSave?.FullFileName is { } projectFileName && file == projectFileName;
            }

            if (extension == BehaviorReference.Extension || extension == BehaviorReference.JsonExtension)
            {
                return _projectState.GumProjectSave?.Behaviors.Any(behavior =>
                    string.Equals(behavior?.Name, file.CaseSensitiveNoPathNoExtension, StringComparison.OrdinalIgnoreCase)) == true;
            }

            if (extension == "ganx" || extension == "ganj")
            {
                // "<Element>Animations.ganx" sits beside the element it animates.
                const string sidecarSuffix = "Animations";
                string withoutExtension = file.RemoveExtension().FullPath;
                if (!withoutExtension.EndsWith(sidecarSuffix, StringComparison.Ordinal))
                {
                    return false;
                }
                string elementExtension = extension == "ganj" ? GumProjectSave.ComponentJsonExtension : GumProjectSave.ComponentExtension;
                FilePath elementFile = new FilePath(withoutExtension.Substring(0, withoutExtension.Length - sidecarSuffix.Length) + "." + elementExtension);
                string? elementName = GetElementNameForElementFile(elementFile, projectDirectory);
                return elementName != null && ObjectFinder.Self.GetElementSave(elementName) != null;
            }

            return false;
        }


        /// <summary>
        /// True when <paramref name="file"/> maps to a loaded element currently flagged
        /// <see cref="ElementSave.IsSourceFileMissing"/>, i.e. its file has reappeared.
        /// </summary>
        public static bool IsReappearanceOfMissingSourceElement(FilePath file, FilePath projectDirectory)
        {
            var elementName = GetElementNameForElementFile(file, projectDirectory);
            if (elementName == null) return false;

            var element = ObjectFinder.Self.GetElementSave(elementName);
            return element != null && element.IsSourceFileMissing;
        }

        private bool ReactToLocalizationFileChanged(FilePath file)
        {
            var gumProject = _projectState.GumProjectSave;
            var projectFiles = gumProject?.LocalizationFiles;

            if(projectFiles == null || projectFiles.Count == 0)
            {
                return false;
            }

            var projectDirectory = _projectState.ProjectDirectory;
            var resolvedBaseFiles = projectFiles
                .Where(path => !string.IsNullOrEmpty(path))
                .Select(path => new FilePath(projectDirectory + path))
                .ToList();

            if(IsLocalizationFileThatShouldTriggerReload(file, resolvedBaseFiles))
            {
                _fileCommands.LoadLocalizationFile();
                // Potential optimization: if the changed file is a satellite (e.g. Strings.es.resx)
                // and CurrentLanguage doesn't map to that satellite's language index, this refresh
                // is unnecessary. The cost is currently acceptable (small XML reload + layout pass),
                // but if flickering becomes noticeable this should be gated on whether the changed
                // satellite matches the active language.
                _wireframeCommands.Refresh();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Returns true if the changed file matches any base localization file in the list, or
        /// is a RESX satellite (e.g. <c>Strings.es.resx</c>) of any base RESX entry in the list.
        /// </summary>
        public static bool IsLocalizationFileThatShouldTriggerReload(FilePath changedFile, IEnumerable<FilePath> baseLocalizationFiles)
        {
            if(baseLocalizationFiles == null)
            {
                return false;
            }

            foreach(var baseFile in baseLocalizationFiles)
            {
                if(IsLocalizationFileThatShouldTriggerReload(changedFile, baseFile))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsLocalizationFileThatShouldTriggerReload(FilePath changedFile, FilePath baseLocalizationFile)
        {
            if(changedFile == baseLocalizationFile)
                return true;

            // CSV files have no satellites
            if(baseLocalizationFile.Extension != "resx")
                return false;

            if(changedFile.Extension != "resx")
                return false;

            // Must be in the same directory
            var baseDirectory = System.IO.Path.GetDirectoryName(baseLocalizationFile.FullPath);
            var changedDirectory = System.IO.Path.GetDirectoryName(changedFile.FullPath);
            if(!string.Equals(baseDirectory, changedDirectory, StringComparison.OrdinalIgnoreCase))
                return false;

            // Changed file name (without extension) must start with "{BaseName}."
            var baseName = System.IO.Path.GetFileNameWithoutExtension(baseLocalizationFile.FullPath);
            var changedName = System.IO.Path.GetFileNameWithoutExtension(changedFile.FullPath);
            return changedName.StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase);
        }

        private string ReactToProjectChanged(FilePath file)
        {
            ForgetReferencedFiles();

            // Reloading the project replaces every element and behavior, so any unsaved edit
            // anywhere in it would be lost (#5388).
            if (_projectState.GumProjectSave is { } project && _unsavedChangesTracker.HasAnyUnsavedChanges(project))
            {
                if (UserKeepsUnsavedChanges(ProjectPromptName, file))
                {
                    return KeptUnsavedChangesTo(ProjectPromptName);
                }
                // The user chose the file on disk, so the load must not ask about the same edits again.
                _unsavedChangesTracker.DiscardAll(project);
            }

            // Before the load, which would finish it and save over an element file changed along with the project.
            _undoManager.DropOpenGesture("project reloaded");

            var currentElement = _selectedState.SelectedElement;
            var elementName = currentElement?.Name;

            // Fire-and-forget: this reaction runs from FileWatchManager's synchronous flush loop
            // (a timer tick, not a user-initiated action), which stays synchronous so one changed
            // file's reload doesn't block the rest of the queue. The load itself now runs off the
            // calling thread (#4871), so this needs its own error reporting - a faulted task here
            // wouldn't otherwise surface anywhere.
            if (_reloadedWhileDeferring != null)
            {
                _projectReloadedWhileDeferring = true;
            }
            _ = ReloadProjectAndReselectAsync(file, elementName);
            return Reloaded(ProjectPromptName);
        }

        private async Task ReloadProjectAndReselectAsync(FilePath file, string? elementName)
        {
            try
            {
                await _fileCommands.LoadProjectAsync(file.FullPath);
            }
            catch (Exception ex)
            {
                _guiCommands.PrintOutput($"Error reloading project after external change to \"{file}\": {ex.Message}");
                return;
            }

            if(!string.IsNullOrEmpty(elementName))
            {
                var elementToSelect = ObjectFinder.Self.GetElementSave(elementName);

                if(elementToSelect != null)
                {
                    _selectedState.SelectedElement = elementToSelect;
                }
            }
        }

        /// <summary>
        /// A file the canvas shows from disk changed, was renamed over or was deleted: an image, svg, lottie
        /// document, animation chain, font or any other file a variable names. Every one of them is cached by
        /// path in <see cref="LoaderManager"/>, so the whole cache is dropped and the shown element rebuilt, even
        /// when it does not use the file itself (it may use it through a nested instance or a base type, and an
        /// element selected later would otherwise draw the cached copy). A file is the tool's business when an
        /// element in the project references it or the canvas cached it (a font the tool generated is cached
        /// without a variable naming it); anything else, such as build output, does nothing.
        /// A flush of several such files reloads once, when its scope closes.
        /// Returns true when the file was judged and the canvas reloads for it; false when it is not the tool's
        /// business or the judgment waits for the open scope (which reports it).
        /// </summary>
        private bool ReactToReferencedFileChanged(FilePath file)
        {
            if (_referencedFileChecksWhileDeferring != null)
            {
                _referencedFileChecksWhileDeferring.Add(file);
                return false;
            }

            if (!IsReferencedFile(file))
            {
                return false;
            }

            if (ListsOtherFiles(file))
            {
                // What the project references includes the pictures this file names, which the edit changed.
                ForgetReferencedFiles();
            }

            if (_reloadedWhileDeferring != null)
            {
                _contentReloadPending = true;
            }
            else
            {
                RefreshCanvasAndVariables();
            }
            return true;
        }

        /// <summary>
        /// The deferred form of <see cref="ReactToReferencedFileChanged"/> for a whole flush: true when some of
        /// <paramref name="files"/> is one the tool refreshes. Files that name other files (an animation chain, a
        /// font) are judged first and then make the project forget what it references, so the pictures they now
        /// name count in the check of the rest; that costs two walks at most however the flush was ordered.
        /// </summary>
        private bool AnyIsReferencedFileAndForgetWhatTheyList(List<FilePath> files)
        {
            bool anyListerChanged = false;
            foreach (FilePath file in files.Where(ListsOtherFiles))
            {
                if (IsReferencedFile(file))
                {
                    anyListerChanged = true;
                }
            }
            if (anyListerChanged)
            {
                ForgetReferencedFiles();
            }

            return anyListerChanged || files.Where(file => !ListsOtherFiles(file)).Any(IsReferencedFile);
        }

        /// <summary>
        /// True when <paramref name="file"/> is one the tool refreshes through the referenced-file reaction: an
        /// element in the project references it, or the canvas cached it. A file with a reaction of its own is
        /// never one, whatever the project lists. The answer comes from the kept set of referenced files and
        /// the canvas's cache, so it is cheap to ask for every file event: the project is walked once until
        /// something changes what it references.
        /// </summary>
        public bool IsReferencedFile(FilePath file) =>
            !HasItsOwnReaction(file.Extension) &&
            (IsReferencedByProject(file) || IsCachedByCanvas(file) || _shaderIncludes.IsIncluded(file));

        /// <summary>
        /// Files another reaction owns, which the project's walk lists anyway: the State Animation plugin reloads
        /// animation collections, and the Fonts tab and code output plugins read their own files. Reloading the
        /// canvas for them as well would redo that work.
        /// </summary>
        private static bool HasItsOwnReaction(string extension) =>
            extension is "ganx" or "ganj" or "gumfcs" or "codsj";

        /// <summary>Files that name other files the project then references (an animation chain's pictures, a font's pages).</summary>
        private static bool ListsOtherFiles(FilePath file) => file.Extension is "achx" or "achj" or "fnt";

        private void ForgetReferencedFiles()
        {
            _referencedFiles.Invalidate();
            _shaderFiles = null;
        }

        /// <summary>
        /// True when <paramref name="file"/> is a shader: a container's <c>SourceShaderFile</c> names it, in any
        /// extension (ShadowDusk reads the text, not the extension), or it has
        /// one of the shader extensions the tool offers, which keeps an unreferenced <c>.slang</c>/<c>.fx</c> the
        /// canvas still caches from reloading everything (#7034). The variable's set is kept with the rest of the
        /// referenced files and forgotten with them.
        /// </summary>
        private bool IsShaderFile(FilePath file)
        {
            if (ShaderFileExtensions.Contains(file.Extension))
            {
                return true;
            }

            // Walks only variables, never the files they name, so it is cheap to ask for every file event.
            _shaderFiles ??= CollectShaderFiles();
            return _shaderFiles.Contains(file);
        }

        private HashSet<FilePath> CollectShaderFiles()
        {
            HashSet<FilePath> shaderFiles = new HashSet<FilePath>();
            string? projectFile = ObjectFinder.Self.GumProjectSave?.FullFileName;
            if (string.IsNullOrEmpty(projectFile))
            {
                return shaderFiles;
            }

            string projectDirectory = FileManager.GetDirectory(projectFile);
            foreach (ElementSave element in ObjectFinder.Self.GumProjectSave!.AllElements)
            {
                foreach (StateSave state in element.AllStates)
                {
                    foreach (VariableSave variable in state.Variables)
                    {
                        if (variable.GetRootName() != "SourceShaderFile" || variable.Value is not string value || value.Length == 0)
                        {
                            continue;
                        }

                        try
                        {
                            // The same resolution the project walk uses: relative to the project file.
                            shaderFiles.Add(new FilePath(System.IO.Path.IsPathRooted(value) ? value : projectDirectory + value));
                        }
                        catch
                        {
                            // An invalid path in a variable cannot be the file that changed.
                        }
                    }
                }
            }
            return shaderFiles;
        }

        private static bool IsCachedByCanvas(FilePath file) =>
            LoaderManager.Self.CachedDisposables.Keys.Any(key => IsSameFile(key, file));

        /// <summary>
        /// A shader source file, or a file a shader <c>#include</c>s, changed or was deleted on disk. The compiled
        /// effect is cached by path (in <see cref="LoaderManager"/>) for every container showing it, and the Variables
        /// tab rows come from that effect and from the defaults in the source text. Dropping the cache entry makes the
        /// next build of any container using the shader, in whatever element is selected later, compile again. For an
        /// include that is the entry of each shader the canvas last compiled with it (#7034). The shown element is
        /// rebuilt now, which also rebuilds the selected instance's rows. Images and fonts stay cached, so the
        /// rebuild is cheap. A shader no element references shows nothing, so nothing is touched.
        /// </summary>
        private bool ReactToShaderFileChanged(FilePath file)
        {
            List<FilePath> shaders = new List<FilePath> { file };
            shaders.AddRange(_shaderIncludes.GetShadersIncluding(file));
            shaders = shaders.Where(IsReferencedByProject).ToList();
            if (shaders.Count == 0)
            {
                return false;
            }

            foreach (FilePath shader in shaders)
            {
                DropCachedEffect(shader);
            }

            // Whatever is shown may use the shader through a nested component instance or a base type, which
            // a per-element file walk does not follow, so the shown element is always rebuilt.
            if (_selectedState.SelectedElement != null)
            {
                _wireframeObjectManager.RefreshAll(true);
            }
            return true;
        }

        private static void DropCachedEffect(FilePath file)
        {
            // The cache key is the path as the canvas built it, so match by file rather than by spelling.
            List<string> keys = LoaderManager.Self.CachedDisposables.Keys
                .Where(key => IsSameFile(key, file))
                .ToList();
            foreach (string key in keys)
            {
                Gum.Wireframe.TextureDiagnostics.RecordDrop("cached effect " + key);
                LoaderManager.Self.Dispose(key);
            }
        }

        private static bool IsSameFile(string path, FilePath file)
        {
            // Most keys are other files; comparing the names first avoids building a path for each of them.
            if (!path.EndsWith(System.IO.Path.GetFileName(file.FullPath), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            try
            {
                return new FilePath(path) == file;
            }
            catch
            {
                // An invalid path in a variable cannot be the file that changed.
                return false;
            }
        }

        /// <summary>
        /// True when some element in the project references <paramref name="file"/> (a variable's value, an
        /// animation chain's frame, a font's page), wherever it lives. The walk of the whole project is kept
        /// until <see cref="InvalidateReferencedFiles"/>.
        /// </summary>
        public bool IsReferencedByProject(FilePath file) => _referencedFiles.Contains(file);

        /// <summary>
        /// Forgets the kept set of referenced files. Called whenever what the project references may have
        /// changed: an element, behavior or project reload here, and an edit made in the tool.
        /// </summary>
        public void InvalidateReferencedFiles() => ForgetReferencedFiles();

        /// <summary>
        /// An edit that can add a reference only through a variable's value (see
        /// <see cref="IProjectReferencedFiles.InvalidateFilesNamedByVariables"/>).
        /// </summary>
        public void InvalidateReferencedFilesNamedByVariables()
        {
            _referencedFiles.InvalidateFilesNamedByVariables();
            _shaderFiles = null;
        }

        private string? ReactToElementSaveChanged(FilePath file)
        {
            // What the project references may have changed.
            ForgetReferencedFiles();

            var projectDirectory = _fileCommands.ProjectDirectory;
            var relativeToFolderForType = GetElementNameForElementFile(file, projectDirectory);
            ////////////////////////Early Out////////////////////////////
            if (relativeToFolderForType == null) return null;
            ///////////////////////End Early Out/////////////////////////

            var element = ObjectFinder.Self.GetElementSave(relativeToFolderForType);

            var refreshingSelected = element == _selectedState.SelectedElement;
            bool dependentsUpdated = false;
            string? whatHappened = null;

            if (element != null && _unsavedChangesTracker.HasUnsavedChanges(element)
                && UserKeepsUnsavedChanges(element.Name, file))
            {
                KeepUnsavedElement(element);
                return KeptUnsavedChangesTo(element.Name);
            }

            if(element != null)
            {
                whatHappened = Reloaded(element.Name);
                // The copy the reload replaces, to find what its behaviors materialized and no longer do.
                ElementSave previousElement = element;
                if (refreshingSelected || _selectedState.SelectedInstances.Any(instance => instance.ParentContainer == element))
                {
                    _undoManager.DropOpenGesture("element reloaded");
                }
                // File changes are only watched while a project is open.
                var gumProject = _projectState.GetLoadedProject();
                gumProject.ReloadElement(element);

                // In a batch, the project initializes and the tree refreshes once when the scope closes. The
                // selected element is the exception: re-selecting it needs both now.
                bool deferRefresh = _reloadedWhileDeferring != null && !refreshingSelected;
                if (deferRefresh)
                {
                    _projectRefreshPending = true;
                }
                else
                {
                    InitializeProject();
                }

                // The reload replaces every InstanceSave, so remember the selection by name.
                List<string> selectedInstanceNames = refreshingSelected
                    ? GetSelectedInstanceNames()
                    : new List<string>();

                if (refreshingSelected)
                {
                    _selectedState.SelectedElement = null;
                }
                if (!deferRefresh)
                {
                    _guiCommands.RefreshElementTreeView();
                }

                element = ObjectFinder.Self.GetElementSave(relativeToFolderForType);

                if(refreshingSelected)
                {
                    _selectedState.SelectedElement = element;
                    ReselectInstancesByName(element, selectedInstanceNames);
                }
                if (element is { IsSourceFileMissing: true })
                {
                    _copiesOfMissingElements.AddOrUpdate(element,
                        _copiesOfMissingElements.TryGetValue(previousElement, out ElementSave? copy) ? copy : previousElement);
                }
                // The reloaded file can hold an element under another name.
                if (element != null)
                {
                    if (deferRefresh)
                    {
                        _elementReloadedEventsWhileDeferring?.Add(element.Name);
                    }
                    else
                    {
                        _pluginManager.ElementReloaded(element);
                    }

                    if (_reloadedWhileDeferring != null)
                    {
                        _reloadedWhileDeferring.TryAdd(element.Name, previousElement);
                    }
                    else
                    {
                        dependentsUpdated = UpdateDependentsOf(
                            new Dictionary<string, ElementSave> { [element.Name] = previousElement },
                            new Dictionary<string, BehaviorSave>());
                    }
                }
            }

            // Elements reading the reloaded one changed their stored values, and may be the selected
            // element or shown by instances the check below does not look at.
            bool shouldReloadWireframe = dependentsUpdated;

            var currentElement = _selectedState.SelectedElement;

            if(currentElement != null)
            {
                var currentElementFile = _fileCommands.GetFullPathXmlFile(currentElement, currentElement.Name);
                shouldReloadWireframe |= currentElementFile == file;
            }

            if(element != null && !shouldReloadWireframe)
            {
                // Update - we should also refresh if the element is referenced by any visual object
                var hasMatchingRepresentation = _wireframeObjectManager.AllIpsos
                    .Any(item => item.Tag is InstanceSave asInstance && asInstance.BaseType == element.Name);

                shouldReloadWireframe = hasMatchingRepresentation;
            }



            if(shouldReloadWireframe)
            {
                if (_reloadedWhileDeferring != null)
                {
                    // One rebuild for the whole batch when the scope closes.
                    _contentReloadPending = true;
                }
                else
                {
                    // todo - this isn't working if I rename a variable...
                    RefreshCanvasAndVariables();
                }
                whatHappened ??= "Rebuilt the canvas";
            }
            return whatHappened;
        }

        private List<string> GetSelectedInstanceNames()
        {
            List<string> names = new List<string>();
            IEnumerable<InstanceSave>? selected = _selectedState.SelectedInstances;
            if (selected == null) return names;

            foreach (InstanceSave? instance in selected)
            {
                if (!string.IsNullOrEmpty(instance?.Name))
                {
                    names.Add(instance!.Name);
                }
            }
            return names;
        }

        /// <summary>
        /// Selects the instances of the reloaded <paramref name="element"/> that match <paramref name="names"/>.
        /// A name no longer in the file (deleted or renamed outside Gum) is skipped; if none match, only
        /// the element stays selected.
        /// </summary>
        private void ReselectInstancesByName(ElementSave? element, List<string> names)
        {
            if (element == null || names.Count == 0) return;

            List<InstanceSave> matches = new List<InstanceSave>();
            foreach (string name in names)
            {
                InstanceSave? match = element.Instances.FirstOrDefault(i => i != null && i.Name == name);
                if (match != null && !matches.Contains(match))
                {
                    matches.Add(match);
                }
            }

            if (matches.Count > 0)
            {
                _selectedState.SelectedInstances = matches;
            }
        }

        /// <summary>
        /// Asks whether to reload <paramref name="file"/> over the unsaved edits of
        /// <paramref name="name"/>; true when the user keeps their edits.
        /// </summary>
        private bool UserKeepsUnsavedChanges(string name, FilePath file)
        {
            string relativeFile = file.RelativeTo(_fileCommands.ProjectDirectory).Replace("\\", "/");
            MessageDialogResult answer = _dialogService.ShowMessage(
                BuildUnsavedChangesPromptMessage(name, relativeFile),
                UnsavedChangesPromptTitle,
                CreateUnsavedChangesPromptStyle());
            return answer != MessageDialogResult.Affirmative;
        }

        /// <summary>How the prompt names the project when its file changes under unsaved edits.</summary>
        public const string ProjectPromptName = "the project";

        /// <summary>Title of the prompt shown when a file changes on disk under unsaved edits (#5379).</summary>
        public const string UnsavedChangesPromptTitle = "File changed outside Gum";

        /// <summary>
        /// The prompt shown when <paramref name="relativeFile"/> changes on disk while
        /// <paramref name="name"/> (an element, a behavior or <see cref="ProjectPromptName"/>) has
        /// unsaved edits in the tool (Auto Save off).
        /// </summary>
        public static string BuildUnsavedChangesPromptMessage(string name, string relativeFile) =>
            $"\"{relativeFile}\" was changed outside Gum, and \"{name}\" has unsaved changes.\n\n" +
            "Reload it from disk and lose your changes, or keep your version? " +
            "If you keep it, your next save overwrites the change made outside Gum.";

        /// <summary>The buttons of the prompt: reload is affirmative, keep is negative.</summary>
        public static MessageDialogStyle CreateUnsavedChangesPromptStyle() => new MessageDialogStyle
        {
            AffirmativeText = "Reload from disk",
            NegativeText = "Keep my changes",
        };

        private void KeepUnsavedElement(ElementSave element)
        {
            // The file is on disk again, so the kept element saves over it instead of being
            // refused as missing.
            if (element.IsSourceFileMissing)
            {
                element.IsSourceFileMissing = false;
                _guiCommands.RefreshElementTreeView();
                _pluginManager.ElementReloaded(element);
            }
        }

        private string? ReactToBehaviorChanged(FilePath file)
        {
            ForgetReferencedFiles();
            // File changes are only watched while a project is open.
            var gumProject = _projectState.GetLoadedProject();
            BehaviorSave? behavior = FindBehavior(file.CaseSensitiveNoPathNoExtension);

            var refreshingSelected = behavior == _selectedState.SelectedBehavior;

            if (behavior != null && _unsavedChangesTracker.HasUnsavedChanges(behavior)
                && UserKeepsUnsavedChanges(behavior.Name, file))
            {
                return KeptUnsavedChangesTo(behavior.Name);
            }

            string? whatHappened = null;
            if (behavior != null)
            {
                whatHappened = Reloaded(behavior.Name);
                // The copy the reload replaces, to find the variables its removed lines materialized.
                BehaviorSave previousBehavior = behavior;
                gumProject.ReloadBehavior(behavior);

                if (_behaviorsReloadedWhileDeferring != null && !refreshingSelected)
                {
                    _projectRefreshPending = true;
                }
                else
                {
                    InitializeProject();
                    if (refreshingSelected)
                    {
                        _selectedState.SelectedBehavior = null;
                    }
                    _guiCommands.RefreshElementTreeView();
                }

                behavior = FindBehavior(file.CaseSensitiveNoPathNoExtension);
                if (refreshingSelected)
                {
                    _selectedState.SelectedBehavior = behavior;

                    _guiCommands.RefreshVariables(force: true);
                }

                // The behavior itself does not show on the canvas, but the values its tool-only references
                // materialize in the components implementing it, and in their instances, do.
                if (_behaviorsReloadedWhileDeferring != null)
                {
                    _behaviorsReloadedWhileDeferring.TryAdd(file.CaseSensitiveNoPathNoExtension, previousBehavior);
                }
                else
                {
                    if (behavior != null)
                    {
                        _undoManager.HandleBehaviorReloaded(behavior);
                    }
                    if (UpdateDependentsOf(
                        new Dictionary<string, ElementSave>(),
                        new Dictionary<string, BehaviorSave> { [file.CaseSensitiveNoPathNoExtension] = previousBehavior }))
                    {
                        RefreshCanvasAndVariables();
                    }
                }
            }
            return whatHappened;
        }

    }
}
