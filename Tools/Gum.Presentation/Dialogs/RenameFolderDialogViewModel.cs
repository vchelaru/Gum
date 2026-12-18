using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using ToolsUtilities;

namespace Gum.Dialogs;

public class RenameFolderDialogViewModel : GetUserStringDialogBaseViewModel
{
    public override string Title => "Rename Folder";
    public override string Message => "Enter new folder name:";
    
    private readonly INameVerifier _nameVerifier;
    private readonly IRenameLogic _renameLogic;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileLocations _fileLocations;
    private readonly IFileCommands _fileCommands;
    private readonly IProjectState _projectState;
    private readonly IPathCaseSensitivity _pathCaseSensitivity;
    private readonly IUndoManager _undoManager;
    private readonly ISelectedState _selectedState;

    public ITreeNode? FolderNode { get => Get<ITreeNode?>(); set => Set(value); }

    public RenameFolderDialogViewModel(
        INameVerifier nameVerifier,
        IRenameLogic renameLogic,
        IGuiCommands guiCommands,
        IFileLocations fileLocations,
        IFileCommands fileCommands,
        IProjectState projectState,
        IPathCaseSensitivity pathCaseSensitivity,
        IUndoManager undoManager,
        ISelectedState selectedState)
    {
        _nameVerifier = nameVerifier;
        _renameLogic = renameLogic;
        _guiCommands = guiCommands;
        _fileLocations = fileLocations;
        _fileCommands = fileCommands;
        _projectState = projectState;
        _pathCaseSensitivity = pathCaseSensitivity;
        _undoManager = undoManager;
        _selectedState = selectedState;
        PreSelect = true;

        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FolderNode))
            {
                Value = FolderNode?.Text;
            }
        };
    }

    public override void OnAffirmative()
    {
        // Folder nodes only have a path, and the project only exists, once the project is saved.
        if (FolderNode is null ||
            Value is null ||
            Error is not null ||
            FolderNode.GetFullFilePath() is not { } oldFullPath ||
            _projectState.GumProjectSave is not { } project)
        {
            return;
        }

        // see if it already exists. Where the file system ignores case (Windows, default macOS), a
        // rename that only changes casing (e.g. "GameMenuScreens" -> "gamemenuscreens") finds the
        // folder itself, so it isn't a collision. Where it doesn't (Linux), foo is its own folder.
        FilePath newFullPath = FileManager.GetDirectory(oldFullPath.FullPath) + Value + "\\";
        StringComparison pathComparison = _pathCaseSensitivity.GetComparison(oldFullPath.FullPath);
        bool isSameFolderDifferentCase =
            string.Equals(oldFullPath.FullPath, newFullPath.FullPath, pathComparison);
        if (!isSameFolderDifferentCase && Directory.Exists(newFullPath.FullPath))
        {
            Error = $"Folder {Value} already exists.";
            return;
        }

        bool isScreens = FolderNode.IsScreensFolderTreeNode();
        string rootForElement;
        if (isScreens)
        {
            rootForElement = _fileLocations.ScreensFolder;
        }
        else if (FolderNode.IsComponentsFolderTreeNode())
        {
            rootForElement = _fileLocations.ComponentsFolder;
        }
        else
        {
            Error = "Invalid root node.";
            return;
        }

        string oldName = FolderNode.Text;
        FolderNode.Text = Value;

        // One undo step, whose undo and redo run the same rename back and forth.
        using UndoLock undoLock = _undoManager.RequestLock();
        try
        {
            RenameFolder(isScreens, rootForElement, oldFullPath.FullPath, newFullPath.FullPath);
        }
        catch (Exception e)
        {
            Error = "Could not move the old folder." +
                $" Additional information: \n{e}";
            return;
        }
        string newName = Value;
        _undoManager.RecordProjectChange(
            () => RenameFolderAndSelect(isScreens, rootForElement, newFullPath.FullPath, oldFullPath.FullPath),
            () => RenameFolderAndSelect(isScreens, rootForElement, oldFullPath.FullPath, newFullPath.FullPath),
            $"Rename folder: {oldName} → {newName}",
            isUndo => !isSameFolderDifferentCase && Directory.Exists(isUndo ? oldFullPath.FullPath : newFullPath.FullPath)
                ? $"Can't {(isUndo ? "undo" : "redo")} the folder rename: a folder named {(isUndo ? oldName : newName)} exists."
                : null);

        base.OnAffirmative();
    }

    private void RenameFolderAndSelect(bool isScreens, string rootForElement, string oldFullPath, string newFullPath)
    {
        if (RenameFolder(isScreens, rootForElement, oldFullPath, newFullPath).FirstOrDefault() is { } first)
        {
            _selectedState.SelectedElement = first;
        }
    }

    // Renames every screen or component under the old folder (its file and the references to it), moves what else the
    // folder holds, and returns the renamed elements.
    private List<ElementSave> RenameFolder(bool isScreens, string rootForElement, string oldFullPath, string newFullPath)
    {
        // The project is open while its folders are renamed, undo and redo included.
        GumProjectSave project = _projectState.GumProjectSave!;
        StringComparison pathComparison = _pathCaseSensitivity.GetComparison(oldFullPath);
        string oldPathRelativeToElementsRoot = FileManager.MakeRelative(oldFullPath, rootForElement, preserveCase: true).Replace("\\", "/");
        string newPathRelativeToElementsRoot = FileManager.MakeRelative(newFullPath, rootForElement, preserveCase: true).Replace("\\", "/");

        // A copy, because the rename may reorder the project's lists.
        List<ElementSave> renamed = (isScreens ? project.Screens.Cast<ElementSave>() : project.Components)
            .Where(element => element.Name.StartsWith(oldPathRelativeToElementsRoot, pathComparison))
            .ToList();
        foreach (ElementSave element in renamed)
        {
            string oldElementName = element.Name;
            element.Name = newPathRelativeToElementsRoot + element.Name.Substring(oldPathRelativeToElementsRoot.Length);
            _renameLogic.HandleRename(element, (InstanceSave?)null, oldElementName, NameChangeAction.Move, askAboutRename: false);
        }

        _fileCommands.MoveDirectory(oldFullPath, newFullPath);
        _guiCommands.RefreshElementTreeView();
        return renamed;
    }

    protected override string? Validate(string? value)
    {
        if (FolderNode is null)
        {
            return "No folder selected";
        }

        if (FolderNode.Text == value) return null;

        return _nameVerifier.IsFolderNameValid(value, out var whyNotValid) ? base.Validate(value) : whyNotValid;
    }
}
