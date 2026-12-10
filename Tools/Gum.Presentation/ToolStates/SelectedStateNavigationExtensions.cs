using Gum.DataTypes;

namespace Gum.ToolStates;

public static class SelectedStateNavigationExtensions
{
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
