using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
#if !FRB
using Gum.StateAnimation.SaveClasses;
#endif
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;

namespace Gum.Bundle;

/// <summary>
/// Walks a <see cref="GumProjectSave"/> and produces the set of files that need to be packaged
/// to make the project loadable from a `.gumpkg` bundle. The single source of truth for
/// "what does this project depend on" — `gumcli pack` consumes the walker's output.
/// </summary>
/// <remarks>
/// Font-cache enumeration relies on <see cref="FontReferenceCollector"/>, which uses
/// <see cref="Gum.Managers.ObjectFinder"/> to resolve component-instance BaseTypes when
/// climbing inherited variables. Callers must therefore set
/// <c>ObjectFinder.Self.GumProjectSave</c> before invoking <see cref="Walk(GumProjectSave, string, GumBundleInclusion)"/>
/// when <see cref="GumBundleInclusion.FontCache"/> is requested. The non-font walks remain
/// free of singleton state.
/// </remarks>
public class GumProjectDependencyWalker
{
    /// <summary>
    /// Maps a Text value to its translation in every language, so BBCode that lives only in a
    /// translation has its fonts enumerated too (see <see cref="FontReferenceCollector.TranslationsOf"/>).
    /// Null scans the raw values only.
    /// </summary>
    public Func<string, IEnumerable<string>>? FontTranslationsOf { get; set; }

    /// <summary>
    /// Fonts already collected for elements of this project by other walks, reused instead of collecting
    /// them again; see <see cref="FontReferenceCache"/> for when sharing one is valid. Null collects every walk.
    /// </summary>
    public FontReferenceCache? FontReferences { get; set; }

    /// <summary>
    /// Enumerates the files the given project depends on, partitioned by category.
    /// Missing files are reported via <see cref="WalkResult.MissingFiles"/> rather than thrown.
    /// </summary>
    /// <param name="project">The loaded project to walk. Element/screen/component lists must be populated.</param>
    /// <param name="projectRootDirectory">Directory that contains the `.gumx` and the `Screens/`, `Components/`, etc. subfolders.</param>
    /// <param name="inclusion">Which categories of files to enumerate.</param>
    public WalkResult Walk(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion)
    {
        return Walk(project, projectRootDirectory, inclusion, scopeElement: null);
    }

    /// <summary>
    /// Same as <see cref="Walk(GumProjectSave, string, GumBundleInclusion)"/> but leaves out every Screen
    /// and Component not named in <paramref name="keptElementNames"/>, with the files only they reference
    /// (textures, fonts, animations). Standards and behaviors are always kept. A null set keeps everything.
    /// </summary>
    public WalkResult Walk(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion, ISet<string>? keptElementNames)
    {
        return Walk(project, projectRootDirectory, inclusion, scopeElement: null, keptElementNames);
    }

    /// <summary>
    /// Same as <see cref="Walk(GumProjectSave, string, GumBundleInclusion)"/> but, when
    /// <paramref name="scopeElement"/> is non-null, restricts the walk to that single element.
    /// In scoped mode the project-wide core files (every screen/component/standard/behavior)
    /// are NOT added — only the .gucx/.gutx files corresponding to the scope element's child
    /// instances and its own file/font references are emitted.
    /// </summary>
    public WalkResult Walk(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion, ElementSave? scopeElement)
    {
        return Walk(project, projectRootDirectory, inclusion, scopeElement, keptElementNames: null);
    }

    /// <summary>
    /// When false, a project-wide walk that does not include the font cache skips resolving every text instance's
    /// effective font to find the font files (a <c>.ttf</c> named through <c>Font</c> or reached through a
    /// base type), which is nearly all of its cost on a project with hundreds of instances. Files a state names
    /// directly (including <c>CustomFontFile</c> with <c>UseCustomFont</c>) are still reported. Default true.
    /// </summary>
    public bool ResolveFontFiles { get; init; } = true;

    /// <summary>
    /// Project-relative <c>.fnt</c> paths under <c>FontCache/</c> that no element uses (for example sizes baked
    /// for font oversampling), added with their pages when a project-wide walk includes the font cache.
    /// A file that is not on disk is skipped, so the caller checks for it first.
    /// </summary>
    public IReadOnlyCollection<string> ExtraFontCacheFiles { get; init; } = Array.Empty<string>();

    private WalkResult Walk(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion,
        ElementSave? scopeElement, ISet<string>? keptElementNames) =>
        Prepare(project, projectRootDirectory, inclusion, scopeElement, keptElementNames).Run();

    /// <summary>
    /// Reads from <paramref name="project"/> everything the walk needs and returns the rest of it, which
    /// checks the disk using only strings: <see cref="PreparedWalk.Run"/> may run on another thread while
    /// the project keeps changing, and gives the result <see cref="Walk(GumProjectSave, string, GumBundleInclusion, ElementSave?)"/>
    /// would have given when this was called.
    /// </summary>
    public PreparedWalk Prepare(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion,
        ElementSave? scopeElement) =>
        Prepare(project, projectRootDirectory, inclusion, scopeElement, keptElementNames: null);

