using System;
using System.Collections.Generic;

namespace Gum.ToolStates;

/// <summary>
/// A variable highlighted outside the canvas: <paramref name="Owner"/> is the <c>InstanceSave</c>, or the
/// <c>ElementSave</c> for the element's own variable, matched by reference against a canvas object's Tag.
/// </summary>
public sealed record HighlightedVariable(object Owner, string RootVariableName);

/// <summary>
/// The variables the user is pointing at or editing outside the canvas (Variables tab rows), so canvas
/// visuals can show what they change. One hover slot and one focus slot, each set by one source (a row);
/// both count at once.
/// </summary>
public interface IVariableHighlightState
{
    /// <summary>Whether either slot holds a variable.</summary>
    bool HasHighlight { get; }

    /// <summary>Raised when either slot changes.</summary>
    event Action? Changed;

    void SetHovered(object source, IReadOnlyList<HighlightedVariable> variables);

    /// <summary>Empties the hover slot, if <paramref name="source"/> set it.</summary>
    void ClearHovered(object source);

    void SetFocused(object source, IReadOnlyList<HighlightedVariable> variables);

    /// <summary>Empties the focus slot, if <paramref name="source"/> set it.</summary>
    void ClearFocused(object source);

    /// <summary>Whether the hovered or focused variables include <paramref name="rootVariableName"/> on <paramref name="owner"/>.</summary>
    bool IsHighlighted(object? owner, string rootVariableName);
}

/// <inheritdoc/>
public sealed class VariableHighlightState : IVariableHighlightState
{
    private object? _hoverSource;
    private IReadOnlyList<HighlightedVariable> _hovered = Array.Empty<HighlightedVariable>();
    private object? _focusSource;
    private IReadOnlyList<HighlightedVariable> _focused = Array.Empty<HighlightedVariable>();

    /// <inheritdoc/>
    public bool HasHighlight => _hovered.Count > 0 || _focused.Count > 0;

    /// <inheritdoc/>
    public event Action? Changed;

    /// <inheritdoc/>
    public void SetHovered(object source, IReadOnlyList<HighlightedVariable> variables)
    {
        _hoverSource = source;
        _hovered = variables;
        Changed?.Invoke();
    }

    /// <inheritdoc/>
    public void ClearHovered(object source)
    {
        if (_hoverSource != source)
        {
            return;
        }
        _hoverSource = null;
        _hovered = Array.Empty<HighlightedVariable>();
        Changed?.Invoke();
    }

    /// <inheritdoc/>
    public void SetFocused(object source, IReadOnlyList<HighlightedVariable> variables)
    {
        _focusSource = source;
        _focused = variables;
        Changed?.Invoke();
    }

    /// <inheritdoc/>
    public void ClearFocused(object source)
    {
        if (_focusSource != source)
        {
            return;
        }
        _focusSource = null;
        _focused = Array.Empty<HighlightedVariable>();
        Changed?.Invoke();
    }

    /// <inheritdoc/>
    public bool IsHighlighted(object? owner, string rootVariableName) =>
        Contains(_hovered, owner, rootVariableName) || Contains(_focused, owner, rootVariableName);

    // Canvas visuals ask this for every selected object each frame, so no LINQ.
    private static bool Contains(IReadOnlyList<HighlightedVariable> variables, object? owner, string rootVariableName)
    {
        for (int i = 0; i < variables.Count; i++)
        {
            if (ReferenceEquals(variables[i].Owner, owner) && variables[i].RootVariableName == rootVariableName)
            {
                return true;
            }
        }
        return false;
    }
}
