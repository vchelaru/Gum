using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using Gum.StateAnimation.SaveClasses;
using StateAnimationPlugin.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ToolsUtilities;

namespace StateAnimationPlugin.Managers;

/// <summary>
/// Loads and saves an element's animations, bridging the on-disk <see cref="ElementAnimationsSave"/>
/// and the editable <see cref="ElementAnimationsViewModel"/>. Instantiated by
/// <see cref="MainStateAnimationPlugin"/>; not an app-wide service.
/// </summary>
public class AnimationCollectionViewModelManager : IAnimationCollectionViewModelManager
{
    private readonly IAnimationFilePathService _animationFilePathService;
    private readonly ISelectedState _selectedState;
    private readonly IFileWatchManager _fileWatchManager;
    private readonly Func<ElementAnimationsViewModel> _animationVmFactory;
    private readonly IOutputManager _outputManager;
    private readonly IProjectManager _projectManager;
    private readonly IFileCommands _fileCommands;
    private readonly HashSet<(string File, DateTime WrittenAt)> _reportedFiles = new HashSet<(string File, DateTime WrittenAt)>();
    // By element, not path: a rename moves the file.
    private readonly ConditionalWeakTable<ElementSave, KnownFile> _knownFiles = new ConditionalWeakTable<ElementSave, KnownFile>();

    public AnimationCollectionViewModelManager(
        ISelectedState selectedState,
        IOutputManager outputManager,
        IFileWatchManager fileWatchManager,
        IAnimationFilePathService animationFilePathService,
        Func<ElementAnimationsViewModel> animationVmFactory,
        IProjectManager projectManager,
        IFileCommands fileCommands)
    {
        _selectedState = selectedState;
        _outputManager = outputManager;
        _fileWatchManager = fileWatchManager;
        _animationFilePathService = animationFilePathService;
        _animationVmFactory = animationVmFactory;
        _projectManager = projectManager;
        _fileCommands = fileCommands;
    }

    /// <inheritdoc/>
    public ElementAnimationsViewModel? GetAnimationCollectionViewModel(ElementSave? element)
    {
        if (element == null)
        {
            return null;
        }

        ElementAnimationsViewModel toReturn = _animationVmFactory();

        if (GetElementAnimationsSave(element) is { } model)
        {
            toReturn.LoadFromSave(model, element);
        }

        toReturn.Element = element;

        return toReturn;
    }

    /// <inheritdoc/>
    public ElementAnimationsSave? GetElementAnimationsSave(ElementSave element)
    {
        ElementAnimationsSave? model = null;
        var fileName = _animationFilePathService.GetAbsoluteAnimationFileNameFor(element);

        NoteFileRead(element);
        if (fileName?.Exists() == true)
        {
            try
            {
                model = ElementAnimationsSave.Load(fileName.FullPath);
            }
            catch (Exception exception)
            {
                // The file is read again for every name check, so each broken version is reported once.
                if (_reportedFiles.Add((fileName.FullPath, File.GetLastWriteTimeUtc(fileName.FullPath))))
                {
                    _outputManager.AddError($"Could not read {fileName.FullPath}: {exception.Message}");
                }
            }
        }

        return model;
    }

    /// <inheritdoc/>
    public void Save(ElementAnimationsViewModel viewModel)
    {
        var currentElement = _selectedState.SelectedElement;

        if (currentElement == null)
        {
            return;
        }

        var fileName = _animationFilePathService.GetAbsoluteAnimationFileNameFor(currentElement);

        if (fileName != null)
        {
            var save = viewModel.ToSave();

            _fileWatchManager.IgnoreNextChangeUntil(fileName.FullPath);
            save.Save(fileName.FullPath);
            NoteFileWritten(currentElement);
            // The file no longer holds a change made on disk before this.
            _knownFiles.GetOrCreateValue(currentElement).HasChanged = false;
            UpdateAnimationFileReference(currentElement, save);
        }
    }

    /// <inheritdoc/>
    public void SaveElementAnimations(ElementSave element, ElementAnimationsSave save)
    {
        var fileName = _animationFilePathService.GetAbsoluteAnimationFileNameFor(element);

        if (fileName != null)
        {
            _fileWatchManager.IgnoreNextChangeUntil(fileName.FullPath);
            ElementAnimationFiles.WriteOrDelete(fileName.FullPath, save);
            NoteFileWritten(element);
            UpdateAnimationFileReference(element, save);
        }
    }

    /// <inheritdoc/>
    public bool TakeDiskChange(ElementSave element)
    {
        NoteFileRead(element);
        KnownFile known = _knownFiles.GetOrCreateValue(element);
        bool hasChanged = known.HasChanged;
        known.HasChanged = false;
        return hasChanged;
    }

    /// <inheritdoc/>
    public void NoteFileRead(ElementSave element)
    {
        KnownFile known = _knownFiles.GetOrCreateValue(element);
        string contents = GetContentsHash(element);
        known.HasChanged |= known.ContentsHash != null && known.ContentsHash != contents;
        known.ContentsHash = contents;
    }

    /// <inheritdoc/>
    public void NoteFileWritten(ElementSave element) =>
        _knownFiles.GetOrCreateValue(element).ContentsHash = GetContentsHash(element);

    /// <inheritdoc/>
    public bool IsAnimationFileUnreadable(ElementSave element) =>
        _animationFilePathService.GetAbsoluteAnimationFileNameFor(element)?.Exists() == true && GetElementAnimationsSave(element) == null;

    // Empty when there is no file.
    private string GetContentsHash(ElementSave element)
    {
        FilePath? file = _animationFilePathService.GetAbsoluteAnimationFileNameFor(element);
        if (file?.Exists() != true)
        {
            return "";
        }
        try
        {
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullPath)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "unreadable";
        }
    }

    private sealed class KnownFile
    {
        /// <summary>Null before the tool has read or written the file.</summary>
        public string? ContentsHash;

        public bool HasChanged;
    }

    /// <inheritdoc/>
    public void RetargetAnimationFileReference(ElementSave element, string oldName)
    {
        if (_projectManager.GumProjectSave is { } project &&
            ElementAnimationFiles.RetargetReference(element, project, oldName))
        {
            _fileCommands.TryAutoSaveElement(element);
        }
    }

    // Keeps the element's AnimationFiles list in step with its sidecar (#7981), saving the element when it changed.
    private void UpdateAnimationFileReference(ElementSave element, ElementAnimationsSave save)
    {
        if (_projectManager.GumProjectSave is { } project &&
            ElementAnimationFiles.UpdateReference(element, project, hasAnimations: save.Animations.Count > 0))
        {
            _fileCommands.TryAutoSaveElement(element);
        }
    }
}
