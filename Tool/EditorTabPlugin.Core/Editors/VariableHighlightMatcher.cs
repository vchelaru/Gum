using System.Collections.Generic;
using Gum.ToolStates;

namespace Gum.Wireframe.Editors;

/// <summary>
/// Finds the canvas objects whose variable is highlighted in the Variables tab, for canvas visuals
/// that show what a hovered or focused row changes.
/// </summary>
public class VariableHighlightMatcher
{
    private readonly IVariableHighlightState _highlightState;

    public VariableHighlightMatcher(IVariableHighlightState highlightState)
    {
        _highlightState = highlightState;
    }

    /// <summary>
    /// Adds to <paramref name="results"/> each selected object, or object inside one, whose
    /// <paramref name="rootVariableName"/> is highlighted. Inner objects count because an exposed
    /// variable highlights the instance inside the component that owns it.
    /// </summary>
    public void AddHighlighted(IEnumerable<GraphicalUiElement> selectedObjects, string rootVariableName, List<GraphicalUiElement> results)
    {
        if (!_highlightState.HasHighlight)
        {
            return;
        }
        foreach (GraphicalUiElement selected in selectedObjects)
        {
            AddHighlightedRecursively(selected, rootVariableName, results);
        }
    }

    private void AddHighlightedRecursively(GraphicalUiElement element, string rootVariableName, List<GraphicalUiElement> results)
    {
        if (_highlightState.IsHighlighted(element.Tag, rootVariableName) && !results.Contains(element))
        {
            results.Add(element);
        }
        IList<GraphicalUiElement> contained = element.ContainedElements;
        for (int i = 0; i < contained.Count; i++)
        {
            AddHighlightedRecursively(contained[i], rootVariableName, results);
        }
    }
}
