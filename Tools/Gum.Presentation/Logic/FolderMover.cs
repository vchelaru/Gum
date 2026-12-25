using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using ToolsUtilities;

namespace Gum.Logic;

/// <summary>
/// Moves or renames a folder of screens or components: its elements with the references to them, then everything else the
/// folder holds, as one undo step whose undo and redo run the same move back and forth.
/// </summary>
internal class FolderMover
{
    private readonly IRenameLogic _renameLogic;
    private readonly IFileCommands _fileCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IProjectState _projectState;
    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly IPathCaseSensitivity _pathCaseSensitivity;

    public FolderMover(IRenameLogic renameLogic,
        IFileCommands fileCommands,
        IGuiCommands guiCommands,
        IProjectState projectState,
        ISelectedState selectedState,
        IUndoManager undoManager,
        IPathCaseSensitivity pathCaseSensitivity)
    {
        _renameLogic = renameLogic;
        _fileCommands = fileCommands;
        _guiCommands = guiCommands;
        _projectState = projectState;
        _selectedState = selectedState;
        _undoManager = undoManager;
        _pathCaseSensitivity = pathCaseSensitivity;
    }

    /// <summary>Moves the folder and records the undo step. The caller has checked that the new folder doesn't exist.</summary>
    /// <param name="folder">The folder's old and new path, ending in a separator, and the kind of element it holds.</param>
    /// <param name="action">What the step and its refusal call the change: <c>rename</c> or <c>move</c>.</param>
    /// <param name="oldName">The name the step shows for the old folder.</param>
    /// <param name="newName">The name the step shows for the new folder.</param>
    /// <exception cref="Exception">The folder's other files could not be moved. Its elements have moved, and undo moves them back.</exception>
    public void Move(FolderMove folder, string action, string oldName, string newName)
    {
        using UndoLock undoLock = _undoManager.RequestLock();
        try
        {
            MoveElementsAndFiles(folder);
        }
        catch
        {
            // The elements that did move still need a step, or undo would restore only what else changed with them.
            if (ElementsIn(folder.IsScreens, folder.ElementsRoot, folder.NewPath).Count > 0)
            {
                _undoManager.RecordProjectChange(() => MoveElements(folder.Reversed()), () => MoveElements(folder),
                    Describe(action, oldName, newName), isUndo => WhyCannotMoveElements(isUndo ? folder.Reversed() : folder));
            }
            throw;
        }

        bool isSameFolderDifferentCase = string.Equals(folder.OldPath, folder.NewPath, _pathCaseSensitivity.GetComparison(folder.OldPath));
        _undoManager.RecordProjectChange(
            () => MoveAndSelect(folder.Reversed()),
            () => MoveAndSelect(folder),
            Describe(action, oldName, newName),
            isUndo => !isSameFolderDifferentCase && Directory.Exists(isUndo ? folder.OldPath : folder.NewPath)
                ? $"Can't {(isUndo ? "undo" : "redo")} the folder {action}: a folder named {(isUndo ? oldName : newName)} exists."
                : null);
    }

    private static string Describe(string action, string oldName, string newName) =>
        $"{char.ToUpperInvariant(action[0])}{action.Substring(1)} folder: {oldName} → {newName}";

    private void MoveAndSelect(FolderMove folder)
    {
        if (MoveElementsAndFiles(folder).FirstOrDefault() is { } first)
        {
            _selectedState.SelectedElement = first;
        }
    }

    private List<ElementSave> MoveElementsAndFiles(FolderMove folder)
    {
        List<ElementSave> moved = MoveElements(folder);
        _fileCommands.MoveDirectory(folder.OldPath, folder.NewPath);
        _guiCommands.RefreshElementTreeView();
        return moved;
    }

    private string? WhyCannotMoveElements(FolderMove folder) =>
        ElementsIn(folder.IsScreens, folder.ElementsRoot, folder.OldPath)
            .Select(element => ElementAnimationFiles.WhyCannotRename(element, element.Name, NameAfter(folder, element), _projectState.GumProjectSave!))
            .FirstOrDefault(whyNot => whyNot != null);

    private static string NameAfter(FolderMove folder, ElementSave element) =>
        (RelativeTo(folder.ElementsRoot, folder.NewPath) + element.Name.Substring(RelativeTo(folder.ElementsRoot, folder.OldPath).Length))
            .Replace("\\", "/");

    // Renames every element in the folder: its file and the references to it.
    private List<ElementSave> MoveElements(FolderMove folder)
    {
        List<ElementSave> elements = ElementsIn(folder.IsScreens, folder.ElementsRoot, folder.OldPath);
        foreach (ElementSave element in elements)
        {
            string oldElementName = element.Name;
            element.Name = NameAfter(folder, element);
            _renameLogic.HandleRename(element, (InstanceSave?)null, oldElementName, NameChangeAction.Move, askAboutRename: false);
        }
        return elements;
    }

    // A copy, because a rename may reorder the project's lists.
    private List<ElementSave> ElementsIn(bool isScreens, string elementsRoot, string folderPath)
    {
        // The project is open while its folders are moved, undo and redo included.
        GumProjectSave project = _projectState.GumProjectSave!;
        string prefix = RelativeTo(elementsRoot, folderPath);
        StringComparison pathComparison = _pathCaseSensitivity.GetComparison(folderPath);
        return (isScreens ? project.Screens.Cast<ElementSave>() : project.Components)
            .Where(element => element.Name.Replace("\\", "/").StartsWith(prefix, pathComparison))
            .ToList();
    }

    private static string RelativeTo(string elementsRoot, string folderPath) =>
        FileManager.MakeRelative(folderPath, elementsRoot, preserveCase: true).Replace("\\", "/");
}

/// <summary>A folder's move from one path to another.</summary>
/// <param name="IsScreens">Whether the folder holds screens rather than components.</param>
/// <param name="ElementsRoot">The project's Screens or Components folder.</param>
/// <param name="OldPath">The folder's full path before the move, ending in a separator.</param>
/// <param name="NewPath">The folder's full path after the move, ending in a separator.</param>
internal record FolderMove(bool IsScreens, string ElementsRoot, string OldPath, string NewPath)
{
    /// <summary>The move that puts the folder back.</summary>
    public FolderMove Reversed() => this with { OldPath = NewPath, NewPath = OldPath };
}
