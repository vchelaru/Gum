using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What removing an element took out of the project, with the positions it had, so <see cref="IElementRemovalLogic.RestoreElement"/>
/// can put the same objects back where they were.
/// </summary>
/// <param name="Element">The removed screen or component.</param>
/// <param name="ElementIndex">Its index in <see cref="GumProjectSave.Screens"/> or <see cref="GumProjectSave.Components"/>.</param>
/// <param name="Reference">Its removed reference, null when the project listed none.</param>
/// <param name="ReferenceIndex">The reference's index in the project's screen or component references.</param>
/// <param name="FavoriteIndex">Its index in <see cref="GumProjectSave.FavoriteComponents"/>, -1 when it was not a favorite.</param>
public record ElementRemoval(ElementSave Element, int ElementIndex, ElementReference? Reference, int ReferenceIndex, int FavoriteIndex);

/// <summary>
/// Removes Screens and Components from a project: the data change behind the tool's element delete, including
/// dropping a Component from the project's favorites. Also removes standard elements for <c>gumcli edit</c>'s
/// removeStandard. Deleting the element's file is left to the caller, after the project saves.
/// </summary>
public interface IElementRemovalLogic
{
    /// <summary>
    /// Removes <paramref name="element"/> and its reference from <paramref name="project"/>. Returns false, and
    /// changes nothing, for a standard element, which is never removed.
    /// </summary>
    bool RemoveElement(GumProjectSave project, ElementSave element);

    /// <summary>
    /// As <see cref="RemoveElement"/>, returning what was removed and where, or null for a standard element.
    /// </summary>
    ElementRemoval? RemoveElementRestorably(GumProjectSave project, ElementSave element);

    /// <summary>
    /// Removes <paramref name="standard"/> and its reference from <paramref name="project"/>. Kept apart from
    /// <see cref="RemoveElement"/>, which the tool's delete relies on to leave standards alone. Nothing checks
    /// whether an instance or base type still uses the standard; callers report that as an error afterwards.
    /// </summary>
    void RemoveStandardElement(GumProjectSave project, StandardElementSave standard);

    /// <summary>Puts back what <see cref="RemoveElementRestorably"/> removed, at the indexes it had.</summary>
    void RestoreElement(GumProjectSave project, ElementRemoval removal);

    /// <summary>
    /// Another element of <paramref name="project"/> whose name matches the removed element's the way element names are
    /// compared (case and spaces ignored), or null. Restoring next to it would give the project two elements with one name.
    /// </summary>
    ElementSave? FindNameConflict(GumProjectSave project, ElementRemoval removal);
}

/// <inheritdoc/>
public class ElementRemovalLogic : IElementRemovalLogic
{
    /// <inheritdoc/>
    public bool RemoveElement(GumProjectSave project, ElementSave element) =>
        RemoveElementRestorably(project, element) != null;

    /// <inheritdoc/>
    public ElementRemoval? RemoveElementRestorably(GumProjectSave project, ElementSave element)
    {
        if (element is ScreenSave screen)
        {
            int index = project.Screens.IndexOf(screen);
            (ElementReference? reference, int referenceIndex) = RemoveReference(element.Name, project.ScreenReferences);
            project.Screens.Remove(screen);
            return new ElementRemoval(element, index, reference, referenceIndex, FavoriteIndex: -1);
        }
        if (element is ComponentSave component)
        {
            int index = project.Components.IndexOf(component);
            (ElementReference? reference, int referenceIndex) = RemoveReference(element.Name, project.ComponentReferences);
            int favoriteIndex = project.FavoriteComponents?.IndexOf(component.Name) ?? -1;
            FavoriteComponentList.Remove(project, component.Name);
            project.Components.Remove(component);
            return new ElementRemoval(element, index, reference, referenceIndex, favoriteIndex);
        }
        return null;
    }

    /// <inheritdoc/>
    public void RemoveStandardElement(GumProjectSave project, StandardElementSave standard)
    {
        RemoveReference(standard.Name, project.StandardElementReferences);
        project.StandardElements.Remove(standard);
    }

    /// <inheritdoc/>
    public void RestoreElement(GumProjectSave project, ElementRemoval removal)
    {
        if (removal.Element is ScreenSave screen)
        {
            Insert(project.Screens, removal.ElementIndex, screen);
            RestoreReference(project.ScreenReferences, removal);
        }
        else if (removal.Element is ComponentSave component)
        {
            Insert(project.Components, removal.ElementIndex, component);
            RestoreReference(project.ComponentReferences, removal);
            if (removal.FavoriteIndex >= 0)
            {
                Insert(project.FavoriteComponents, removal.FavoriteIndex, component.Name);
            }
        }
    }

    /// <inheritdoc/>
    public ElementSave? FindNameConflict(GumProjectSave project, ElementRemoval removal)
    {
        NameRules rules = new NameRules();
        string name = rules.Standardize(removal.Element.Name);
        return project.AllElements.FirstOrDefault(element => element != removal.Element && rules.Standardize(element.Name) == name);
    }

    private static (ElementReference? Reference, int Index) RemoveReference(string name, List<ElementReference> references)
    {
        int index = references.FindIndex(item => item.Name == name);
        if (index < 0)
        {
            return (null, -1);
        }
        ElementReference reference = references[index];
        references.RemoveAt(index);
        return (reference, index);
    }

    private static void RestoreReference(List<ElementReference> references, ElementRemoval removal)
    {
        if (removal.Reference != null)
        {
            Insert(references, removal.ReferenceIndex, removal.Reference);
        }
    }

    // A list that is shorter than when the item was removed appends it.
    internal static void Insert<T>(List<T> list, int index, T item) =>
        list.Insert(System.Math.Min(index, list.Count), item);
}
