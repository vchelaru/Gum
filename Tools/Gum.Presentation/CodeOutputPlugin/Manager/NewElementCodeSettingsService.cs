using System;
using System.Collections.Generic;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using ToolsUtilities;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// Gives an element created in the tool (added, duplicated, pasted) the code settings it should
/// start with. A duplicate keeps the settings copied from its source; any other new element starts
/// from defaults, so a .codsj already sitting at its name is left over from something else (an
/// element deleted outside the tool, or one set to Never Generate, whose files delete leaves alone)
/// and is recycled rather than applied. Loading a project never goes through here, so settings
/// files restored from source control are kept.
/// </summary>
public class NewElementCodeSettingsService
{
    private readonly CodeOutputElementSettingsManager _settingsManager;
    private readonly IFileCommands _fileCommands;
    private readonly IOutputManager _outputManager;

    // ElementDuplicate fires just before the copy's ElementAdd.
    private ElementSave? _elementWithCopiedSettings;

    // Elements deleted from the open project. Adding one of these objects back (undoing its delete, redoing its add) is not a new element.
    private readonly HashSet<ElementSave> _deletedElements = new HashSet<ElementSave>(ReferenceEqualityComparer.Instance);

    public NewElementCodeSettingsService(
        CodeOutputElementSettingsManager settingsManager, IFileCommands fileCommands, IOutputManager outputManager)
    {
        _settingsManager = settingsManager;
        _fileCommands = fileCommands;
        _outputManager = outputManager;
    }

    public void HandleElementDuplicate(ElementSave source, ElementSave copy)
    {
        bool copied = false;
        try
        {
            copied = _settingsManager.CopySettings(source, copy);
        }
        catch (UnreadableCodeSettingsException exception)
        {
            _outputManager.AddError($"\"{copy.Name}\" starts from default code settings. {exception.Message}");
        }
        _elementWithCopiedSettings = copied ? copy : null;
    }

    public void HandleElementDelete(ElementSave element) => _deletedElements.Add(element);

    /// <summary>Forgets the deleted elements of the previous project.</summary>
    public void HandleProjectLoaded() => _deletedElements.Clear();

    public void HandleElementAdd(ElementSave element)
    {
        // A deleted element added back (undoing its delete) brings its own settings, as a duplicate does.
        if (_deletedElements.Remove(element))
        {
            return;
        }

        bool hasCopiedSettings = element == _elementWithCopiedSettings;
        _elementWithCopiedSettings = null;
        if (hasCopiedSettings)
        {
            return;
        }

        FilePath? settingsFile = _settingsManager.GetCodeSettingsFilePath(element);
        if (settingsFile?.Exists() != true)
        {
            return;
        }

        try
        {
            _fileCommands.MoveToRecycleBin(settingsFile);
            _outputManager.AddOutput(
                $"Moved leftover code settings file \"{settingsFile.FullPath}\" to the recycle bin; the new element \"{element.Name}\" starts from default code settings.");
        }
        catch (Exception exception)
        {
            _outputManager.AddError(
                $"Could not remove leftover code settings file \"{settingsFile.FullPath}\", so the new element \"{element.Name}\" uses its settings: {exception.Message}");
        }
    }
}