    private PreparedWalk Prepare(GumProjectSave project, string projectRootDirectory, GumBundleInclusion inclusion,
        ElementSave? scopeElement, ISet<string>? keptElementNames)
    {
        if (project == null)
        {
            throw new ArgumentNullException(nameof(project));
        }
        if (projectRootDirectory == null)
        {
            throw new ArgumentNullException(nameof(projectRootDirectory));
        }

        HashSet<string> core = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> fontCache = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> external = new HashSet<string>(StringComparer.Ordinal);
        WalkMissingFiles missing = new WalkMissingFiles();
        // Every step that reads the disk or adds to the sets the disk decides, in walk order, so running
        // them in order later gives the same sets, missing list and order as running them inline.
        List<Action> diskSteps = new List<Action>();
        Action<Action> defer = diskSteps.Add;

        // The walk resolves instance BaseTypes via ObjectFinder.Self.GetElementSave/GetRootVariable
        // for every instance in the project. Without the cache those fall back to an O(n) linear
        // scan of Screens/Components/StandardElements per call, so the walk's cost scales with
        // project size squared. EnableCache/DisableCache is reference-counted, so this composes
        // safely with an already-active cache from an outer caller.
        // The single source of truth for "is this project JSON or XML formatted" (see
        // GumProjectSave.IsJsonFormat) - element/behavior core files must resolve against the
        // project's actual on-disk format, not always the XML extensions (#4345).
        bool isJsonFormat = GumProjectSave.IsJsonFormat(project.FullFileName ?? string.Empty);

        // Standards are always kept: they are small and every runtime needs them.
        List<ElementSave> keptElements = project.AllElements
            .Where(element => keptElementNames == null || element is StandardElementSave || keptElementNames.Contains(element.Name))
            .ToList();

        ObjectFinder.Self.EnableCache();
        try
        {
            if (scopeElement == null)
            {
                if (inclusion.HasFlag(GumBundleInclusion.Core))
                {
                    CollectCoreFiles(project, projectRootDirectory, core, missing, isJsonFormat, keptElementNames, defer);
                    CollectInstanceTypeCoreFiles(keptElements, project, core, isJsonFormat);
                }

                if (inclusion.HasFlag(GumBundleInclusion.FontCache) || inclusion.HasFlag(GumBundleInclusion.ExternalFiles))
                {
                    CollectFileAndFontReferences(project, keptElements, projectRootDirectory, inclusion, fontCache, external, missing, defer);
                }

                if (inclusion.HasFlag(GumBundleInclusion.FontCache) || inclusion.HasFlag(GumBundleInclusion.ExternalFiles))
                {
                    if (inclusion.HasFlag(GumBundleInclusion.FontCache) || ResolveFontFiles)
                    {
                        CollectFontCacheReferences(project, keptElements, projectRootDirectory,
                            inclusion.HasFlag(GumBundleInclusion.FontCache), inclusion.HasFlag(GumBundleInclusion.ExternalFiles),
                            fontCache, external, missing, defer);
                    }

                    if (inclusion.HasFlag(GumBundleInclusion.FontCache))
                    {
                        foreach (string extraFontCacheFile in ExtraFontCacheFiles)
                        {
                            defer(() => AddFontCacheFntAndPages(extraFontCacheFile, projectRootDirectory, fontCache));
                        }
                    }

                    // Project-wide only: scoped walks back the tool's per-element error check,
                    // which should not parse every .fnt/.achx on each refresh. The tool's one
                    // project-wide walk (file-watch roots, on project load) does pay it once.
                    bool referencedIncludeFontCache = inclusion.HasFlag(GumBundleInclusion.FontCache);
                    bool referencedIncludeExternal = inclusion.HasFlag(GumBundleInclusion.ExternalFiles);
                    defer(() => CollectFilesReferencedByReferencedFiles(projectRootDirectory,
                        referencedIncludeFontCache, referencedIncludeExternal, fontCache, external, missing));
                }
            }
            else
            {
                CollectForSingleElement(project, scopeElement, projectRootDirectory, inclusion, core, fontCache, external, missing, isJsonFormat, defer);

                if (inclusion.HasFlag(GumBundleInclusion.FontCache) || inclusion.HasFlag(GumBundleInclusion.ExternalFiles))
                {
                    CollectFontCacheReferences(project, new[] { scopeElement }, projectRootDirectory,
                        inclusion.HasFlag(GumBundleInclusion.FontCache), inclusion.HasFlag(GumBundleInclusion.ExternalFiles),
                        fontCache, external, missing, defer);
                }
            }
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }

        return new PreparedWalk(() =>
        {
            foreach (Action step in diskSteps)
            {
                step();
            }

            // Enforce precedence: Core wins over FontCache wins over External.
            fontCache.ExceptWith(core);
            external.ExceptWith(core);
            external.ExceptWith(fontCache);

            return new WalkResult(
                coreFiles: core.OrderBy(p => p, StringComparer.Ordinal).ToList(),
                fontCacheFiles: fontCache.OrderBy(p => p, StringComparer.Ordinal).ToList(),
                externalFiles: external.OrderBy(p => p, StringComparer.Ordinal).ToList(),
                missingFiles: missing,
                referencedFrom: missing.ReferencedFrom);
        });
    }

