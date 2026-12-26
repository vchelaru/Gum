using Gum.DataTypes;
using Gum.StateAnimation.SaveClasses;

namespace Gum.ProjectServices.Editing;

// The animation file and code settings beside an element, for the operations that remove the element or its instances.
public partial class ProjectEditService
{
    // Animation operations and renames cannot be in one file, so an element's animations are held in one place or the other.
    private bool _editsAnimations;

    private ElementAnimationsSave? GetAnimations(GumProjectSave project, ElementSave element) =>
        _editsAnimations ? _pendingAnimations.GetForEdit(element, project) : _pendingFiles.GetAnimationsFor(element, project);

    private void RemoveKeyframesPlaying(GumProjectSave project, ElementSave element, string instanceName)
    {
        if (_editsAnimations)
        {
            ElementAnimationFiles.RemoveKeyframesPlaying(_pendingAnimations.GetForEdit(element, project), instanceName);
        }
        else
        {
            _pendingFiles.InstanceRemoved(element, instanceName);
        }
    }

    private void RemoveSidecars(ElementSave element)
    {
        if (_pendingFiles.ElementRemoved(element) is { } animationFile)
        {
            _pendingAnimations.SidecarRemoved(animationFile);
        }
    }

    // A new element lists the animation file already at its name, which can be one a removed element leaves until the save.
    private void UnlistRemovedSidecar(GumProjectSave project, ElementSave added)
    {
        if (_pendingAnimations.IsRemoved(added, project))
        {
            ElementAnimationFiles.UpdateReference(added, project, hasAnimations: false);
        }
    }
}
