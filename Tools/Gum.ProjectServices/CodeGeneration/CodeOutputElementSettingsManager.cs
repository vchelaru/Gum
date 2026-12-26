using Gum.DataTypes;
using Newtonsoft.Json;
using System;
using System.IO;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Loads and saves per-element code output settings (.codsj files alongside element XML).
/// </summary>
public class CodeOutputElementSettingsManager
{
    private readonly IProjectDirectoryProvider _projectDirectoryProvider;

    public CodeOutputElementSettingsManager(IProjectDirectoryProvider projectDirectoryProvider)
    {
        _projectDirectoryProvider = projectDirectoryProvider;
    }

    /// <summary>
    /// Writes element-level code settings to the .codsj file alongside the element's XML.
    /// </summary>
    public void WriteSettingsForElement(ElementSave element, CodeOutputElementSettings settings)
    {
        var fileName = GetCodeSettingsFilePath(element);
        if (fileName == null)
        {
            return;
        }
        settings.NormalizePathSeparators();
        var serialized = JsonConvert.SerializeObject(settings);
        System.IO.File.WriteAllText(fileName.FullPath, serialized);
    }

    /// <summary>
    /// Whether the two settings would write the same .codsj contents.
    /// </summary>
    public static bool HaveSameValues(CodeOutputElementSettings first, CodeOutputElementSettings second) =>
        JsonConvert.SerializeObject(first) == JsonConvert.SerializeObject(second);

    /// <summary>
    /// Gives a duplicated element the source element's settings. The Generated File Name override is
    /// cleared, since keeping it would make both elements generate into the same file. Does nothing
    /// when the source has no settings file.
    /// </summary>
    /// <returns>Whether settings were written for the copy.</returns>
    /// <exception cref="UnreadableCodeSettingsException">The source's file cannot be read.</exception>
    public bool CopySettings(ElementSave source, ElementSave copy)
    {
        FilePath? sourceFile = GetCodeSettingsFilePath(source);
        FilePath? copyFile = GetCodeSettingsFilePath(copy);
        if (sourceFile == null || copyFile == null || !sourceFile.Exists())
        {
            return false;
        }

        CodeOutputElementSettings settings = LoadOrCreateSettingsFor(source);
        settings.GeneratedFileName = string.Empty;

        // A paste into a folder can land before the copy's own XML has created that folder.
        if (copyFile.GetDirectoryContainingThis() is { } directory)
        {
            System.IO.Directory.CreateDirectory(directory.FullPath);
        }
        WriteSettingsForElement(copy, settings);
        return true;
    }

    /// <summary>
    /// Gets the path to the element's .codsj settings file, which sits alongside the element's XML,
    /// or null when the element has no resolvable XML path. Public so delete/rename reconciliation
    /// outside this assembly can move or remove the file along with the element.
    /// Pass <paramref name="forcedElementName"/> to resolve the path the file had under a different
    /// element name, which rename uses to find the file still sitting at the old name.
    /// </summary>
    public FilePath? GetCodeSettingsFilePath(ElementSave? element, string? forcedElementName = null)
    {
        FilePath? fileName = ElementFilePathHelper.GetFullPathXmlFile(element,
            _projectDirectoryProvider.ProjectDirectory, forcedElementName);
        if (fileName == null)
        {
            return null;
        }
        return fileName.RemoveExtension() + ".codsj";
    }

    /// <summary>
    /// Loads element-level code settings from disk, or creates defaults if the file does not exist.
    /// </summary>
    /// <exception cref="UnreadableCodeSettingsException">The file exists but cannot be read.</exception>
    public CodeOutputElementSettings LoadOrCreateSettingsFor(ElementSave? element) =>
        TryLoadSettingsFor(element, out UnreadableCodeSettings? unreadable)
            ?? throw new UnreadableCodeSettingsException(unreadable!);

    /// <summary>
    /// Loads element-level code settings from disk, or creates defaults if the file does not exist. Returns null
    /// and sets <paramref name="unreadable"/> when the file exists but cannot be read.
    /// </summary>
    public CodeOutputElementSettings? TryLoadSettingsFor(ElementSave? element, out UnreadableCodeSettings? unreadable)
    {
        unreadable = null;
        FilePath? fileName = GetCodeSettingsFilePath(element);
        if (fileName?.Exists() != true)
        {
            // As of August 3, 2022 we now have basic refactoring support
            // in place (rename, change base type) so we can probably handle
            // regen on change:
            return new CodeOutputElementSettings { AutoGenerateOnChange = true };
        }

        CodeOutputElementSettings? settings = Read(fileName, out string? reason);
        if (settings == null)
        {
            unreadable = new UnreadableCodeSettings(element!.Name, fileName, reason!);
        }
        return settings;
    }

    /// <summary>
    /// The settings of an element that is being deleted, or null when its code settings and generated code stay: the
    /// element is set to <see cref="GenerationBehavior.NeverGenerate"/>, so its files are kept by hand, or
    /// <paramref name="unreadable"/> says why its settings cannot be read.
    /// </summary>
    public CodeOutputElementSettings? GetSettingsToDelete(ElementSave element, out UnreadableCodeSettings? unreadable)
    {
        CodeOutputElementSettings? settings = TryLoadSettingsFor(element, out unreadable);
        return settings?.GenerationBehavior == GenerationBehavior.NeverGenerate ? null : settings;
    }

    /// <summary>Whether <paramref name="unreadable"/>'s file still exists and still cannot be read.</summary>
    public static bool IsStillUnreadable(UnreadableCodeSettings unreadable) =>
        unreadable.FilePath.Exists() && Read(unreadable.FilePath, out _) == null;

    private static CodeOutputElementSettings? Read(FilePath fileName, out string? reason)
    {
        reason = null;
        CodeOutputElementSettings? settings = null;
        try
        {
            settings = JsonConvert.DeserializeObject<CodeOutputElementSettings>(File.ReadAllText(fileName.FullPath));
            if (settings == null)
            {
                reason = "The file holds no settings.";
            }
        }
        catch (Exception exception) when (exception is JsonException || exception is IOException || exception is UnauthorizedAccessException)
        {
            reason = exception.Message;
        }
        settings?.NormalizePathSeparators();
        return settings;
    }
}
