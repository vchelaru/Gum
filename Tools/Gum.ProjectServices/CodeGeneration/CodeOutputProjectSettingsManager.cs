using Newtonsoft.Json;
using System;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Loads and saves project-level code output settings (ProjectCodeSettings.codsj).
/// </summary>
public class CodeOutputProjectSettingsManager
{
    private readonly ICodeGenLogger _logger;
    private readonly IProjectDirectoryProvider _projectDirectoryProvider;

    public CodeOutputProjectSettingsManager(ICodeGenLogger logger, IProjectDirectoryProvider projectDirectoryProvider)
    {
        _logger = logger;
        _projectDirectoryProvider = projectDirectoryProvider;
    }

    /// <summary>
    /// Writes the project settings to the ProjectCodeSettings.codsj file.
    /// </summary>
    public void WriteSettingsForProject(CodeOutputProjectSettings settings)
    {
        var fileName = GetProjectCodeSettingsFilePath();
        if (fileName != null)
        {
            settings.NormalizePathSeparators();
            var serialized = JsonConvert.SerializeObject(settings,
                // This makes debugging a little easier:
                Formatting.Indented);
            System.IO.File.WriteAllText(fileName.FullPath, serialized);
        }
    }

    internal static void MigrateIfNeeded(CodeOutputProjectSettings settings)
    {
        // Version 1: DefaultScreenBase was previously set to stale defaults
        // (e.g. "Gum.Wireframe.BindableGue", "Gum.Wireframe.GraphicalUiElement")
        // by project templates, but the value was never actually used in codegen
        // for GumForms screens. Now that codegen respects it, clear it so
        // each OutputLibrary falls back to its own appropriate default.
        if (settings.Version < 1)
        {
            settings.DefaultScreenBase = "";
            settings.Version = 1;
        }
    }

    public FilePath? GetProjectCodeSettingsFilePath()
    {
        var projectDirectory = _projectDirectoryProvider.ProjectDirectory;
        if (projectDirectory == null)
        {
            return null;
        }
        FilePath folder = projectDirectory;
        var fileName = folder + "ProjectCodeSettings.codsj";
        return fileName;
    }

    /// <summary>
    /// Loads the project code settings from disk, or creates defaults if not found.
    /// </summary>
    public CodeOutputProjectSettings CreateOrLoadSettingsForProject()
    {
        CodeOutputProjectSettings? toReturn = TryLoadSettingsForProject();

        return toReturn ?? CreateDefaultSettings();
    }

    /// <summary>The settings a project without a ProjectCodeSettings.codsj uses.</summary>
    public static CodeOutputProjectSettings CreateDefaultSettings()
    {
        CodeOutputProjectSettings settings = new CodeOutputProjectSettings();
        settings.SetDefaults();
        MigrateIfNeeded(settings);
        return settings;
    }

    /// <summary>
    /// Loads the project code settings from disk, or returns null when the file is missing or can't
    /// be read (the error is logged).
    /// </summary>
    public CodeOutputProjectSettings? TryLoadSettingsForProject() => TryLoadSettingsForProject(out _);

    /// <summary>
    /// Loads the project code settings from disk, or returns null when the file is missing or can't
    /// be read. <paramref name="loadError"/> is why a file that exists could not be read, else null.
    /// </summary>
    public CodeOutputProjectSettings? TryLoadSettingsForProject(out string? loadError)
    {
        loadError = null;
        CodeOutputProjectSettings? toReturn = null;
        var fileName = GetProjectCodeSettingsFilePath();
        try
        {
            if (fileName?.Exists() == true)
            {
                var contents = System.IO.File.ReadAllText(fileName.FullPath);

                toReturn = JsonConvert.DeserializeObject<CodeOutputProjectSettings>(contents);
            }
        }
        catch (Exception e)
        {
            loadError = e.Message;
            _logger.PrintError($"Error loading project code settings from \"{fileName}\": {e.Message}");
        }

        if (toReturn != null)
        {
            toReturn.NormalizePathSeparators();
            MigrateIfNeeded(toReturn);
        }

        return toReturn;
    }
}
