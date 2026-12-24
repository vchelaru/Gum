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
            UpdateAnimationFileReference(element, save);
        }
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
