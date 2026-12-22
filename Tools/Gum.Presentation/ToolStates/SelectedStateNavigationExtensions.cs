using Gum.DataTypes;
using Gum.DataTypes.Variables;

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
