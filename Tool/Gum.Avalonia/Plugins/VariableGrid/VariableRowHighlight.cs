using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Gum.PropertyGridHelpers;
using Gum.ToolStates;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Plugins.VariableGrid;

/// <summary>
/// Reports a Variables tab row to <see cref="IVariableHighlightState"/> while the pointer is over it
/// or a field in it has focus, so canvas visuals can show what the row changes.
/// </summary>
public class VariableRowHighlight
{
    private readonly IVariableHighlightState _highlightState;
    private readonly VariableHighlightResolver _resolver;
    private readonly ConditionalWeakTable<Border, Action> _clears = new ConditionalWeakTable<Border, Action>();

    public VariableRowHighlight(IVariableHighlightState highlightState, VariableHighlightResolver resolver)
    {
        _highlightState = highlightState;
        _resolver = resolver;
    }

    /// <summary>Reports <paramref name="row"/>, whose DataContext is its member, for as long as the row lives.</summary>
    public void Attach(Border row)
    {
        InstanceMember? watched = null;
        bool isHovered = false;
        bool isFocused = false;

        void Report()
        {
            if (isHovered)
            {
                _highlightState.SetHovered(row, VariablesOf(row.DataContext));
            }
            if (isFocused)
            {
                _highlightState.SetFocused(row, VariablesOf(row.DataContext));
            }
        }

        void Clear()
        {
            isHovered = false;
            isFocused = false;
            _highlightState.ClearHovered(row);
            _highlightState.ClearFocused(row);
        }

        row.PointerEntered += (_, _) =>
        {
            isHovered = true;
            Report();
        };
        row.PointerExited += (_, e) =>
        {
            // A drag inside the row (a label scrub, a slider) captures the pointer, and Avalonia then
            // reports the row as exited. The row stays hovered until that capture ends.
            if (e.Pointer.Captured is InputElement captured
                && (captured == row || row.IsVisualAncestorOf(captured)))
            {
                void HandleCaptureLost(object? sender, PointerCaptureLostEventArgs args)
                {
                    captured.PointerCaptureLost -= HandleCaptureLost;
                    // Pointer-over is recomputed after the capture ends; a row still under the pointer
                    // keeps its hover.
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (isHovered && !row.IsPointerOver)
                        {
                            isHovered = false;
                            _highlightState.ClearHovered(row);
                        }
                    });
                }
                captured.PointerCaptureLost += HandleCaptureLost;
                return;
            }
            isHovered = false;
            _highlightState.ClearHovered(row);
        };
        row.GotFocus += (_, _) =>
        {
            isFocused = true;
            Report();
        };
        row.LostFocus += (_, _) =>
        {
            isFocused = false;
            _highlightState.ClearFocused(row);
        };
        // A row rebuilt away (or hidden, see ClearWithin) under the pointer or focus gets no exit or
        // lost-focus event.
        row.DetachedFromVisualTree += (_, _) => Clear();
        _clears.AddOrUpdate(row, Clear);
        // A row re-pointed at another instance (a new selection) re-reports once the member names it;
        // Retargeting is raised before the member changes.
        void HandleRetargeting(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Report);
        row.DataContextChanged += (_, _) =>
        {
            if (watched != null)
            {
                watched.Retargeting -= HandleRetargeting;
            }
            Clear();
            watched = row.DataContext as InstanceMember;
            if (watched != null)
            {
                watched.Retargeting += HandleRetargeting;
            }
        };
    }

    /// <summary>Stops reporting the rows inside <paramref name="hidden"/>, a view the grid hid with its rows still in the tree.</summary>
    public void ClearWithin(Control hidden)
    {
        foreach (Border row in hidden.GetVisualDescendants().OfType<Border>())
        {
            if (_clears.TryGetValue(row, out Action? clear))
            {
                clear();
            }
        }
    }

    private IReadOnlyList<HighlightedVariable> VariablesOf(object? dataContext) => dataContext switch
    {
        StateReferencingInstanceMember member => Resolve(member) is { } variable ? new[] { variable } : Array.Empty<HighlightedVariable>(),
        // A multi-selection's row stands for the same variable on every selected object.
        MultiSelectInstanceMember multiSelect => multiSelect.InstanceMembers
            .OfType<StateReferencingInstanceMember>().Select(Resolve).OfType<HighlightedVariable>().ToArray(),
        _ => Array.Empty<HighlightedVariable>(),
    };

    private HighlightedVariable? Resolve(StateReferencingInstanceMember member) =>
        _resolver.Resolve(member.ElementSave, member.InstanceSave, member.RootVariableName);
}