    private static void CollectCoreFiles(
        GumProjectSave project,
        string projectRootDirectory,
        HashSet<string> core,
        List<DependencyWarning> missing,
        bool isJsonFormat,
        ISet<string>? keptElementNames,
        Action<Action> defer)
    {
        // .gumx itself — derive from FullFileName when present, else from any single .gumx in the root.
        string? fullFileName = project.FullFileName;
        defer(() =>
        {
            string? gumxRelative = TryGetGumxRelativePath(fullFileName, projectRootDirectory);
            if (gumxRelative != null)
            {
                core.Add(gumxRelative);
            }
        });

        foreach (ElementReference reference in project.ScreenReferences ?? new List<ElementReference>())
        {
            if (keptElementNames != null && !keptElementNames.Contains(reference.Name))
            {
                continue;
            }
            reference.ElementType = ElementType.Screen;
            AddElementReference(reference, projectRootDirectory, core, missing, isJsonFormat, defer);
            AddElementAnimations(project, project.Screens?.FirstOrDefault(item => item.Name == reference.Name), reference,
                projectRootDirectory, core, missing, isJsonFormat, defer);
        }
        foreach (ElementReference reference in project.ComponentReferences ?? new List<ElementReference>())
        {
            if (keptElementNames != null && !keptElementNames.Contains(reference.Name))
            {
                continue;
            }
            reference.ElementType = ElementType.Component;
            AddElementReference(reference, projectRootDirectory, core, missing, isJsonFormat, defer);
            AddElementAnimations(project, project.Components?.FirstOrDefault(item => item.Name == reference.Name), reference,
                projectRootDirectory, core, missing, isJsonFormat, defer);
        }
        foreach (ElementReference reference in project.StandardElementReferences ?? new List<ElementReference>())
        {
            reference.ElementType = ElementType.Standard;
            AddElementReference(reference, projectRootDirectory, core, missing, isJsonFormat, defer);
            AddElementAnimations(project, project.StandardElements?.FirstOrDefault(item => item.Name == reference.Name), reference,
                projectRootDirectory, core, missing, isJsonFormat, defer);
        }
        foreach (BehaviorReference reference in project.BehaviorReferences ?? new List<BehaviorReference>())
        {
            string relative = NormalizeRelative(reference.GetRelativeFilePath(isJsonFormat));
            string behaviorName = reference.Name ?? string.Empty;
            defer(() =>
            {
                core.Add(relative);
                string fullPath = Path.Combine(projectRootDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
                if (!ExistsUnder(projectRootDirectory, fullPath))
                {
                    missing.Add(new DependencyWarning(relative, behaviorName,
                        $"Behavior file '{relative}' was not found on disk."));
                }
            });
        }

        List<string> localizationFiles = (project.LocalizationFiles ?? new List<string>()).ToList();
        defer(() => CollectLocalizationFiles(localizationFiles, projectRootDirectory, core, missing));

        List<string> designTokenFiles = project.DesignTokenFiles.Select(file => file.Path).ToList();
        defer(() => CollectDesignTokenFiles(designTokenFiles, projectRootDirectory, core, missing));
    }

    /// <summary>
    /// Adds the element's animation files. A project at <see cref="GumProjectSave.GumxVersions.ExplicitAnimationFileReferences"/>
    /// or newer lists them in <see cref="ElementSave.AnimationFiles"/>, and a listed file that is not on disk is reported
    /// missing. Older projects add <c>{Name}Animations.ganx</c> (or <c>.ganj</c> for a JSON project) when it exists,
    /// matching the runtime's naming-convention lookup.
    /// </summary>
    private static void AddElementAnimations(
        GumProjectSave project,
        ElementSave? element,
        ElementReference reference,
        string projectRootDirectory,
        HashSet<string> core,
        List<DependencyWarning> missing,
        bool isJsonFormat,
        Action<Action> defer)
    {
#if !FRB
        if (project.UsesExplicitAnimationFileReferences)
        {
            string elementName = reference.Name ?? string.Empty;
            foreach (string listed in element?.AnimationFiles ?? new List<string>())
            {
                string listedRelative = NormalizeRelative(listed);
                defer(() =>
                {
                    core.Add(listedRelative);
                    if (!ExistsUnder(projectRootDirectory, ToFullPath(projectRootDirectory, listedRelative)))
                    {
                        missing.Add(new DependencyWarning(listedRelative, elementName,
                            $"Animation file '{listedRelative}' was not found on disk."));
                    }
                });
            }
            return;
        }

        // FRB compiles this file without Gum's animation save classes, and loads animations itself.
        string relative = NormalizeRelative(reference.Subfolder + "/" + reference.Name
            + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat));
        defer(() =>
        {
            if (ExistsUnder(projectRootDirectory, ToFullPath(projectRootDirectory, relative)))
            {
                core.Add(relative);
            }
        });
#endif
    }

