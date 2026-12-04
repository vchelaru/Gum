using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.StateAnimation.SaveClasses;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Writes an element's <c>.ganx</c> fixture through the tool's own serializer and lists it on the element, as a
/// tool-saved project has it. A hand-written file differs from what the tool saves (line endings, encoding), so a
/// scenario that snapshots the project and later compares it with a tool-saved file would report a difference the
/// user never made.
/// </summary>
internal static class AnimationFixtures
{
    /// <summary>Writes <paramref name="element"/>'s animation file with one animation holding one keyframe on <paramref name="stateName"/>.</summary>
    public static void Write(ToolProjectFixture project, ElementSave element, string animationName, string stateName)
    {
        AnimationSave animation = new AnimationSave { Name = animationName };
        animation.States.Add(new AnimatedStateSave { StateName = stateName, Time = 0 });
        Save(project, element, animation);
    }

    /// <summary>Writes <paramref name="element"/>'s animation file with one animation that plays <paramref name="referencedAnimation"/> (<c>Instance.Animation</c>) at time 0.</summary>
    public static void WriteSubAnimation(ToolProjectFixture project, ElementSave element, string animationName, string referencedAnimation)
    {
        AnimationSave animation = new AnimationSave { Name = animationName };
        animation.Animations.Add(new AnimationReferenceSave { Name = referencedAnimation, Time = 0 });
        Save(project, element, animation);
    }

    private static void Save(ToolProjectFixture project, ElementSave element, AnimationSave animation)
    {
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(animation);
        project.WriteAnimations(element, animations);
    }
}
