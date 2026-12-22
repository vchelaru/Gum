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
    private readonly IFileLocations _fileLocations;
    private readonly IProjectState _projectState;
    private readonly IPathCaseSensitivity _pathCaseSensitivity;
    private readonly FolderMover _folderMover;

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
        _fileLocations = fileLocations;
        _projectState = projectState;
        _pathCaseSensitivity = pathCaseSensitivity;
        _folderMover = new FolderMover(renameLogic, fileCommands, guiCommands, projectState, selectedState, undoManager, pathCaseSensitivity);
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
            _projectState.GumProjectSave is null)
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

        try
        {
            _folderMover.Move(new FolderMove(isScreens, rootForElement, oldFullPath.FullPath, newFullPath.FullPath), "rename", oldName, Value);
        }
        catch (Exception e)
        {
            Error = "Could not move the old folder." +
                $" Additional information: \n{e}";
            return;
        }

        base.OnAffirmative();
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
