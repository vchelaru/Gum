using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using Gum.StateAnimation.SaveClasses;
using StateAnimationPlugin.ViewModels;
using System;
using System.IO;
using System.Runtime.CompilerServices;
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
        KnownFile known = ReadFile(element);
        return known.Contents == null ? null : Parse(known.Contents, known.IsJson);
    }

    /// <inheritdoc/>
    public AnimationSaveResult Save(ElementAnimationsViewModel viewModel)
    {
        ElementSave? currentElement = _selectedState.SelectedElement;
        if (currentElement == null)
        {
            return AnimationSaveResult.Saved;
        }
        KnownFile known = ReadFile(currentElement);
        if (!known.IsUnreadable && known.HasBecomeReadable)
        {
            return AnimationSaveResult.ReadableSinceLoad;
        }
        AnimationSaveResult result = Write(currentElement, viewModel.ToSave(), (path, save) => save.Save(path));
        if (result == AnimationSaveResult.Saved)
        {
            // The file no longer holds a change made on disk before this.
            known.HasChanged = false;
        }
        return result;
    }

    /// <inheritdoc/>
    public AnimationSaveResult SaveElementAnimations(ElementSave element, ElementAnimationsSave save, bool updateElement = true) =>
        Write(element, save, ElementAnimationFiles.WriteOrDelete, updateElement);

    // Every write goes through here, so a file that cannot be read is never written over.
    private AnimationSaveResult Write(ElementSave element, ElementAnimationsSave save, Action<string, ElementAnimationsSave> write, bool updateElement = true)
    {
        KnownFile known = ReadFile(element);
        if (known.IsUnreadable)
        {
            return known.IsInUse ? AnimationSaveResult.CannotOpen : AnimationSaveResult.CannotRead;
        }
        if (_animationFilePathService.GetAbsoluteAnimationFileNameFor(element) is { } file)
        {
            _fileWatchManager.IgnoreNextChangeUntil(file.FullPath);
            try
            {
                write(file.FullPath, save);
            }
            catch (Exception exception) when (FileOperationFailure.IsAccessFailure(exception))
            {
                // Otherwise the watcher takes the next change, by the program that holds the file, for this save.
                _fileWatchManager.RecordWrittenContent(file.FullPath);
                return AnimationSaveResult.CannotOpen;
            }
            bool hadChanged = known.HasChanged;
            ReadFile(element);
            known.HasChanged = hadChanged;
            if (updateElement)
            {
                UpdateAnimationFileReference(element, save);
            }
        }
        return AnimationSaveResult.Saved;
    }

    /// <inheritdoc/>
    public bool TakeDiskChange(ElementSave element)
    {
        KnownFile known = ReadFile(element);
        bool hasChanged = known.HasChanged;
        known.HasChanged = false;
        known.HasBecomeReadable = false;
        return hasChanged;
    }

    /// <inheritdoc/>
    public bool IsAnimationFileUnreadable(ElementSave element) => ReadFile(element).IsUnreadable;

    private KnownFile ReadFile(ElementSave element)
    {
        KnownFile known = _knownFiles.GetOrCreateValue(element);
        FilePath? file = _animationFilePathService.GetAbsoluteAnimationFileNameFor(element);
        byte[]? contents = null;
        bool isJson = file != null && ElementAnimationsSave.IsJsonFormat(file.FullPath);
        if (file?.Exists() == true)
        {
            try
            {
                contents = File.ReadAllBytes(file.FullPath);
                if (!AreSame(contents, known.Contents))
                {
                    Parse(contents, isJson);
                }
            }
            catch (Exception exception)
            {
                // The file is read again for every name check, but reported once.
                if (!known.IsUnreadable)
                {
                    _outputManager.AddError($"Could not read {file.FullPath}: {exception.Message}");
                }
                known.IsUnreadable = true;
                known.IsInUse = contents == null;
                // The first contents that can be read then are a change on disk.
                known.IsKnown = true;
                return known;
            }
        }

        bool isChanged = known.IsKnown && !AreSame(contents, known.Contents);
        known.HasChanged |= isChanged;
        known.HasBecomeReadable |= known.IsUnreadable && isChanged;
        known.IsUnreadable = false;
        known.IsInUse = false;
        known.IsKnown = true;
        known.Contents = contents;
        known.IsJson = isJson;
        return known;
    }

    private static bool AreSame(byte[]? first, byte[]? second) =>
        first == null || second == null ? first == second : first.AsSpan().SequenceEqual(second);

    private static ElementAnimationsSave Parse(byte[] contents, bool isJson)
    {
        using MemoryStream stream = new MemoryStream(contents);
        using StreamReader reader = new StreamReader(stream);
        ElementAnimationsSave? save = isJson
            ? GumAnimationJsonFileSerializer.DeserializeElementAnimations(reader.ReadToEnd())
            : FileManager.XmlDeserializeFromStream<ElementAnimationsSave>(stream);
        return save ?? throw new InvalidDataException("The file is empty");
    }

    /// <summary>What the element's animation file held when it could last be read.</summary>
    private sealed class KnownFile
    {
        /// <summary>False before Gum first looked at the file.</summary>
        public bool IsKnown;

        /// <summary>Null when there was no file, or none that could be read yet.</summary>
        public byte[]? Contents;

        public bool IsJson;

        /// <summary>Whether the contents changed on disk and <see cref="TakeDiskChange"/> has not told so yet.</summary>
        public bool HasChanged;

        /// <summary>
        /// Whether a file that could not be read turned out to hold something else than <see cref="Contents"/>, so that a tab
        /// loaded before does not show it. Until <see cref="TakeDiskChange"/>.
        /// </summary>
        public bool HasBecomeReadable;

        public bool IsUnreadable;

        /// <summary>Whether <see cref="IsUnreadable"/> is because the file could not be opened.</summary>
        public bool IsInUse;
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
