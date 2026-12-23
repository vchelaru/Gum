using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ToolStates;

public static class SelectedStateNavigationExtensions
{
    /// <summary>
    /// The state to read or edit <paramref name="element"/>'s variables in: the selected state when
    /// <paramref name="element"/> is the selected element, else its default state. The selected state can belong to
    /// another element or a behavior, so code handed an element must not use it directly.
    /// </summary>
    public static StateSave? GetStateFor(this ISelectedState selectedState, ElementSave element) =>
        element == selectedState.SelectedElement ? selectedState.SelectedStateSave : element.DefaultState;

    /// <summary>The element to edit <paramref name="instance"/> in, or null for a behavior's instance, which has none.</summary>
    public static ElementSave? GetOwnerOf(this ISelectedState selectedState, InstanceSave instance) =>
        instance.ParentContainer ??
        (selectedState.SelectedElement is { } selected && selected.Instances.Contains(instance) ? selected : null);

    /// <summary>
    /// Whether every selected instance has <see cref="InstanceSave.Locked"/> on, so a canvas gesture has nothing to
    /// change. With some of them free, each gesture skips the locked ones.
    /// </summary>
    public static bool IsWholeSelectionLocked(this ISelectedState selectedState) =>
        selectedState.SelectedInstance?.Locked == true && selectedState.SelectedInstances.All(instance => instance.Locked);

    /// <summary>
    /// Whether <paramref name="variableName"/> is read-only in the Variables tab, so no other edit may write it either.
    /// False when there is no state to edit.
    /// </summary>
    /// <param name="selectedState">The selection, which says the edited state.</param>
    /// <param name="instance">The instance that is edited, or null for the selected element itself.</param>
    /// <param name="variableName">The name on that instance or element, such as <c>X</c>.</param>
    public static bool IsVariableLocked(this ISelectedState selectedState, InstanceSave? instance, string variableName) =>
        selectedState.GetVariableLocks(instance)?.IsLocked(variableName) == true;

    /// <summary>
    /// What is locked on <paramref name="instance"/>, or on the selected element when null. Null when there is no state to
    /// edit. Ask it instead of <see cref="IsVariableLocked"/> for several variables of one object.
    /// </summary>
    public static VariableLocks? GetVariableLocks(this ISelectedState selectedState, InstanceSave? instance)
    {
        ElementSave? element = instance == null ? selectedState.SelectedElement : selectedState.GetOwnerOf(instance);
        return element != null && selectedState.GetStateFor(element) is { } state ? new VariableLocks(element, instance, state) : null;
    }

    /// <summary>
    /// The selected instances of elements other than the selected one, which the canvas does not show. A
    /// behavior's instances are in no element and are left out.
    /// </summary>
    public static List<InstanceSave> GetSelectedInstancesOffCanvas(this ISelectedState selectedState) =>
        selectedState.SelectedInstances
            .Where(instance => instance.ParentContainer is { } owner && owner != selectedState.SelectedElement)
            .ToList();

    /// <summary>
    /// Jumps to <paramref name="instance"/> in <paramref name="element"/>, or to the element alone when
    /// <paramref name="instance"/> is null, as one selection change. Setting the element and then the
    /// instance would fire two selections, and the Back button would stop on the element in between.
    /// </summary>
    public static void SelectElementAndInstance(this ISelectedState selectedState, ElementSave element, InstanceSave? instance)
    {
        // Selecting an instance selects its element too.
        if (instance != null && selectedState.SelectedInstance != instance)
        {
            selectedState.SelectedInstance = instance;
        }
        if (selectedState.SelectedElement != element)
        {
            selectedState.SelectedElement = element;
        }
        if (instance == null && selectedState.SelectedInstance != null)
        {
            selectedState.SelectedInstance = null;
        }
    }
}
