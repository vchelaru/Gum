using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.StateAnimation.SaveClasses;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices;

/// <summary>
/// Reports animation keyframes that reference a state which no longer exists on the element. Runs as
/// part of the headless per-element error pass (via <see cref="IAdditionalErrorSource"/>), so the
/// error surfaces on project open and on edits — not only when the State Animation plugin's view
/// model happens to hold the element. See issue #3293.
/// </summary>
/// <remarks>
/// Currently validates state keyframes (<c>AnimationSave.States</c>). Sub-animation references
/// (<c>AnimationSave.Animations</c>) are not yet validated here.
/// </remarks>
public class AnimationKeyframeErrorSource : IAdditionalErrorSource
{
    private readonly IElementAnimationsProvider _animationsProvider;

    public AnimationKeyframeErrorSource(IElementAnimationsProvider animationsProvider)
    {
        _animationsProvider = animationsProvider;
    }

    /// <inheritdoc/>
    public IEnumerable<ErrorResult> GetErrors(ElementSave element, GumProjectSave project)
    {
        ElementAnimationsSave? animations;
        try
        {
            animations = _animationsProvider.GetAnimationsFor(element, project);
        }
        catch (Exception exception)
        {
            // Whatever the reader threw, it is an error to show, not an exception that disables the Errors tab.
            return
            [
                new ErrorResult
                {
                    ElementName = element.Name,
                    Code = "GUM0042",
                    Message = $"The animation file could not be read: {exception.Message}",
                    Severity = ErrorSeverity.Error
                }
            ];
        }

        return animations == null ? [] : GetKeyframeErrors(element, animations, project);
    }

    private IEnumerable<ErrorResult> GetKeyframeErrors(ElementSave element, ElementAnimationsSave animations, GumProjectSave project)
    {
        foreach (AnimationSave animation in animations.Animations)
        {
            foreach (ErrorResult error in GetNamelessKeyframeErrors(element, animation))
            {
                yield return error;
            }

            foreach (AnimatedStateSave keyframe in animation.States)
            {
                if (!string.IsNullOrEmpty(keyframe.StateName) && !AnimationStateLookup.StateExists(keyframe.StateName, element))
                {
                    yield return new ErrorResult
                    {
                        ElementName = element.Name,
                        Message = $"Animation \"{animation.Name}\" keyframe at time {keyframe.Time} " +
                                  $"references state \"{keyframe.StateName}\" which does not exist.",
                        Severity = ErrorSeverity.Error,
                        Code = "GUM0043",
                        Details = new KeyframeMissingStateDetails
                        {
                            AnimationName = animation.Name,
                            Time = keyframe.Time,
                            StateName = keyframe.StateName
                        }
                    };
                }
            }

            foreach (AnimationReferenceSave keyframe in animation.Animations)
            {
                if (!string.IsNullOrEmpty(keyframe.Name) && !SubAnimationExists(keyframe, element, animations, project))
                {
                    yield return new ErrorResult
                    {
                        ElementName = element.Name,
                        Message = $"Animation \"{animation.Name}\" keyframe at time {keyframe.Time} " +
                                  $"plays animation \"{keyframe.Name}\" which does not exist.",
                        Severity = ErrorSeverity.Error,
                        Code = "GUM0044",
                        Details = new KeyframeMissingAnimationDetails
                        {
                            AnimationName = animation.Name,
                            Time = keyframe.Time,
                            MissingAnimationName = keyframe.Name
                        }
                    };
                }
            }
        }
    }

    // A warning, since the keyframe does nothing at run time and an error would stop code generation for the element.
    private static IEnumerable<ErrorResult> GetNamelessKeyframeErrors(ElementSave element, AnimationSave animation)
    {
        IEnumerable<(string Kind, float Time)> nameless = animation.States
            .Where(keyframe => string.IsNullOrEmpty(keyframe.StateName)).Select(keyframe => ("state", keyframe.Time))
            .Concat(animation.Animations.Where(keyframe => string.IsNullOrEmpty(keyframe.Name)).Select(keyframe => ("animation", keyframe.Time)))
            .Concat(animation.Events.Where(keyframe => string.IsNullOrEmpty(keyframe.Name)).Select(keyframe => ("event", keyframe.Time)));

        return nameless.Select(keyframe => new ErrorResult
        {
            ElementName = element.Name,
            Message = $"Animation \"{animation.Name}\" keyframe at time {keyframe.Time} names no {keyframe.Kind}, so it does nothing.",
            Severity = ErrorSeverity.Warning,
            Code = "GUM0057",
            Details = new NamelessKeyframeDetails { AnimationName = animation.Name, Time = keyframe.Time, Kind = keyframe.Kind }
        });
    }

    /// <summary>
    /// Mirrors the State Animation plugin's reference resolution: "Animation" is one of the element's
    /// own animations; "Instance.Animation" is one of the instance's element's animations.
    /// </summary>
    private bool SubAnimationExists(AnimationReferenceSave keyframe, ElementSave element, ElementAnimationsSave ownAnimations, GumProjectSave project)
    {
        if (string.IsNullOrEmpty(keyframe.SourceObject))
        {
            return ownAnimations.Animations.Any(item => item.Name == keyframe.RootName);
        }

        InstanceSave? instance = element.Instances.FirstOrDefault(item => item.Name == keyframe.SourceObject);
        ElementSave? instanceElement = instance == null ? null : project.AllElements.FirstOrDefault(item => item.Name == instance.BaseType);
        if (instanceElement == null)
        {
            return false;
        }
        ElementAnimationsSave? instanceAnimations;
        try
        {
            instanceAnimations = _animationsProvider.GetAnimationsFor(instanceElement, project);
        }
        catch (Exception)
        {
            // The instance element's own check reports its unreadable file; a keyframe into it
            // cannot be judged, so it is not also reported as missing.
            return true;
        }
        return instanceAnimations?.Animations.Any(item => item.Name == keyframe.RootName) == true;
    }
}
