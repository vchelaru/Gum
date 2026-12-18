using System.IO;
using Gum.DataTypes;
using Gum.Managers;
using ToolsUtilities;

namespace GumRuntime;

/// <summary>
/// Resolves design token rows (<c>Color = {Brand:color.primary}</c>) in a game (#8984), from the token files the loaded
/// project lists in <see cref="GumProjectSave.DesignTokenFiles"/>, relative to the .gumx and read through
/// <see cref="FileManager.GetStreamForFile"/> (so a bundle or custom content loader serves them too). A token that
/// gives no value, such as one whose file is missing, leaves its row unapplied, so the value the tool baked stays.
/// </summary>
public static class RuntimeDesignTokens
{
    private static readonly object Gate = new object();
    private static readonly DesignTokenResolveHandler Handler = Resolve;
    private static readonly System.Func<DesignTokenFileSet?> CurrentHandler = GetCurrent;
    private static DesignTokenFileSet? _current;
    private static string? _projectDirectory;

    private static bool _registered;

    /// <summary>
    /// Subscribes to <see cref="Gum.GumServiceEvents"/> so every GumService Initialize that loads a project with token
    /// files installs the resolver, and every Uninitialize removes it. Called by the module initializer this package adds
    /// to the game project; safe to call more than once.
    /// </summary>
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
        // SPIKE: order logging for the autoreg spike.
        System.Console.Error.WriteLine("[Gum.DesignTokens] Register()");
        Gum.GumServiceEvents.AddProjectLoading(Gum.GumAddOnOrder.DesignTokens, (_, project, directory) =>
        {
            if (project.DesignTokenFiles.Count > 0)
            {
                System.Console.Error.WriteLine("[Gum.DesignTokens] ProjectLoading: Install(" + directory + ")");
                Install(directory);
            }
        });
        Gum.GumServiceEvents.AddUninitializing(Gum.GumAddOnOrder.DesignTokens, (_, _) =>
        {
            System.Console.Error.WriteLine("[Gum.DesignTokens] Uninitializing: Uninstall()");
            Uninstall();
        });
    }

    /// <summary>Whether <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> is this class's resolver.</summary>
    public static bool IsInstalled => ElementSaveExtensions.CustomResolveDesignTokens == Handler;

    /// <summary>
    /// Sets <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> and <see cref="DesignTokenFileSet.CustomGetCurrent"/>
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
            DesignTokenFileSet.CustomGetCurrent = CurrentHandler;
        }
    }

    /// <summary>
    /// Clears <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> and <see cref="DesignTokenFileSet.CustomGetCurrent"/>
    /// when they are this class's.
    /// </summary>
    public static void Uninstall()
    {
        if (IsInstalled)
        {
            ElementSaveExtensions.CustomResolveDesignTokens = null;
        }
        if (DesignTokenFileSet.CustomGetCurrent == CurrentHandler)
        {
            DesignTokenFileSet.CustomGetCurrent = null;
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

    private static DesignTokenFileSet? GetCurrent()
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
