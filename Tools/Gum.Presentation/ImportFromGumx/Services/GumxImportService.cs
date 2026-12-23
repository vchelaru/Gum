using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.DataTypes.Serialization;
using Gum.DataTypes.Serialization.Json;
using Gum.StateAnimation.SaveClasses;
using Gum.Commands;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using ImportFromGumxPlugin.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ToolsUtilities;

namespace ImportFromGumxPlugin.Services;

/// <summary>
/// Orchestrates the actual import of elements from a source GumProjectSave into the destination
/// project. Writes files to disk in import order, then registers each via IImportLogic.
/// </summary>
public class GumxImportService : IGumxImportService
{
    private readonly IImportLogic _importLogic;
    // The components, screens and standards this import writes, keyed by "Subfolder/DestName", so the animation step can point
    // their AnimationFiles at the destination sidecar (#7981).
    private readonly Dictionary<string, ElementSave> _importedClones = new(StringComparer.OrdinalIgnoreCase);
    private readonly IProjectState _projectState;
    private readonly IFileCommands _fileCommands;
    private readonly IProjectManager _projectManager;
    private readonly IGumxSourceService _sourceService;
    private readonly IImportVersionGate _versionGate;
    private readonly IFileWatchIgnoreList _fileWatch;
    private readonly IFileWatchManager? _fileWatchManager;
    // Not the tool's undo-recording one: an import is not an undo step.
    private readonly IExposedNameSync _exposedNameSync = new ExposedNameSync();
    // The components Skip kept that still gained instances or states.
    private readonly List<ComponentSave> _extendedComponents = new();

    public GumxImportService(
        IImportLogic importLogic,
        IProjectState projectState,
        IFileCommands fileCommands,
        IGumxSourceService sourceService,
        IImportVersionGate versionGate,
        IProjectManager projectManager,
        IFileWatchIgnoreList fileWatch,
        IFileWatchManager? fileWatchManager = null)
    {
        _fileWatchManager = fileWatchManager;
        _fileWatch = fileWatch;
        _importLogic = importLogic;
        _projectState = projectState;
        _fileCommands = fileCommands;
        _sourceService = sourceService;
        _versionGate = versionGate;
        _projectManager = projectManager;
    }

    /// <inheritdoc/>
    public ImportDestinationStatus GetDestinationStatus(GumProjectSave source, string destinationSubfolder)
    {
        if (_projectState.ProjectDirectory is not { } projectDir)
        {
            return ImportDestinationStatus.None;
        }

        ImportSelections everything = new ImportSelections
        {
            DirectComponents = source.Components.ToList(),
            DirectScreens = source.Screens.ToList(),
            Behaviors = source.Behaviors.ToList(),
        };
        var (_, unchanged, differing) = ClassifyExistingDestinations(
            everything,
            source,
            BuildNameMap(everything, destinationSubfolder),
            BuildQualifiedNameMap(everything, destinationSubfolder),
            projectDir,
            IsDestinationJsonFormat);

        return new ImportDestinationStatus(ToKeys(differing), ToKeys(unchanged));

        HashSet<ImportItemKey> ToKeys(HashSet<object> items)
        {
            HashSet<ImportItemKey> keys = new HashSet<ImportItemKey>();
            foreach (object item in items)
            {
                keys.Add(item switch
                {
                    ComponentSave component => new ImportItemKey(ElementItemType.Component, component.Name),
                    ScreenSave screen => new ImportItemKey(ElementItemType.Screen, screen.Name),
                    BehaviorSave behavior => new ImportItemKey(ElementItemType.Behavior, behavior.Name),
                    _ => throw new InvalidOperationException($"Unexpected import item {item.GetType().Name}."),
                });
            }
            return keys;
        }
    }

