using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What removing a behavior took out of the project, with the positions it had, so
/// <see cref="BehaviorRemovalLogic.Restore"/> can put the same objects back where they were.
/// </summary>
/// <param name="Behavior">The removed behavior.</param>
/// <param name="BehaviorIndex">Its index in <see cref="GumProjectSave.Behaviors"/>.</param>
/// <param name="References">Each removed <see cref="BehaviorReference"/> with its index, in removal order.</param>
/// <param name="ElementReferences">
/// Each element that used the behavior, by name, with the removed reference and its index in the element's behaviors.
/// Elements are found by name on restore, since a reload of the same project replaces the element objects.
/// </param>
public record BehaviorRemoval(
    BehaviorSave Behavior,
    int BehaviorIndex,
    IReadOnlyList<(int Index, BehaviorReference Reference)> References,
    IReadOnlyList<(string ElementName, int Index, ElementBehaviorReference Reference)> ElementReferences);

/// <summary>
/// Removes a behavior from a project: the behavior, its project reference, and every element's reference to it. The data
/// change behind the tool's behavior delete. Deleting the behavior's file is left to the caller.
/// </summary>
public static class BehaviorRemovalLogic
{
    /// <summary>Removes <paramref name="behavior"/> and every reference to it from <paramref name="project"/>.</summary>
    public static BehaviorRemoval Remove(GumProjectSave project, BehaviorSave behavior)
    {
        string name = behavior.Name;
        List<(int, BehaviorReference)> references = new List<(int, BehaviorReference)>();
        for (int i = project.BehaviorReferences.Count - 1; i >= 0; i--)
        {
            if (project.BehaviorReferences[i].Name == name)
            {
                references.Insert(0, (i, project.BehaviorReferences[i]));
                project.BehaviorReferences.RemoveAt(i);
            }
        }

        int behaviorIndex = project.Behaviors.IndexOf(behavior);
        project.Behaviors.Remove(behavior);

        List<(string, int, ElementBehaviorReference)> elementReferences = new List<(string, int, ElementBehaviorReference)>();
        foreach (ElementSave element in project.AllElements)
        {
            int index = element.Behaviors.FindIndex(item => item.BehaviorName == name);
            if (index >= 0)
            {
                elementReferences.Add((element.Name, index, element.Behaviors[index]));
                element.Behaviors.RemoveAt(index);
            }
        }

        return new BehaviorRemoval(behavior, behaviorIndex, references, elementReferences);
    }

    /// <summary>
    /// Another behavior of <paramref name="project"/> whose name matches the removed behavior's the way behavior names
    /// are compared (case and spaces ignored), or null.
    /// </summary>
    public static BehaviorSave? FindNameConflict(GumProjectSave project, BehaviorRemoval removal)
    {
        NameRules rules = new NameRules();
        string name = rules.Standardize(removal.Behavior.Name);
        return project.Behaviors.FirstOrDefault(behavior => behavior != removal.Behavior && rules.Standardize(behavior.Name) == name);
    }

    /// <summary>
    /// Puts back what <see cref="Remove"/> removed, skipping an element that already references the behavior. Returns the
    /// elements whose behaviors it changed.
    /// </summary>
    public static IReadOnlyList<ElementSave> Restore(GumProjectSave project, BehaviorRemoval removal)
    {
        ElementRemovalLogic.Insert(project.Behaviors, removal.BehaviorIndex, removal.Behavior);
        foreach ((int index, BehaviorReference reference) in removal.References)
        {
            ElementRemovalLogic.Insert(project.BehaviorReferences, index, reference);
        }

        List<ElementSave> changed = new List<ElementSave>();
        foreach ((string elementName, int index, ElementBehaviorReference reference) in removal.ElementReferences)
        {
            // An element the same undo step also changed through its own snapshot (an instance deleted with the
            // behavior) already has its reference back.
            ElementSave? element = project.AllElements.FirstOrDefault(item => item.Name == elementName);
            if (element != null && !element.Behaviors.Any(item => item.BehaviorName == reference.BehaviorName))
            {
                ElementRemovalLogic.Insert(element.Behaviors, index, reference);
                changed.Add(element);
            }
        }
        return changed;
    }
}
