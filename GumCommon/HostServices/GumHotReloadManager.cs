#if MONOGAME || KNI || FNA
#define XNALIKE
#endif
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Localization;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

// Companion types to Gum.GumService (issue #3119) — hot reload is wired via
// GumService.EnableHotReload, so these live in the same namespace.
namespace Gum;

#if !IOS && !ANDROID

/// <summary>
/// Watches a Gum project directory for file changes and triggers a reload when relevant files are modified.
/// </summary>
public interface IGumHotReloadManager
{
    /// <summary>
    /// Raised after a reload has been performed in response to a file change.
    /// </summary>
    event Action? ReloadCompleted;

    /// <summary>
    /// Raised after every reload attempt, successful or not, right after <see cref="ReloadCompleted"/>
    /// when that is raised. The result lists every issue present in that reload, even one an earlier
    /// reload already had; only the console output is once-only.
    /// </summary>
    event Action<HotReloadResult>? ReloadFinished;

    /// <summary>
    /// Starts watching the directory containing the specified .gumx project file for changes.
    /// This is not typically called directly — use <c>GumServiceSkiaExtensions.EnableHotReload</c>
    /// or the MonoGame/Raylib GumService's equivalent instead.
    /// </summary>
    /// <param name="absoluteGumxSourcePath">The absolute path to the .gumx project file.</param>
    void Start(string absoluteGumxSourcePath);

    /// <summary>
    /// Stops watching for file changes and releases the underlying file system watcher.
    /// </summary>
    void Stop();

    /// <summary>
    /// Checks for a pending reload and, if enough time has elapsed since the last file change, performs the reload.
    /// This is not typically called directly — the owning service calls this automatically each frame.
    /// </summary>
    /// <param name="roots">The roots whose direct children will be rebuilt from the reloaded project.
    /// Typically the same collection passed to the owning service's per-frame Update.</param>
    void Update(IEnumerable<GraphicalUiElement> roots);
}

/// <summary>
/// Default implementation of <see cref="IGumHotReloadManager"/>. Watches Gum project files on disk
/// and hot-reloads the element tree when changes are detected.
/// </summary>
/// <remarks>
/// Lives in GumCommon (not a MonoGame/Raylib-specific project) so any host — including Skia-family
/// hosts via <c>GumServiceSkiaBase</c> — can reuse it (issue #4452). The two platform-specific
/// operations a reload needs to re-run (applying the project's texture filter, and loading
/// *Animations.ganx/.ganj files) are supplied by the owning service via the constructor instead of
/// being hardcoded to a specific concrete GumService type.
/// </remarks>
public class GumHotReloadManager : IGumHotReloadManager
{
    /// <summary>
    /// Whether a reload that finds the shown screen gone from the project prints that. A host that
    /// rebuilds what it shows after such a reload (GumPreview) sets this to false: the message says
    /// the old UI stays, which is not true there. This only affects printing: the result still lists <see cref="HotReloadIssueKind.ShownElementGone"/> and <see cref="HotReloadResult.MatchesRestart"/> stays false.
    /// </summary>
    public static bool PrintsShownElementGone { get; set; } = true;

    private readonly Action<GumProjectSave> _applyProjectTextureFilter;
    private readonly Func<GumProjectSave, Gum.Bundle.IGumFileProvider, int> _loadAnimationsFromProvider;
    private readonly Action<string> _disposeCachedAsset;
    private readonly Func<DateTime> _utcNow;