    /// <summary>
    /// Adds <see cref="GumProjectSave.LocalizationFiles"/>, which <c>GumService</c> loads at startup,
    /// plus each <c>.resx</c> file's <c>{BaseName}.*.resx</c> satellites, discovered the same way the
    /// runtime's RESX loader discovers them.
    /// </summary>
    private static void CollectLocalizationFiles(
        IEnumerable<string> localizationFiles,
        string projectRootDirectory,
        HashSet<string> core,
        List<DependencyWarning> missing)
    {
        foreach (string localizationFile in localizationFiles)
        {
            if (string.IsNullOrEmpty(localizationFile))
            {
                continue;
            }

            string relative = NormalizeRelative(localizationFile);
            core.Add(relative);
            string fullPath = ToFullPath(projectRootDirectory, relative);
            if (!ExistsUnder(projectRootDirectory, fullPath))
            {
                missing.Add(new DependencyWarning(relative, "(project)",
                    $"Localization file '{relative}' was not found on disk."));
                continue;
            }

            if (!string.Equals(Path.GetExtension(relative), ".resx", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relativeDirectory = GetRelativeDirectory(relative);
            string satellitePattern = Path.GetFileNameWithoutExtension(relative) + ".*.resx";
            foreach (string satellite in Directory.GetFiles(Path.GetDirectoryName(fullPath)!, satellitePattern))
            {
                core.Add(relativeDirectory + Path.GetFileName(satellite));
            }
        }
    }

    /// <summary>
    /// Adds <see cref="GumProjectSave.DesignTokenFiles"/>, which a game reads to resolve design token rows (#8984).
    /// </summary>
    private static void CollectDesignTokenFiles(
        IEnumerable<string> designTokenFiles,
        string projectRootDirectory,
        HashSet<string> core,
        List<DependencyWarning> missing)
    {
        foreach (string designTokenFile in designTokenFiles)
        {
            if (string.IsNullOrEmpty(designTokenFile))
            {
                continue;
            }

            string relative = NormalizeRelative(designTokenFile);
            core.Add(relative);
            if (!ExistsUnder(projectRootDirectory, ToFullPath(projectRootDirectory, relative)))
            {
                missing.Add(new DependencyWarning(relative, "(project)",
                    $"Design token file '{relative}' was not found on disk."));
            }
        }
    }

    private static void AddElementReference(
        ElementReference reference,
        string projectRootDirectory,
        HashSet<string> core,
        List<DependencyWarning> missing,
        bool isJsonFormat,
        Action<Action> defer)
    {
        string relative = NormalizeRelative(reference.Subfolder + "/" + reference.Name + "." + reference.GetExtension(isJsonFormat));
        string referenceName = reference.Name ?? string.Empty;
        defer(() =>
        {
            core.Add(relative);
            string fullPath = Path.Combine(projectRootDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!ExistsUnder(projectRootDirectory, fullPath))
            {
                missing.Add(new DependencyWarning(relative, referenceName,
                    $"Element file '{relative}' was not found on disk."));
            }
        });
    }

    private static string? TryGetGumxRelativePath(string? projectFullFileName, string projectRootDirectory)
    {
        if (!string.IsNullOrEmpty(projectFullFileName))
        {
            string fileName = Path.GetFileName(projectFullFileName);
            if (!string.IsNullOrEmpty(fileName))
            {
                return NormalizeRelative(fileName);
            }
        }
        if (Directory.Exists(projectRootDirectory))
        {
            // Both formats are candidates - a bundled project can be .gumx or .gumj, and globbing
            // only for .gumx made a JSON project unresolvable here (issue #4595).
            string[] projectFiles = Directory
                .GetFiles(projectRootDirectory, "*." + GumProjectSave.ProjectExtension, SearchOption.TopDirectoryOnly)
                .Concat(Directory.GetFiles(projectRootDirectory, "*." + GumProjectSave.ProjectJsonExtension, SearchOption.TopDirectoryOnly))
                .ToArray();
            if (projectFiles.Length == 1)
            {
                return NormalizeRelative(Path.GetFileName(projectFiles[0]));
            }
        }
        return null;
    }

    private static void CollectFileAndFontReferences(
        GumProjectSave project,
        IEnumerable<ElementSave> elements,
        string projectRootDirectory,
        GumBundleInclusion inclusion,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing,
        Action<Action> defer)
    {
        bool includeFontCache = inclusion.HasFlag(GumBundleInclusion.FontCache);
        bool includeExternal = inclusion.HasFlag(GumBundleInclusion.ExternalFiles);

        foreach (ElementSave element in elements)
        {
            foreach (StateSave state in element.AllStates)
            {
                // Element-level (no instance): a state can carry SourceFile / CustomFontFile. Category
                // states matter as much as Default - a Text standard that points each style state at
                // its own pre-baked atlas has no Default-state reference to those files.
                CollectFromState(element, instance: null, state, projectRootDirectory,
                    includeFontCache, includeExternal, fontCache, external, missing, defer);

                if (element.Instances == null)
                {
                    continue;
                }
                foreach (InstanceSave instance in element.Instances)
                {
                    CollectFromState(element, instance, state, projectRootDirectory,
                        includeFontCache, includeExternal, fontCache, external, missing, defer);
                }
            }
        }

        // SinglePixelTextureFile is a project-level external reference.
        if (includeExternal && !string.IsNullOrEmpty(project.SinglePixelTextureFile))
        {
            AddExternalOrFontCache(project.SinglePixelTextureFile, ownerName: "(project)",
                projectRootDirectory, includeFontCache, includeExternal, fontCache, external, missing, defer);
        }
    }

    private static void CollectInstanceTypeCoreFiles(IEnumerable<ElementSave> elements, GumProjectSave project, HashSet<string> core, bool isJsonFormat)
    {
        // Mirror the historical ObjectFinder behavior: for every instance, add the .gucx/.gutx
        // file for its BaseType. Projects loaded normally have ComponentReferences/StandardElementReferences
        // populated (and CollectCoreFiles already adds those), but projects built programmatically
        // — common in tests and headless tools — may only have Components/StandardElements lists.
        Dictionary<string, ElementSave> elementsByName = new Dictionary<string, ElementSave>(StringComparer.OrdinalIgnoreCase);
        foreach (ElementSave e in project.AllElements)
        {
            if (!string.IsNullOrEmpty(e.Name) && !elementsByName.ContainsKey(e.Name))
            {
                elementsByName[e.Name] = e;
            }
        }

        foreach (ElementSave element in elements)
        {
            if (element.Instances == null)
            {
                continue;
            }
            foreach (InstanceSave instance in element.Instances)
            {
                if (string.IsNullOrEmpty(instance.BaseType)
                    || !elementsByName.TryGetValue(instance.BaseType, out ElementSave? instanceElement))
                {
                    continue;
                }
                string? subfolder = instanceElement is ScreenSave ? null : ElementReference.GetSubfolder(instanceElement);
                if (subfolder != null)
                {
                    core.Add(NormalizeRelative(subfolder + "/" + instanceElement.Name + "." + GetElementExtension(instanceElement, isJsonFormat)));
                }
            }
        }
    }

    /// <summary>
    /// Returns <see cref="ElementSave.FileExtension"/> (XML) or its JSON counterpart, matching
    /// the project's actual format. Same "x"-&gt;"j" convention as <see cref="ElementSave.Save"/>.
    /// </summary>
    private static string GetElementExtension(ElementSave element, bool isJsonFormat)
    {
        string extension = element.FileExtension;
        return isJsonFormat ? extension.Substring(0, extension.Length - 1) + "j" : extension;
    }

    private static void CollectForSingleElement(
        GumProjectSave project,
        ElementSave scopeElement,
        string projectRootDirectory,
        GumBundleInclusion inclusion,
        HashSet<string> core,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing,
        bool isJsonFormat,
        Action<Action> defer)
    {
        bool includeCore = inclusion.HasFlag(GumBundleInclusion.Core);
        bool includeFontCache = inclusion.HasFlag(GumBundleInclusion.FontCache);
        bool includeExternal = inclusion.HasFlag(GumBundleInclusion.ExternalFiles);
        bool includeFileOrFont = includeFontCache || includeExternal;

        // Build a name -> element lookup once for resolving instance BaseTypes; matches the
        // private dictionary the project-wide walk uses, scoped here to the single-element path.
        // Only built when includeCore is set (the only place it's consulted below) - callers that
        // scope to ExternalFiles/FontCache only (e.g. the interactive error checker, called once
        // per element on a full-tree refresh) would otherwise pay this O(n) build for nothing,
        // turning that refresh into O(n^2) in project size (#4495).
        Dictionary<string, ElementSave>? elementsByName = null;
        if (includeCore)
        {
            elementsByName = new Dictionary<string, ElementSave>(StringComparer.OrdinalIgnoreCase);
            foreach (ElementSave e in project.AllElements)
            {
                if (!string.IsNullOrEmpty(e.Name) && !elementsByName.ContainsKey(e.Name))
                {
                    elementsByName[e.Name] = e;
                }
            }
        }

        if (includeFileOrFont)
        {
            CollectFromState(scopeElement, instance: null, scopeElement.DefaultState, projectRootDirectory,
                includeFontCache, includeExternal, fontCache, external, missing, defer);
        }

        if (scopeElement.Instances != null)
        {
            foreach (StateSave state in scopeElement.AllStates)
            {
                foreach (InstanceSave instance in scopeElement.Instances)
                {
                    if (includeCore && !string.IsNullOrEmpty(instance.BaseType)
                        && elementsByName!.TryGetValue(instance.BaseType, out ElementSave? instanceElement))
                    {
                        string? subfolder = instanceElement is ScreenSave ? null : ElementReference.GetSubfolder(instanceElement);
                        if (subfolder != null)
                        {
                            string relative = NormalizeRelative(subfolder + "/" + instanceElement.Name + "." + GetElementExtension(instanceElement, isJsonFormat));
                            core.Add(relative);
                        }
                    }

                    if (includeFileOrFont)
                    {
                        CollectFromState(scopeElement, instance, state, projectRootDirectory,
                            includeFontCache, includeExternal, fontCache, external, missing, defer);
                    }
                }
            }
        }
    }

    private static void CollectFromState(
        ElementSave element,
        InstanceSave? instance,
        StateSave? state,
        string projectRootDirectory,
        bool includeFontCache,
        bool includeExternal,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing,
        Action<Action> defer)
    {
        if (state == null)
        {
            return;
        }

        string ownerName = instance == null ? element.Name : element.Name + "." + instance.Name;
        string instancePrefix = instance == null ? string.Empty : instance.Name + ".";

        // Flag-driven scan: any variable whose root (defined on the standard element) has
        // IsFile=true is treated as an external file reference. This generalizes the prior
        // hardcoded "SourceFile" lookup so future IsFile variables on standard elements
        // (or custom standards) are bundled automatically.
        // CustomFontFile is excluded here and handled below — it has conditional semantics
        // (only collected when UseCustomFont is true).
        foreach (VariableSave variable in state.Variables)
        {
            if (variable.Value is not string variableValue || string.IsNullOrEmpty(variableValue))
            {
                continue;
            }

            // Only consider variables that belong to this state's scope: when scoped to an
            // instance, the variable name must be prefixed with "<instance>."; when scoped
            // to the element itself, the variable must have no prefix.
            if (instance == null)
            {
                if (variable.Name.Contains('.'))
                {
                    continue;
                }
            }
            else
            {
                if (!variable.Name.StartsWith(instancePrefix, StringComparison.Ordinal))
                {
                    continue;
                }
            }

            string leafName = instance == null
                ? variable.Name
                : variable.Name.Substring(instancePrefix.Length);

            if (string.Equals(leafName, "CustomFontFile", StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsFileVariable(variable, leafName, element, instance))
            {
                continue;
            }

            AddExternalOrFontCache(variableValue, ownerName, projectRootDirectory,
                includeFontCache, includeExternal, fontCache, external, missing, defer);
        }

        // Custom font (UseCustomFont=true with a CustomFontFile path) is an ExternalFiles concern;
        // the standard font-cache .fnt + .png pages are emitted by CollectFontCacheReferences via
        // FontReferenceCollector, which handles partial state overrides + Standards inheritance.
        // Fall back to the default state: a category state commonly overrides only CustomFontFile
        // while the flag that makes it apply is declared once on Default.
        bool useCustomFont = GetValueConsideringDefaultState(element, state, instancePrefix + "UseCustomFont") as bool? ?? false;

        if (useCustomFont)
        {
            if (GetValueConsideringDefaultState(element, state, instancePrefix + "CustomFontFile") is string customFont
                && !string.IsNullOrEmpty(customFont))
            {
                AddExternalOrFontCache(customFont, ownerName, projectRootDirectory,
                    includeFontCache, includeExternal, fontCache, external, missing, defer);
            }
        }
    }

    /// <summary>
    /// The value <paramref name="state"/> sets for <paramref name="variableName"/>, or the element's
    /// default-state value when this state doesn't set it.
    /// </summary>
    /// <remarks>
    /// Deliberately not <c>GetValueRecursive</c>: <c>GumProjectSave.Load</c> leaves category
    /// states' <c>ParentContainer</c> unassigned, which that method requires. Like the rest of this
    /// walker, it reads declared values and does not climb base types.
    /// </remarks>
    private static object? GetValueConsideringDefaultState(ElementSave element, StateSave state, string variableName)
    {
        return state.GetVariableSave(variableName)?.Value
            ?? element.DefaultState?.GetVariableSave(variableName)?.Value;
    }

    /// <summary>
    /// True when <paramref name="variable"/> (a variable of one of <paramref name="element"/>'s states, named
    /// <c>Variable</c> or <c>Instance.Variable</c>) holds a file path, the way the walk decides it does.
    /// </summary>
    public static bool IsFileVariable(VariableSave variable, ElementSave element)
    {
        string leafName = variable.Name;
        InstanceSave? instance = null;
        int dot = leafName.IndexOf('.');
        if (dot >= 0)
        {
            instance = element.GetInstance(leafName.Substring(0, dot));
            if (instance == null)
            {
                return false;
            }
            leafName = leafName.Substring(dot + 1);
        }

        return string.Equals(leafName, "CustomFontFile", StringComparison.Ordinal)
            || IsFileVariable(variable, leafName, element, instance);
    }

    private static bool IsFileVariable(VariableSave variable, string leafName, ElementSave element, InstanceSave? instance)
    {
        // Most authoritative source first: the variable on the state itself may already carry
        // the flag (common in fixtures and in-memory projects built without standard-element
        // initialization).
        if (variable.IsFile)
        {
            return true;
        }

        // Fall back to the standard-element root variable, which is where the IsFile flag is
        // populated by StandardElementsManager.RefreshDefaults() for the built-in standards
        // (Sprite/SourceFile, Svg/SourceFile, LottieAnimation/SourceFile, Text/CustomFontFile).
        VariableSave? rootVariable = instance == null
            ? ObjectFinder.Self.GetRootVariable(leafName, element)
            : ObjectFinder.Self.GetRootVariable(variable.Name, instance, element);

        return rootVariable?.IsFile == true;
    }

    private void CollectFontCacheReferences(
        GumProjectSave project,
        IEnumerable<ElementSave> elements,
        string projectRootDirectory,
        bool includeFontCache,
        bool includeExternal,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing,
        Action<Action> defer)
    {
        // Font-cache collection relies on StateSave.ParentContainer (set by ElementSave.Initialize)
        // and on ObjectFinder.Self resolving instance BaseTypes. Project initialization sorts its
        // element lists, so avoid it for ExternalFiles-only scoped walks such as gumcli check.
        // ProjectLoader has already initialized normal pack inputs, and direct Font .ttf references
        // only need the resolved font values below.
        StandardElementsManager.Self.Initialize();
        if (includeFontCache)
        {
            project.Initialize(tolerateMissingDefaultStates: true);
        }

        FontReferenceCollector collector = new FontReferenceCollector(
            instance => ObjectFinder.Self.GetElementSave(instance))
        {
            TranslationsOf = FontTranslationsOf
        };

        // A localization lookup adds the fonts of translated text, which a cache shared with walks
        // that have none would mix up, and reads files the cache never checks again.
        Dictionary<string, BmfcSave> fonts = FontReferences == null || FontTranslationsOf != null
            ? collector.Collect(project, elements)
            : FontReferences.Collect(elements, includeFontCache, single => collector.Collect(project, new[] { single }));

        foreach (BmfcSave bmfc in fonts.Values)
        {
            string ownerName = string.IsNullOrEmpty(bmfc.FontName) ? "(font)" : bmfc.FontName;

            if (!string.IsNullOrEmpty(bmfc.FontFile))
            {
                AddExternalOrFontCache(bmfc.FontFile!, ownerName, projectRootDirectory,
                    includeFontCache: false, includeExternal, fontCache, external, missing, defer);
            }

            if (includeFontCache)
            {
                string fontCacheFileName = bmfc.FontCacheFileName;
                defer(() => AddFontCacheFntAndPages(fontCacheFileName, projectRootDirectory, fontCache));
            }
        }
    }

    private static void AddExternalOrFontCache(
        string referencedPath,
        string ownerName,
        string projectRootDirectory,
        bool includeFontCache,
        bool includeExternal,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing,
        Action<Action> defer)
    {
        defer(() => AddExternalOrFontCacheNow(referencedPath, ownerName, projectRootDirectory,
            includeFontCache, includeExternal, fontCache, external, missing));
    }

    private static void AddExternalOrFontCacheNow(
        string referencedPath,
        string ownerName,
        string projectRootDirectory,
        bool includeFontCache,
        bool includeExternal,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing)
    {
        if (ToolsUtilities.FileManager.IsUrl(referencedPath))
        {
            // A web URL is loaded over the network, so it is neither on disk nor bundled.
            return;
        }

        string relative = NormalizeRelative(referencedPath);
        (missing as WalkMissingFiles)?.RecordOwner(relative, ownerName);
        bool isFontCache = relative.StartsWith("FontCache/", StringComparison.OrdinalIgnoreCase);

        if (isFontCache && includeFontCache)
        {
            fontCache.Add(relative);
        }
        else if (!isFontCache && includeExternal)
        {
            external.Add(relative);
        }
        else
        {
            return;
        }

        string fullPath = Path.Combine(projectRootDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
        if (!ExistsUnder(projectRootDirectory, fullPath))
        {
            missing.Add(new DependencyWarning(relative, ownerName,
                $"Referenced file '{relative}' was not found on disk."));
        }
    }

    /// <summary>
    /// Adds the files that already-collected files load in turn: a <c>.fnt</c>'s page textures and
    /// an <c>.achx</c>/<c>.achj</c>'s frame textures. Each is resolved the way the runtime resolves it.
    /// </summary>
    private static void CollectFilesReferencedByReferencedFiles(
        string projectRootDirectory,
        bool includeFontCache,
        bool includeExternal,
        HashSet<string> fontCache,
        HashSet<string> external,
        List<DependencyWarning> missing)
    {
        foreach (string referencingFile in fontCache.Concat(external).ToList())
        {
            string fullPath = ToFullPath(projectRootDirectory, referencingFile);
            if (!ExistsUnder(projectRootDirectory, fullPath))
            {
                continue;
            }

            IEnumerable<string> referencedFiles;
            try
            {
                referencedFiles = GetFilesReferencedBy(referencingFile, fullPath);
            }
            catch (Exception exception)
            {
                missing.Add(new DependencyWarning(referencingFile, referencingFile,
                    $"File '{referencingFile}' could not be read to find the files it references: {exception.Message}"));
                continue;
            }

            foreach (string referencedFile in referencedFiles)
            {
                AddExternalOrFontCacheNow(referencedFile, referencingFile, projectRootDirectory,
                    includeFontCache, includeExternal, fontCache, external, missing);
            }
        }
    }

    private static IEnumerable<string> GetFilesReferencedBy(string relativePath, string fullPath)
    {
        string extension = Path.GetExtension(relativePath).ToLowerInvariant();
        string relativeDirectory = GetRelativeDirectory(relativePath);

        if (extension == ".fnt")
        {
            // BitmapFont.ReloadTextures: page files are relative to the .fnt's own directory.
            List<string> files = GetPagesOf(fullPath, relativeDirectory);

            // BitmapFont probes for a "-shadow.fnt" sibling when it loads a dropshadow font, so the
            // sibling and its pages ship with the font or the bundled shadow silently disappears (#8399).
            string shadowRelative = ToShadowSiblingPath(relativePath);
            string shadowFull = ToShadowSiblingPath(fullPath);
            if (File.Exists(shadowFull))
            {
                files.Add(shadowRelative);
                files.AddRange(GetPagesOf(shadowFull, relativeDirectory));
            }
            return files;
        }

        if (extension == ".achx" || extension == ".achj")
        {
            // AnimationChainList.ToAnimationChainList: frame textures are relative to the .achx when
            // FileRelativeTextures is set, else to the project directory (the runtime's RelativeDirectory).
            AnimationChainListSave chains = AnimationChainListSave.FromFile(fullPath);
            string textureDirectory = chains.FileRelativeTextures ? relativeDirectory : string.Empty;
            return chains.AnimationChains
                .SelectMany(chain => chain.Frames)
                .Select(frame => frame.TextureName)
                .Where(texture => !string.IsNullOrEmpty(texture))
                .Select(texture => ResolveAgainst(textureDirectory, texture!))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        return Enumerable.Empty<string>();
    }

    // Mirrors BitmapFont.GetShadowSiblingFntPath, which GumCommon can't reference: "a.fnt" -> "a-shadow.fnt".
    private static string ToShadowSiblingPath(string fntPath) =>
        fntPath.Substring(0, fntPath.Length - ".fnt".Length) + "-shadow.fnt";

    // BitmapFont.ReloadTextures: page files are relative to the .fnt's own directory.
    private static List<string> GetPagesOf(string fntFullPath, string relativeDirectory)
    {
        ParsedFontFile fontFile = new ParsedFontFile(File.ReadAllText(fntFullPath));
        return fontFile.GetPagesAsArrayOfStrings
            .Where(page => !string.IsNullOrEmpty(page))
            .Select(page => ResolveAgainst(relativeDirectory, page))
            .ToList();
    }

    /// <summary>
    /// Combines a forward-slash directory (empty, or ending in '/') with a path, collapsing "." and
    /// ".." segments. A rooted <paramref name="path"/> is returned unchanged.
    /// </summary>
    private static string ResolveAgainst(string relativeDirectory, string path)
    {
        string normalized = NormalizeRelative(path);
        if (Path.IsPathRooted(path))
        {
            return normalized;
        }

        List<string> segments = new List<string>();
        foreach (string segment in (relativeDirectory + normalized).Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }
            if (segment == ".." && segments.Count > 0 && segments[segments.Count - 1] != "..")
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else
            {
                segments.Add(segment);
            }
        }
        return string.Join("/", segments);
    }

    /// <summary>The forward-slash directory of <paramref name="relativePath"/>, ending in '/', or empty.</summary>
    private static string GetRelativeDirectory(string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        return slash < 0 ? string.Empty : relativePath.Substring(0, slash + 1);
    }

    private static string ToFullPath(string projectRootDirectory, string relativePath) =>
        Path.Combine(projectRootDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));

    // Every read of a project-named file is gated on this, so a refused path (a network or device
    // path the project names, #8909) is reported as missing and never opened.
    private static bool ExistsUnder(string projectRootDirectory, string fullPath) =>
        !ToolsUtilities.FileManager.IsRefusedPath(fullPath, projectRootDirectory) && File.Exists(fullPath);

    private static void AddFontCacheFntAndPages(
        string fntRelative,
        string projectRootDirectory,
        HashSet<string> fontCache)
    {
        string normalizedFnt = NormalizeRelative(fntRelative);
        string fntDirectoryRelative = Path.GetDirectoryName(normalizedFnt)?.Replace('\\', '/') ?? "FontCache";
        string fntFullDir = Path.Combine(projectRootDirectory, fntDirectoryRelative.Replace('/', Path.DirectorySeparatorChar));
        string fntFullPath = Path.Combine(projectRootDirectory, normalizedFnt.Replace('/', Path.DirectorySeparatorChar));

        if (!ExistsUnder(projectRootDirectory, fntFullPath))
        {
            return;
        }

        fontCache.Add(normalizedFnt);

        // Multi-page bitmap fonts emit MyFont.png OR MyFont_0.png, MyFont_1.png, etc.
        // Enumerate the FontCache directory for any .png whose name matches the .fnt base.
        string fntBaseName = Path.GetFileNameWithoutExtension(normalizedFnt);

        if (!Directory.Exists(fntFullDir))
        {
            return;
        }

        // Match "BaseName.png" and "BaseName_<digits>.png".
        foreach (string pngPath in Directory.EnumerateFiles(fntFullDir, fntBaseName + "*.png"))
        {
            string pngFileName = Path.GetFileName(pngPath);
            string withoutExt = Path.GetFileNameWithoutExtension(pngFileName);
            if (withoutExt == fntBaseName || IsPagedSuffix(withoutExt, fntBaseName))
            {
                string pngRelative = NormalizeRelative(fntDirectoryRelative + "/" + pngFileName);
                fontCache.Add(pngRelative);
            }
        }
    }

    private static bool IsPagedSuffix(string candidate, string baseName)
    {
        if (!candidate.StartsWith(baseName + "_", StringComparison.Ordinal))
        {
            return false;
        }
        string suffix = candidate.Substring(baseName.Length + 1);
        return suffix.Length > 0 && suffix.All(char.IsDigit);
    }

    private static string NormalizeRelative(string path)
    {
        string normalized = path.Replace('\\', '/');
        // A rooted Unix path keeps its leading separator, as a drive-rooted Windows path keeps its
        // drive; only a stray leading separator on a relative path is dropped.
        bool rootedUnixPath = Path.DirectorySeparatorChar == '/' && Path.IsPathRooted(path);
        return rootedUnixPath ? normalized : normalized.TrimStart('/');
    }
}

/// <summary>
/// The walk's missing-file list, which also remembers who referenced each path so a
/// <see cref="WalkResult"/> can name the owner of any file, not only the missing ones.
/// </summary>
internal sealed class WalkMissingFiles : List<DependencyWarning>
{
    public Dictionary<string, string> ReferencedFrom { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Keeps the first owner seen for <paramref name="relativePath"/>.</summary>
    public void RecordOwner(string relativePath, string ownerName)
    {
        if (!ReferencedFrom.ContainsKey(relativePath))
        {
            ReferencedFrom[relativePath] = ownerName;
        }
    }
}

/// <summary>
/// The part of a <see cref="GumProjectDependencyWalker"/> walk that checks the disk, made by
/// <see cref="GumProjectDependencyWalker.Prepare(GumProjectSave, string, GumBundleInclusion, ElementSave?)"/>. It holds only strings and runs once.
/// </summary>
public sealed class PreparedWalk
{
    private readonly Func<WalkResult> _run;
    private WalkResult? _result;

    internal PreparedWalk(Func<WalkResult> run)
    {
        _run = run;
    }

    /// <summary>Checks the disk and returns the walk's result; a second call returns the same result.</summary>
    public WalkResult Run() => _result ??= _run();
}
