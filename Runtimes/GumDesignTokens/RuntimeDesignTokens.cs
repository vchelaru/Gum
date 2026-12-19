using System;
using System.IO;
using Gum;
using Gum.DataTypes;
using Gum.Managers;
using RenderingLibrary;
using ToolsUtilities;

namespace GumRuntime;

/// <summary>
/// Resolves design token rows (<c>Color = {Brand:color.primary}</c>) in a game (#8984), from the token files the loaded
/// project lists in <see cref="GumProjectSave.DesignTokenFiles"/>, relative to the .gumx and read through
/// <see cref="FileManager.GetStreamForFile"/> (so a bundle or custom content loader serves them too). A token that
/// gives no value, such as one whose file is missing, leaves its row unapplied, so the value the tool baked stays.
/// Referencing the Gum.DesignTokens package sets it up: the package adds a module initializer to the game project that
/// calls <see cref="Register"/>.
/// </summary>
public static class RuntimeDesignTokens
{
    private static readonly object Gate = new object();
    private static readonly DesignTokenResolveHandler Handler = Resolve;
    private static readonly Func<IDesignTokenValues?> CurrentHandler = GetCurrent;
    private static DesignTokenFileSet? _current;
    private static string? _projectDirectory;
    private static bool _registered;

    /// <summary>
    /// Makes every GumService install the resolver when it loads a project that lists token files, and remove it on
    /// Uninitialize.
    /// </summary>
    /// <remarks>
    /// Called by the module initializer the package compiles into the game project; game code does not call it.
    /// Calling it again does nothing.
    /// </remarks>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }
            _registered = true;
        }
        GumServiceEvents.AddProjectLoading(GumAddOnOrder.DesignTokens, OnProjectLoading);
        GumServiceEvents.AddUninitializing(GumAddOnOrder.DesignTokens, OnUninitializing);
    }

    // Undoes Register, so a test process without the module initializer leaves no handler behind.
    internal static void UnregisterForTests()
    {
        lock (Gate)
        {
            GumServiceEvents.Remove((Action<IGumService, GumProjectSave, string>)OnProjectLoading);
            GumServiceEvents.Remove((Action<IGumService, bool>)OnUninitializing);
            _registered = false;
        }
    }

    // Token rows read the files the .gumx lists, relative to it; a file that cannot be read keeps the baked value (#8984).
    // Installed even for a project with no token files, since hot reload can add one and raises no ProjectLoading; the
    // resolver does nothing until the loaded project uses tokens.
    private static void OnProjectLoading(IGumService service, GumProjectSave project, string projectDirectory) =>
        Install(projectDirectory);

    private static void OnUninitializing(IGumService service, bool isLastService) => Uninstall();

    /// <summary>Whether <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> is this class's resolver.</summary>
    public static bool IsInstalled => ElementSaveExtensions.CustomResolveDesignTokens == Handler;

    /// <summary>
    /// Sets <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> and <see cref="DesignTokenValues.CustomGetCurrent"/>
    /// to read the token files of <see cref="ObjectFinder.GumProjectSave"/>, unless another resolver (the tool's) is already set.
    /// </summary>
    /// <param name="projectDirectory">The .gumx's folder, used when the project's <see cref="GumProjectSave.FullFileName"/>
    /// is relative.</param>
    public static void Install(string? projectDirectory = null)
    {
        lock (Gate)
        {
            _projectDirectory = projectDirectory;
            _current = null;
        }
        if (ElementSaveExtensions.CustomResolveDesignTokens == null)
        {
            ElementSaveExtensions.CustomResolveDesignTokens = Handler;
            DesignTokenValues.CustomGetCurrent = CurrentHandler;
        }
    }

    /// <summary>
    /// Clears <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> and <see cref="DesignTokenValues.CustomGetCurrent"/>
    /// when they are this class's.
    /// </summary>
    public static void Uninstall()
    {
        if (IsInstalled)
        {
            ElementSaveExtensions.CustomResolveDesignTokens = null;
        }
        if (DesignTokenValues.CustomGetCurrent == CurrentHandler)
        {
            DesignTokenValues.CustomGetCurrent = null;
        }
        lock (Gate)
        {
            _current = null;
        }
    }

    private static bool Resolve(string rightSide, out string resolved, out DesignTokenFailure? failure)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        if (project == null || !project.UsesDesignTokens)
        {
            resolved = rightSide;
            failure = null;
            return false;
        }
        return GetFiles(project).ResolveRightSide(rightSide, out resolved, out failure);
    }

    private static IDesignTokenValues? GetCurrent()
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        return project == null || !project.UsesDesignTokens ? null : GetFiles(project);
    }

    // A fresh set for each project and token file list: a hot reload loads a new project, so its rows read the edited files.
    private static DesignTokenFileSet GetFiles(GumProjectSave project)
    {
        string key = DesignTokenFileSet.BuildKey(project);
        lock (Gate)
        {
            if (_current == null || !ReferenceEquals(_current.Project, project) || _current.Key != key)
            {
                _current = new DesignTokenFileSet(project, project.DesignTokenFiles, key, DirectoryOf(project), FileManager.GetStreamForFile);
            }
            return _current;
        }
    }

    private static string DirectoryOf(GumProjectSave project)
    {
        string? fullFileName = project.FullFileName;
        if (!string.IsNullOrEmpty(fullFileName) && Path.IsPathRooted(fullFileName))
        {
            return Path.GetDirectoryName(fullFileName) ?? Directory.GetCurrentDirectory();
        }
        return _projectDirectory ?? Directory.GetCurrentDirectory();
    }
}