    private string _projectSourcePath = "";
    private string _binGumDirectory = "";
    private FileSystemWatcher? _watcher;
    // One watcher per folder of a listed design token file outside the project folder, by full folder path (#8984).
    private readonly Dictionary<string, FileSystemWatcher> _tokenWatchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders the manager watches: the project folder (with its subfolders) and each outside token file's folder.</summary>
    internal IReadOnlyCollection<string> WatchedDirectories
    {
        get
        {
            List<string> directories = new List<string>();
            if (_watcher != null)
            {
                directories.Add(_watcher.Path);
            }
            directories.AddRange(_tokenWatchers.Keys);
            return directories;
        }
    }
    // The watcher thread writes these and the game thread reads and clears them, always together
    // under _pendingReloadLock, so Update never sees a pending change with an older timestamp and
    // a change recorded while Update decides is not cleared unseen.
    private bool _pendingReload;
    private DateTime _lastChangeTime;
    private readonly object _pendingReloadLock = new object();
    // Consecutive reloads that failed to read the project; reset by any new file change.
    private int _failedAttempts;
    // Problems the last reload printed (a visual whose element is gone). A problem is printed once,
    // not on every later save, and printed again if it goes away and comes back; game thread only.
    // It never filters a reload's result, which lists every issue of that reload.
    private readonly HashSet<string> _reportedProblems = new HashSet<string>();
    // The base type and exposed variables each element's visuals were built with, kept for an element
    // whose definition has since changed. The diff re-points a visual at the new element, so without
    // this the next reload would see no change and stop listing a tree that is still stale.
    private readonly ReloadMemory _memory = new ReloadMemory();
    private static readonly bool _isFileSystemCaseInsensitive =
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)
        || System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX);
    // Most font files one reload copies; the rest wait for the next reload.
    private const int MaxFontsPerReload = 500;
    // Reloads in a row that only font files asked for, before the manager stops believing they are
    // changes. A copy that raises events for the files it reads would otherwise reload forever.
    private const int MaxFontOnlyReloads = 5;
    private readonly HashSet<string> _changedFontFiles;
    // Changed images the running game still shows the old copy of, keyed by standardized path. Listed in
    // every later result until the manager is replaced; game thread only.
    private readonly Dictionary<string, HotReloadIssue> _staleImages = new Dictionary<string, HotReloadIssue>();
    // Consecutive tries at the files beside the project that could not be read (one the editor still had
    // open); reset by any new file change; guarded by _pendingReloadLock.
    private int _failedFileAttempts;
    private readonly object _fontFileLock = new object();
    // Failed copies of a font since it last changed: the first is reported and retried, the second is dropped.
    private readonly Dictionary<string, int> _fontCopyFailures;
    // Set by the watcher thread (under _fontFileLock) when a file other than a font changed, so a reload
    // with no such change and a font queue is known to have been asked for by fonts alone.
    private bool _projectFileChangedSinceReload;
    private bool _fontQueueContinues;
    private int _fontOnlyReloads;
    private bool _fontEventsIgnored;
    private HotReloadIssue? _loopIssue;
    // What a reload attempt that is tried again took off the font queue. The retry finds nothing left to
    // copy, so without these it would report clean (#8980); game thread only.
    private bool _retryFontsEvicted;
    private string? _retryFontFailure;
    // Changed font sources and shaders that failed to load, waiting to be reported with the next result; game thread only.
    private readonly List<HotReloadIssue> _queuedFileIssues = new List<HotReloadIssue>();
    // Old shader effects a container kept after its reload failed while the cache moved on to a new one; disposed
    // by a later shader reload once no container draws them. Game thread only.
    private readonly List<IDisposable> _heldShaderEffects = new List<IDisposable>();
    // Changed files that are not project/element/font files. Each is checked against what the loaded
    // visuals reference once the debounce passes; guarded by _pendingReloadLock.
    private readonly HashSet<string> _changedOtherFiles = new HashSet<string>();
    // Separate from _lastChangeTime so editor temp files and the like cannot push a pending project
    // reload past its debounce.
    private DateTime _lastOtherChangeTime;

    /// <param name="applyProjectTextureFilter">
    /// Applies the reloaded project's settings, such as <see cref="GumProjectSave.TextureFilter"/> and
    /// <see cref="GumProjectSave.SnapLayoutToWholePixels"/>, to the host: the same operation the host's own
    /// Initialize runs on first load.
    /// </param>
    /// <param name="loadAnimationsFromProvider">
    /// Loads *Animations.ganx/.ganj files from the given file provider into the reloaded project.
    /// Each host's GumService already implements this (e.g. <c>GumService.LoadAnimationsFromProvider</c>).
    /// </param>
    /// <param name="disposeCachedAsset">
    /// Evicts a standardized (absolute, case-preserved) file path from the host's content cache, so a
    /// changed font/texture reloads from disk instead of returning the stale cached version. The
    /// concrete cache (<c>RenderingLibrary.Content.LoaderManager</c>) is an engine-specific type not
    /// available in GumCommon, so the host supplies this hook (e.g.
    /// <c>path => RenderingLibrary.Content.LoaderManager.Self.Dispose(path)</c>).
    /// </param>
    public GumHotReloadManager(
        Action<GumProjectSave> applyProjectTextureFilter,
        Func<GumProjectSave, Gum.Bundle.IGumFileProvider, int> loadAnimationsFromProvider,
        Action<string> disposeCachedAsset)
        : this(applyProjectTextureFilter, loadAnimationsFromProvider, disposeCachedAsset, () => DateTime.UtcNow)
    {
    }

    // Takes the clock so tests can pin the debounce without waiting on real time.
    internal GumHotReloadManager(
        Action<GumProjectSave> applyProjectTextureFilter,
        Func<GumProjectSave, Gum.Bundle.IGumFileProvider, int> loadAnimationsFromProvider,
        Action<string> disposeCachedAsset,
        Func<DateTime> utcNow)
    {
        _applyProjectTextureFilter = applyProjectTextureFilter;
        _loadAnimationsFromProvider = loadAnimationsFromProvider;
        _disposeCachedAsset = disposeCachedAsset;
        _utcNow = utcNow;
        StringComparer comparer = _isFileSystemCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        _changedFontFiles = new HashSet<string>(comparer);
        _fontCopyFailures = new Dictionary<string, int>(comparer);
    }

    /// <summary>
    /// Returns the localization service the game translates text with, or null when it has none. The
    /// service is a host static (<c>CustomSetPropertyOnRenderable.LocalizationService</c>), so each host
    /// supplies it; without it a changed localization file is not reloaded.
    /// </summary>
    public Func<ILocalizationService?>? LocalizationServiceProvider { get; set; }

    /// <summary>
    /// Writes a changed image's new pixels into the texture the host cached for it, given the path the
    /// game loads it by. The texture is never disposed: a Sprite holds it directly, and code that loaded
    /// it through the content cache, or another GumService in the process, still draws it. Without it a
    /// changed image is reported as needing a restart.
    /// </summary>
    public Func<string, CachedImageReplacement>? ReplaceCachedImage { get; set; }

    /// <summary>
    /// Parses a Text's BBCode markup (<see cref="IText.StoredMarkupText"/>) again and lays its element out, given the
    /// renderable and the element that owns it. The parser is a host type, so each host supplies it; without it, text
    /// whose tags use a design token (<c>[Color={Design:colors.level}]</c>) keeps the old token values after a reload.
    /// </summary>
    public Action<IText, GraphicalUiElement>? ReparseTextMarkup { get; set; }

    /// <summary>
    /// Registers again the runtime types the project in <see cref="ObjectFinder"/> picks for its elements (the Forms
    /// control each component's behaviors choose). Called whenever a reload swaps the project in or back out, so a
    /// visual built after the reload uses the saved behaviors. The registrations are host types, so each host
    /// supplies it; without it a behavior change reaches new visuals only after a restart.
    /// </summary>
    public Action? RegisterProjectRuntimeTypes { get; set; }

    /// <inheritdoc/>
    public event Action? ReloadCompleted;

    /// <inheritdoc/>
    public event Action<HotReloadResult>? ReloadFinished;

    /// <summary>
    /// Raised for each variable a reload writes to a live visual (the ones the saved file changed),
    /// before the reload finishes. For diagnostics such as Preview's log; handlers must not throw or do heavy work.
    /// </summary>
    public static event Action<GraphicalUiElement, VariableSave>? VariableApplied;

    /// <inheritdoc/>
    public void Start(string absoluteGumxSourcePath)
    {
        _projectSourcePath = absoluteGumxSourcePath;
        _binGumDirectory = ToolsUtilities.FileManager.RelativeDirectory;

        var directory = Path.GetDirectoryName(absoluteGumxSourcePath)
            ?? throw new ArgumentException("Cannot determine directory from path.", nameof(absoluteGumxSourcePath));

        _watcher = new FileSystemWatcher(directory)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
            IncludeSubdirectories = true,
            EnableRaisingEvents = true
        };

        _watcher.Changed += HandleFileChange;
        _watcher.Created += HandleFileChange;
        _watcher.Renamed += (sender, e) => HandleFileChange(sender, e);
        SyncTokenWatchers(ObjectFinder.Self.GumProjectSave);
    }

    /// <inheritdoc/>
    public void Stop()
    {
        if (_watcher != null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
        foreach (FileSystemWatcher tokenWatcher in _tokenWatchers.Values)
        {
            tokenWatcher.EnableRaisingEvents = false;
            tokenWatcher.Dispose();
        }
        _tokenWatchers.Clear();
    }

    // Watches the folder of each design token file the project lists outside the project folder, which the project
    // watcher does not see (#8984). Called on Start and after each reload, since the list can change.
    private void SyncTokenWatchers(GumProjectSave? project)
    {
        string? sourceDirectory = _watcher?.Path;
        if (sourceDirectory == null)
        {
            return;
        }
        string sourcePrefix = sourceDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DesignTokenFileReference file in project?.DesignTokenFiles ?? new List<DesignTokenFileReference>())
        {
            if (string.IsNullOrEmpty(file.Path))
            {
                continue;
            }
            string? directory;
            try
            {
                directory = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(sourceDirectory, file.Path)));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }
            if (directory != null && !(directory + Path.DirectorySeparatorChar).StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(directory))
            {
                wanted.Add(directory);
            }
        }

        foreach (string stale in _tokenWatchers.Keys.Where(directory => !wanted.Contains(directory)).ToList())
        {
            _tokenWatchers[stale].Dispose();
            _tokenWatchers.Remove(stale);
        }
        foreach (string directory in wanted)
        {
            if (_tokenWatchers.ContainsKey(directory))
            {
                continue;
            }
            FileSystemWatcher tokenWatcher = new FileSystemWatcher(directory)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                EnableRaisingEvents = true,
            };
            tokenWatcher.Changed += HandleFileChange;
            tokenWatcher.Created += HandleFileChange;
            tokenWatcher.Renamed += (sender, e) => HandleFileChange(sender, e);
            _tokenWatchers[directory] = tokenWatcher;
        }
    }

    /// <inheritdoc/>
    public void Update(IEnumerable<GraphicalUiElement> roots)
    {
        DateTime now = _utcNow();
        bool reload;
        // Created only past the early out, so an idle frame allocates nothing (#8472).
        List<string> otherFiles;
        lock (_pendingReloadLock)
        {
            TimeSpan debounce = TimeSpan.FromMilliseconds(200);
            reload = _pendingReload && (now - _lastChangeTime) >= debounce;
            bool checkOtherFiles = _changedOtherFiles.Count > 0 && (now - _lastOtherChangeTime) >= debounce;
            if (!reload && !checkOtherFiles)
            {
                return;
            }
            if (reload)
            {
                _pendingReload = false;
            }
            if (checkOtherFiles)
            {
                otherFiles = _changedOtherFiles.ToList();
                _changedOtherFiles.Clear();
            }
            else
            {
                otherFiles = new List<string>();
            }
        }

        try
        {
            List<GraphicalUiElement> rootList = roots.ToList();
            bool shadersApplied = false;
            if (otherFiles.Count > 0)
            {
                shadersApplied = ReassignShaderFiles(rootList, otherFiles);
                ReportChangedFontSources(otherFiles);
                // A token file edit changes what token rows give: reload the project from the source folder, so the
                // rows read the edited file, and apply every row again (#8984).
                if (IsDesignTokenFile(otherFiles))
                {
                    reload = true;
                }
            }
            if (reload)
            {
                PerformReload(rootList, otherFiles);
            }
            else if (otherFiles.Count > 0)
            {
                PerformFileReload(rootList, otherFiles, shadersApplied);
            }
            else if (_queuedFileIssues.Count > 0)
            {
                List<HotReloadIssue> issues = new List<HotReloadIssue>();
                AddQueuedFileIssues(issues);
                RaiseIsolated(ReloadFinished, new HotReloadResult(issues), nameof(ReloadFinished));
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Update runs on the game's thread: a bad save must never end the game (#8979).
            List<HotReloadIssue> issues = new List<HotReloadIssue>();
            Report(issues, new HotReloadIssue(
                HotReloadIssueKind.ReloadFailed,
                $"Hot reload failed: {exception.Message}\nThe UI may be partially updated; the next save reloads."));
            RaiseResult(applied: false, issues);
        }
    }

    private void HandleFileChange(object sender, FileSystemEventArgs e) => NotifyFileChanged(e.FullPath);

    // Called from the watcher's thread-pool thread; internal so tests can drive it without a
    // FileSystemWatcher.
    internal void NotifyFileChanged(string fullPath) => NotifyFileChanged(fullPath, pageChanged: false);

    // pageChanged: the font was queued because a page it names changed, so its own copy being current says nothing.
    private void NotifyFileChanged(string fullPath, bool pageChanged)
    {
        // The game's own build folder under the project folder holds copies; a change there is not an edit.
        if (IsInsideNestedLoadFolder(fullPath))
        {
            return;
        }

        string extension = Path.GetExtension(fullPath).ToLowerInvariant();
        if (extension == ".png" && !IsCopyCurrent(fullPath))
        {
            // A font's page can be written after its .fnt; the font is loaded again to pick it up.
            foreach (string fontFile in FontsThatNamePage(fullPath))
            {
                NotifyFileChanged(fontFile, pageChanged: true);
            }
        }

        if (IsWatchedExtension(extension))
        {
            if (extension == ".fnt")
            {
                // macOS reports a copy as a change of the file it read, so a font the load folder
                // already holds in this version is the manager's own copy, not an edit.
                if (!pageChanged && IsCopyCurrent(fullPath))
                {
                    return;
                }

                // An editor saves through a hidden temp file (".!123!Font.fnt") and renames it.
                string name = Path.GetFileName(fullPath);
                if (name.StartsWith(".", StringComparison.Ordinal) || name.StartsWith("~", StringComparison.Ordinal))
                {
                    return;
                }

                lock (_fontFileLock)
                {
                    if (_fontEventsIgnored)
                    {
                        return;
                    }

                    _changedFontFiles.Add(fullPath);
                    _fontCopyFailures.Remove(fullPath);
                }
            }
            else
            {
                lock (_fontFileLock)
                {
                    _projectFileChangedSinceReload = true;
                    _fontEventsIgnored = false;
                }
            }

            DateTime now = _utcNow();
            lock (_pendingReloadLock)
            {
                _lastChangeTime = now;
                _pendingReload = true;
                _failedAttempts = 0;
            }
        }
        else if (extension.Length > 0)
        {
            // Not a file Gum owns, but an element may reference it (a shader, in any format).
            DateTime now = _utcNow();
            lock (_pendingReloadLock)
            {
                _lastOtherChangeTime = now;
                _changedOtherFiles.Add(fullPath);
                _failedFileAttempts = 0;
            }
        }
    }

    // Whether a changed file is one of the token files the running project lists, resolved against the source folder.
    private bool IsDesignTokenFile(List<string> changedFiles)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        if (project == null || project.DesignTokenFiles.Count == 0 || string.IsNullOrEmpty(sourceDirectory))
        {
            return false;
        }
        foreach (DesignTokenFileReference file in project.DesignTokenFiles)
        {
            if (string.IsNullOrEmpty(file.Path))
            {
                continue;
            }
            string tokenPath = ToolsUtilities.FileManager.Standardize(Path.GetFullPath(Path.Combine(sourceDirectory, file.Path)), preserveCase: false, makeAbsolute: true);
            foreach (string changed in changedFiles)
            {
                if (ToolsUtilities.FileManager.Standardize(Path.GetFullPath(changed), preserveCase: false, makeAbsolute: true) == tokenPath)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // A .ttf or .otf is turned into a bitmap font by the generator, and which generated fonts came from
    // it is not known here, so a change cannot be applied; the result says so.
    private void ReportChangedFontSources(List<string> changedFiles)
    {
        foreach (string file in changedFiles)
        {
            string extension = Path.GetExtension(file).ToLowerInvariant();
            if (extension is ".ttf" or ".otf")
            {
                _queuedFileIssues.Add(new HotReloadIssue(
                    HotReloadIssueKind.FontSourceChanged,
                    $"Font source file {Path.GetFileName(file)} changed. Fonts already generated from it keep the old glyphs; restart to apply."));
            }
        }
    }

    private void AddQueuedFileIssues(List<HotReloadIssue> issues)
    {
        foreach (HotReloadIssue issue in _queuedFileIssues)
        {
            Report(issues, issue);
        }
        _queuedFileIssues.Clear();
    }

    // Re-assigns SourceShaderFile on every container using a changed file, so each looks its effect up
    // again. The tree is not rebuilt. The rule is "an element references the file", so no extension list.
    // A shader that does not load (compile error, empty, deleted, locked) is reported once per file and every
    // container using it keeps the effect it had (#8979): the old effect leaves the cache undisposed and is
    // disposed only when no container still draws with it. Returns whether any container was re-assigned.
    private bool ReassignShaderFiles(List<GraphicalUiElement> roots, List<string> changedFiles)
    {
        HashSet<string> changed = new HashSet<string>(
            changedFiles.Select(file => ToolsUtilities.FileManager.Standardize(file, preserveCase: false, makeAbsolute: true)));

        List<GraphicalUiElement> visited = new List<GraphicalUiElement>();
        foreach (GraphicalUiElement root in roots)
        {
            CollectDescendants(root, visited);
        }

        global::RenderingLibrary.Content.LoaderManager loader = global::RenderingLibrary.Content.LoaderManager.Self;
        // The effects each changed shader had in the cache, under every key that held them.
        Dictionary<string, List<(string Key, IDisposable Effect)>> staleByCacheKey = new Dictionary<string, List<(string, IDisposable)>>();
        HashSet<string> failed = new HashSet<string>();
        List<IRenderTargetRenderable> renderTargets = new List<IRenderTargetRenderable>();
        bool applied = false;

        // A failure must reach the catch below whatever the game chose: under ConsumeSilently the dispatcher
        // would clear the effect instead of keeping the last good one.
        MissingFileBehavior? assignedBehavior = GraphicalUiElement.AssignedMissingFileBehavior;
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
        try
        {
            foreach (GraphicalUiElement element in visited)
            {
                if (element.RenderableComponent is not IRenderTargetRenderable renderTarget)
                {
                    continue;
                }
                renderTargets.Add(renderTarget);

                string? shaderFile = ShaderParameterVariables.GetShaderFile(renderTarget);
                if (shaderFile == null)
                {
                    continue;
                }

                if (!TryResolveReference(shaderFile, out string cacheKey, out string standardized)
                    || !(changed.Contains(standardized) || ShaderIncludeTracker.Includes(standardized, changed)))
                {
                    continue;
                }

                // The effect is cached by the path the container resolved; take it out so the assignment compiles again.
                if (!staleByCacheKey.ContainsKey(cacheKey))
                {
                    List<(string, IDisposable)> stale = new List<(string, IDisposable)>();
                    foreach (string key in new[] { cacheKey, shaderFile })
                    {
                        IDisposable? cached = loader.GetDisposable(key);
                        if (cached != null && !stale.Any(entry => ReferenceEquals(entry.Item2, cached)))
                        {
                            loader.RemoveWithoutDisposing(cached);
                            stale.Add((key, cached));
                        }
                    }
                    staleByCacheKey[cacheKey] = stale;
                }

                try
                {
                    // Throws before it replaces the container's effect, so a failure keeps the last good one.
                    element.SetProperty("SourceShaderFile", shaderFile);
                    applied = true;
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    if (failed.Add(cacheKey))
                    {
                        // The dispatcher's missing-file wording leaves out the resolver's own reason.
                        string reason = exception.InnerException == null || exception.Message.Contains(exception.InnerException.Message)
                            ? exception.Message
                            : exception.Message + "\n" + exception.InnerException.Message;
                        QueueFileIssue(new HotReloadIssue(
                            HotReloadIssueKind.ReloadFailed,
                            $"Hot reload could not load the changed shader {shaderFile}: {reason}\n" +
                            "Containers using it keep the last shader that loaded; the next save tries again.",
                            instanceName: element.Name));
                    }
                }
            }
        }
        finally
        {
            GraphicalUiElement.AssignedMissingFileBehavior = assignedBehavior;
        }

        foreach (List<(string Key, IDisposable Effect)> stale in staleByCacheKey.Values)
        {
            foreach ((string key, IDisposable effect) in stale)
            {
                if (renderTargets.Any(renderTarget => ReferenceEquals(renderTarget.RenderTargetEffect, effect)))
                {
                    // Still drawn by a container whose reload failed: it stays the cached effect until one loads.
                    if (loader.GetDisposable(key) == null)
                    {
                        loader.AddDisposable(key, effect);
                    }
                    else if (!_heldShaderEffects.Contains(effect))
                    {
                        // Another container loaded the new effect under this key; this one is disposed once unused.
                        _heldShaderEffects.Add(effect);
                    }
                }
                else
                {
                    effect.Dispose();
                }
            }
        }

        for (int i = _heldShaderEffects.Count - 1; i >= 0; i--)
        {
            IDisposable held = _heldShaderEffects[i];
            if (!renderTargets.Any(renderTarget => ReferenceEquals(renderTarget.RenderTargetEffect, held)))
            {
                _heldShaderEffects.RemoveAt(i);
                held.Dispose();
            }
        }

        return applied;
    }

    // A file's issue rides the next result; a retried reload re-reports the same failure, which is said once.
    private void QueueFileIssue(HotReloadIssue issue)
    {
        if (!_queuedFileIssues.Any(queued => queued.Message == issue.Message))
        {
            _queuedFileIssues.Add(issue);
        }
    }

    // The key the content cache stores a file reference under (a relative reference resolves against the
    // game's content folder) and its standardized form for comparing with a changed file's path.
    private static bool TryResolveReference(string reference, out string cacheKey, out string standardized)
    {
        cacheKey = reference;
        standardized = "";
        try
        {
            cacheKey = ToolsUtilities.FileManager.IsRelative(reference) && !ToolsUtilities.FileManager.IsUrl(reference)
                ? ToolsUtilities.FileManager.RemoveDotDotSlash(ToolsUtilities.FileManager.RelativeDirectory + reference)
                : reference;
            standardized = ToolsUtilities.FileManager.Standardize(cacheKey, preserveCase: false, makeAbsolute: true);
            return true;
        }
        catch (ArgumentException)
        {
            // An invalid path in a variable cannot be the file that changed.
            return false;
        }
    }

    private static void CollectDescendants(GraphicalUiElement element, List<GraphicalUiElement> into)
    {
        into.Add(element);
        foreach (GraphicalUiElement child in ContainedAndChildren(element))
        {
            CollectDescendants(child, into);
        }
    }

    /// <summary>
    /// True when <paramref name="extension"/> (including the leading dot, lower-invariant) is a file
    /// type that should trigger a hot reload - both the XML and JSON forms of the project, element,
    /// animation, and behavior formats, plus bitmap fonts. Internal (not private) so tests can pin
    /// the watched set directly; the actual reload dispatch (<c>GumProjectSave.Load</c>,
    /// the injected animation loader) already handles both XML and JSON content, so
    /// this gate is the only place that needed the JSON siblings added (issue #4182).
    /// </summary>
    internal static bool IsWatchedExtension(string extension) =>
        extension is ".gumx" or ".gumj"
            or ".gucx" or ".gucj"
            or ".gusx" or ".gusj"
            or ".gutx" or ".gutj"
            or ".ganx" or ".ganj"
            or ".behx" or ".behj"
            or ".fnt";

    // Returns a description of the fonts that could not be copied (a file the editor still has open); null
    // when every font copied. A failed copy is tried once more by the next reload and then dropped, so a
    // file that stays locked is reported once, not on every reload.
    // fontsEvicted is true when a font was dropped from the cache, so Text that already holds it (or
    // fell back to the default font while it was missing) has to resolve its font again.
    private string? CopyAndUnloadChangedFonts(out bool fontsEvicted)
    {
        fontsEvicted = false;
        List<string> changedFonts;
        bool projectFileChanged;
        bool continuation;
        lock (_fontFileLock)
        {
            changedFonts = new List<string>(_changedFontFiles);
            _changedFontFiles.Clear();
            projectFileChanged = _projectFileChangedSinceReload;
            _projectFileChangedSinceReload = false;
            continuation = _fontQueueContinues;
            _fontQueueContinues = false;
        }

        var sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        if (sourceDirectory == null)
        {
            return null;
        }

        fontsEvicted |= DropVanishedFonts(changedFonts, sourceDirectory);
        AddFontsChangedWithoutNotice(changedFonts, sourceDirectory);
        if (changedFonts.Count == 0)
        {
            _fontOnlyReloads = 0;
            return null;
        }

        if (!projectFileChanged && !continuation)
        {
            _fontOnlyReloads++;
            if (_fontOnlyReloads > MaxFontOnlyReloads)
            {
                StopBelievingFontEvents();
                return null;
            }
        }
        else if (projectFileChanged)
        {
            _fontOnlyReloads = 0;
        }

        if (changedFonts.Count > MaxFontsPerReload)
        {
            RequeueFonts(changedFonts.Skip(MaxFontsPerReload));
            changedFonts = changedFonts.Take(MaxFontsPerReload).ToList();
        }

        string? failures = null;
        foreach (var sourceFntPath in changedFonts)
        {
            try
            {
                fontsEvicted |= CopyAndUnloadFont(sourceFntPath, sourceDirectory);
                lock (_fontFileLock)
                {
                    _fontCopyFailures.Remove(sourceFntPath);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                bool firstFailure;
                lock (_fontFileLock)
                {
                    firstFailure = !_fontCopyFailures.ContainsKey(sourceFntPath);
                    _fontCopyFailures[sourceFntPath] = 1;
                }

                if (firstFailure)
                {
                    RequeueFonts(new[] { sourceFntPath });
                    failures += $"\nCould not copy font file {sourceFntPath}: {exception.Message}";
                }
            }
        }

        return failures;
    }

    // A watcher drops events when its buffer overflows, so a font the load folder holds in another
    // version than the project folder is also changed, whether or not a notification arrived.
    private void AddFontsChangedWithoutNotice(List<string> changedFonts, string sourceDirectory)
    {
        if (IsSameFile(sourceDirectory, LoadFolder))
        {
            return;
        }

        StringComparer comparer = _isFileSystemCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        HashSet<string> queued = new HashSet<string>(changedFonts.Select(Path.GetFullPath), comparer);
        foreach (string sourceFnt in EnumerateProjectFonts(sourceDirectory))
        {
            string destination = LoadFolderPathOf(sourceFnt, sourceDirectory);
            if (!queued.Contains(Path.GetFullPath(sourceFnt)) && File.Exists(destination) && !IsCurrent(sourceFnt, destination))
            {
                changedFonts.Add(sourceFnt);
            }
        }
    }

    // Every .fnt under the project folder, except the ones in a build folder nested under it.
    private IEnumerable<string> EnumerateProjectFonts(string sourceDirectory)
    {
        Stack<string> folders = new Stack<string>();
        folders.Push(sourceDirectory);
        while (folders.Count > 0)
        {
            string folder = folders.Pop();
            if (IsInsideNestedLoadFolder(folder))
            {
                continue;
            }

            foreach (string subfolder in Directory.GetDirectories(folder))
            {
                folders.Push(subfolder);
            }

            foreach (string font in Directory.GetFiles(folder, "*.fnt"))
            {
                yield return font;
            }
        }
    }

    // A queued font whose file is gone and that the load folder never held (a temp file an editor saved
    // through) is not a failure; it is dropped from the queue. One the load folder holds a copy of stays
    // queued so the failed copy is reported, since the game still shows it. A font loaded from where it is
    // (Preview) that is gone is dropped from the cache, as a restart would not find it. Returns whether
    // a cached font was dropped.
    private bool DropVanishedFonts(List<string> changedFonts, string sourceDirectory)
    {
        bool evicted = false;
        for (int i = changedFonts.Count - 1; i >= 0; i--)
        {
            string font = changedFonts[i];
            if (File.Exists(font))
            {
                continue;
            }

            string loaded = LoadFolderPathOf(font, sourceDirectory);
            if (IsSameFile(font, loaded))
            {
                _disposeCachedAsset(ToolsUtilities.FileManager.Standardize(loaded, preserveCase: true, makeAbsolute: true));
                evicted = true;
                changedFonts.RemoveAt(i);
            }
            else if (!File.Exists(loaded))
            {
                changedFonts.RemoveAt(i);
            }
        }

        return evicted;
    }

    // Puts fonts back and asks for a reload after the debounce to process them.
    private void RequeueFonts(IEnumerable<string> fonts)
    {
        lock (_fontFileLock)
        {
            foreach (string font in fonts)
            {
                _changedFontFiles.Add(font);
            }
            _fontQueueContinues = true;
        }

        lock (_pendingReloadLock)
        {
            _lastChangeTime = _utcNow();
            _pendingReload = true;
        }
    }

    private void StopBelievingFontEvents()
    {
        _fontOnlyReloads = 0;
        lock (_fontFileLock)
        {
            _fontEventsIgnored = true;
            _fontCopyFailures.Clear();
        }

        _loopIssue = new HotReloadIssue(
            HotReloadIssueKind.ReloadFailed,
            "Hot reload stopped queueing font files: they kept changing with no change to the project, "
            + "which usually means the game's own copy of them is being reported as an edit. A change to the project restarts it.");
    }

    private static bool IsSameFile(string first, string second)
    {
        StringComparison comparison = _isFileSystemCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(
            Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            comparison);
    }

    // The destination holds this file as it is now: the same length and write time (copies keep the
    // source's write time). A file that is its own destination (Preview) is never "current".
    private static bool IsCurrent(string source, string destination)
    {
        try
        {
            if (IsSameFile(source, destination) || !File.Exists(destination))
            {
                return false;
            }

            return new FileInfo(source).Length == new FileInfo(destination).Length
                && File.GetLastWriteTimeUtc(source) == File.GetLastWriteTimeUtc(destination);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Where the game loads a file of the project from: the same place relative to the load folder. A file
    // outside the project folder, or already inside the load folder (a build folder under the project),
    // has no such place, so it is loaded from where it is.
    private string LoadFolderPathOf(string sourceFile, string sourceDirectory)
    {
        string relative = Path.GetRelativePath(sourceDirectory, sourceFile);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) || IsInside(LoadFolder, sourceFile))
        {
            return sourceFile;
        }

        return Path.Combine(LoadFolder, relative);
    }

    private bool IsCopyCurrent(string sourceFile)
    {
        string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        return !string.IsNullOrEmpty(sourceDirectory) && IsCurrent(sourceFile, LoadFolderPathOf(sourceFile, sourceDirectory));
    }

    private string LoadFolder => string.IsNullOrEmpty(_binGumDirectory) ? "." : _binGumDirectory;

    // The game's load folder sits inside the project folder (a build folder under the project).
    private bool IsInsideNestedLoadFolder(string path)
    {
        string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        if (string.IsNullOrEmpty(sourceDirectory) || IsSameFile(sourceDirectory, LoadFolder))
        {
            return false;
        }

        return IsInside(sourceDirectory, LoadFolder) && IsInside(LoadFolder, path);
    }

    private static bool IsInside(string folder, string file)
    {
        string relative = Path.GetRelativePath(folder, file);
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    // A game that loads its content from the folder the tool saves into (Preview) has the file where
    // the runtime reads it, so there is nothing to copy. The copy keeps the source's write time, which
    // is how IsCurrent tells a copy that is up to date. Returns whether the file was copied.
    private static bool CopyUnlessCurrent(string source, string destination)
    {
        if (IsSameFile(source, destination) || IsCurrent(source, destination))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: true);
        File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
        return true;
    }

    // The .fnt and its texture pages go to the load folder (a no-op where the game loads from the project
    // folder) and are dropped from the cache under the path the game loads them by, wherever in the
    // project the font lives (FontCache/ for generated fonts, anywhere for a CustomFontFile). Nothing is
    // dropped when the load folder already holds every file as it is now, and a font loaded from where it
    // is (Preview) is dropped, since the event itself is the change. Returns whether the font was dropped.
    private bool CopyAndUnloadFont(string sourceFntPath, string sourceDirectory)
    {
        string destinationFile = LoadFolderPathOf(sourceFntPath, sourceDirectory);
        bool loadedFromSource = IsSameFile(sourceFntPath, destinationFile);
        bool changed = CopyUnlessCurrent(sourceFntPath, destinationFile) || loadedFromSource;

        List<string> changedPages = new List<string>();
        foreach (string pageFile in PagesOf(sourceFntPath))
        {
            string pageSource = Path.Combine(Path.GetDirectoryName(sourceFntPath)!, pageFile);
            if (File.Exists(pageSource))
            {
                string pageDestination = LoadFolderPathOf(pageSource, sourceDirectory);
                if (CopyUnlessCurrent(pageSource, pageDestination) || loadedFromSource)
                {
                    changedPages.Add(pageDestination);
                }
            }
        }

        if (!changed && changedPages.Count == 0)
        {
            return false;
        }

        // Unload the cached font so it gets reloaded from the new file
        _disposeCachedAsset(ToolsUtilities.FileManager.Standardize(destinationFile, preserveCase: true, makeAbsolute: true));

        // Unload the cached texture pages so they get reloaded too
        foreach (string pagePath in changedPages)
        {
            _disposeCachedAsset(ToolsUtilities.FileManager.Standardize(pagePath, preserveCase: true, makeAbsolute: true));
        }

        return true;
    }

    // The .fnt files next to a texture that name it as a page. Only a .fnt whose name starts the
    // texture's name is read, which is how the generator names pages.
    private static IEnumerable<string> FontsThatNamePage(string pagePath)
    {
        string? directory = Path.GetDirectoryName(pagePath);
        if (directory == null || !Directory.Exists(directory))
        {
            return Array.Empty<string>();
        }

        string pageName = Path.GetFileName(pagePath);
        string pageBaseName = Path.GetFileNameWithoutExtension(pagePath);
        List<string> fonts = new List<string>();
        try
        {
            foreach (string fontFile in Directory.GetFiles(directory, "*.fnt"))
            {
                if (pageBaseName.StartsWith(Path.GetFileNameWithoutExtension(fontFile), StringComparison.OrdinalIgnoreCase)
                    && PagesOf(fontFile).Any(page => string.Equals(Path.GetFileName(page), pageName, StringComparison.OrdinalIgnoreCase)))
                {
                    fonts.Add(fontFile);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed has no font to reload.
        }

        return fonts;
    }

    // The page files a .fnt names, plus the files next to it that share its name, which are the pages
    // the font generator writes and cover a .fnt that cannot be read yet.
    private static IEnumerable<string> PagesOf(string fntPath)
    {
        HashSet<string> pages = new HashSet<string>();
        try
        {
            ParsedFontFile parsed = new ParsedFontFile(File.ReadAllText(fntPath));
            foreach (string page in parsed.GetPagesAsArrayOfStrings.Where(page => !Path.IsPathRooted(page)))
            {
                pages.Add(page);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && exception is not IOException)
        {
            // Not a text/XML .fnt: the generator's naming below is all there is to go by.
        }

        string baseName = Path.GetFileNameWithoutExtension(fntPath);
        foreach (string sibling in Directory.GetFiles(Path.GetDirectoryName(fntPath)!, baseName + "*.png"))
        {
            pages.Add(Path.GetFileName(sibling));
        }

        return pages;
    }

    // internal (not private) so tests can drive a reload deterministically without the
    // FileSystemWatcher + debounce. ApplyDiff is exposed for tests for the same reason.
    internal void PerformReload(IEnumerable<GraphicalUiElement> roots, IReadOnlyCollection<string>? changedFiles = null)
    {
        List<HotReloadIssue> issues = new List<HotReloadIssue>();
        List<GraphicalUiElement> rootList = roots.ToList();
        changedFiles ??= Array.Empty<string>();

        // What the changed files are showing now; the reload may point visuals at other files.
        List<ChangedReference> shownBefore = FindChangedReferences(rootList, changedFiles);

        // Materialize so we can iterate twice and so the caller's collection
        // is safe from us modifying it via the rebuild step.
        bool applied = TryReload(rootList, changedFiles, issues, out bool willRetry);

        // An attempt that is tried again says nothing: only the end of the chain is a result. The files
        // that changed beside the project are looked at again with it.
        if (willRetry)
        {
            lock (_pendingReloadLock)
            {
                _lastOtherChangeTime = _utcNow();
                _changedOtherFiles.UnionWith(changedFiles);
            }
            return;
        }

        if (applied)
        {
            ApplyChangedFiles(rootList, changedFiles, issues, shownBefore);
            SyncTokenWatchers(ObjectFinder.Self.GumProjectSave);
        }
        AddQueuedFileIssues(issues);

        RaiseResult(applied, issues);
    }

    // A change to files the project does not own (localization, animation chains, images) with no project save beside it. Raises a result only when something was applied or has to be reported.
    // shadersApplied: Update already re-assigned a changed shader, which counts as applying the change.
    internal void PerformFileReload(IEnumerable<GraphicalUiElement> roots, IReadOnlyCollection<string> changedFiles, bool shadersApplied = false)
    {
        List<HotReloadIssue> issues = new List<HotReloadIssue>();
        bool applied = shadersApplied;
        try
        {
            List<GraphicalUiElement> rootList = roots.ToList();
            GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
            if (project != null)
            {
                // A file the editor still has open is tried once more after the debounce, as the project is.
                bool lastTry;
                lock (_pendingReloadLock)
                {
                    lastTry = _failedFileAttempts >= 1;
                }

                if (ReloadLocalization(project, null, changedFiles, issues, lastTry, out bool willRetry))
                {
                    RefreshLocalization(rootList);
                    applied = true;
                }

                if (willRetry)
                {
                    lock (_pendingReloadLock)
                    {
                        _failedFileAttempts++;
                        _lastOtherChangeTime = _utcNow();
                        _changedOtherFiles.UnionWith(changedFiles);
                    }
                    return;
                }
            }

            applied |= ApplyChangedFiles(rootList, changedFiles, issues);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Update runs on the game's thread: a failure here must not end the game.
            Report(issues, new HotReloadIssue(
                HotReloadIssueKind.ReloadFailed,
                $"Hot reload failed while applying the changed files: {exception.Message}\nThe UI may be partially updated; the next save reloads."));
        }

        AddQueuedFileIssues(issues);
        if (applied || issues.Count > 0)
        {
            RaiseResult(applied, issues);
        }
    }

    private void RaiseResult(bool applied, List<HotReloadIssue> issues)
    {
        // A subscriber that throws must not break Update or keep the others from hearing.
        if (applied)
        {
            RaiseIsolated(ReloadCompleted, nameof(ReloadCompleted));
        }
        // The stale images are still stale: a result that left them out would claim a match.
        List<HotReloadIssue> reported = issues.Concat(_staleImages.Values.Where(stale => !issues.Contains(stale))).ToList();
        RaiseIsolated(ReloadFinished, new HotReloadResult(reported), nameof(ReloadFinished));
    }

    private static void RaiseIsolated(Action? handlers, string eventName)
    {
        if (handlers == null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                ReportError($"Hot reload: a {eventName} subscriber threw: {exception}");
            }
        }
    }

    private static void RaiseIsolated<T>(Action<T>? handlers, T argument, string eventName)
    {
        if (handlers == null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<T>)handler)(argument);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                ReportError($"Hot reload: a {eventName} subscriber threw: {exception}");
            }
        }
    }

    // Returns whether the reload was applied; every issue the attempt had is added to issues.
    // willRetry is true when the attempt failed and will be tried again after the debounce.
    private bool TryReload(List<GraphicalUiElement> rootList, IReadOnlyCollection<string> changedFiles, List<HotReloadIssue> issues, out bool willRetry)
    {
        string? fontFailure = CopyAndUnloadChangedFonts(out bool fontsEvicted);
        fontFailure = _retryFontFailure == null ? fontFailure : _retryFontFailure + fontFailure;
        fontsEvicted |= _retryFontsEvicted;
        HotReloadIssue? loopIssue = _loopIssue;
        _loopIssue = null;

        bool applied = TryApplyReload(rootList, changedFiles, issues, fontFailure, fontsEvicted, out willRetry);

        // An attempt that is tried again raises nothing, so what it consumed goes to the retry.
        _retryFontsEvicted = willRetry && fontsEvicted;
        _retryFontFailure = willRetry ? fontFailure : null;
        if (willRetry)
        {
            _loopIssue = loopIssue;
        }
        else if (loopIssue != null)
        {
            Report(issues, loopIssue);
        }

        return applied;
    }

    // Puts back the previous project's registrations after a failed apply; the failure being reported is the useful one.
    private void TryRegisterProjectRuntimeTypes()
    {
        try
        {
            RegisterProjectRuntimeTypes?.Invoke();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
        }
    }

    private bool TryApplyReload(
        List<GraphicalUiElement> rootList, IReadOnlyCollection<string> changedFiles, List<HotReloadIssue> issues,
        string? fontFailure, bool fontsEvicted, out bool willRetry)
    {
        willRetry = false;

        // The whole project is read into a temporary first. A file caught half written, locked by the
        // editor or unparsable leaves the running tree and ObjectFinder exactly as they were (#6978).
        GumProjectSave? newProject = TryLoadProject(issues, out string? loadFailure);
        if (newProject == null)
        {
            willRetry = HandleFailedReload(loadFailure, fontFailure, issues);
            return false;
        }

        GumProjectSave? previousProject = ObjectFinder.Self.GumProjectSave;
        List<HotReloadIssue> diffIssues = new List<HotReloadIssue>();
        List<HotReloadIssue> localizationIssues = new List<HotReloadIssue>();
        try
        {
            newProject.Initialize();
            ObjectFinder.Self.GumProjectSave = newProject;
            // Before the diff, so an instance it creates gets the control its component's saved behaviors pick.
            RegisterProjectRuntimeTypes?.Invoke();

            // Re-apply the project's texture filter and whole-pixel layout so editing them in the tool carries over
            // on reload (issue #3199). On XNALIKE this takes effect on the next Draw; on raylib it affects
            // textures loaded after this point (already-cached textures keep their prior filter).
            _applyProjectTextureFilter(newProject);

            // Reload animations from the source project directory (loose files on disk) by enumerating
            // its *Animations.ganx files. Hot reload only ever runs against a real filesystem, so a
            // LooseFileGumFileProvider rooted at the source directory is the right seam - no need to
            // mutate FileManager.RelativeDirectory the way the old per-element probe did.
            string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
            Gum.Bundle.LooseFileGumFileProvider animationProvider = new Gum.Bundle.LooseFileGumFileProvider(
                string.IsNullOrEmpty(sourceDirectory) ? "." : sourceDirectory);
            _loadAnimationsFromProvider(newProject, animationProvider);

            // The database is replaced before the diff so text the save changed translates against it.
            bool localizationReloaded = ReloadLocalization(newProject, previousProject, changedFiles, localizationIssues, reportFailure: true, out _);

            ApplyDiff(rootList, newProject, ISystemManagers.Default!, previousProject, _reportedProblems, diffIssues, _memory);

            if (localizationReloaded)
            {
                RefreshLocalization(rootList);
            }

            if (fontsEvicted)
            {
                ReapplyFonts(rootList);
            }

            ReparseTokenMarkup(rootList);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ObjectFinder.Self.GumProjectSave = previousProject;
            if (previousProject != null)
            {
                _applyProjectTextureFilter(previousProject);
                TryRegisterProjectRuntimeTypes();
            }

            // What the walk found before it threw was not printed yet.
            PrintIssues(diffIssues, printedProblems: null);
            issues.AddRange(diffIssues);
            issues.AddRange(localizationIssues);
            willRetry = HandleFailedReload(
                $"Hot reload failed while applying {_projectSourcePath}: {exception.Message}\nThe UI may be partially updated; the next complete save reloads.",
                fontFailure,
                issues,
                uiUnchanged: false);
            return false;
        }

        issues.AddRange(diffIssues);
        issues.AddRange(localizationIssues);
        if (fontFailure != null)
        {
            Report(issues, new HotReloadIssue(HotReloadIssueKind.FontFailure, fontFailure.Trim()));
        }

        return true;
    }

    // The diff only touches Text whose font variables changed. A font file that changed under the same
    // name, or arrived after the project that asks for it, is a different font for Text whose variables
    // did not, so every Text resolves its font from its properties again (a cache hit when its font was
    // not evicted).
    private static void ReapplyFonts(List<GraphicalUiElement> roots)
    {
        List<GraphicalUiElement> visited = new List<GraphicalUiElement>();
        foreach (GraphicalUiElement root in roots)
        {
            CollectDescendants(root, visited);
        }

        foreach (GraphicalUiElement element in visited)
        {
            if (element.RenderableComponent is IText)
            {
                element.UpdateToFontValues();
            }
        }
    }

    // The diff sets only Text whose variable changed, but a token in a BBCode tag reads the token files, which this
    // reload may have changed (a token file edit, or the project's token file list) while the Text stayed the same
    // string. Any '{' counts, as in the same-string parse cache.
    private void ReparseTokenMarkup(List<GraphicalUiElement> roots)
    {
        if (ReparseTextMarkup == null)
        {
            return;
        }

        List<GraphicalUiElement> visited = new List<GraphicalUiElement>();
        foreach (GraphicalUiElement root in roots)
        {
            CollectDescendants(root, visited);
        }

        foreach (GraphicalUiElement element in visited)
        {
            if (element.RenderableComponent is IText text && text.StoredMarkupText?.IndexOf('{') >= 0)
            {
                ReparseTextMarkup(text, element);
            }
        }
    }

    private sealed class ChangedReference
    {
        public ChangedReference(GraphicalUiElement element, string sourceFile, string cacheKey, string standardized, string changedFile)
        {
            Element = element;
            SourceFile = sourceFile;
            CacheKey = cacheKey;
            Standardized = standardized;
            ChangedFile = changedFile;
        }

        public GraphicalUiElement Element { get; }
        public string SourceFile { get; }
        public string CacheKey { get; }
        public string Standardized { get; }
        public string ChangedFile { get; }
        public bool IsAnimationChain => Path.GetExtension(SourceFile).ToLowerInvariant() is ".achx" or ".achj";

        // False when code replaced the chains after the file was assigned; those are left alone.
        public bool ChainsStillFromFile { get; set; } = true;
    }

    // The visuals whose SourceFile is one of the changed files.
    private List<ChangedReference> FindChangedReferences(List<GraphicalUiElement> roots, IReadOnlyCollection<string> changedFiles)
    {
        List<ChangedReference> references = new List<ChangedReference>();
        if (changedFiles.Count == 0)
        {
            return references;
        }

        Dictionary<string, string> changedByStandardizedPath = new Dictionary<string, string>();
        foreach (string file in changedFiles)
        {
            foreach (string candidate in WithBinCounterpart(file))
            {
                try
                {
                    changedByStandardizedPath[ToolsUtilities.FileManager.Standardize(candidate, preserveCase: false, makeAbsolute: true)] = file;
                }
                catch (ArgumentException)
                {
                    // Not a path that can name a file a visual references.
                }
            }
        }

        List<GraphicalUiElement> visited = new List<GraphicalUiElement>();
        foreach (GraphicalUiElement root in roots)
        {
            CollectDescendants(root, visited);
        }

        Dictionary<string, List<string>> chainTextures = new Dictionary<string, List<string>>();
        foreach (GraphicalUiElement element in visited)
        {
            string? sourceFile = element.AssignedSourceFile;
            if (sourceFile == null || !TryResolveReference(sourceFile, out string cacheKey, out string standardized))
            {
                continue;
            }

            if (changedByStandardizedPath.TryGetValue(standardized, out string? changedFile))
            {
                ChangedReference reference = new ChangedReference(element, sourceFile, cacheKey, standardized, changedFile);
                if (reference.IsAnimationChain)
                {
                    object? cached = global::RenderingLibrary.Content.LoaderManager.Self.GetDisposable(cacheKey);
                    object? inUse = (element.RenderableComponent as IAnimationChainRenderable)?.AnimationChainList;
                    // Without a cache entry there is nothing to compare with: the file is taken as the source.
                    reference.ChainsStillFromFile = cached == null || ReferenceEquals(cached, inUse);
                }
                references.Add(reference);
            }
            else if (Path.GetExtension(sourceFile).ToLowerInvariant() is ".achx" or ".achj")
            {
                // A chain file names its own frame images; replacing one of them is the same as replacing a SourceFile image.
                if (!chainTextures.TryGetValue(cacheKey, out List<string>? textures))
                {
                    textures = ChainTexturePaths(cacheKey);
                    chainTextures[cacheKey] = textures;
                }
                foreach (string texture in textures)
                {
                    if (changedByStandardizedPath.TryGetValue(texture, out string? changedTexture))
                    {
                        references.Add(new ChangedReference(element, changedTexture, texture, texture, changedTexture));
                    }
                }
            }
        }

        return references;
    }

    // The standardized paths of the frame images a chain file names: relative to the file when it says so,
    // else to the game's content folder, as the chain loader resolves them.
    private static List<string> ChainTexturePaths(string chainFile)
    {
        List<string> paths = new List<string>();
        try
        {
            Gum.Content.AnimationChain.AnimationChainListSave chains = Gum.Content.AnimationChain.AnimationChainListSave.FromFile(chainFile);
            string directory = chains.FileRelativeTextures
                ? (Path.GetDirectoryName(chainFile) ?? "")
                : ToolsUtilities.FileManager.RelativeDirectory;
            foreach (Gum.Content.AnimationChain.AnimationChainSave chain in chains.AnimationChains)
            {
                foreach (Gum.Content.AnimationChain.AnimationFrameSave frame in chain.Frames)
                {
                    if (!string.IsNullOrEmpty(frame.TextureName))
                    {
                        string path = Path.IsPathRooted(frame.TextureName) ? frame.TextureName : Path.Combine(directory, frame.TextureName);
                        paths.Add(ToolsUtilities.FileManager.Standardize(path, preserveCase: false, makeAbsolute: true));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A chain file that cannot be read has no images to compare; reloading the file reports it.
        }
        return paths;
    }

    // Applies the files that changed beside the project to the visuals showing them. An animation chain
    // file is evicted from the content cache and assigned again, so every Sprite and NineSlice playing it
    // picks up the new frames. An image's new pixels are written into its cached texture (ReplaceCachedImage);
    // one that changed size, or a host without that hook, keeps the cached copy until a restart, which the
    // result says. A file that no visual showed before this reload (one the same save just
    // pointed a visual at) was loaded fresh by it and needs nothing: pass what FindChangedReferences found
    // before the reload as shownBefore. Returns whether any visual was changed.
    private bool ApplyChangedFiles(
        List<GraphicalUiElement> roots, IReadOnlyCollection<string> changedFiles, List<HotReloadIssue> issues,
        List<ChangedReference>? shownBefore = null)
    {
        HashSet<string>? shownBeforePaths = shownBefore == null
            ? null
            : new HashSet<string>(shownBefore.Select(reference => reference.Standardized));

        bool applied = false;
        HashSet<string> handled = new HashSet<string>();
        foreach (ChangedReference reference in FindChangedReferences(roots, changedFiles))
        {
            if (shownBeforePaths != null && !shownBeforePaths.Contains(reference.Standardized))
            {
                continue;
            }

            if (reference.IsAnimationChain)
            {
                if (!reference.ChainsStillFromFile)
                {
                    // Code replaced the chains after the file was assigned; they are the game's now.
                    continue;
                }

                if (handled.Add(reference.CacheKey))
                {
                    CopyToBin(reference.ChangedFile, issues);
                    _disposeCachedAsset(reference.CacheKey);
                }
                try
                {
                    reference.Element.SetProperty("SourceFile", reference.SourceFile);
                    applied = true;
                    if ((reference.Element.RenderableComponent as IAnimationChainRenderable)?.IsNamedChainMissing == true)
                    {
                        // The renderable keeps the last frame it showed; only a restart clears it.
                        Report(issues, new HotReloadIssue(
                            HotReloadIssueKind.ReloadFailed,
                            $"Hot reload: the animation chain the visual was playing is no longer in {reference.ChangedFile}. It keeps its last frame until the game restarts.",
                            instanceName: reference.Element.Name));
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    Report(issues, new HotReloadIssue(
                        HotReloadIssueKind.ReloadFailed,
                        $"Hot reload could not load the changed animation file {reference.ChangedFile}: {exception.Message}"));
                }
            }
            else if (handled.Add(reference.Standardized))
            {
                string? reason = ReplaceImage(reference, issues);
                if (reason == null)
                {
                    _staleImages.Remove(reference.Standardized);
                    applied = true;
                }
                else if (!_staleImages.ContainsKey(reference.Standardized))
                {
                    // Listed in every later result too: the game keeps showing the old image until it restarts.
                    HotReloadIssue issue = new HotReloadIssue(
                        HotReloadIssueKind.ReloadFailed,
                        $"Hot reload cannot apply the changed file {reference.ChangedFile}: {reason}");
                    _staleImages[reference.Standardized] = issue;
                    Report(issues, issue);
                }
            }
        }

        return applied;
    }

    // Puts the changed image's pixels into the cached texture. Returns null when it did, otherwise why not.
    private string? ReplaceImage(ChangedReference reference, List<HotReloadIssue> issues)
    {
        if (ReplaceCachedImage == null)
        {
            return "images stay cached until the game restarts.";
        }

        CopyToBin(reference.ChangedFile, issues);
        CachedImageReplacement replacement;
        try
        {
            replacement = ReplaceCachedImage(reference.CacheKey);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return $"{exception.Message} The old image shows until the game restarts.";
        }

        return replacement switch
        {
            CachedImageReplacement.Replaced => null,
            CachedImageReplacement.SizeChanged => "its size changed, and a cached image keeps its size until the game restarts.",
            _ => "the cached image cannot be replaced, so the old one shows until the game restarts.",
        };
    }

    // The file and, when the game loads from a copy of the project (bin) apart from the source folder
    // the editor writes to, the copy's path.
    private IEnumerable<string> WithBinCounterpart(string sourceFile)
    {
        yield return sourceFile;
        string? binFile = BinCounterpart(sourceFile);
        if (binFile != null)
        {
            yield return binFile;
        }
    }

    private string? BinCounterpart(string sourceFile)
    {
        string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        if (string.IsNullOrEmpty(sourceDirectory) || string.IsNullOrEmpty(_binGumDirectory))
        {
            return null;
        }

        string relative = Path.GetRelativePath(sourceDirectory, sourceFile);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? null
            : Path.Combine(_binGumDirectory, relative);
    }

    private void CopyToBin(string sourceFile, List<HotReloadIssue> issues)
    {
        string? binFile = BinCounterpart(sourceFile);
        if (binFile == null
            || ToolsUtilities.FileManager.Standardize(binFile, preserveCase: false, makeAbsolute: true)
                == ToolsUtilities.FileManager.Standardize(sourceFile, preserveCase: false, makeAbsolute: true))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(binFile)!);
            File.Copy(sourceFile, binFile, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Report(issues, new HotReloadIssue(
                HotReloadIssueKind.ReloadFailed,
                $"Hot reload could not copy {sourceFile}: {exception.Message}"));
        }
    }

    // Replaces the localization database when the project's list of files changed or one of the listed
    // files (or a .resx satellite) changed on disk. Returns whether it did, so the caller translates the
    // visuals again. The files load into a scratch service first: one that cannot be read leaves the
    // game's database, and so its text, as it was.
    // A file that cannot be read sets willRetry unless reportFailure is true, in which case it is reported.
    private bool ReloadLocalization(
        GumProjectSave project, GumProjectSave? previousProject, IReadOnlyCollection<string> changedFiles, List<HotReloadIssue> issues,
        bool reportFailure, out bool willRetry)
    {
        willRetry = false;
        ILocalizationService? service = LocalizationServiceProvider?.Invoke();
        string? sourceDirectory = Path.GetDirectoryName(_projectSourcePath);
        if (service == null || string.IsNullOrEmpty(sourceDirectory))
        {
            return false;
        }

        bool listChanged = previousProject != null
            && !previousProject.LocalizationFiles.SequenceEqual(project.LocalizationFiles);
        bool fileChanged = changedFiles.Any(file => ProjectLocalizationLoader.IsLocalizationFile(project, sourceDirectory, file));
        if (!listChanged && !fileChanged)
        {
            return false;
        }

        CapturedLocalization captured = new CapturedLocalization();
        List<string> skipped = new List<string>();
        try
        {
            ProjectLocalizationLoader.Load(project, sourceDirectory, captured, new ProjectLocalizationLoadOptions
            {
                OnSkipped = skipped.Add,
                OnWarning = ReportError,
            });
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (!reportFailure)
            {
                willRetry = true;
                return false;
            }

            Report(issues, new HotReloadIssue(
                HotReloadIssueKind.ReloadFailed,
                $"Hot reload could not read the localization files: {exception.Message}\nText keeps its previous translations until the next save."));
            return false;
        }

        service.Clear();
        if (captured.Database != null)
        {
            service.AddDatabase(captured.Database, captured.Languages);
        }

        foreach (string message in skipped)
        {
            Report(issues, new HotReloadIssue(HotReloadIssueKind.MissingFile, "Hot reload left out a localization file. " + message));
        }

        return true;
    }

    private static void RefreshLocalization(List<GraphicalUiElement> roots)
    {
        foreach (GraphicalUiElement root in roots)
        {
            root.RefreshLocalization();
            // A re-translated Text leaves its size to the next frame; a result is read before one.
            root.UpdateLayout();
        }
    }

    // Collects what a loader hands to ILocalizationService.AddDatabase.
    private sealed class CapturedLocalization : ILocalizationService
    {
        public Dictionary<string, string[]>? Database { get; private set; }
        public List<string> Languages { get; private set; } = new List<string>();

        public int CurrentLanguage { get; set; }
        IReadOnlyList<string> ILocalizationService.Languages => Languages;
        public event Action? CurrentLanguageChanged { add { } remove { } }

        public void AddDatabase(Dictionary<string, string[]> entryDictionary, List<string> headerList)
        {
            Database = entryDictionary;
            Languages = headerList;
        }

        public void Clear()
        {
            Database = null;
            Languages = new List<string>();
        }

        public string Translate(string stringId) => stringId;
    }

    // Returns null with a description when the project cannot be read. Files the project lists but that
    // are gone (a git checkout between branches) are reported and left out, so the rest still reloads.
    private GumProjectSave? TryLoadProject(List<HotReloadIssue> issues, out string? failure)
    {
        failure = null;
        GumProjectSave? project;
        GumLoadResult result;
        try
        {
            project = GumProjectSave.Load(_projectSourcePath, out result);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            failure = $"Could not read {_projectSourcePath}: {exception.Message}";
            return null;
        }

        if (project == null || !string.IsNullOrEmpty(result.ErrorMessage))
        {
            failure = $"Could not read {_projectSourcePath}: {result.ErrorMessage?.Trim()}";
            if (result.MissingFiles?.Count > 0)
            {
                failure += "\nMissing: " + string.Join(", ", result.MissingFiles);
            }
            return null;
        }

        _memory.MissingElements.Clear();
        if (result.MissingFiles?.Count > 0)
        {
            foreach (string missingFile in result.MissingFiles)
            {
                _memory.MissingElements.Add(ElementNameOf(missingFile));
            }
            Report(issues, new HotReloadIssue(
                HotReloadIssueKind.MissingFile,
                "Hot reload left out missing file(s): " + string.Join(", ", result.MissingFiles)));
        }

        return project;
    }

    // "<project>/Components/Widgets/Widget.gucx" is the element "Widgets/Widget".
    private string ElementNameOf(string file)
    {
        string? directory = Path.GetDirectoryName(_projectSourcePath);
        string relative = string.IsNullOrEmpty(directory) ? file : Path.GetRelativePath(directory, file);
        string[] segments = relative.Replace('\\', '/').Split('/');
        string name = string.Join("/", segments.Skip(1));
        return Path.ChangeExtension(name, null);
    }

    // A failed read is tried once more after the debounce, since the writer may still have had the file
    // open; a second failure is reported and waits for the next save.
    // Returns whether the attempt will be tried again.
    private bool HandleFailedReload(
        string? failure, string? fontFailure, List<HotReloadIssue> issues, bool uiUnchanged = true)
    {
        bool retry;
        lock (_pendingReloadLock)
        {
            _failedAttempts++;
            retry = _failedAttempts < 2;
            if (retry)
            {
                _lastChangeTime = _utcNow();
                _pendingReload = true;
            }
        }

        if (retry)
        {
            return true;
        }

        string prefix = uiUnchanged ? "Hot reload skipped, the running UI is unchanged. " : "";
        Report(issues, new HotReloadIssue(HotReloadIssueKind.ReloadFailed, (prefix + failure + fontFailure).Trim()));
        return false;
    }

    // Adds the issue to the reload's result and prints it.
    private static void Report(List<HotReloadIssue> issues, HotReloadIssue issue)
    {
        issues.Add(issue);
        ReportError(issue.Message);
    }

    private static void ReportError(string message) => ElementSaveExtensions.ReportDiagnostic(message);

    /// <summary>
    /// Applies a structural + variable diff from <paramref name="newProject"/> onto the live
    /// visual trees in <paramref name="roots"/>. For every visual whose ElementSave name matches
    /// an element in the project, design-time children (those whose <c>Tag</c> is an
    /// <see cref="InstanceSave"/>) are added, removed, retyped, and reordered to match the
    /// project's <c>Instances</c> list, and the new default-state variables are re-applied.
    /// Runtime-added children (no <c>InstanceSave</c> tag) are left untouched. Primarily
    /// called by <see cref="PerformReload"/>; exposed publicly for tests. While it runs,
    /// <c>ObjectFinder.Self.GumProjectSave</c> is <paramref name="newProject"/>; the previous project is
    /// restored when it returns, so the caller decides afterward which project the finder holds.
    /// </summary>
    public static HotReloadResult ApplyDiff(
        IEnumerable<GraphicalUiElement> roots,
        GumProjectSave newProject,
        ISystemManagers systemManagers)
    {
        return ApplyDiff(roots, newProject, systemManagers, ObjectFinder.Self.GumProjectSave);
    }

    /// <summary>
    /// Same as the three-argument overload, with the project the live visuals were built from.
    /// A reload compares it with <paramref name="newProject"/> to decide which variables the file
    /// changed; a variable it did not change keeps the value the game gave it (#6980). Without it
    /// (null, or the same object as the new project) the comparison uses what the visuals still
    /// hold of the old project, and an element it cannot find an old version of is applied in full.
    /// </summary>
    public static HotReloadResult ApplyDiff(
        IEnumerable<GraphicalUiElement> roots,
        GumProjectSave newProject,
        ISystemManagers systemManagers,
        GumProjectSave? oldProject)
    {
        List<HotReloadIssue> issues = new List<HotReloadIssue>();
        ApplyDiff(roots, newProject, systemManagers, oldProject, printedProblems: null, issues, memory: null);
        return new HotReloadResult(issues);
    }

    // printedProblems is the manager's memory of what it already printed; null prints every problem.
    // It only decides what is printed: every issue of this walk lands in issues either way.
    private static void ApplyDiff(
        IEnumerable<GraphicalUiElement> roots,
        GumProjectSave newProject,
        ISystemManagers systemManagers,
        GumProjectSave? oldProject,
        HashSet<string>? printedProblems,
        List<HotReloadIssue> issues,
        ReloadMemory? memory)
    {
        // References and base types resolve through ObjectFinder, so for this call it holds the new
        // project whatever it held before, and the caller's project is put back afterward.
        GumProjectSave? previousProject = ObjectFinder.Self.GumProjectSave;
        ObjectFinder.Self.GumProjectSave = newProject;
        GraphicalUiElement.IsReapplyingStyles = true;
        try
        {
            ApplyDiffToNewProject(roots, newProject, systemManagers, oldProject, printedProblems, issues, memory);
        }
        finally
        {
            GraphicalUiElement.IsReapplyingStyles = false;
            ObjectFinder.Self.GumProjectSave = previousProject;
        }
    }

    private static void ApplyDiffToNewProject(
        IEnumerable<GraphicalUiElement> roots,
        GumProjectSave newProject,
        ISystemManagers systemManagers,
        GumProjectSave? oldProject,
        HashSet<string>? printedProblems,
        List<HotReloadIssue> issues,
        ReloadMemory? memory)
    {
        // A file the tool did not save together with the files that read it (a text-editor edit of one
        // swatch) leaves the readers holding the value they were saved with. A reference sets the final
        // value, so the rows are evaluated in dependency order against the new project first, the way
        // a tool save does, and a reference that reads another reference sees the end of the chain (#6853).
        // Only the elements the new files can change, and what reads them, are applied; the result is the full pass's.
        ReloadReferenceScope.Apply(newProject, oldProject);

        Dictionary<string, ElementSave> byName = new Dictionary<string, ElementSave>(StringComparer.OrdinalIgnoreCase);
        foreach (ElementSave element in newProject.AllElements)
        {
            byName[element.Name] = element;
        }

        List<GraphicalUiElement> rootList = roots.ToList();

        ReloadContext context = new ReloadContext(byName, oldProject, newProject, rootList, issues, memory ?? new ReloadMemory());

        // The same three passes RefreshStyles runs, so a control keeps what it holds in code and the
        // state it is in: save before anything is re-applied, restore after everything is (#6855).
        foreach (GraphicalUiElement root in rootList)
        {
            root.SaveFormsRuntimePropertiesRecursive();
        }

        // A Forms property such as IsChecked can hold what the player chose, so it is decided once, after every layer.
        GraphicalUiElement.ApplyKeepingFormsValues(
            rootList,
            () => ApplyLayers(rootList, oldProject, newProject, byName, systemManagers, context),
            appliesOnlyChanges: true);

        // A Forms property the reload edited or removed (Placeholder, AcceptsReturn) is a control property, not a
        // visual variable, so it is written to the control here; a stale code-assigned record would win otherwise.
        foreach (GraphicalUiElement root in rootList)
        {
            root.ReapplyChangedFormsPropertiesRecursive(name => context.OldByName.TryGetValue(name, out ElementSave? old) ? old : null);
        }

        foreach (GraphicalUiElement root in rootList)
        {
            root.RestoreFormsRuntimePropertiesRecursive();
        }

        PrintIssues(issues, printedProblems);
    }

    private static void ApplyLayers(
        List<GraphicalUiElement> rootList,
        GumProjectSave? oldProject,
        GumProjectSave newProject,
        Dictionary<string, ElementSave> byName,
        ISystemManagers systemManagers,
        ReloadContext context)
    {
        // Both passes set values one layer at a time, so a state can end up over a value of a higher layer or under one of
        // a lower layer, and what a state the edit no longer picks set stays. What a build of each project writes tells
        // which values those are (#9609).
        HotReloadBuildValues valuesBefore = HotReloadBuildValues.Read(rootList, oldProject, before: null);
        HotReloadBuildValues valuesAfter;
        Dictionary<GraphicalUiElement, Dictionary<string, object?>> writes = new Dictionary<GraphicalUiElement, Dictionary<string, object?>>();
        GraphicalUiElement.WritesOfReload = writes;
        try
        {
            // An instance the walk skips because it would contain itself is part of this reload's result,
            // printed with the issues instead of on its own.
            using (ElementSaveExtensions.ReportCircularInstancesTo((instance, message) => context.ReportOnce(
                $"loop:{instance.ParentContainer?.Name}.{instance.Name}",
                new HotReloadIssue(HotReloadIssueKind.InstanceLoop, message, instance.ParentContainer?.Name, instance.Name))))
            {
                foreach (GraphicalUiElement root in rootList)
                {
                    ApplyDiffRecursive(root, byName, systemManagers, context);
                }
            }

            valuesAfter = HotReloadBuildValues.Read(rootList, newProject, valuesBefore);
            valuesAfter.RecordPicks(valuesBefore);

            // Re-applying a default state overwrites what a categorical state set, so each visual goes
            // back into the state it was in: first the ones code drove by name, then the Forms controls,
            // which work out their own state (disabled, hovered, checked) and restore what code assigned.
            // Only what this reload could have changed is applied again; a value set in code stays (#9308).
            foreach (GraphicalUiElement root in rootList)
            {
                root.ReapplyAppliedCategoryStatesRecursive(skipCodeCreated: true,
                    (visual, category, state, variable) => StateVariableNeedsReapply(visual, category, state, variable, context));
            }
        }
        finally
        {
            GraphicalUiElement.WritesOfReload = null;
        }
        valuesAfter.CorrectAfterReload(valuesBefore, writes);

        // After every state and container, so each Parent has already moved its instance to its final container.
        foreach (GraphicalUiElement element in context.ToReorder)
        {
            ReorderDesignTimeChildren(element, element.ElementSave!, context);
        }

        // After the children have their values and places, and before the controls restore what they hold.
        foreach (GraphicalUiElement element in context.ToReorder)
        {
            RefreshNamedChildrenOfControl(element, context);
        }
        foreach (GraphicalUiElement element in context.ToReorder)
        {
            ((element as InteractiveGue)?.FormsControlAsObject as ItemsControl)?.SyncAuthoredItemsAfterReload();
            ReportMissingContentPanel(element, context);
        }
    }

    // A Forms control finds children by name when it gets its visual, so it has to look again when the reload changed
    // them (#9739). A control that cannot work with what is there now keeps the children it had: a restart would throw,
    // and the reload must not. It is tried again on every reload until it succeeds.
    private static void RefreshNamedChildrenOfControl(GraphicalUiElement element, ReloadContext context)
    {
        if (!context.ChildrenChanged.Contains(element) && !context.Memory.IsControlStale(element))
        {
            return;
        }
        if ((element as InteractiveGue)?.FormsControlAsObject is not FrameworkElement control)
        {
            return;
        }

        try
        {
            control.RefreshNamedChildrenAfterReload();
            context.Memory.SetControlStale(element, false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            context.Memory.SetControlStale(element, true);
            context.ReportOnce(
                $"children:{element.ElementSave?.Name}",
                new HotReloadIssue(
                    HotReloadIssueKind.ReloadFailed,
                    $"Hot reload: the {control.GetType().Name} '{element.ElementSave?.Name}' keeps using the instances it had. {exception.Message}",
                    element.ElementSave?.Name,
                    element.Name));
        }
    }

    // Reported by every reload until the panel is back or the content is gone, since the content stays hidden.
    private static void ReportMissingContentPanel(GraphicalUiElement element, ReloadContext context)
    {
        if ((element as InteractiveGue)?.FormsControlAsObject is FrameworkElement control &&
            control.GetMissingPanelWithContent() is { } panelName)
        {
            context.Report(new HotReloadIssue(
                HotReloadIssueKind.ReloadFailed,
                $"Hot reload: '{panelName}' was removed from the {control.GetType().Name} '{element.Name}' ({element.ElementSave?.Name}) " +
                "while it held content. The content does not show until the panel is back or the game restarts.",
                element.ElementSave?.Name,
                element.Name));
        }
    }

    // Printing is the only place that remembers what was already said: a shown element that stays gone
    // is printed on the first reload and not on every later save, but it is an issue of each result.
    private static void PrintIssues(List<HotReloadIssue> issues, HashSet<string>? printedProblems)
    {
        HashSet<string> current = new HashSet<string>();
        foreach (HotReloadIssue issue in issues)
        {
            if (issue.Kind == HotReloadIssueKind.ShownElementGone && !PrintsShownElementGone)
            {
                continue;
            }

            string? key = issue.Persists ? issue.Kind + ":" + issue.ElementName : null;
            if (key != null)
            {
                current.Add(key);
            }

            if (key == null || printedProblems == null || !printedProblems.Contains(key))
            {
                ReportError(issue.Message);
            }
        }

        if (printedProblems != null)
        {
            printedProblems.Clear();
            printedProblems.UnionWith(current);
        }
    }

    private static string KindOf(ElementSave element) => element switch
    {
        ScreenSave => "screen",
        ComponentSave => "component",
        _ => "element"
    };

    /// <summary>
    /// Points the visual's state and category dictionaries at the new element's save objects. A
    /// visual keeps the instances it was created with, so without this a state applied after the
    /// reload (a mouse over, then off) would use the values from before the edit. Entries that came
    /// from an element of the replaced project and are gone from the new file are removed; entries
    /// added in code, which belong to no project element, are kept.
    /// </summary>
    private static void RefreshStatesAndCategories(
        GraphicalUiElement element,
        ElementSave newEs,
        Dictionary<string, ElementSave> byName)
    {
        bool IsFromReplacedElement(ElementSave? owner) =>
            owner != null
            && !(byName.TryGetValue(owner.Name, out ElementSave? current) && ReferenceEquals(current, owner));

        foreach (KeyValuePair<string, StateSaveCategory> category in element.Categories.ToList())
        {
            if (IsFromReplacedElement(category.Value.States.FirstOrDefault()?.ParentContainer))
            {
                element.Categories.Remove(category.Key);
            }
        }

        foreach (KeyValuePair<string, StateSave> state in element.States.ToList())
        {
            if (IsFromReplacedElement(state.Value.ParentContainer))
            {
                element.States.Remove(state.Key);
            }
        }

        // Resolves base types through ObjectFinder, which a reload has already pointed at the new project.
        element.AddStatesAndCategoriesRecursivelyToGue(newEs);
    }

    private static void ApplyDiffRecursive(
        GraphicalUiElement element,
        Dictionary<string, ElementSave> byName,
        ISystemManagers systemManagers,
        ReloadContext context)
    {
        string? name = element.ElementSave?.Name;
        HashSet<string>? designTimeChildNames = null;

        if (name != null && byName.TryGetValue(name, out ElementSave? newEs))
        {
            // While its instances are walked, this element counts as being built, as it is when a
            // restart builds it: an instance of it created below (a component that contains this one)
            // is skipped and reported instead of growing the tree one level per reload until the
            // stack overflows (#7988).
            using ElementSaveExtensions.BuildScope building = ElementSaveExtensions.EnterBuild(newEs);

            ElementSave? oldEs = element.ElementSave;
            element.ElementSave = newEs;
            if (element.Tag is ElementSave)
            {
                // A root's Tag is its element too, and RefreshStyles reads it first.
                element.Tag = newEs;
            }
            RefreshStatesAndCategories(element, newEs, byName);

            DiffDesignTimeChildren(element, newEs, systemManagers, context);

            // An instance is built from its own element, so an edit to that element (a component's
            // default state or its own instances) has to reach it too, however deeply nested.
            // Innermost first: this element's overrides are applied next and must win over the
            // component's defaults.
            foreach (GraphicalUiElement instance in ContainedAndChildren(element))
            {
                if (instance.Tag is not InstanceSave)
                {
                    continue;
                }

                if (instance.ElementSave is StandardElementSave builtFromStandard)
                {
                    ReportStandardChange(builtFromStandard, byName, context);
                }
                else
                {
                    ApplyDiffRecursive(instance, byName, systemManagers, context);
                }
            }

            if (newEs.DefaultState != null)
            {
                if (oldEs != null && !ReferenceEquals(oldEs, newEs))
                {
                    context.OldByName[newEs.Name] = oldEs;
                }
                SetChangedVariablesRecursively(element, newEs, context);
                ResetVariablesRemovedFromCategoryStates(element, newEs, context);
            }

            context.ToReorder.Add(element);

            if (newEs.Instances != null)
            {
                designTimeChildNames = new HashSet<string>(
                    newEs.Instances.Select(i => i.Name).Where(n => n != null)!,
                    StringComparer.OrdinalIgnoreCase);
            }
        }
        else if (name != null && element.ElementSave is ElementSave goneElement and not StandardElementSave)
        {
            // Nothing in the new project says what this visual should become. There is no identity
            // across a rename or a move to another folder, so it stays as it is and the game is told.
            string kind = KindOf(goneElement);
            context.ReportOnce("gone:" + name, new HotReloadIssue(
                HotReloadIssueKind.ShownElementGone,
                $"Hot reload: the {kind} '{name}' the game is showing is not in the project any more " +
                "(renamed, moved to another folder or deleted). It stays on screen as it was, and edits " +
                $"to it, or to what replaced it, will not reach the game until you restart it.",
                elementName: name));
        }

        foreach (GraphicalUiElement child in element.Children.ToList())
        {
            // Instances are handled by the element that owns them (above, or by the screen that
            // parented them here), so only runtime-added children are left.
            if (child.Tag is InstanceSave
                || (designTimeChildNames != null
                    && child.Name != null
                    && designTimeChildNames.Contains(child.Name)))
            {
                continue;
            }
            ApplyDiffRecursive(child, byName, systemManagers, context);
        }
    }

    /// <summary>
    /// What one reload knows while it walks the tree: the elements of the project the visuals were
    /// built from, the visuals it has rebuilt, and the variables it has already applied to each
    /// visual so a value the file did not change but a lower layer just reset can be put back.
    /// </summary>
    private sealed class ReloadContext
    {
        public Dictionary<string, ElementSave> OldByName { get; } =
            new Dictionary<string, ElementSave>(StringComparer.OrdinalIgnoreCase);

        public HashSet<GraphicalUiElement> Recreated { get; } = new HashSet<GraphicalUiElement>();

        // Visuals whose instances this walk added, removed or replaced.
        public HashSet<GraphicalUiElement> ChildrenChanged { get; } = new HashSet<GraphicalUiElement>();

        // Visuals of a component or screen, whose instances are put in a restart's order when the walk is done.
        public List<GraphicalUiElement> ToReorder { get; } = new List<GraphicalUiElement>();

        // Many visuals share an element, so its default places are worked out once per walk.
        private readonly Dictionary<ElementSave, Dictionary<string, (string Parent, int Index)>> _places =
            new Dictionary<ElementSave, Dictionary<string, (string Parent, int Index)>>();

        private readonly Dictionary<ElementSave, bool> _isMovedByLayers = new Dictionary<ElementSave, bool>();

        // Whether something besides the element's default states can move its instances: one of its category states, or
        // a container through an exposed Parent.
        public bool IsMovedByLayers(ElementSave element)
        {
            if (!_isMovedByLayers.TryGetValue(element, out bool isMoved))
            {
                isMoved = InstancePlaces.GetChainBaseFirst(element).Any(item =>
                    item.DefaultState?.Variables.Any(variable => variable.ExposedAsName != null && variable.GetRootName() == "Parent") == true
                    || item.Categories.Any(category => category.States.Any(state =>
                        state.Variables.Any(variable => variable.GetRootName() == "Parent"))));
                _isMovedByLayers[element] = isMoved;
            }
            return isMoved;
        }

        private readonly Dictionary<(ElementSave, string), bool> _exposedParents = new Dictionary<(ElementSave, string), bool>();

        // Whether the name, exposed at any depth, stands for the Parent of an instance.
        public bool IsExposedParent(ElementSave element, string name)
        {
            if (!_exposedParents.TryGetValue((element, name), out bool isParent))
            {
                isParent = ElementSaveExtensionMethods.GetPathBehindExposed(element, name).EndsWith(".Parent", StringComparison.Ordinal);
                _exposedParents[(element, name)] = isParent;
            }
            return isParent;
        }

        public Dictionary<string, (string Parent, int Index)> DefaultPlacesOf(ElementSave element)
        {
            if (!_places.TryGetValue(element, out Dictionary<string, (string Parent, int Index)>? places))
            {
                places = InstancePlaces.Get(InstancePlaces.GetChainBaseFirst(element));
                _places[element] = places;
            }
            return places;
        }

        // What this walk found, for the reload's result. The same problem is added once per walk.
        private readonly List<HotReloadIssue> _issues;

        // The project the visuals were built from, when the caller gave it.
        public GumProjectSave? OldProject { get; }

        // See the manager's _memory; a static ApplyDiff call gets a fresh one.
        public ReloadMemory Memory { get; }

        // Standard elements whose defaults were already compared in this walk.
        public HashSet<string> CheckedDefinitions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The element layers of each visual whose definition was already compared in this walk.
        private readonly Dictionary<GraphicalUiElement, HashSet<string>> _checkedLayers =
            new Dictionary<GraphicalUiElement, HashSet<string>>();
        private readonly Dictionary<ElementSave, DefinitionShape> _shapes = new Dictionary<ElementSave, DefinitionShape>();
        private readonly Dictionary<(string, string), bool> _pureRenames = new Dictionary<(string, string), bool>();

        public bool MarkLayerChecked(GraphicalUiElement visual, string elementName)
        {
            if (!_checkedLayers.TryGetValue(visual, out HashSet<string>? layers))
            {
                layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _checkedLayers[visual] = layers;
            }
            return layers.Add(elementName);
        }

        // Many visuals share an element, so its shape and each rename check are worked out once per walk.
        public DefinitionShape ShapeOf(ElementSave element)
        {
            if (!_shapes.TryGetValue(element, out DefinitionShape? shape))
            {
                shape = DefinitionShape.Of(element);
                _shapes[element] = shape;
            }
            return shape;
        }

        public bool IsPureRenameOnce(string oldBase, string newBase)
        {
            if (!_pureRenames.TryGetValue((oldBase, newBase), out bool isRename))
            {
                isRename = IsPureRename(oldBase, newBase, this);
                _pureRenames[(oldBase, newBase)] = isRename;
            }
            return isRename;
        }
        private readonly HashSet<string> _issueKeys = new HashSet<string>();

        public Dictionary<GraphicalUiElement, HashSet<string>> Applied { get; } =
            new Dictionary<GraphicalUiElement, HashSet<string>>();

        public ReloadContext(
            Dictionary<string, ElementSave> newByName,
            GumProjectSave? oldProject,
            GumProjectSave newProject,
            List<GraphicalUiElement> roots,
            List<HotReloadIssue> issues,
            ReloadMemory memory)
        {
            _issues = issues;
            Memory = memory;
            OldProject = oldProject;
            if (oldProject != null && !ReferenceEquals(oldProject, newProject))
            {
                foreach (ElementSave element in oldProject.AllElements)
                {
                    OldByName[element.Name] = element;
                }
            }

            // What the visuals still hold of the old project fills in when the caller did not give it.
            HashSet<GraphicalUiElement> visited = new HashSet<GraphicalUiElement>();
            foreach (GraphicalUiElement root in roots)
            {
                CollectOldElements(root, newByName, visited);
            }
        }

        private void CollectOldElements(
            GraphicalUiElement element,
            Dictionary<string, ElementSave> newByName,
            HashSet<GraphicalUiElement> visited)
        {
            if (!visited.Add(element))
            {
                return;
            }

            ElementSave? elementSave = element.ElementSave;
            if (elementSave != null
                && !OldByName.ContainsKey(elementSave.Name)
                && newByName.TryGetValue(elementSave.Name, out ElementSave? current)
                && !ReferenceEquals(current, elementSave))
            {
                OldByName[elementSave.Name] = elementSave;
            }

            foreach (GraphicalUiElement child in ContainedAndChildren(element))
            {
                CollectOldElements(child, newByName, visited);
            }
        }

        /// <summary>What the new category states of each element no longer set, or moved, compared with the old ones.</summary>
        public Dictionary<ElementSave, List<(VariableSave Variable, bool IsRemoved)>> CategoryStateChanges { get; } =
            new Dictionary<ElementSave, List<(VariableSave, bool)>>();

        // Many visuals share an element, so what its old state set is worked out once per walk.
        private readonly Dictionary<StateSave, (Dictionary<string, VariableSave> ByName, HashSet<string> RowTargets)> _oldValues =
            new Dictionary<StateSave, (Dictionary<string, VariableSave>, HashSet<string>)>();

        /// <summary>The variables the old state gave a value, by name, and the ones its reference rows wrote.</summary>
        public (Dictionary<string, VariableSave> ByName, HashSet<string> RowTargets) GetOldValues(StateSave oldState)
        {
            if (!_oldValues.TryGetValue(oldState, out (Dictionary<string, VariableSave> ByName, HashSet<string> RowTargets) values))
            {
                values = (new Dictionary<string, VariableSave>(StringComparer.Ordinal), GetRowTargets(oldState));
                foreach (VariableSave variable in oldState.Variables)
                {
                    if (AppliesAValue(variable))
                    {
                        values.ByName[variable.Name] = variable;
                    }
                }
                _oldValues[oldState] = values;
            }
            return values;
        }

        public void Report(HotReloadIssue issue) => _issues.Add(issue);

        // Adds the issue unless this walk already added one with the same key.
        public void ReportOnce(string key, HotReloadIssue issue)
        {
            if (_issueKeys.Add(key))
            {
                _issues.Add(issue);
            }
        }

        public void RecordApplied(GraphicalUiElement element, VariableSave variable)
        {
            try
            {
                VariableApplied?.Invoke(element, variable);
            }
            catch (Exception)
            {
                // A diagnostic subscriber must never break a reload.
            }
            if (!Applied.TryGetValue(element, out HashSet<string>? names))
            {
                names = new HashSet<string>(StringComparer.Ordinal);
                Applied[element] = names;
            }
            names.Add(variable.Name);
            names.Add(variable.GetRootName());
            if (!string.IsNullOrEmpty(variable.ExposedAsName))
            {
                names.Add(variable.ExposedAsName!);
            }
        }
    }

    /// <summary>
    /// Applies <paramref name="es"/>'s default state (and its base types') to <paramref name="element"/>
    /// the way <c>SetVariablesRecursively</c> does, except that a variable is only set when the file
    /// changed it: its value differs from the previous project's, it is new, or something earlier in
    /// this reload reset the live value (a lower layer or a rebuilt instance). Any other variable keeps
    /// what the game gave it. A layer with no previous version is applied in full. References are
    /// evaluated as ever, since a reference's source may have changed (#6980).
    /// </summary>
    private static void SetChangedVariablesRecursively(
        GraphicalUiElement element, ElementSave es, ReloadContext context)
    {
        StateSave? state = es.DefaultState;
        if (state == null)
        {
            return;
        }

        element.BeginReferenceLoad();
        try
        {
            if (!string.IsNullOrEmpty(es.BaseType))
            {
                ElementSave? baseElementSave = ObjectFinder.Self.GetBaseElement(es);
                if (baseElementSave != null)
                {
                    SetChangedVariablesRecursively(element, baseElementSave, context);
                }
            }

            StateSave? oldState = null;
            if (context.OldByName.TryGetValue(es.Name, out ElementSave? oldEs)
                && !ReferenceEquals(oldEs, es))
            {
                ReportDefinitionChanges(element, oldEs, es, context);
                oldState = oldEs.DefaultState;
                // Lower layers were applied first, so a variable this layer dropped falls back to
                // what the layers below it say.
                ResetRemovedVariables(element, oldEs, es, context);
            }

            if (oldState == null || ReferenceEquals(oldState, state))
            {
                element.ApplyState(state);
                foreach (VariableSave variable in state.Variables.Where(v => v.SetsValue && v.Value != null))
                {
                    context.RecordApplied(element, variable);
                }
            }
            else
            {
                StateSave changed = CreateChangedState(element, state, oldState, context);
                element.ApplyState(changed);
                // A variable that sets no value (a category's empty LookState) wrote nothing, so it reset nothing.
                foreach (VariableSave variable in changed.Variables.Where(v => v.IsAppliedWhenStateApplies(changed)))
                {
                    context.RecordApplied(element, variable);
                }
            }

            if (es is not StandardElementSave && context.Memory.HasBuiltShape(element, es.Name))
            {
                // Edited back or not, the check compares with what the visual was built from.
                ReportDefinitionChanges(element, null, es, context);
            }

            element.ApplyVariableReferences(state);

            if (es is not StandardElementSave)
            {
                VariableReferenceGraph graph = VariableReferenceGraph.GetFor(es);
                if (graph.HasChains || graph.HasInheritedRows)
                {
                    graph.ApplyAll(es, element);
                }
            }
        }
        finally
        {
            element.EndReferenceLoad();
        }
    }

    /// <summary>What the manager remembers between reloads about definitions the diff cannot apply.</summary>
    private sealed class ReloadMemory
    {
        // The base type, exposed variables and Forms behaviors a visual was built with, per element layer,
        // kept while they differ from the project. The diff re-points a visual at the new element, so without
        // this the next reload would see no change and stop listing a tree that is still stale. It is kept per
        // visual: a visual built after a reload (Preview's rebuild, a screen the game shows next) has no entry,
        // because it was built from the project that reload loaded.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, Dictionary<string, DefinitionShape>> _builtShapes =
            new System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, Dictionary<string, DefinitionShape>>();

        public bool HasBuiltShape(GraphicalUiElement visual, string elementName) =>
            _builtShapes.TryGetValue(visual, out Dictionary<string, DefinitionShape>? shapes) && shapes.ContainsKey(elementName);

        public DefinitionShape? GetBuiltShape(GraphicalUiElement visual, string elementName) =>
            _builtShapes.TryGetValue(visual, out Dictionary<string, DefinitionShape>? shapes)
                && shapes.TryGetValue(elementName, out DefinitionShape? shape) ? shape : null;

        public void SetBuiltShape(GraphicalUiElement visual, string elementName, DefinitionShape shape) =>
            _builtShapes.GetValue(visual, _ => new Dictionary<string, DefinitionShape>(StringComparer.OrdinalIgnoreCase))[elementName] = shape;

        public void ForgetBuiltShape(GraphicalUiElement visual, string elementName)
        {
            if (_builtShapes.TryGetValue(visual, out Dictionary<string, DefinitionShape>? shapes))
            {
                shapes.Remove(elementName);
            }
        }

        // Visuals whose Forms control still uses children the reload removed, because it needs one that is gone.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, object> _staleControls =
            new System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, object>();

        public bool IsControlStale(GraphicalUiElement visual) => _staleControls.TryGetValue(visual, out _);

        public void SetControlStale(GraphicalUiElement visual, bool isStale)
        {
            _staleControls.Remove(visual);
            if (isStale)
            {
                _staleControls.Add(visual, visual.GetType());
            }
        }

        // Elements whose file is missing in the reload being applied; the missing file is their one issue.
        public HashSet<string> MissingElements { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What a reload cannot apply to visuals that already exist: the base type, the exposed variables, and the
    /// Forms behaviors (which pick the Forms control a visual is built with).
    /// </summary>
    private sealed record DefinitionShape(string BaseType, string Exposed, string Behaviors)
    {
        public static DefinitionShape Of(ElementSave element) => new DefinitionShape(
            element.BaseType ?? "",
            string.Join(";", (element.DefaultState?.Variables ?? new List<VariableSave>())
                .Where(variable => !string.IsNullOrEmpty(variable.ExposedAsName))
                .Select(variable => variable.Name + "=" + variable.ExposedAsName)
                .OrderBy(entry => entry, StringComparer.Ordinal)),
            string.Join(";", element.Behaviors
                .Select(behavior => behavior.BehaviorName)
                .Where(name => name != null && StandardFormsBehaviorNames.All.Contains(name))
                .OrderBy(name => name, StringComparer.Ordinal)));
    }

    // Visuals are built with the element's base type, exposed variables and Forms behaviors, and the
    // diff does not rebuild them. The element is listed for as long as its definition differs from the one the
    // visuals were built with, and dropped from the list when an edit puts it back. Any change of the
    // base type counts, whatever the two bases contain: deciding that two bases are equivalent has
    // missed real differences, and a needless report costs one reload on a rare edit.
    private static void ReportDefinitionChanges(
        GraphicalUiElement visual, ElementSave? previous, ElementSave current, ReloadContext context)
    {
        if (!context.MarkLayerChecked(visual, current.Name))
        {
            return;
        }

        DefinitionShape now = context.ShapeOf(current);
        DefinitionShape? kept = context.Memory.GetBuiltShape(visual, current.Name);
        bool wasListed = kept != null;
        DefinitionShape builtFrom = kept ?? (previous != null ? context.ShapeOf(previous) : now);

        // A base that is missing now but that the visuals were built with (the old project had it).
        bool baseGone = now.BaseType.Length > 0
            && ObjectFinder.Self.GetElementSave(now.BaseType) == null
            && (wasListed || context.OldByName.ContainsKey(now.BaseType));
        bool baseChanged = builtFrom.BaseType != now.BaseType
            && !context.IsPureRenameOnce(builtFrom.BaseType, now.BaseType);
        bool exposedChanged = builtFrom.Exposed != now.Exposed;
        bool behaviorsChanged = builtFrom.Behaviors != now.Behaviors;
        if (!baseGone && !baseChanged && !exposedChanged && !behaviorsChanged)
        {
            context.Memory.ForgetBuiltShape(visual, current.Name);
            return;
        }

        context.Memory.SetBuiltShape(visual, current.Name, builtFrom);
        if (context.Memory.MissingElements.Contains(current.Name))
        {
            // Emptied because its file is missing; the missing file is the one issue.
            return;
        }

        if (baseGone)
        {
            context.ReportOnce("basegone:" + current.Name, new HotReloadIssue(
                HotReloadIssueKind.BaseElementMissing,
                $"Hot reload: '{current.Name}' derives from '{now.BaseType}', which is not in the project. " +
                "What it inherited from it stays as it was until you restart.",
                current.Name));
        }
        else if (baseChanged)
        {
            context.ReportOnce("base:" + current.Name, new HotReloadIssue(
                HotReloadIssueKind.ComponentBaseTypeChanged,
                $"Hot reload: '{current.Name}' changed its base type; visuals already on screen keep the " +
                "visual type and its default values, the Forms control and the exposed variables they were built with " +
                "until you restart.",
                current.Name));
        }
        if (exposedChanged)
        {
            context.ReportOnce("exposed:" + current.Name, new HotReloadIssue(
                HotReloadIssueKind.ExposedVariableChanged,
                $"Hot reload: '{current.Name}' changed which variables it exposes; instances already on screen " +
                "keep the exposure they were built with until you restart.",
                current.Name));
        }
        if (behaviorsChanged)
        {
            context.ReportOnce("behaviors:" + current.Name, new HotReloadIssue(
                HotReloadIssueKind.BehaviorsChanged,
                $"Hot reload: '{current.Name}' changed its behaviors; visuals already on screen keep the behaviors " +
                "they were built with until you restart.",
                current.Name));
        }
    }

    // A base change from A to B is a pure rename, and the tree already equals a restart, when A is gone
    // from the new project, B is new, and the old A and the new B serialize to the same text once
    // each one's name is replaced by a placeholder. The serializer is the project's own, so no field
    // can be forgotten. Anything else, including a missing old project, is a change.
    private static bool IsPureRename(string oldBase, string newBase, ReloadContext context)
    {
        GumProjectSave? oldProject = context.OldProject;
        if (oldBase.Length == 0 || newBase.Length == 0 || oldProject == null
            || ReferenceEquals(oldProject, ObjectFinder.Self.GumProjectSave))
        {
            return false;
        }

        ElementSave? oldDefinition = oldProject.AllElements.FirstOrDefault(
            element => string.Equals(element.Name, oldBase, StringComparison.OrdinalIgnoreCase));
        ElementSave? newDefinition = ObjectFinder.Self.GetElementSave(newBase);
        if (oldDefinition == null || newDefinition == null
            || ObjectFinder.Self.GetElementSave(oldBase) != null
            || oldProject.AllElements.Any(element => string.Equals(element.Name, newBase, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        try
        {
            return NormalizedDefinition(oldDefinition, oldBase) == NormalizedDefinition(newDefinition, newBase);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    // The element as the project serializes it, with its name, and every reference to it, replaced.
    private static string NormalizedDefinition(ElementSave element, string name)
    {
        string text = Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.SerializeElement(element);
        string encodedName = System.Text.Json.JsonEncodedText.Encode(name).ToString();
        return System.Text.RegularExpressions.Regex.Replace(
            text,
            "(?<![A-Za-z0-9_])" + System.Text.RegularExpressions.Regex.Escape(encodedName) + "(?![A-Za-z0-9_])",
            "\u0001",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    // A visual keeps the standard element it was built from, so comparing it with the new project's
    // version of that element finds a default the file changed since.
    private static void ReportStandardChange(
        StandardElementSave builtFrom, Dictionary<string, ElementSave> byName, ReloadContext context)
    {
        if (!byName.TryGetValue(builtFrom.Name, out ElementSave? current)
            || ReferenceEquals(current, builtFrom)
            || !context.CheckedDefinitions.Add("standard:" + builtFrom.Name))
        {
            return;
        }

        Dictionary<string, object?> Defaults(ElementSave element) =>
            (element.DefaultState?.Variables ?? new List<VariableSave>())
                .Where(AppliesAValue)
                .ToDictionary(variable => variable.Name, variable => variable.Value, StringComparer.Ordinal);

        Dictionary<string, object?> before = Defaults(builtFrom);
        Dictionary<string, object?> after = Defaults(current);
        bool same = before.Count == after.Count
            && before.All(entry => after.TryGetValue(entry.Key, out object? value) && ValuesMatch(entry.Value, value));
        if (!same)
        {
            context.ReportOnce("standard:" + builtFrom.Name, new HotReloadIssue(
                HotReloadIssueKind.StandardElementChanged,
                $"Hot reload: the default of the standard element '{builtFrom.Name}' changed; instances already " +
                "on screen keep their old values until you restart.",
                builtFrom.Name));
        }
    }

    private static StateSave CreateChangedState(
        GraphicalUiElement element, StateSave state, StateSave oldState, ReloadContext context)
    {
        // The live value of a variable an old row wrote came from that row, not from the file, so the
        // file's value (what a restart shows) is applied again whatever the old file held.
        (Dictionary<string, VariableSave> oldByName, HashSet<string> oldRowTargets) = context.GetOldValues(oldState);

        StateSave changed = new StateSave { Name = state.Name, ParentContainer = state.ParentContainer };
        foreach (VariableSave variable in state.Variables)
        {
            if (!variable.SetsValue)
            {
                continue;
            }

            // A reparent is cheap and keeps the tree right after instances were rebuilt or moved.
            bool isChanged = !oldByName.TryGetValue(variable.Name, out VariableSave? oldVariable)
                || !ValuesMatch(oldVariable.Value, variable.Value);
            if (isChanged && variable.Value is string)
            {
                TryMoveToParentBelow(element, variable, state.GetValueRecursive(variable.Name, ignoreOwnValue: true), context);
            }
            bool applies = isChanged
                || variable.GetRootName() == "Parent"
                || (variable.Value is string && element.ElementSave is { } owner && context.IsExposedParent(owner, variable.Name))
                || oldRowTargets.Contains(variable.Name);

            if (!applies)
            {
                applies = WasResetThisReload(element, variable.Name, context);
            }

            if (applies)
            {
                changed.Variables.Add(variable);
            }
        }

        // Lists (variable references) are applied as ever.
        changed.VariableLists.AddRange(state.VariableLists);
        return changed;
    }

    /// <summary>
    /// Whether a state variable the visual is in must be applied again after the diff: the state's value
    /// changed (or there is no previous version to compare), or this reload set the variable or applied the
    /// state's assignment (<c>LookState</c>), on the visual or through a container's path to it, or rebuilt
    /// something on that path. Otherwise the live value, the state's or one set in code, is what the
    /// visual should keep (#6980, #9308).
    /// </summary>
    private static bool StateVariableNeedsReapply(GraphicalUiElement visual, string categoryName, StateSave state, VariableSave variable, ReloadContext context)
    {
        StateSave? oldState = FindOldState(state, context);
        if (oldState == null || ReferenceEquals(oldState, state))
        {
            return true;
        }

        VariableSave? oldVariable = oldState.Variables.Find(candidate => candidate.Name == variable.Name);
        if (oldVariable == null || oldVariable.SetsValue != variable.SetsValue || !ValuesMatch(oldVariable.Value, variable.Value))
        {
            return true;
        }

        GraphicalUiElement current = visual;
        string name = variable.Name;
        string assignment = categoryName + "State";
        while (true)
        {
            if (context.Recreated.Contains(current) || WasResetThisReload(current, name, context)
                || AppliedAssignment(current, assignment, state.Name, context))
            {
                return true;
            }
            if (current.Tag is not InstanceSave instance || current.ElementGueContainingThis is not { } container)
            {
                return false;
            }
            name = instance.Name + "." + name;
            assignment = instance.Name + "." + assignment;
            current = container;
        }
    }

    // Whether this reload applied the element's own assignment of the state (an empty LookState applies nothing).
    private static bool AppliedAssignment(GraphicalUiElement element, string assignment, string stateName, ReloadContext context) =>
        context.Applied.TryGetValue(element, out HashSet<string>? applied) && applied.Contains(assignment)
        && element.ElementSave?.DefaultState?.GetValueRecursive(assignment) as string == stateName;

    // The same-named state of the same-named category in the previous project's version of the element
    // that owns the state, or null when there is none to compare against.
    private static StateSave? FindOldState(StateSave state, ReloadContext context)
    {
        if (state.ParentContainer is not { } owner || !context.OldByName.TryGetValue(owner.Name, out ElementSave? oldOwner))
        {
            return null;
        }
        foreach (StateSaveCategory newCategory in owner.Categories)
        {
            if (!newCategory.States.Contains(state))
            {
                continue;
            }
            StateSaveCategory? oldCategory = oldOwner.Categories.Find(candidate => candidate.Name == newCategory.Name);
            return oldCategory?.States.FindByName(state.Name);
        }
        return null;
    }

    /// <summary>
    /// Whether something earlier in this reload set <paramref name="name"/> (a path such as
    /// <c>Button1.Background.Width</c>) under <paramref name="element"/>: a lower layer, a reset in an
    /// instance's own element at any depth, or a rebuilt instance on the path. A fresh build applies
    /// this element's value after all of those, so the reload has to apply it again.
    /// </summary>
    private static bool WasResetThisReload(GraphicalUiElement element, string name, ReloadContext context)
    {
        GraphicalUiElement current = element;
        string remaining = name;
        while (true)
        {
            if (context.Applied.TryGetValue(current, out HashSet<string>? applied) && applied.Contains(remaining))
            {
                return true;
            }

            int dot = remaining.IndexOf('.');
            if (dot < 0)
            {
                return false;
            }

            GraphicalUiElement? next = current.GetGraphicalUiElementByName(remaining.Substring(0, dot));
            if (next == null)
            {
                return false;
            }
            if (context.Recreated.Contains(next))
            {
                return true;
            }
            current = next;
            remaining = remaining.Substring(dot + 1);
        }
    }

    internal static bool ValuesMatch(object? oldValue, object? newValue) => !ProjectValueRule.DidChange(oldValue, newValue);

    /// <summary>
    /// Puts back the default of every variable the previous default state set and the new one no
    /// longer does. A reload only applies the variables the new file has, so without this a
    /// variable the file dropped (an instance detached from its parent, a width set back to its
    /// default) keeps its old value on the live visual. It compares the two save objects rather
    /// than the visuals, so a value assigned in code, which is in neither, is never touched.
    /// Runs before the new state is applied, so the new file's values win.
    /// </summary>
    private static void ResetRemovedVariables(
        GraphicalUiElement element, ElementSave oldEs, ElementSave newEs, ReloadContext context)
    {
        StateSave? oldState = oldEs.DefaultState;
        StateSave? newState = newEs.DefaultState;

        // The same state object means the project was edited in place, so the old values are gone.
        if (oldState == null || newState == null || ReferenceEquals(oldState, newState))
        {
            return;
        }

        // Only a variable that applies a value counts. The tool saves a detached instance's Parent
        // as a variable that is still marked as set but has no value, and applying a state skips
        // a variable with no value, so it changes nothing on the visual.
        HashSet<string> stillSet = new HashSet<string>(
            newState.Variables.Where(AppliesAValue).Select(v => v.Name),
            StringComparer.Ordinal);

        foreach (VariableSave variable in oldState.Variables)
        {
            if (!AppliesAValue(variable) || stillSet.Contains(variable.Name))
            {
                continue;
            }

            if (StaysWhenDropped(variable, oldEs))
            {
                continue;
            }

            ResetToDefault(element, newState, variable, context);
        }

        // A variable an old row wrote and the old file never stored has no old value to compare, and
        // the live value is the row's.
        foreach (string target in context.GetOldValues(oldState).RowTargets)
        {
            if (stillSet.Contains(target) || oldState.Variables.Any(v => AppliesAValue(v) && v.Name == target))
            {
                continue;
            }

            VariableSave variable = new VariableSave { Name = target };
            if (variable.GetRootName() != "Parent" && !StaysWhenDropped(variable, oldEs))
            {
                ResetToDefault(element, newState, variable, context);
            }
        }
    }

    /// <summary>
    /// Puts back the default-state value of every variable that any category state of the visual set
    /// before the reload and no longer sets, including when the state itself is gone. States do not
    /// undo each other, so a value set by a state the visual has left (Enabled, before moving to
    /// Pressed) can still be on it. Re-applying the current states afterwards sets what they still
    /// have, so without this the removed value stays on the live visual until a restart (an undo in
    /// the tool, a variable reset to default).
    /// </summary>
    private static void ResetVariablesRemovedFromCategoryStates(
        GraphicalUiElement element, ElementSave newEs, ReloadContext context)
    {
        StateSave? newDefault = newEs.DefaultState;
        if (newDefault == null)
        {
            return;
        }

        if (!context.CategoryStateChanges.TryGetValue(newEs, out List<(VariableSave Variable, bool IsRemoved)>? changes))
        {
            changes = FindCategoryStateChanges(newEs, context);
            context.CategoryStateChanges[newEs] = changes;
        }

        foreach ((VariableSave variable, bool isRemoved) in changes)
        {
            if (isRemoved)
            {
                ResetToDefault(element, newDefault, variable, context);
            }
            else
            {
                // A new Parent moves the instance from its default place, which decides its order.
                TryMoveToParentBelow(element, variable, newDefault.GetValueRecursive(variable.Name), context);
            }
        }
    }

    // The variables the category states of the element's previous version set and the new ones do not, and the text ones
    // (a Parent) they set to another value.
    private static List<(VariableSave Variable, bool IsRemoved)> FindCategoryStateChanges(ElementSave newEs, ReloadContext context)
    {
        List<(VariableSave, bool)> changes = new List<(VariableSave, bool)>();

        ElementSave? ResolveOld(string name) =>
            context.OldByName.TryGetValue(name, out ElementSave? old) ? old : ObjectFinder.Self.GetElementSave(name);

        ElementSave oldEs = ResolveOld(newEs.Name) ?? newEs;

        HashSet<string> visitedElements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenCategories = new HashSet<string>(StringComparer.Ordinal);
        ElementSave? current = oldEs;
        while (current != null && visitedElements.Add(current.Name))
        {
            foreach (StateSaveCategory category in current.Categories)
            {
                // The nearest element that has a category owns it, as a visual's categories are gathered.
                if (!seenCategories.Add(category.Name))
                {
                    continue;
                }

                foreach (StateSave oldState in category.States)
                {
                    StateSave? newState = FindCategoryState(newEs, category.Name, oldState.Name, ObjectFinder.Self.GetElementSave);
                    if (ReferenceEquals(oldState, newState))
                    {
                        continue;
                    }

                    HashSet<string> stillSet = new HashSet<string>(
                        (newState?.Variables ?? new List<VariableSave>()).Where(AppliesAValue).Select(v => v.Name),
                        StringComparer.Ordinal);

                    foreach (VariableSave variable in oldState.Variables)
                    {
                        if (!AppliesAValue(variable) || StaysWhenDropped(variable, oldEs))
                        {
                            continue;
                        }
                        if (stillSet.Contains(variable.Name))
                        {
                            if (variable.Value is string && !ValuesMatch(variable.Value, newState!.GetValue(variable.Name)))
                            {
                                changes.Add((variable, false));
                            }
                            continue;
                        }
                        changes.Add((variable, true));
                    }
                }
            }
            current = string.IsNullOrEmpty(current.BaseType) ? null : ResolveOld(current.BaseType!);
        }
        return changes;
    }

    // The state named stateName in the category named categoryName, on the element or the nearest base
    // type that has the category, as a visual's categories are gathered.
    private static StateSave? FindCategoryState(
        ElementSave element, string categoryName, string stateName, Func<string, ElementSave?> resolve)
    {
        HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ElementSave? current = element;
        while (current != null && visited.Add(current.Name))
        {
            StateSaveCategory? category = current.Categories.FirstOrDefault(c => c.Name == categoryName);
            if (category != null)
            {
                return category.States.FirstOrDefault(s => s.Name == stateName);
            }
            current = string.IsNullOrEmpty(current.BaseType) ? null : resolve(current.BaseType!);
        }
        return null;
    }

    // Whether a dropped variable is a state assignment. Resetting it would only pick the state a lower layer picks; what the
    // dropped state set is put back at the end of the reload, with every other value a build would leave different (#9609).
    private static bool StaysWhenDropped(VariableSave variable, ElementSave owner) => variable.IsState(owner);

    private static void ResetToDefault(
        GraphicalUiElement element, StateSave newState, VariableSave variable, ReloadContext context)
    {
        object? defaultValue = newState.GetValueRecursive(variable.Name);
        if (TryMoveToParentBelow(element, variable, defaultValue, context))
        {
            return;
        }

        if (defaultValue != null)
        {
            element.SetProperty(variable.Name, defaultValue);

            // Layers above this one may still set the variable; they apply it again.
            GraphicalUiElement? owner = string.IsNullOrEmpty(variable.SourceObject)
                ? element
                : element.GetGraphicalUiElementByName(variable.SourceObject);
            if (owner != null)
            {
                context.RecordApplied(owner, variable);
            }
        }
    }

    /// <summary>
    /// When <paramref name="variable"/> is the Parent of an instance, set directly or through an exposed name, puts that
    /// instance where a restart has it before the variable applies: on the parent its own component gives it, then on
    /// <paramref name="parentBelow"/>, what the layers below the variable's give it. False for every other variable.
    /// </summary>
    private static bool TryMoveToParentBelow(
        GraphicalUiElement element, VariableSave variable, object? parentBelow, ReloadContext context)
    {
        const string parentSuffix = ".Parent";
        string path = element.ElementSave is { } owner
            ? ElementSaveExtensionMethods.GetPathBehindExposed(owner, variable.Name)
            : variable.Name;
        if (!path.EndsWith(parentSuffix, StringComparison.Ordinal))
        {
            return false;
        }

        GraphicalUiElement? instance = element.GetGraphicalUiElementByName(path.Substring(0, path.Length - parentSuffix.Length));
        if (instance?.ElementGueContainingThis is not { } holder)
        {
            return true;
        }

        instance.SetProperty("Parent", "");
        if (holder != element && holder.ElementSave?.DefaultState?.GetValueRecursive(instance.Name + parentSuffix) is { } ownParent)
        {
            instance.SetProperty("Parent", ownParent);
        }
        if (parentBelow != null)
        {
            element.SetProperty(variable.Name, parentBelow);
        }
        // Layers above this one may still set the variable; they apply it again.
        context.RecordApplied(element, variable);
        return true;
    }

    /// <summary>
    /// The variables the rows of <paramref name="state"/> wrote when it was applied: every row outside a
    /// loop, since a row in a loop is never evaluated and leaves the stored value (#6871).
    /// </summary>
    internal static HashSet<string> GetRowTargets(StateSave state)
    {
        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
        ElementSave? owner = state.ParentContainer;
        if (owner == null || !state.VariableLists.Any(list => list.GetRootName() == "VariableReferences"))
        {
            return targets;
        }

        foreach (ReferenceRow row in VariableReferenceGraph.GetForState(owner, state).LoadOrderRows)
        {
            targets.Add(row.WrittenName);
        }
        return targets;
    }

    // Whether applying a state would set this variable.
    private static bool AppliesAValue(VariableSave variable) => variable.SetsValue && variable.Value != null;

    /// <summary>
    /// Brings <paramref name="parent"/>'s design-time children (those tagged with an
    /// <see cref="InstanceSave"/>) into structural alignment with <paramref name="newEs"/>'s
    /// <c>Instances</c> list: removes missing instances, creates added ones, replaces visuals
    /// whose <c>BaseType</c> changed, and reorders the design-time slice to match the new
    /// order. Runtime-added children (no <c>InstanceSave</c> tag) are left in place.
    /// Reordering happens later, in <see cref="ReorderDesignTimeChildren"/>.
    /// </summary>
    private static void DiffDesignTimeChildren(
        GraphicalUiElement parent,
        ElementSave newEs,
        ISystemManagers systemManagers,
        ReloadContext context)
    {
        // Two lookup tables: one for design-time children (Tag is InstanceSave) so we can do
        // typed operations like retype/remove, and one keyed by Name across ALL children so
        // we don't duplicate a runtime-claimed child (e.g. one whose Tag was nulled by user
        // code — the documented limitation in issue #2848). ContainedElements is included
        // because an instance with a Parent variable (e.g. a ListBoxItem inside a ComboBox)
        // belongs to this element without being one of its direct Children.
        Dictionary<string, GraphicalUiElement> designTimeByName =
            new Dictionary<string, GraphicalUiElement>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, GraphicalUiElement> anyByName =
            new Dictionary<string, GraphicalUiElement>(StringComparer.OrdinalIgnoreCase);
        foreach (GraphicalUiElement child in ContainedAndChildren(parent))
        {
            // Only this element's own instances: a child that the screen parented under a
            // component instance carries the screen's InstanceSave, not the component's.
            if (child.Tag is InstanceSave existingInstance
                && existingInstance.Name != null
                && string.Equals(existingInstance.ParentContainer?.Name, newEs.Name, StringComparison.OrdinalIgnoreCase))
            {
                designTimeByName[existingInstance.Name] = child;
            }
            if (child.Name != null && !anyByName.ContainsKey(child.Name))
            {
                anyByName[child.Name] = child;
            }
        }

        List<InstanceSave> newInstances = newEs.Instances ?? new List<InstanceSave>();
        HashSet<string> newNames = new HashSet<string>(
            newInstances.Where(i => i.Name != null).Select(i => i.Name!),
            StringComparer.OrdinalIgnoreCase);

        void Forget(string name)
        {
            context.ChildrenChanged.Add(parent);
            designTimeByName.Remove(name);
            anyByName.Remove(name);
        }

        GraphicalUiElement? CreateAndTrack(InstanceSave instance)
        {
            GraphicalUiElement? created = CreateAndAttach(parent, instance, systemManagers);
            if (created != null)
            {
                context.ChildrenChanged.Add(parent);
                context.Recreated.Add(created);
                designTimeByName[instance.Name!] = created;
                anyByName[instance.Name!] = created;
            }
            return created;
        }

        foreach (KeyValuePair<string, GraphicalUiElement> kvp in designTimeByName.ToList())
        {
            if (!newNames.Contains(kvp.Key))
            {
                DetachAndRemove(kvp.Value);
                Forget(kvp.Key);
            }
        }

        foreach (InstanceSave newInstance in newInstances)
        {
            if (newInstance.Name == null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(newInstance.BaseType)
                && ObjectFinder.Self.GetElementSave(newInstance) == null)
            {
                // The file keeps an instance of a component that was deleted, and a restart cannot
                // build it. Without this the visual matches itself by its old element's name and stays.
                if (designTimeByName.TryGetValue(newInstance.Name, out GraphicalUiElement? orphan))
                {
                    DetachAndRemove(orphan);
                    Forget(newInstance.Name);
                    context.Report(new HotReloadIssue(
                        HotReloadIssueKind.InstanceRemoved,
                        $"Hot reload: '{newInstance.Name}' in '{newEs.Name}' is a '{newInstance.BaseType}', " +
                        "which is not in the project any more. It was removed from the running UI, as a restart would.",
                        newEs.Name,
                        newInstance.Name));
                }
                continue;
            }

            if (designTimeByName.TryGetValue(newInstance.Name, out GraphicalUiElement? existingChild))
            {
                // The existing visual's ElementSave reflects what it was actually built from;
                // comparing the new BaseType against that catches retypes regardless of whether
                // the caller passed a fresh project or mutated the existing one in place.
                string? existingBaseTypeName = existingChild.ElementSave?.Name;
                if (!string.Equals(existingBaseTypeName, newInstance.BaseType, StringComparison.Ordinal))
                {
                    DetachAndRemove(existingChild);
                    Forget(newInstance.Name);
                    if (CreateAndTrack(newInstance) != null)
                    {
                        ReportRebuilt(context, newEs, newInstance, existingBaseTypeName);
                    }
                }
                else
                {
                    existingChild.Tag = newInstance;
                    if (existingChild.Name != newInstance.Name)
                    {
                        // Matched ignoring case; everything that finds the child by name is case sensitive.
                        existingChild.Name = newInstance.Name;
                        context.ChildrenChanged.Add(parent);
                    }
                }
            }
            else if (anyByName.ContainsKey(newInstance.Name))
            {
                // A non-design-time child already owns this name. User code is in control of
                // that visual (or its Tag was nulled). Don't create a duplicate — the parent's
                // qualified-name variable application will still hit it by Name during the
                // subsequent SetVariablesRecursively call.
                continue;
            }
            else
            {
                CreateAndTrack(newInstance);
            }
        }
    }

    // A component rename or a retype rebuilds the instance's visual. The tree is right, but code
    // references and Forms handlers on the old visual are stale, so the game is told once per pair
    // of components however many instances changed.
    private static void ReportRebuilt(
        ReloadContext context, ElementSave owner, InstanceSave instance, string? oldBaseType)
    {
        string was = string.IsNullOrEmpty(oldBaseType) ? "" : $" (was '{oldBaseType}')";
        context.ReportOnce(
            $"rebuilt:{oldBaseType}->{instance.BaseType}",
            new HotReloadIssue(
                HotReloadIssueKind.InstanceRebuilt,
                $"Hot reload: '{instance.Name}' in '{owner.Name}' is now a '{instance.BaseType}'{was}. " +
                "Its visual was rebuilt, so code references and Forms handlers on it are stale.",
                owner.Name,
                instance.Name));
    }

    // An instance with a Parent variable is in ContainedElements without being a direct child.
    private static List<GraphicalUiElement> ContainedAndChildren(GraphicalUiElement element) =>
        element.ContainedElements.Concat(element.Children).Distinct().ToList();

    private static void DetachAndRemove(GraphicalUiElement child)
    {
        child.Parent = null;
        child.ElementGueContainingThis = null;
        child.RemoveFromManagers();
    }

    private static GraphicalUiElement? CreateAndAttach(
        GraphicalUiElement parent,
        InstanceSave newInstance,
        ISystemManagers systemManagers)
    {
        GraphicalUiElement? newChild = newInstance.ToGraphicalUiElement(systemManagers);
        if (newChild == null)
        {
            return null;
        }

        newChild.Parent = parent;
        newChild.ElementGueContainingThis = parent;
        return newChild;
    }

    /// <summary>
    /// Reorders the design-time instances of <paramref name="element"/> so that, within each
    /// container they sit in, they appear in the order a restart gives them (<see cref="InstancePlaces"/>): from the
    /// element's default states, or from every layer when a state or a container moved one. One that code moved
    /// comes after the others. A container is the element itself or, for an instance with a Parent variable, another instance at any depth. Only the slots held by this
    /// element's instances are reshuffled: runtime-added children and instances that belong
    /// to a nested component keep their slots.
    /// </summary>
    private static void ReorderDesignTimeChildren(
        GraphicalUiElement element,
        ElementSave newElement,
        ReloadContext context)
    {
        // Reading every layer costs more, so only an element that needs it does.
        Dictionary<string, (string Parent, int Index)> places = context.IsMovedByLayers(newElement)
            ? InstancePlaces.GetAfter(InstancePlaces.GetChainBaseFirst(newElement), element.GetInstanceParentsInBuildOrder())
            : context.DefaultPlacesOf(newElement);
        List<InstanceSave> newInstances = newElement.Instances;
        Dictionary<InstanceSave, int> orderByInstance = new Dictionary<InstanceSave, int>();
        for (int i = 0; i < newInstances.Count; i++)
        {
            orderByInstance[newInstances[i]] = i;
        }

        HashSet<GraphicalUiElement> containers = new HashSet<GraphicalUiElement>();
        foreach (GraphicalUiElement child in ContainedAndChildren(element))
        {
            if (child.Tag is InstanceSave instance
                && orderByInstance.TryGetValue(instance, out int listIndex)
                && child.Parent is GraphicalUiElement container)
            {
                containers.Add(container);
                bool isInItsPlace = places.TryGetValue(instance.Name, out (string Parent, int Index) place)
                    && container == (place.Parent == "" ? element : element.GetGraphicalUiElementByName(place.Parent));
                orderByInstance[instance] = isInItsPlace ? place.Index : MovedLater + listIndex;
            }
        }

        foreach (GraphicalUiElement container in containers)
        {
            if ((container.ElementGueContainingThis as InteractiveGue)?.FormsControlAsObject is ItemsControl items && items.InnerPanel == container)
            {
                PlaceCreatedRows(container.Children, orderByInstance, container.ElementGueContainingThis == element, context);
            }
            ReorderWithinContainer(container.Children, orderByInstance);
        }
    }

    // Added to the order of an instance moved out of its place, so it sorts after every one that is in it.
    private const int MovedLater = 1 << 20;

    // A new row goes next to the row before or after it in the project, so rows of items added in code stay after or
    // before the authored ones as they were. With no other row of its element, one of the control's own comes first and one
    // of a screen follows the last authored child, before what code added, as in a restart.
    private static void PlaceCreatedRows(
        ObservableCollection<GraphicalUiElement> children,
        Dictionary<InstanceSave, int> orderByInstance,
        bool isControlsOwn,
        ReloadContext context)
    {
        List<GraphicalUiElement> authored = children
            .Where(child => child.Tag is InstanceSave instance && orderByInstance.ContainsKey(instance))
            .OrderBy(child => orderByInstance[(InstanceSave)child.Tag!])
            .ToList();
        for (int i = 0; i < authored.Count; i++)
        {
            GraphicalUiElement created = authored[i];
            if (!context.Recreated.Contains(created))
            {
                continue;
            }

            int from = children.IndexOf(created);
            GraphicalUiElement? next = i > 0 ? null : authored.Skip(1).FirstOrDefault(row => !context.Recreated.Contains(row));
            int to;
            if (i > 0)
            {
                int previous = children.IndexOf(authored[i - 1]);
                to = previous < from ? previous + 1 : previous;
            }
            else if (next != null)
            {
                int following = children.IndexOf(next);
                to = following < from ? following : following - 1;
            }
            else
            {
                int lastAuthored = isControlsOwn
                    ? -1
                    : children.ToList().FindLastIndex(child => child.Tag is InstanceSave && !authored.Contains(child));
                to = lastAuthored < from ? lastAuthored + 1 : lastAuthored;
            }
            if (to != from)
            {
                children.Move(from, to);
            }
        }
    }

    private static void ReorderWithinContainer(
        ObservableCollection<GraphicalUiElement> children,
        Dictionary<InstanceSave, int> orderByInstance)
    {
        List<int> slots = new List<int>();
        List<GraphicalUiElement> desired = new List<GraphicalUiElement>();
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Tag is InstanceSave instance && orderByInstance.ContainsKey(instance))
            {
                slots.Add(i);
                desired.Add(children[i]);
            }
        }

        desired.Sort((a, b) =>
            orderByInstance[(InstanceSave)a.Tag!].CompareTo(orderByInstance[(InstanceSave)b.Tag!]));

        List<GraphicalUiElement> final = children.ToList();
        for (int i = 0; i < slots.Count; i++)
        {
            final[slots[i]] = desired[i];
        }

        // Fill the prefix left to right; every Move pulls the wanted child back from a later index.
        for (int i = 0; i < final.Count; i++)
        {
            if (children[i] != final[i])
            {
                children.Move(children.IndexOf(final[i]), i);
            }
        }
    }
}
#endif // !IOS && !ANDROID
