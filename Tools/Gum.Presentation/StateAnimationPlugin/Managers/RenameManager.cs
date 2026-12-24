using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ToolStates;
using Gum.StateAnimation.SaveClasses;
using StateAnimationPlugin.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace StateAnimationPlugin.Managers
{
    public class RenameManager : IRenameManager
    {
        private readonly IAnimationFilePathService _animationFilePathService;
        private readonly ISelectedState _selectedState;
        private readonly IOutputManager _outputManager;
        private readonly IAnimationCollectionViewModelManager _animationCollectionViewModelManager;
        private readonly IProjectManager _projectManager;

        public RenameManager(
            ISelectedState selectedState,
            IOutputManager outputManager,
            IAnimationFilePathService animationFilePathService,
            IAnimationCollectionViewModelManager animationCollectionViewModelManager,
            IProjectManager projectManager)
        {
            _selectedState = selectedState;
            _outputManager = outputManager;
            _animationFilePathService = animationFilePathService;
            _animationCollectionViewModelManager = animationCollectionViewModelManager;
            _projectManager = projectManager;
        }

        public void HandleRename(ElementSave elementSave, string oldName, ElementAnimationsViewModel viewModel)
        {
            if (elementSave == viewModel?.Element)
            {
                var oldFileName = _animationFilePathService.GetAbsoluteAnimationFileNameFor(oldName);
                var newFileName = _animationFilePathService.GetAbsoluteAnimationFileNameFor(elementSave);

                // save if we had an old file, or if there are any animations.
                // We still want to save if there are no animations because the
                // user may explicitly remove animations and we want that to save
                // so it can overwrite old files that might have animations.
                var shouldSave = oldFileName?.Exists() == true || viewModel.Animations.Count > 0;

                // A rename that only changes casing names the same physical file on Windows and
                // macOS, so deleting the "old" file after saving would delete the new one. Move it
                // to the new casing instead and skip the delete.
                var isCasingOnly = oldFileName != null && newFileName != null &&
                    SidecarFileMover.IsSameFileWithDifferentCase(oldFileName, newFileName);
                // Moved rather than written again, since a file that cannot be read is kept as it is.
                if (oldFileName?.Exists() == true && newFileName != null && (isCasingOnly || !newFileName.Exists()))
                {
                    SidecarFileMover.Move(oldFileName, newFileName);
                }

                // save the new:
                bool succeeded = false;
                try
                {
                    if(shouldSave)
                    {
                        // Before the save, which lists the new sidecar, so the element keeps one reference, not two.
                        _animationCollectionViewModelManager.RetargetAnimationFileReference(elementSave, oldName);
                        succeeded = _animationCollectionViewModelManager.Save(viewModel) == AnimationSaveResult.Saved;
                    }
                }
                catch
                {
                    succeeded = false;
                }

                if (succeeded && !isCasingOnly)
                {
                    if (oldFileName?.Exists() == true)
                    {
                        System.IO.File.Delete(oldFileName.FullPath);
                    }
                }
            }
            else // renaming an element that is not currently selected. See if it has an animation, and if so move it
            {
                var gumProject = _projectManager.GumProjectSave;
                if(gumProject == null)
                {
                    throw new InvalidOperationException("Renaming elements is not supported when a Gum project is null...how did this happen anyway?");
                }
                // A project that was never saved has no folder, so there is no animation file to move.
                if (gumProject.FullFileName is not { } projectFileName)
                {
                    return;
                }
                var projectDirectory = FileManager.GetDirectory(projectFileName);

                // Suffix follows the open project's own format so a .gumj project moves .ganj
                // rather than looking for a .ganx that doesn't exist (issue #4595).
                var suffix = ElementAnimationsSave.GetFileNameSuffix(GumProjectSave.IsJsonFormat(projectFileName));

                var oldFile = new FilePath( projectDirectory + elementSave.Subfolder + "/" + oldName + suffix);

                var newFile = new FilePath(projectDirectory + elementSave.Subfolder + "/" + elementSave.Name + suffix);

                // A file already at the destination belongs to some other element, so leave both
                // alone rather than overwriting animations that cannot be recovered.
                var isDestinationTaken = newFile.Exists() &&
                    !SidecarFileMover.IsSameFileWithDifferentCase(oldFile, newFile);

                if(oldFile.Exists() && !isDestinationTaken)
                {
                    SidecarFileMover.Move(oldFile, newFile);
                    // Only when the file moved: a sidecar left at the old name stays the element's.
                    _animationCollectionViewModelManager.RetargetAnimationFileReference(elementSave, oldName);
                }
            }
        }



        public void HandleRename(InstanceSave instanceSave, string oldName, ElementAnimationsViewModel viewModel)
        {
            var whatToLookFor = $"{oldName}.";

            foreach (var animation in viewModel.Animations)
            {
                foreach (var keyframe in animation.Keyframes)
                {
                    if(keyframe.AnimationName != null && keyframe.AnimationName.StartsWith(whatToLookFor, StringComparison.Ordinal))
                    {

                        var variable =
                            keyframe.AnimationName.Substring(whatToLookFor.Length);

                        keyframe.AnimationName =
                            instanceSave.Name + "." + variable; 
                    }
                }
            }

        }

        public void HandleRename(StateSave stateSave, string oldName, ElementAnimationsViewModel viewModel)
        {
            var parentCategory = _selectedState.SelectedElement?.Categories.FirstOrDefault(item => item.States.Contains(stateSave));

            string prefix = "";
            if(parentCategory != null)
            {
                prefix = parentCategory + "/";
            }

            oldName = prefix + oldName;

            foreach(var animation in viewModel.Animations)
            {
                foreach(var keyframe in animation.Keyframes)
                {
                    if(keyframe.StateName == oldName)
                    {
                        keyframe.StateName = prefix + stateSave.Name;
                    }
                }
            }
        }

        public void HandleRename(StateSaveCategory category, string oldName, ElementAnimationsViewModel viewModel)
        {
            foreach (var animation in viewModel.Animations)
            {
                foreach (var keyframe in animation.Keyframes)
                {
                    if(keyframe.StateName != null && keyframe.StateName.StartsWith(oldName + "/"))
                    {
                        keyframe.StateName = category.Name + "/" + FileManager.RemovePath(keyframe.StateName);
                    }
                }
            }
        }

        public void HandleRename(AnimationViewModel animationViewModel, string oldAnimationName,
            IEnumerable<AnimationViewModel> animations)
        {
            foreach (var keyframe in animations.SelectMany(item => item.Keyframes))
            {
                if (keyframe.AnimationName == oldAnimationName)
                {
                    keyframe.AnimationName = animationViewModel.Name;
                }
            }
        }

        public void RenameAnimationReferencesInOtherElements(ElementSave element, string oldAnimationName, string newAnimationName)
        {
            // Unfortunately we have to jump out of the view model and
            // look at any object where this is an instance, and see if
            // its animation is referenced.
            var elementsReferencingThis = ObjectFinder.Self.GetElementsReferencing(element);


            foreach (var elementReferencing in elementsReferencingThis)
            {
                bool didChange = false;

                if (_animationCollectionViewModelManager.GetElementAnimationsSave(elementReferencing) is { } animationSave)
                {
                    try
                    {
                        var potentialAnimations = animationSave.Animations
                            .SelectMany(item => item.Animations)
                            .Where(item =>!string.IsNullOrEmpty(item.SourceObject)
                                        && item.RootName == oldAnimationName);

                        foreach (var animationReference in potentialAnimations)
                        {
                            var instance = elementReferencing.GetInstance(animationReference.SourceObject);
                            if(instance != null)
                            {
                                // Is the instance this?
                                var instanceElement = ObjectFinder.Self.GetElementSave(instance);
                                if(instanceElement == element)
                                {
                                    didChange = true;
                                    animationReference.Name = animationReference.SourceObject + "." + newAnimationName;
                                }
                            }
                        }

                        if(didChange)
                        {
                            AnimationSaveResult result = _animationCollectionViewModelManager.SaveElementAnimations(
                                elementReferencing, animationSave, updateElement: false);
                            if (result == AnimationSaveResult.CannotOpen)
                            {
                                _outputManager.AddError($"The animations of \"{elementReferencing.Name}\" still play \"{oldAnimationName}\" " +
                                    "because their file cannot be written. It may be in use by another program");
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        _outputManager.AddError(e.ToString());
                    }
                }
            }
        }
    }
}