    /// <summary>
    /// Whether a variable value names a file the import copies: the tool's own Source File formats
    /// (<see cref="ImageFileExtensions.AllSourceFileFormats"/>), font files, bitmap font (.fnt), tga and shader files.
    /// </summary>
    private static bool IsAssetPath(string value)
    {
        string extension = Path.GetExtension(value);
        if (extension.Length == 0)
        {
            return false;
        }

        string bare = extension.TrimStart('.');
        return ImageFileExtensions.AllSourceFileFormats.Contains(bare, StringComparer.OrdinalIgnoreCase)
            || bare.Equals("tga", StringComparison.OrdinalIgnoreCase)
            || bare.Equals("fnt", StringComparison.OrdinalIgnoreCase)
            || ShaderFileExtensions.Contains(bare)
            || global::RenderingLibrary.Graphics.Fonts.BmfcSave.FontFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public async Task<ImportResult> ImportAsync(
        ImportSelections selections,
        GumProjectSave source,
        string sourceBase,
        string destinationSubfolder,
        ConflictResolution conflictResolution = ConflictResolution.Cancel,
        Action? beforeImport = null,
        bool replaceStandardAnimations = true)
    {
        var result = new ImportResult();
        _importedClones.Clear();
        _extendedComponents.Clear();
        if (_projectState.GumProjectSave is { } destination)
        {
            result.VersionRejection = _versionGate.GetRejection(
                source.Version, destination.Version, "The source project");
            if (result.VersionRejection != null)
            {
                return result;
            }
        }

        string projectDir = _projectState.ProjectDirectory
            ?? throw new InvalidOperationException("No project is loaded");

        // The import compares with, writes and reopens the project's files, so what is only in memory is saved first.
        if (!_fileCommands.SaveUnsavedChangesBefore("Import from .gumx"))
        {
            result.WasCanceled = true;
            return result;
        }

        var nameMap = BuildNameMap(selections, destinationSubfolder);
        var qualifiedNameMap = BuildQualifiedNameMap(selections, destinationSubfolder);

        // Conflicts are file-level: a destination element file already exists at the same path.
        // The set of names is needed downstream regardless of resolution so writers can decide
        // whether to skip the file write (Skip) or write it themselves (Overwrite). An overwritten element
        // the project already lists is not registered again: it refreshes on the post-import reload.
        // A destination file whose content already equals what would be written is not a conflict:
        // it is left alone, so re-importing an unchanged source stays a no-op.
        ExternalAssetPlan externalPlan = ExternalAssetPlan.Build(
            CollectReferencedAssetPaths(selections.Standards.Cast<ElementSave>()
                .Concat(selections.TransitiveComponents)
                .Concat(selections.DirectComponents)
                .Concat(selections.DirectScreens))
                .Concat(CollectBehaviorAssetPaths(selections.Behaviors)),
            sourceBase, projectDir);
        var (conflicts, unchanged, _) = ClassifyExistingDestinations(
            selections, source, nameMap, qualifiedNameMap, projectDir, IsDestinationJsonFormat, externalPlan);
        if (conflicts.Count > 0 && conflictResolution == ConflictResolution.Cancel)
        {
            result.ConflictingElements.AddRange(conflicts);
            return result;
        }
        var conflictNameSet = new HashSet<string>(conflicts, StringComparer.Ordinal);

        // An earlier import can have written an unchanged item but not every file that goes with it, so what is missing
        // is still brought in.
        List<ComponentSave> unchangedComponents = selections.TransitiveComponents.Concat(selections.DirectComponents)
            .Where(unchanged.Contains).ToList();
        List<ScreenSave> unchangedScreens = selections.DirectScreens.Where(unchanged.Contains).ToList();
        List<ElementSave> unchangedElements = unchangedComponents.Concat<ElementSave>(unchangedScreens).ToList();
        bool IsInProject(string assetPath) => File.Exists(DestinationPathFor(assetPath, projectDir, externalPlan));
        List<string> unchangedAssetPaths = CollectReferencedAssetPaths(unchangedElements)
            .Concat(CollectOutsideBehaviorAssetPaths(selections.Behaviors.Where(unchanged.Contains), sourceBase))
            // A chain or font that is there can still lack a texture.
            .Where(path => LinkedTextureNames.IsLinkingFile(path) || !IsInProject(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        selections = selections.WithoutUnchanged(unchanged);

        string? projectFile = _projectState.GumProjectSave?.FullFileName;
        if (projectFile != null && ImportFile.IsReadOnly(projectFile) && AddsToProject())
        {
            throw new ImportFailedException(
                new IOException($"\"{Path.GetFileName(projectFile)}\" is read-only, so the new items cannot be added to the project"),
                result.WrittenFiles);
        }

        bool IsListed(object item) => item switch
        {
            ComponentSave component => IsComponentListed(nameMap.GetValueOrDefault(component.Name) ?? component.Name),
            ScreenSave screen => IsScreenListed(nameMap.GetValueOrDefault(screen.Name) ?? screen.Name),
            BehaviorSave behavior => IsBehaviorListed(behavior.Name),
            _ => false,
        };

        // Whether the import would list an item the project does not have. One kept by Skip stays as it is.
        bool AddsToProject()
        {
            bool IsKept(string name) => conflictResolution == ConflictResolution.Skip && conflictNameSet.Contains(name);
            return selections.TransitiveComponents.Concat<ElementSave>(selections.DirectComponents).Concat(selections.DirectScreens)
                    .Any(element => !element.IsSourceFileMissing && !IsListed(element)
                        && !IsKept(nameMap.GetValueOrDefault(element.Name) ?? element.Name))
                || selections.Behaviors.Any(behavior => !behavior.IsSourceFileMissing && !IsListed(behavior) && !IsKept(behavior.Name));
        }

        // The items the import brought in, or left as they are on Skip.
        HashSet<object> imported = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Exception? failure = null;
        try
        {
            // The project is reopened from disk below, so everything the import saves is written whatever the Auto Save setting.
            using IDisposable importSaves = _projectManager.ForceAutoSave();
            beforeImport?.Invoke();

            // Pre-fetch all assets for all candidate elements in parallel, so we can gate each
            // element's import on whether its required assets are actually available.
            var allCandidateElements = selections.Standards.Cast<ElementSave>()
                .Concat(selections.TransitiveComponents)
                .Concat(selections.DirectComponents)
                .Concat(selections.DirectScreens)
                .ToList();
            List<string> behaviorAssetPaths = CollectOutsideBehaviorAssetPaths(selections.Behaviors, sourceBase);

            var assetsByElement = allCandidateElements.ToDictionary(
                e => e,
                e => CollectReferencedAssetPaths(new[] { e }));

            var allAssetPaths = assetsByElement.Values
                .SelectMany(p => p)
                .Concat(behaviorAssetPaths)
                .Concat(unchangedAssetPaths)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var fetchTasks = allAssetPaths
                .Select(async p =>
                {
                    // A file whose real path is outside the source project (a link planted in it) is reported and treated as missing.
                    // A plain "..", absolute or missing path is not a link escape: planned files are copied to external.
                    string? refusal = externalPlan.Contains(p) ? null : SourceProjectContainment.GetRefusal(sourceBase, p);
                    if (refusal != null && refusal != SourceProjectContainment.LeavesProjectReason)
                    {
                        result.AddSkipped(p, refusal);
                        return (path: p, file: default(FetchedFile));
                    }
                    return (path: p, file: await FetchFileAsync(p.Replace('\\', '/'), sourceBase));
                })
                .ToList();
            Dictionary<string, FetchedFile> fetchedFiles = (await Task.WhenAll(fetchTasks))
                .ToDictionary(t => t.path, t => t.file, StringComparer.OrdinalIgnoreCase);
            var assetCache = fetchedFiles.ToDictionary(pair => pair.Key, pair => pair.Value.Bytes, StringComparer.OrdinalIgnoreCase);

            // The reason an item is not imported because of the files it uses, or null when they are all there.
            string? DescribeUnavailableFiles(IEnumerable<string> paths)
            {
                List<string> unavailable = paths.Where(p => fetchedFiles.TryGetValue(p, out FetchedFile file) && file.Bytes == null).ToList();
                List<string> unreadable = unavailable.Where(p => fetchedFiles[p].ReadFailure != null).ToList();
                return unreadable.Count > 0 ? "file(s) it uses could not be read: " + string.Join(", ", unreadable)
                    : unavailable.Count > 0 ? "file(s) it uses not found: " + string.Join(", ", unavailable)
                    : null;
            }

            // Whatever the source lists but did not load is reported here; an empty stand-in for a missing
            // file is never written as if it were the real element.
            foreach (SourceProblem problem in GumxSourceProblems.Find(source)
                .Where(problem => selections.ReportSourceProblem?.Invoke(problem) ?? true))
                result.AddSkipped(problem.Name, problem.Reason);

            // The textures inside each fetched .achx/.achj are found now and fetched with the rest.
            Dictionary<string, LinkedTextures> linkedTextures = await ResolveLinkedTexturesAsync(assetCache, sourceBase, externalPlan);

            HashSet<ElementSave> skippedElements = allCandidateElements.Where(e => e.IsSourceFileMissing).ToHashSet();
            foreach (ElementSave element in allCandidateElements.Where(e => !e.IsSourceFileMissing))
            {
                if (DescribeUnavailableFiles(assetsByElement[element]) is { } reason)
                {
                    skippedElements.Add(element);
                    result.AddSkipped(element.Name, reason);
                }
            }

            // A Source File whose extension the importer does not recognise is never fetched or copied, so say so.
            foreach (ElementSave element in allCandidateElements.Where(e => !skippedElements.Contains(e)))
            {
                foreach (string path in CollectUnrecognizedSourceFiles(element))
                    result.AddSkipped(path, $"Source File used by \"{element.Name}\" has an unrecognized extension, so it was not copied");
            }

            foreach (string linkingPath in CollectReferencedAssetPaths(allCandidateElements.Where(e => !skippedElements.Contains(e))))
            {
                if (linkedTextures.TryGetValue(linkingPath, out LinkedTextures? linked))
                    ReportLinkProblems(linkingPath, linked, result);
            }

            foreach (string path in unchangedAssetPaths)
            {
                FetchedFile file = fetchedFiles[path];
                if (file.Bytes == null && !IsInProject(path))
                    result.AddSkipped(path, file.ReadFailure ?? "file not found");
                else if (linkedTextures.TryGetValue(path, out LinkedTextures? linked))
                    ReportMissingTextures(path, linked, result, isInProject: IsInProject);
            }

            bool IsWritten(ElementSave element) =>
                !skippedElements.Contains(element)
                && !(conflictResolution == ConflictResolution.Skip
                    && conflictNameSet.Contains(nameMap.TryGetValue(element.Name, out var destName) ? destName : element.Name));

            // A component kept by Skip still gains the instances the imported elements read through
            // VariableReferences and it lacks, such as a Styles swatch a newer control uses (#6755), and the
            // category states they select on its instances, such as a new Icon color (#6764).
            // Everything it already has stays as it is, since the user may have changed it. This runs
            // before anything registers, so each element's error check already sees the added instances.
            if (conflictResolution == ConflictResolution.Skip)
            {
                Dictionary<string, ComponentSave> keptComponents = selections.TransitiveComponents
                    .Concat(selections.DirectComponents)
                    .Where(c => !skippedElements.Contains(c) && !IsWritten(c))
                    .GroupBy(c => c.Name)
                    .ToDictionary(g => g.Key, g => g.First());
                if (keptComponents.Count > 0)
                {
                    // Unchanged elements read them too: the import that wrote those can have failed to add the instances.
                    AddMissingReferencedInstances(keptComponents, allCandidateElements.Where(IsWritten).Concat(unchangedElements), projectDir, nameMap, result, externalPlan);
                }
            }

            void Finish(object item, string name, string? failure)
            {
                if (failure == null)
                    imported.Add(item);
                else
                    result.AddSkipped(name, failure);
            }

            string? ImportComponent(ComponentSave component) => ImportElementInMemory(component, "Components",
                ComponentExtension(IsDestinationJsonFormat), IsComponentListed, clone => _importLogic.ImportComponent(clone, saveProject: false),
                projectDir, nameMap, qualifiedNameMap, conflictNameSet, conflictResolution, result, externalPlan);

            string? ImportScreen(ScreenSave screen) => ImportElementInMemory(screen, "Screens",
                ScreenExtension(IsDestinationJsonFormat), IsScreenListed, clone => _importLogic.ImportScreen(clone, saveProject: false),
                projectDir, nameMap, qualifiedNameMap, conflictNameSet, conflictResolution, result, externalPlan);

            try
            {
                // 1. Standards (always overwritten by design — see GumxImportServiceTests on standards)
                foreach (var standard in selections.Standards.Where(s => !skippedElements.Contains(s)))
                {
                    Finish(standard, "Standards/" + standard.Name,
                        await WriteAndImportStandardAsync(standard, source, sourceBase, projectDir, result, externalPlan));
                }

                // 2. Transitive components — topological order (already sorted by GumxDependencyResolver)
                foreach (var component in selections.TransitiveComponents.Where(c => !skippedElements.Contains(c)))
                {
                    Finish(component, component.Name, ImportComponent(component));
                }

                // 3. Behaviors
                foreach (var behavior in selections.Behaviors.Where(b => !b.IsSourceFileMissing))
                {
                    Finish(behavior, "Behaviors/" + behavior.Name,
                        DescribeUnavailableFiles(CollectOutsideBehaviorAssetPaths(new[] { behavior }, sourceBase))
                        ?? await WriteAndImportBehaviorAsync(behavior, source, sourceBase, projectDir, nameMap, conflictNameSet, conflictResolution, result, externalPlan));
                }

                // 4. Direct components
                foreach (var component in selections.DirectComponents.Where(c => !skippedElements.Contains(c)))
                {
                    Finish(component, component.Name, ImportComponent(component));
                }

                // 5. Screens
                foreach (var screen in selections.DirectScreens.Where(s => !skippedElements.Contains(s)))
                {
                    Finish(screen, screen.Name, ImportScreen(screen));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // What was imported before it still gets its files, and is saved and reopened below.
                failure = exception;
            }

            bool addedTokenFiles = false;
            try
            {
                // 6. Write pre-fetched asset files to disk for imported elements
                List<string> importedAssetPaths = CollectReferencedAssetPaths(allCandidateElements.Where(imported.Contains))
                    .Concat(CollectOutsideBehaviorAssetPaths(selections.Behaviors.Where(imported.Contains), sourceBase))
                    .Concat(unchangedAssetPaths)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                CopyAssets(importedAssetPaths.Select(path => (path, assetCache.GetValueOrDefault(path)))
                    .Concat(importedAssetPaths.Where(linkedTextures.ContainsKey)
                        .SelectMany(path => linkedTextures[path].Textures.Select(texture => (texture.Key, texture.Value.Bytes)))),
                    projectDir, result, externalPlan);

                // An unchanged element that lists other animation files does not use the one the import writes.
                bool LacksAnimationFile(ElementSave element)
                {
                    string relativePath = element.Subfolder + "/" + (nameMap.GetValueOrDefault(element.Name) ?? element.Name)
                        + ElementAnimationsSave.GetFileNameSuffix(IsDestinationJsonFormat);
                    return !File.Exists(Path.Combine(projectDir, relativePath))
                        && (!source.UsesExplicitAnimationFileReferences
                            || element.AnimationFiles.All(file => file.Replace('\\', '/').Equals(relativePath, StringComparison.OrdinalIgnoreCase)));
                }

                // 7. Copy sibling .ganx (state animation) files for each imported element. A conflicting
                // element left alone by Skip keeps its own animations too.
                var allComponents = selections.TransitiveComponents.Cast<ElementSave>()
                    .Concat(selections.DirectComponents)
                    .Where(c => imported.Contains(c) && IsWritten(c))
                    .Concat(unchangedComponents.Where(LacksAnimationFile));
                await CopyGanxFilesAsync(source.UsesExplicitAnimationFileReferences, allComponents, "Components", nameMap, sourceBase, projectDir, result);
                await CopyGanxFilesAsync(source.UsesExplicitAnimationFileReferences,
                    selections.DirectScreens.Cast<ElementSave>().Where(s => imported.Contains(s) && IsWritten(s))
                        .Concat(unchangedScreens.Where(LacksAnimationFile)),
                    "Screens", nameMap, sourceBase, projectDir, result);
                // A standard's animations are replaced whole along with its element file (#5238, #5340),
                // including by none when the source has none. Standards are never renamed, so no name map.
                if (replaceStandardAnimations)
                {
                    await CopyGanxFilesAsync(source.UsesExplicitAnimationFileReferences,
                        selections.Standards.Cast<ElementSave>().Where(imported.Contains),
                        "Standards", new Dictionary<string, string>(), sourceBase, projectDir, result,
                        removeWhenSourceHasNone: true);
                }

                // 8. The source's design token files that written elements read are listed in the destination (#8975).
                if (_projectState.GumProjectSave is { } destinationProject)
                {
                    int tokenFileCount = destinationProject.DesignTokenFiles.Count;
                    DesignTokenFileImport.AddUsedTokenFiles(allCandidateElements.Where(e => imported.Contains(e) && IsWritten(e)), source, sourceBase,
                        destinationProject, projectDir, result);
                    addedTokenFiles = destinationProject.DesignTokenFiles.Count > tokenFileCount;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failure ??= exception;
            }

            // 9. Save project then reload (standards take effect only after reload)
            List<object> listed = imported.Where(IsListed).ToList();
            bool isReadOnly = projectFile != null && ImportFile.IsReadOnly(projectFile);
            bool wasSaved = !isReadOnly && _fileCommands.TryAutoSaveProject();
            if (projectFile is not null)
            {
                await (wasSaved ? _fileCommands.LoadProjectAsync(projectFile) : _fileCommands.ReloadSavedProjectAsync());

                List<object> notSaved = listed.Where(item => !IsListed(item)).ToList();
                if (notSaved.Count > 0 || (isReadOnly && addedTokenFiles))
                {
                    imported.ExceptWith(notSaved);
                    failure ??= new IOException($"\"{Path.GetFileName(projectFile)}\" could not be saved, so the project does not list everything that was imported");
                }
            }

            SyncExposedNames();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The import writes in place (the project's own save and the registration of each
            // element are not stageable), so a failure leaves the files written so far.
            failure ??= exception;
        }
        finally
        {
            // Elements registered, files written and Standards or fonts changed by the import may name files the
            // File Watch's kept set does not list. A reload tells it too, but a failed import skips that, and fires no
            // event of its own for what it wrote.
            _fileWatchManager?.InvalidateReferencedFiles();
        }

        if (failure != null)
        {
            throw new ImportFailedException(failure, result.WrittenFiles, DescribeNotImported(selections, imported));
        }
        return result;
    }

    // The selected items a failed import did not bring in, named the way skipped ones are.
    private static List<string> DescribeNotImported(ImportSelections selections, HashSet<object> imported) =>
        selections.Standards.Select(standard => (Item: (object)standard, Name: "Standards/" + standard.Name))
            .Concat(selections.TransitiveComponents.Select(component => (Item: (object)component, Name: component.Name)))
            .Concat(selections.Behaviors.Select(behavior => (Item: (object)behavior, Name: "Behaviors/" + behavior.Name)))
            .Concat(selections.DirectComponents.Select(component => (Item: (object)component, Name: component.Name)))
            .Concat(selections.DirectScreens.Select(screen => (Item: (object)screen, Name: screen.Name)))
            .Where(entry => !imported.Contains(entry.Item))
            .Select(entry => entry.Name)
            .ToList();

    /// <summary>
    /// Scans all states of each element for VariableSave entries whose value looks like
    /// an asset file path (known extension). Excludes paths inside a FontCache folder.
    /// Returns each unique path once.
    /// </summary>
    private static List<string> CollectReferencedAssetPaths(IEnumerable<ElementSave> elements) =>
        CollectAssetPaths(elements.SelectMany(element => element.AllStates.SelectMany(state => state.Variables)));

    /// <summary>The same scan over a behavior's states, required variables and forms properties.</summary>
    private static List<string> CollectBehaviorAssetPaths(IEnumerable<BehaviorSave> behaviors) =>
        CollectAssetPaths(behaviors.SelectMany(ExternalAssetPlan.GetVariables));

    /// <summary>
    /// Only the files a behavior names from outside the source project: those are copied to external and
    /// a missing one skips the behavior. Inside-project files are left alone, as before external files existed.
    /// </summary>
    private static List<string> CollectOutsideBehaviorAssetPaths(IEnumerable<BehaviorSave> behaviors, string sourceBase) =>
        CollectBehaviorAssetPaths(behaviors).Where(path => ExternalAssetPlan.IsOutside(sourceBase, path)).ToList();

    private static List<string> CollectAssetPaths(IEnumerable<VariableSave> variables)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var variable in variables)
        {
            if (variable.Value is string stringValue && !string.IsNullOrEmpty(stringValue)
                && IsAssetPath(stringValue)
                && !IsFontCachePath(stringValue)
                && seen.Add(stringValue))
            {
                result.Add(stringValue);
            }
        }
        return result;
    }

    /// <summary>
    /// Source File values of the element that name a file with an extension the import does not copy
    /// (<see cref="IsAssetPath"/>). Web addresses and extensionless values are not files to copy.
    /// </summary>
    private static IEnumerable<string> CollectUnrecognizedSourceFiles(ElementSave element) =>
        element.AllStates
            .SelectMany(state => state.Variables)
            .Where(variable => (variable.Name == "SourceFile" || variable.Name.EndsWith(".SourceFile", StringComparison.Ordinal))
                && variable.Value is string { Length: > 0 } value
                && Path.GetExtension(value).Length > 0
                && !value.Contains("://")
                && !IsAssetPath(value))
            .Select(variable => (string)variable.Value!)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>A source file's content; without it, <see cref="ReadFailure"/> says why it could not be read, or is null when there is no such file.</summary>
    private readonly record struct FetchedFile(byte[]? Bytes, string? ReadFailure);

    private async Task<FetchedFile> FetchFileAsync(string relativePath, string sourceBase)
    {
        try
        {
            return new FetchedFile(await _sourceService.FetchBinaryAsync(relativePath, sourceBase), null);
        }
        catch (Exception exception) when (ImportFile.IsFileFailure(exception))
        {
            return new FetchedFile(null, $"could not be read ({ImportFile.FirstLine(exception)})");
        }
    }

    /// <summary>Writes a project file with <see cref="ImportFile.TryWrite"/> and records it. Returns null, or why it failed.</summary>
    private string? TryWrite(string path, ImportResult result, Action<string> write)
    {
        MuteFileWatcher(path);
        string? failure = ImportFile.TryWrite(path, write);
        if (failure == null && !result.WrittenFiles.Contains(path)) { result.WrittenFiles.Add(path); }
        return failure;
    }

    /// <summary>
    /// The textures one .achx/.achj or .fnt lists: each as its source-relative path with the fetched file, plus the entries that
    /// were refused and why.
    /// </summary>
    private sealed class LinkedTextures
    {
        public string? LoadFailure;
        public Dictionary<string, FetchedFile> Textures { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Name, string Reason)> Refused { get; } = new();
    }

    /// <summary>
    /// Loads each fetched animation chain and bitmap font with Gum's own loader and fetches the textures it lists. A texture
    /// name is relative to that file (or to the project when a chain says FileRelativeTextures is false).
    /// </summary>
    private async Task<Dictionary<string, LinkedTextures>> ResolveLinkedTexturesAsync(
        Dictionary<string, byte[]?> assetCache, string sourceBase, ExternalAssetPlan externalPlan)
    {
        Dictionary<string, LinkedTextures> linkingFiles = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Task<FetchedFile>> fetches = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string linkingPath, byte[]? bytes) in assetCache.Where(pair => pair.Value != null && LinkedTextureNames.IsLinkingFile(pair.Key)))
        {
            LinkedTextures linked = new LinkedTextures();
            linkingFiles[linkingPath] = linked;

            List<string> names;
            bool isFileRelative;
            string temp = Path.Combine(Path.GetTempPath(), "GumLinks_" + Guid.NewGuid().ToString("N") + Path.GetExtension(linkingPath));
            try
            {
                File.WriteAllBytes(temp, bytes!);
                (names, isFileRelative) = LinkedTextureNames.Read(temp);
            }
            catch (Exception exception)
            {
                linked.LoadFailure = exception.Message;
                continue;
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            string[] baseSegments = isFileRelative
                ? linkingPath.Split('/', '\\').SkipLast(1).ToArray()
                : Array.Empty<string>();
            foreach (string name in names)
            {
                string? resolved;
                string? refusal = null;
                if (externalPlan.HasChain(linkingPath) && !Path.IsPathRooted(name) && !name.Contains("://"))
                {
                    externalPlan.TryGetChainTexture(linkingPath, name, out string planned);
                    resolved = planned;
                }
                else
                {
                    resolved = ResolveTexturePath(baseSegments, name, out refusal);
                }
                if (resolved == null)
                {
                    linked.Refused.Add((name, refusal!));
                    continue;
                }
                string? linkRefusal = externalPlan.Contains(resolved) ? null : SourceProjectContainment.GetRefusal(sourceBase, resolved);
                if (linkRefusal != null && linkRefusal != SourceProjectContainment.LeavesProjectReason)
                {
                    linked.Refused.Add((resolved, linkRefusal));
                    continue;
                }
                if (!fetches.ContainsKey(resolved))
                {
                    fetches[resolved] = FetchFileAsync(resolved, sourceBase);
                }
                linked.Textures[resolved] = default;
            }
        }

        await Task.WhenAll(fetches.Values);
        foreach (LinkedTextures linked in linkingFiles.Values)
        {
            foreach (string resolved in linked.Textures.Keys.ToList())
                linked.Textures[resolved] = fetches[resolved].Result;
        }
        return linkingFiles;
    }

    /// <summary>
    /// Joins <paramref name="name"/> onto <paramref name="baseSegments"/> as a forward-slash path inside the
    /// source project; null (with the reason) for an absolute path, a web address, or a path that leaves the project.
    /// </summary>
    private static string? ResolveTexturePath(string[] baseSegments, string name, out string? refusal)
    {
        refusal = null;
        if (name.Contains("://") || Path.IsPathRooted(name) || name.StartsWith('/') || name.StartsWith('\\')
            || (name.Length >= 2 && name[1] == ':'))
        {
            refusal = "absolute texture path, so it was not copied";
            return null;
        }

        List<string> stack = baseSegments.Where(segment => segment.Length > 0 && segment != ".").ToList();
        foreach (string segment in name.Split('/', '\\'))
        {
            if (segment.Length == 0 || segment == ".") continue;
            if (segment == "..")
            {
                if (stack.Count == 0)
                {
                    refusal = "texture path " + SourceProjectContainment.LeavesProjectReason;
                    return null;
                }
                stack.RemoveAt(stack.Count - 1);
            }
            else
            {
                stack.Add(segment);
            }
        }
        return stack.Count == 0 ? null : string.Join("/", stack);
    }

    private static void ReportLinkProblems(string linkingPath, LinkedTextures linked, ImportResult result)
    {
        string linkingName = Path.GetFileName(linkingPath);
        if (linked.LoadFailure != null)
            result.AddSkipped(linkingPath, $"{(LinkedTextureNames.IsFontFile(linkingPath) ? "font" : "animation chain")} could not be read, so its textures were not copied ({linked.LoadFailure})");
        foreach ((string name, string reason) in linked.Refused)
            result.AddSkipped(name, $"used by \"{linkingName}\": {reason}");
        ReportMissingTextures(linkingPath, linked, result, isInProject: _ => false);
    }

    private static void ReportMissingTextures(string linkingPath, LinkedTextures linked, ImportResult result, Func<string, bool> isInProject)
    {
        string linkingName = Path.GetFileName(linkingPath);
        foreach ((string texture, FetchedFile file) in linked.Textures.Where(pair => pair.Value.Bytes == null && !isInProject(pair.Key)))
        {
            result.AddSkipped(texture, file.ReadFailure != null
                ? $"used by \"{linkingName}\": {file.ReadFailure}"
                : $"texture used by \"{linkingName}\" not found");
        }
    }

    /// <summary>Where an asset lands in the destination: its planned copy under external, else the same relative path.</summary>
    private static string DestinationPathFor(string sourcePath, string projectDir, ExternalAssetPlan externalPlan)
    {
        string relative = externalPlan.TryGetDestination(sourcePath, out string planned) ? planned : sourcePath;
        return Path.Combine(projectDir, relative
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar));
    }

    private static bool IsFontCachePath(string relativePath) =>
        relativePath.IndexOf("FontCache/", StringComparison.OrdinalIgnoreCase) >= 0
        || relativePath.IndexOf("FontCache\\", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>
    /// Writes each pre-fetched file the project does not have yet, once. One without bytes was reported when it was fetched.
    /// </summary>
    private void CopyAssets(IEnumerable<(string Path, byte[]? Bytes)> assets, string projectDir, ImportResult result, ExternalAssetPlan externalPlan)
    {
        foreach ((string relativePath, byte[]? bytes) in assets.DistinctBy(asset => asset.Path, StringComparer.OrdinalIgnoreCase))
        {
            string destPath = DestinationPathFor(relativePath, projectDir, externalPlan);
            if (!File.Exists(destPath))
            {
                if (bytes == null) continue;
                if (TryWrite(destPath, result, path => File.WriteAllBytes(path, bytes)) is { } failure)
                {
                    result.AddSkipped(relativePath, failure);
                    continue;
                }
            }
            result.CopiedAssets.Add(relativePath);
        }
    }

    /// <summary>
    /// Copies the sibling state-animation file for each element, if one exists in the source. The
    /// naming convention is {elementName}Animations.ganx/.ganj, located in the same subfolder as
    /// the element file (e.g. Components/Controls/ButtonAnimations.ganx). Both source extensions
    /// are attempted, and whichever is found is re-serialized into the destination project's own
    /// format - a byte copy would put XML inside a .ganj the runtime then fails to parse
    /// (issue #4595). Skips elements that have neither file, unless
    /// <paramref name="removeWhenSourceHasNone"/> is set, in which case the destination's sidecar is
    /// deleted so it matches the source.
    /// </summary>
    private async Task CopyGanxFilesAsync(
        bool sourceUsesExplicitReferences,
        IEnumerable<ElementSave> elements,
        string elementSubfolder,
        Dictionary<string, string> nameMap,
        string sourceBase,
        string projectDir,
        ImportResult result,
        bool removeWhenSourceHasNone = false)
    {
        foreach (var element in elements)
        {
            string sourceName = element.Name;
            string destName = nameMap.TryGetValue(sourceName, out var mapped) ? mapped : sourceName;
            string skippedName = $"{elementSubfolder}/{sourceName} animations";

            string destPath = Path.Combine(projectDir, elementSubfolder,
                destName + ElementAnimationsSave.GetFileNameSuffix(IsDestinationJsonFormat));

            ElementAnimationsSave? animations;
            try
            {
                animations = sourceUsesExplicitReferences
                    ? await FetchListedSourceAnimationsAsync(element, sourceBase)
                    : await FetchSourceAnimationsAsync(elementSubfolder, sourceName, sourceBase);
            }
            catch (Exception exception)
            {
                result.AddSkipped(skippedName, $"its animation file could not be read ({ImportFile.FirstLine(exception)})");
                continue;
            }
            if (animations == null)
            {
                if (removeWhenSourceHasNone && File.Exists(destPath))
                {
                    MuteFileWatcher(destPath);
                    if (ImportFile.TryDelete(destPath) is { } deleteFailure) { result.AddSkipped(skippedName, deleteFailure); }
                }
                continue;
            }

            string? failure = TryWrite(destPath, result, animations.Save)
                ?? ListDestinationSidecar(elementSubfolder, destName, projectDir, result);
            if (failure != null) result.AddSkipped(skippedName, failure);
        }
    }

    // The source's paths mean nothing in the destination, so the clone starts with none; the animation step lists the
    // destination sidecar once it is written.
    private void TrackClone(ElementSave clone)
    {
        clone.AnimationFiles.Clear();
        _importedClones[clone.Subfolder + "/" + clone.Name] = clone;
    }

    // Whether this import wrote another version of the element over the file of the one in memory.
    private bool IsOverwritten(ElementSave inMemory) =>
        _importedClones.TryGetValue(inMemory.Subfolder + "/" + inMemory.Name, out ElementSave? clone) && clone != inMemory;

    // Lists the sidecar just written on the imported element and writes the element again, since it was saved before
    // the animation step. Returns null, or why it could not be written.
    private string? ListDestinationSidecar(string elementSubfolder, string destName, string projectDir, ImportResult result)
    {
        if (_projectState.GumProjectSave is not { } destination ||
            !_importedClones.TryGetValue(elementSubfolder + "/" + destName, out ElementSave? clone) ||
            !ElementAnimationFiles.UpdateReference(clone, destination, hasAnimations: true))
        {
            return null;
        }
        string extension = clone switch
        {
            ScreenSave => ScreenExtension(IsDestinationJsonFormat),
            StandardElementSave => StandardExtension(IsDestinationJsonFormat),
            _ => ComponentExtension(IsDestinationJsonFormat),
        };
        return WriteElementToDisk(clone, Path.Combine(projectDir, elementSubfolder, destName + "." + extension), result);
    }

    /// <summary>
    /// Loads every animation file the source element lists in <see cref="ElementSave.AnimationFiles"/> (#7981), merged
    /// in list order into the one sidecar the destination writes, or null when it lists none. A listed file the source
    /// does not have is an error, reported as a skipped item.
    /// </summary>
    private async Task<ElementAnimationsSave?> FetchListedSourceAnimationsAsync(ElementSave element, string sourceBase)
    {
        ElementAnimationsSave? merged = null;
        foreach (string listed in element.AnimationFiles)
        {
            string relativeSourcePath = listed.Replace('\\', '/');
            string? refusal = SourceProjectContainment.GetRefusal(sourceBase, relativeSourcePath);
            if (refusal != null) throw new IOException($"{relativeSourcePath} {refusal}");

            byte[] bytes = await _sourceService.FetchBinaryAsync(relativeSourcePath, sourceBase)
                ?? throw new IOException($"{relativeSourcePath} was not found");
            ElementAnimationsSave animations = DeserializeAnimations(bytes, relativeSourcePath.EndsWith(
                "." + ElementAnimationsSave.JsonFileExtension, StringComparison.OrdinalIgnoreCase));
            if (merged == null)
            {
                merged = animations;
            }
            else
            {
                merged.Animations.AddRange(animations.Animations);
            }
        }
        return merged;
    }

    private static ElementAnimationsSave DeserializeAnimations(byte[] bytes, bool isJson) =>
        isJson
            ? GumAnimationJsonFileSerializer.DeserializeElementAnimations(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'))
            : FileManager.XmlDeserializeFromStream<ElementAnimationsSave>(new MemoryStream(bytes));

    /// <summary>
    /// Loads {elementName}Animations from the source's .ganx or .ganj, whichever exists, or null
    /// when it has neither.
    /// </summary>
    private async Task<ElementAnimationsSave?> FetchSourceAnimationsAsync(
        string elementSubfolder, string sourceName, string sourceBase)
    {
        foreach (bool isSourceJson in new[] { false, true })
        {
            string relativeSourcePath = $"{elementSubfolder}/{sourceName}" +
                ElementAnimationsSave.GetFileNameSuffix(isSourceJson);

            string? refusal = SourceProjectContainment.GetRefusal(sourceBase, relativeSourcePath);
            if (refusal != null) throw new IOException($"{relativeSourcePath} {refusal}");

            byte[]? bytes = await _sourceService.FetchBinaryAsync(relativeSourcePath, sourceBase);
            if (bytes == null)
            {
                continue;
            }

            return DeserializeAnimations(bytes, isSourceJson);
        }
        return null;
    }

    /// <summary>
    /// A conflict is a destination file that already exists with different content, so every path
    /// here uses the destination project's own format - in a .gumj project the existing file is a
    /// .gucj, and probing for .gucx would report no conflict and then silently overwrite (issue
    /// #4595). An existing file whose content equals what the import would write is unchanged, not
    /// a conflict; an unreadable one counts as different. A file the project does not list is never
    /// unchanged: when its content matches, the element is new, so that importing it lists it.
    /// </summary>
    private (List<string> Conflicts, HashSet<object> Unchanged, HashSet<object> Differing) ClassifyExistingDestinations(
        ImportSelections selections,
        GumProjectSave sourceProject,
        Dictionary<string, string> nameMap,
        Dictionary<string, string> qualifiedNameMap,
        string projectDir,
        bool isJsonFormat,
        ExternalAssetPlan? externalPlan = null)
    {
        var conflicts = new List<string>();
        var unchanged = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var differing = new HashSet<object>(ReferenceEqualityComparer.Instance);
        ObjectFinder sourceFinder = new ObjectFinder { GumProjectSave = sourceProject };

        foreach (var component in selections.TransitiveComponents.Concat(selections.DirectComponents))
        {
            string destName = nameMap.TryGetValue(component.Name, out var mapped) ? mapped : component.Name;
            string destPath = Path.Combine(projectDir, "Components", destName + "." + ComponentExtension(isJsonFormat));
            ClassifyElement(component, sourceFinder, IsComponentListed(destName), destName, destPath, nameMap, qualifiedNameMap, conflicts, unchanged, differing, externalPlan);
        }

        foreach (var screen in selections.DirectScreens)
        {
            string destName = nameMap.TryGetValue(screen.Name, out var mapped) ? mapped : screen.Name;
            string destPath = Path.Combine(projectDir, "Screens", destName + "." + ScreenExtension(isJsonFormat));
            ClassifyElement(screen, sourceFinder, IsScreenListed(destName), destName, destPath, nameMap, qualifiedNameMap, conflicts, unchanged, differing, externalPlan);
        }

        foreach (var behavior in selections.Behaviors)
        {
            string destPath = Path.Combine(projectDir, "Behaviors", behavior.Name + "." + BehaviorExtension(isJsonFormat));
            if (!File.Exists(destPath)) { continue; }

            if (IsSameContent(TryReadBehavior(destPath), RewrittenBehaviorCopy(behavior, nameMap, externalPlan)))
            {
                if (IsBehaviorListed(behavior.Name)) { unchanged.Add(behavior); }
            }
            else
            {
                conflicts.Add(behavior.Name);
                differing.Add(behavior);
            }
        }

        return (conflicts, unchanged, differing);
    }

    // Ignores case like the file system does, so a file already listed under another casing is not listed twice.
    private bool IsComponentListed(string name) => IsListed(_projectState.GumProjectSave?.Components.Select(component => component.Name), name);

    private bool IsScreenListed(string name) => IsListed(_projectState.GumProjectSave?.Screens.Select(screen => screen.Name), name);

    private bool IsBehaviorListed(string name) => IsListed(_projectState.GumProjectSave?.Behaviors.Select(behavior => behavior.Name), name);

    private static bool IsListed(IEnumerable<string>? listed, string name) =>
        listed?.Contains(name, StringComparer.OrdinalIgnoreCase) == true;

    private static void ClassifyElement<T>(
        T source,
        ObjectFinder sourceFinder,
        bool isListed,
        string destName,
        string destPath,
        Dictionary<string, string> nameMap,
        Dictionary<string, string> qualifiedNameMap,
        List<string> conflicts,
        HashSet<object> unchanged,
        HashSet<object> differing,
        ExternalAssetPlan? externalPlan)
        where T : ElementSave, new()
    {
        if (!File.Exists(destPath)) { return; }

        T incoming = BuildImportClone(source, destName, nameMap, qualifiedNameMap, externalPlan);
        T? existing = TryReadElement<T>(destPath);
        if (existing != null)
        {
            // Either project can be missing a component that declares a units variable of this element.
            UnitVariableTypes.UseSameTypes(incoming, source, sourceFinder, existing, ObjectFinder.Self);
        }
        if (IsSameContent(existing, incoming))
        {
            if (isListed) { unchanged.Add(source); }
        }
        else
        {
            conflicts.Add(destName);
            differing.Add(source);
        }
    }

    /// <summary>
    /// The behavior as the import writes it: a copy whose outside file paths point at their external copies and whose
    /// default implementation has the name its component gets in the destination.
    /// </summary>
    private static BehaviorSave RewrittenBehaviorCopy(BehaviorSave behavior, Dictionary<string, string> nameMap, ExternalAssetPlan? externalPlan)
    {
        string? defaultImplementation = DestinationDefaultImplementation(behavior.DefaultImplementation, nameMap);
        if (externalPlan is not { HasEntries: true } && defaultImplementation == behavior.DefaultImplementation) return behavior;
        BehaviorSave copy = FileManager.CloneSaveObject(behavior);
        externalPlan?.Rewrite(copy);
        copy.DefaultImplementation = defaultImplementation;
        return copy;
    }

    private static string? DestinationDefaultImplementation(string? sourceName, Dictionary<string, string> nameMap) =>
        sourceName != null && nameMap.TryGetValue(sourceName, out string? destinationName) ? destinationName : sourceName;

    private static bool IsSameContent<T>(T? existing, T incoming) where T : class
    {
        return existing != null && SerializeCompact(existing) == SerializeCompact(incoming);
    }

    private static T? TryReadElement<T>(string path) where T : ElementSave, new()
    {
        try
        {
            T? element = DeserializeElementText<T>(path, File.ReadAllText(path));
            if (element != null)
            {
                foreach (var state in element.AllStates)
                {
                    state.FixEnumerations();
                }
            }
            return element;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static BehaviorSave? TryReadBehavior(string path)
    {
        try
        {
            string content = File.ReadAllText(path);
            return string.Equals(FileManager.GetExtension(path), BehaviorReference.JsonExtension,
                StringComparison.OrdinalIgnoreCase)
                ? GumJsonFileSerializer.DeserializeBehavior(content)
                : GumFileSerializer.DeserializeBehaviorSave(content, GumProjectSave.NativeVersion);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string SerializeCompact<T>(T value)
    {
        var serializer = GumFileSerializer.GetCompactSerializer(typeof(T));
        using var writer = new StringWriter();
        serializer.Serialize(writer, value);
        return writer.ToString();
    }

    private static Dictionary<string, string> BuildNameMap(
        ImportSelections selections,
        string destinationSubfolder)
    {
        var map = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(destinationSubfolder))
        {
            return map; // No remapping needed
        }

        var allComponents = selections.DirectComponents
            .Concat(selections.TransitiveComponents);

        foreach (var component in allComponents)
        {
            string newName = destinationSubfolder.TrimEnd('/') + "/" + component.Name;
            map[component.Name] = newName;
        }

        foreach (var screen in selections.DirectScreens)
        {
            string newName = destinationSubfolder.TrimEnd('/') + "/" + screen.Name;
            map[screen.Name] = newName;
        }

        return map;
    }

    /// <summary>
    /// Builds a map of qualified element names (e.g. "Components/Styles" → "Components/Theme/Styles")
    /// for use in rewriting VariableReferences entries whose right-hand sides reference other
    /// simultaneously-imported elements by qualified name.
    /// </summary>
    private static Dictionary<string, string> BuildQualifiedNameMap(
        ImportSelections selections,
        string destinationSubfolder)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(destinationSubfolder))
        {
            return map;
        }

        string subfolder = destinationSubfolder.TrimEnd('/');

        foreach (var component in selections.DirectComponents.Concat(selections.TransitiveComponents))
        {
            map[$"Components/{component.Name}"] = $"Components/{subfolder}/{component.Name}";
        }

        foreach (var screen in selections.DirectScreens)
        {
            map[$"Screens/{screen.Name}"] = $"Screens/{subfolder}/{screen.Name}";
        }

        return map;
    }

    // IImportLogic returns null when the project already has an element of that name.
    private const string ProjectRefusedReason = "the project already has an element with this name";

    private async Task<string?> WriteAndImportStandardAsync(
        StandardElementSave standard,
        GumProjectSave source,
        string sourceBase,
        string projectDir,
        ImportResult result,
        ExternalAssetPlan externalPlan)
    {
        // Source extension follows the SOURCE project's format, destination the destination's -
        // the two are independent, so this is a re-serialize rather than a copy (issue #4595).
        bool isSourceJson = GumProjectSave.IsJsonFormat(source.FullFileName ?? "");
        string relativeSrc = $"Standards/{standard.Name}." + StandardExtension(isSourceJson);
        string destPath = Path.Combine(projectDir, "Standards",
            standard.Name + "." + StandardExtension(IsDestinationJsonFormat));

        // Standards are not imported via IImportLogic - they are loaded on project reload.
        return await CopySourceFileAsync(relativeSrc, sourceBase, destPath, result,
            text => DeserializeElementText<StandardElementSave>(relativeSrc, text),
            (standardFile, path) =>
            {
                externalPlan.Rewrite(standardFile);
                TrackClone(standardFile);
                standardFile.Save(path, UseCompact);
            });
    }

    /// <summary>
    /// Component and screen path (issue #2839 refactor): clone the source element in memory, mutate Name / BaseType /
    /// VariableReferences in-place on the clone, write it, then hand it to IImportLogic, which adds it to the project.
    /// Written first, so an element whose file cannot be written is never listed. One the project already lists is
    /// only written: IImportLogic refuses it, and the reload after the import picks up the new content.
    /// </summary>
    /// <returns>Null when the element is in (or Skip keeps the project's own), or why it is not.</returns>
    private string? ImportElementInMemory<T>(
        T sourceElement,
        string folder,
        string extension,
        Func<string, bool> isListed,
        Func<T, T?> register,
        string projectDir,
        Dictionary<string, string> nameMap,
        Dictionary<string, string> qualifiedNameMap,
        HashSet<string> conflictNameSet,
        ConflictResolution conflictResolution,
        ImportResult result,
        ExternalAssetPlan externalPlan)
        where T : ElementSave, new()
    {
        string sourceName = sourceElement.Name;
        string destName = nameMap.TryGetValue(sourceName, out var mapped) ? mapped : sourceName;
        if (conflictNameSet.Contains(destName) && conflictResolution == ConflictResolution.Skip) { return null; }

        T clone = BuildImportClone(sourceElement, destName, nameMap, qualifiedNameMap, externalPlan);
        TrackClone(clone);

        string destPath = Path.Combine(projectDir, folder, destName + "." + extension);
        bool isNewFile = !File.Exists(destPath);
        if (WriteElementToDisk(clone, destPath, result) is { } failure)
        {
            _importedClones.Remove(clone.Subfolder + "/" + clone.Name);
            return failure;
        }
        if (isListed(destName) || register(clone) != null) { return null; }

        if (isNewFile)
        {
            File.Delete(destPath);
            result.WrittenFiles.Remove(destPath);
        }
        return ProjectRefusedReason;
    }

    // "Components/Folder/Name.Instance.Variable": group 1 is the component's name, group 2 the path after it.
    private static readonly Regex ComponentReferencePathRegex = new(@"(?<![\w./])Components/([\w/]+)((?:\.\w+)+)");

    // "Instance.Variable" read from the line's own element.
    private static readonly Regex LocalReferencePathRegex = new(@"(?<![\w./:])([A-Za-z_]\w*(?:\.\w+)+)");

    /// <summary>
    /// Adds to the destination copy of each kept component the instances that <paramref name="readers"/>
    /// read through VariableReferences and it lacks. Each added instance brings its values from every
    /// state the destination also has, the parent it is attached to, and whatever its own
    /// VariableReferences read. A path through an instance of another kept component
    /// (<c>Components/Panel.Inner.Deep.X</c>) adds what that component lacks too. Existing instances and
    /// values are never changed; a reference to something the source lacks too is left for GUM0009.
    /// Category states the readers select on a kept component and it lacks are added the same way.
    /// </summary>
    private void AddMissingReferencedInstances(
        Dictionary<string, ComponentSave> keptComponents,
        IEnumerable<ElementSave> readers,
        string projectDir,
        Dictionary<string, string> nameMap,
        ImportResult result,
        ExternalAssetPlan externalPlan)
    {
        var destinations = new Dictionary<ComponentSave, ComponentSave?>();
        var added = new Dictionary<ComponentSave, List<InstanceSave>>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<(ComponentSave Owner, string[] Path)>();

        // Reader lines still use source names: the remap to a subfolder happens on their clones.
        void EnqueueReferences(IEnumerable<StateSave> states, Func<VariableListSave, bool> isReferenceList, ComponentSave? localOwner)
        {
            foreach (string line in states
                .SelectMany(state => state.VariableLists)
                .Where(isReferenceList)
                .SelectMany(list => list.ValueAsIList.OfType<string>()))
            {
                int equalsIndex = line.IndexOf('=');
                if (equalsIndex < 0) { continue; }
                string right = line.Substring(equalsIndex + 1);

                foreach (Match match in ComponentReferencePathRegex.Matches(right))
                {
                    if (keptComponents.TryGetValue(match.Groups[1].Value, out var owner))
                    {
                        pending.Enqueue((owner, match.Groups[2].Value.Substring(1).Split('.')));
                    }
                }
                if (localOwner != null)
                {
                    foreach (Match match in LocalReferencePathRegex.Matches(ComponentReferencePathRegex.Replace(right, " ")))
                    {
                        pending.Enqueue((localOwner, match.Groups[1].Value.Split('.')));
                    }
                }
            }
        }

        ComponentSave? GetDestination(ComponentSave owner)
        {
            if (!destinations.TryGetValue(owner, out var destination))
            {
                destination = TryReadElement<ComponentSave>(DestinationComponentPath(owner, projectDir, nameMap));
                destinations[owner] = destination;
            }
            return destination;
        }

        List<ElementSave> readerList = readers.ToList();
        EnqueueReferences(readerList.SelectMany(element => element.AllStates),
            list => list.GetRootName() == "VariableReferences", localOwner: null);

        // Source elements by name, to walk instance paths and base types.
        var sourceElements = new Dictionary<string, ElementSave>(StringComparer.Ordinal);
        foreach (ElementSave element in readerList.Concat(keptComponents.Values))
        {
            sourceElements.TryAdd(element.Name, element);
        }

        // The kept component that defines the category, found on the type or up its base types.
        ComponentSave? FindCategoryOwner(string? typeName, string categoryName)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (typeName != null && seen.Add(typeName) && sourceElements.TryGetValue(typeName, out var element))
            {
                if (element.Categories.Any(c => c.Name == categoryName))
                {
                    return keptComponents.TryGetValue(typeName, out var kept) ? kept : null;
                }
                typeName = element.BaseType;
            }
            return null;
        }

        // Category states the readers select on a kept component ("Icon.ColorCategoryState = Primary"
        // on an instance, a nested "Panel.Icon.ColorCategoryState", or "ColorCategoryState" on a derived
        // element) and it lacks (#6764). Each added state's own references and the instances its
        // variables set are queued, so the swatches it reads and the instances it sets come back too.
        var addedStates = new Dictionary<ComponentSave, List<(StateSaveCategory Category, StateSave State)>>();
        foreach (ElementSave reader in readerList)
        {
            foreach (VariableSave variable in reader.AllStates.SelectMany(state => state.Variables))
            {
                string[] parts = variable.Name.Split('.');
                string leaf = parts[^1];
                if (variable.Value is not string stateName || leaf.Length <= "State".Length
                    || !leaf.EndsWith("State", StringComparison.Ordinal)) { continue; }

                string? typeName = reader.BaseType;
                ElementSave? current = reader;
                for (int i = 0; i < parts.Length - 1 && current != null; i++)
                {
                    typeName = current.GetInstance(parts[i])?.BaseType;
                    current = typeName != null && sourceElements.TryGetValue(typeName, out var next) ? next : null;
                }
                string categoryName = leaf.Substring(0, leaf.Length - "State".Length);
                if (FindCategoryOwner(typeName, categoryName) is not { } owner) { continue; }
                StateSaveCategory category = owner.Categories.First(c => c.Name == categoryName);
                if (category.States.FirstOrDefault(s => s.Name == stateName) is not { } state) { continue; }
                if (GetDestination(owner) is not { } stateDestination) { continue; }
                if (stateDestination.Categories.FirstOrDefault(c => c.Name == categoryName)?.States
                    .Any(s => s.Name == stateName) == true) { continue; }

                if (!addedStates.TryGetValue(owner, out var statesForOwner))
                {
                    addedStates[owner] = statesForOwner = new List<(StateSaveCategory, StateSave)>();
                }
                if (statesForOwner.Any(pair => pair.State == state)) { continue; }
                statesForOwner.Add((category, state));
                EnqueueReferences(new[] { state }, list => list.GetRootName() == "VariableReferences", localOwner: owner);
                foreach (string? sourceObject in state.Variables.Select(v => v.SourceObject)
                    .Concat(state.VariableLists.Select(l => VariableSave.GetSourceObject(l.Name))).Distinct())
                {
                    if (sourceObject != null)
                    {
                        pending.Enqueue((owner, new[] { sourceObject }));
                    }
                }
            }
        }

        while (pending.Count > 0)
        {
            var (owner, path) = pending.Dequeue();
            if (!visited.Add(owner.Name + "|" + string.Join(".", path))) { continue; }
            if (owner.GetInstance(path[0]) is not { } instance) { continue; }

            if (GetDestination(owner) is not { } destination) { continue; }

            if (!added.TryGetValue(owner, out var addedToOwner))
            {
                added[owner] = addedToOwner = new List<InstanceSave>();
            }
            if (destination.GetInstance(instance.Name) == null && !addedToOwner.Contains(instance))
            {
                addedToOwner.Add(instance);
                string prefix = instance.Name + ".";
                if (owner.DefaultState?.Variables.FirstOrDefault(v => v.Name == prefix + "Parent")?.Value is string parent
                    && parent.Length > 0)
                {
                    pending.Enqueue((owner, new[] { parent.Split('.')[0] }));
                }
                EnqueueReferences(owner.AllStates, list => list.Name == prefix + "VariableReferences", localOwner: owner);
            }

            // Inner.Deep.X: Deep lives in Inner's component, which may be kept too.
            if (path.Length > 2 && instance.BaseType != null && keptComponents.TryGetValue(instance.BaseType, out var inner))
            {
                pending.Enqueue((inner, path.Skip(1).ToArray()));
            }
        }

        var changedOwners = added.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key)
            .Concat(addedStates.Keys)
            .Distinct();
        foreach (ComponentSave owner in changedOwners)
        {
            ComponentSave destination = destinations[owner]!;
            string destName = nameMap.TryGetValue(owner.Name, out var mapped) ? mapped : owner.Name;
            AddTo(destination);
            if (WriteElementToDisk(destination, DestinationComponentPath(owner, projectDir, nameMap), result) is { } failure)
            {
                result.AddSkipped(owner.Name, failure);
                continue;
            }
            if (_projectState.GumProjectSave?.Components.FirstOrDefault(c => c.Name == destName) is { } inMemory)
            {
                AddTo(inMemory);
            }
            _extendedComponents.Add(destination);

            void AddTo(ComponentSave target)
            {
                // States first, so an instance added below also gets its values in them.
                if (addedStates.TryGetValue(owner, out var states))
                {
                    AddCategoryStates(states, target, externalPlan);
                }
                if (added.TryGetValue(owner, out var instances))
                {
                    AddInstances(owner, instances, target, nameMap, externalPlan);
                }
            }
        }
    }

    // An imported element can derive from a kept one, and a kept one from an overwritten one, whose exposed names differ
    // from the names its states were saved with.
    private void SyncExposedNames()
    {
        if (_projectState.GumProjectSave is not { } project)
        {
            return;
        }

        HashSet<string> names = _importedClones.Values.Concat(_extendedComponents)
            .Select(element => element.Name).ToHashSet();
        foreach (ElementSave changed in project.AllElements
            .Where(element => names.Contains(element.Name))
            .SelectMany(element => _exposedNameSync.Sync(element))
            .Select(change => change.Element)
            .Distinct()
            .ToList())
        {
            _fileCommands.TryAutoSaveElement(changed);
        }
    }

    // Copies each state into the target's category of the same name, creating the category when the
    // target lacks it. A category the target lacks gets only these states, not the source's others.
    private static void AddCategoryStates(List<(StateSaveCategory Category, StateSave State)> states, ComponentSave target, ExternalAssetPlan externalPlan)
    {
        foreach (var (category, state) in states)
        {
            StateSaveCategory? targetCategory = target.Categories.FirstOrDefault(c => c.Name == category.Name);
            if (targetCategory == null)
            {
                targetCategory = new StateSaveCategory { Name = category.Name };
                target.Categories.Add(targetCategory);
            }
            if (targetCategory.States.Any(s => s.Name == state.Name)) { continue; }

            StateSave copy = state.Clone();
            foreach (VariableSave variable in copy.Variables) externalPlan.Rewrite(variable);
            copy.ParentContainer = target;
            targetCategory.States.Add(copy);
        }
    }

    private string DestinationComponentPath(ComponentSave source, string projectDir, Dictionary<string, string> nameMap)
    {
        string destName = nameMap.TryGetValue(source.Name, out var mapped) ? mapped : source.Name;
        return Path.Combine(projectDir, "Components", destName + "." + ComponentExtension(IsDestinationJsonFormat));
    }

    // Copies each instance and its values into the target's matching states. A category or state the
    // target lacks is not created.
    private static void AddInstances(ComponentSave source, List<InstanceSave> instances, ComponentSave target,
        Dictionary<string, string> nameMap, ExternalAssetPlan externalPlan)
    {
        var statePairs = new List<(StateSave From, StateSave? To)>();
        statePairs.AddRange(source.States.Select(state => (state, target.States.FirstOrDefault(s => s.Name == state.Name))));
        foreach (var category in source.Categories)
        {
            var targetCategory = target.Categories.FirstOrDefault(c => c.Name == category.Name);
            statePairs.AddRange(category.States.Select(state =>
                (state, targetCategory?.States.FirstOrDefault(s => s.Name == state.Name))));
        }

        foreach (InstanceSave instance in instances.Where(i => target.GetInstance(i.Name) == null))
        {
            InstanceSave copy = instance.Clone();
            copy.ParentContainer = target;
            if (copy.BaseType != null && nameMap.TryGetValue(copy.BaseType, out var newBase))
            {
                copy.BaseType = newBase;
            }
            target.Instances.Add(copy);

            string prefix = instance.Name + ".";
            foreach (var (from, to) in statePairs)
            {
                if (to == null) { continue; }
                to.Variables.AddRange(from.Variables
                    .Where(v => v.Name.StartsWith(prefix, StringComparison.Ordinal) && to.Variables.All(t => t.Name != v.Name))
                    .Select(v => externalPlan.Rewrite(v.Clone())));
                to.VariableLists.AddRange(from.VariableLists
                    .Where(v => v.Name.StartsWith(prefix, StringComparison.Ordinal) && to.VariableLists.All(t => t.Name != v.Name))
                    .Select(v => v.Clone()));
            }
        }
    }

    /// <summary>
    /// The element exactly as the import writes it: a clone of <paramref name="source"/> renamed to
    /// <paramref name="destName"/> with its base types and variable references remapped.
    /// </summary>
    private static T BuildImportClone<T>(
        T source,
        string destName,
        Dictionary<string, string> nameMap,
        Dictionary<string, string> qualifiedNameMap,
        ExternalAssetPlan? externalPlan)
        where T : ElementSave, new()
    {
        T clone = CloneElement(source);
        clone.Name = destName;
        RemapBaseTypes(clone, nameMap);
        RemapVariableReferences(clone, qualifiedNameMap);
        externalPlan?.Rewrite(clone);
        return clone;
    }

    /// <summary>
    /// Clones an ElementSave via a serializer round-trip. Round-tripping (rather than mutating
    /// the source instance) protects the source GumProjectSave's in-memory copy, which may still
    /// be visible to the import preview dialog. <see cref="StateSave.FixEnumerations"/> is called
    /// after the round-trip for the same reason GumxSourceService applies it on load (issue #2810):
    /// keep int-on-disk enum values typed in-memory before downstream comparers see them.
    /// </summary>
    private static T CloneElement<T>(T source) where T : ElementSave, new()
    {
        var serializer = GumFileSerializer.GetCompactSerializer(typeof(T));
        using var reader = new StringReader(SerializeCompact(source));
        var clone = (T)serializer.Deserialize(reader)!;

        foreach (var state in clone.AllStates)
        {
            state.FixEnumerations();
        }
        return clone;
    }

    /// <summary>
    /// Mirrors the BaseType column of the prior string-replace logic, but on the in-memory model:
    /// rewrites the element's own BaseType and every instance's BaseType when they point at
    /// another simultaneously-imported element.
    /// </summary>
    private static void RemapBaseTypes(ElementSave element, Dictionary<string, string> nameMap)
    {
        if (nameMap.Count == 0) { return; }

        if (element.BaseType != null && nameMap.TryGetValue(element.BaseType, out var newBase))
        {
            element.BaseType = newBase;
        }

        if (element.Instances != null)
        {
            foreach (var instance in element.Instances)
            {
                if (instance.BaseType != null && nameMap.TryGetValue(instance.BaseType, out var newInstanceBase))
                {
                    instance.BaseType = newInstanceBase;
                }
            }
        }
    }

    /// <summary>
    /// Issue #2839: rewrite the right-hand side of every VariableReferences entry whose qualified
    /// prefix (e.g. "Components/Styles") points at a simultaneously-imported element that is
    /// gaining the destination subfolder. Pattern mirrors RenameLogic.ApplyElementReferences.
    /// </summary>
    private static void RemapVariableReferences(ElementSave element, Dictionary<string, string> qualifiedNameMap)
    {
        if (qualifiedNameMap.Count == 0) { return; }

        foreach (var state in element.AllStates)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences") { continue; }

                var values = variableList.ValueAsIList;
                for (int i = 0; i < values.Count; i++)
                {
                    if (values[i] is not string line) { continue; }

                    int eqIndex = line.IndexOf('=');
                    if (eqIndex < 0) { continue; }

                    string left = line.Substring(0, eqIndex).TrimEnd();
                    string right = line.Substring(eqIndex + 1).TrimStart();

                    foreach (var (oldQualified, newQualified) in qualifiedNameMap)
                    {
                        if (right.StartsWith(oldQualified + ".", StringComparison.Ordinal))
                        {
                            right = newQualified + right.Substring(oldQualified.Length);
                            break;
                        }
                    }

                    values[i] = $"{left} = {right}";
                }
            }
        }
    }

    /// <returns>Null when the file was written, or why it was not.</returns>
    private string? WriteElementToDisk(ElementSave element, string destPath, ImportResult result) =>
        TryWrite(destPath, result, path => element.Save(path, UseCompact));

    /// <returns>Null when the behavior is in, or why it is not.</returns>
    private async Task<string?> WriteAndImportBehaviorAsync(
        BehaviorSave behavior,
        GumProjectSave source,
        string sourceBase,
        string projectDir,
        Dictionary<string, string> nameMap,
        HashSet<string> conflictNameSet,
        ConflictResolution conflictResolution,
        ImportResult result,
        ExternalAssetPlan externalPlan)
    {
        bool isConflict = conflictNameSet.Contains(behavior.Name);
        if (isConflict && conflictResolution == ConflictResolution.Skip) { return null; }

        // Source extension follows the SOURCE project's format, destination the destination's
        // (issue #4595).
        bool isSourceJson = GumProjectSave.IsJsonFormat(source.FullFileName ?? "");
        var matchingReference = source.BehaviorReferences?.FirstOrDefault(item => item.Name == behavior.Name);
        string relativeSrc = matchingReference != null
            ? matchingReference.GetRelativeFilePath(isSourceJson)
            : $"Behaviors/{behavior.Name}." + BehaviorExtension(isSourceJson);
        string destPath = Path.Combine(projectDir, "Behaviors",
            behavior.Name + "." + BehaviorExtension(IsDestinationJsonFormat));

        BehaviorSave? written = null;
        string? failure = await CopySourceFileAsync(relativeSrc, sourceBase, destPath, result,
            text => string.Equals(FileManager.GetExtension(relativeSrc), BehaviorReference.JsonExtension,
                StringComparison.OrdinalIgnoreCase)
                ? GumJsonFileSerializer.DeserializeBehavior(text)
                : GumFileSerializer.DeserializeBehaviorSave(text, GumProjectSave.NativeVersion),
            (behaviorFile, path) =>
            {
                externalPlan.Rewrite(behaviorFile);
                // The source project's override is not in the behavior's file.
                string? sourceDefault = string.IsNullOrEmpty(matchingReference?.DefaultImplementationOverride)
                    ? behaviorFile.DefaultImplementation
                    : matchingReference.DefaultImplementationOverride;
                behaviorFile.DefaultImplementation = DestinationDefaultImplementation(sourceDefault, nameMap);
                behaviorFile.Save(path, UseCompact);
                written = behaviorFile;
            });
        if (failure != null) { return failure; }

        if (isConflict && written != null && _projectState.GumProjectSave is { } destinationProject)
        {
            // The overwritten behavior may add categories or states; its implementers get them
            // the way they would on adding the behavior, saved so the reload below sees them. One this
            // import already overwrote is still the old version in memory, so saving it would undo that.
            foreach (ElementSave implementer in new ComponentBehaviorLogic(new StateCreationLogic(), new CategoryVariablePropagator())
                .AddCategoriesToImplementers(destinationProject, written)
                .Where(implementer => !IsOverwritten(implementer)))
            {
                _fileCommands.TryAutoSaveElement(implementer);
            }
        }
        if ((!isConflict || !IsBehaviorListed(behavior.Name))
            && _importLogic.ImportBehavior(new FilePath(destPath), saveProject: false) == null)
        {
            return "the project did not take it";
        }
        return null;
    }

    /// <summary>
    /// Fetches a source element/behavior file and writes it to <paramref name="destPath"/> in the
    /// destination project's own format. The source and destination formats are independent - a
    /// .gumx source imported into a .gumj project has to be re-serialized, not byte-copied, or the
    /// destination gets XML inside a .gucj the project can never load (issue #4595).
    /// </summary>
    /// <returns>Null when the file was written, or why it was not (nothing is written then).</returns>
    private async Task<string?> CopySourceFileAsync<T>(
        string relativeSourcePath, string sourceBase, string destPath, ImportResult result,
        Func<string, T?> deserialize, Action<T, string> save)
        where T : class
    {
        T? parsed;
        try
        {
            string? content = await _sourceService.FetchElementTextAsync(relativeSourcePath, sourceBase);
            if (content == null) return $"file not found: {relativeSourcePath}";
            parsed = deserialize(content);
        }
        catch (Exception exception)
        {
            return $"{relativeSourcePath} could not be read ({ImportFile.FirstLine(exception)})";
        }
        if (parsed == null) return $"{relativeSourcePath} could not be read";

        return TryWrite(destPath, result, path => save(parsed, path));
    }

    /// <summary>
    /// Deserializes element text whose format is decided by <paramref name="relativeSourcePath"/>'s
    /// own extension - the source project's format, which need not match the destination's.
    /// </summary>
    private static T? DeserializeElementText<T>(string relativeSourcePath, string content)
        where T : ElementSave, new()
    {
        string extension = FileManager.GetExtension(relativeSourcePath);
        string jsonExtension = new T().GetFileExtension(isJsonFormat: true);

        return string.Equals(extension, jsonExtension, StringComparison.OrdinalIgnoreCase)
            ? GumJsonFileSerializer.DeserializeElement<T>(content)
            : GumFileSerializer.DeserializeElementSave<T>(content, GumProjectSave.NativeVersion);
    }

    // A file the import writes itself would otherwise come back from the watcher as an outside change.
    private void MuteFileWatcher(string path)
    {
        _fileWatch.IgnoreNextChangeUntil(new FilePath(Path.GetDirectoryName(path)!));
        _fileWatch.IgnoreNextChangeUntil(new FilePath(path));
    }

    private static string ComponentExtension(bool isJsonFormat) =>
        isJsonFormat ? GumProjectSave.ComponentJsonExtension : GumProjectSave.ComponentExtension;

    private static string ScreenExtension(bool isJsonFormat) =>
        isJsonFormat ? GumProjectSave.ScreenJsonExtension : GumProjectSave.ScreenExtension;

    private static string StandardExtension(bool isJsonFormat) =>
        isJsonFormat ? GumProjectSave.StandardJsonExtension : GumProjectSave.StandardExtension;

    private static string BehaviorExtension(bool isJsonFormat) =>
        isJsonFormat ? BehaviorReference.JsonExtension : BehaviorReference.Extension;

    /// <summary>True when the destination project is JSON-formatted (.gumj).</summary>
    private bool IsDestinationJsonFormat =>
        GumProjectSave.IsJsonFormat(_projectState.GumProjectSave?.FullFileName ?? "");

    private bool UseCompact =>
        _projectState.GumProjectSave?.Version >= (int)GumProjectSave.GumxVersions.AttributeVersion;
}
