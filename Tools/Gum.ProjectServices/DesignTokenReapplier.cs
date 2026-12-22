using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Undo;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>
/// Re-applies the <c>VariableReferences</c> rows of every state that reads a design token, so the baked values follow
/// the token files (#8975). The tool runs it on project load and when a listed token file changes.
/// </summary>
public static class DesignTokenReapplier
{
    /// <summary>
    /// <see cref="Reapply(GumProjectSave, Func{ElementSave, GraphicalUiElement}?)"/> for a project that is not the open
    /// one: a token file may have changed while nothing had the project open, so token rows and the elements reading them
    /// bake the current values, as the tool's load does (#8975). Does nothing unless a resolver is installed (gumcli, the
    /// tool) and the project lists token files.
    /// </summary>
    internal static void ReapplyIfResolvable(GumProjectSave project)
    {
        if (!project.UsesDesignTokens || project.DesignTokenFiles.Count == 0 || ElementSaveExtensions.CustomResolveDesignTokens == null)
        {
            return;
        }
        // The resolver and the reader cascade read the project through ObjectFinder.
        using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = project }))
        {
            DesignTokenResolution.Invalidate();
            Reapply(project);
        }
    }

    /// <summary>
    /// Re-applies every element holding a token row (<see cref="Reapply(ElementSave)"/>), then the elements that read a
    /// changed one through an element path (<c>Width = Components/Styles.Width</c>), as an in-tool edit's cascade does.
    /// Returns the elements whose saved values changed. <paramref name="liveRootFor"/> gives an element's displayed tree
    /// for rows reading live layout, or null.
    /// </summary>
    public static IReadOnlyList<ElementSave> Reapply(GumProjectSave project, Func<ElementSave, GraphicalUiElement?>? liveRootFor = null)
    {
        List<ElementSave> changed = FindElementsWithTokenRows(project).Where(Reapply).ToList();
        VariableReferenceCascade cascade = new VariableReferenceCascade();
        foreach (ElementSave element in changed.ToList())
        {
            foreach (StoredValueChange change in cascade.ApplyToElementsReading(element, liveRootFor ?? (_ => null), isFullCommit: true).Changes)
            {
                if (!changed.Contains(change.Element))
                {
                    changed.Add(change.Element);
                }
            }
        }
        return changed;
    }

    /// <summary>The elements with a state holding a token row, the only ones a token file change can alter.</summary>
    public static IReadOnlyList<ElementSave> FindElementsWithTokenRows(GumProjectSave project) =>
        project.AllElements.Where(element => element.AllStates.Any(HasTokenRow)).ToList();

    /// <summary>
    /// Applies every row of each state of <paramref name="element"/> holding a token row (so rows reading a token row's
    /// result follow). Returns whether a saved value changed.
    /// </summary>
    public static bool Reapply(ElementSave element)
    {
        bool changed = false;
        foreach (StateSave state in element.AllStates)
        {
            if (!HasTokenRow(state))
            {
                continue;
            }
            List<(VariableSave Variable, object? Value)> before = state.Variables.Select(variable => (variable, variable.Value)).ToList();
            element.ApplyVariableReferences(state, notifyChanges: false);
            changed |= state.Variables.Count != before.Count
                || before.Any(item => !Equals(item.Value, item.Variable.Value) || !state.Variables.Contains(item.Variable));
        }
        return changed;
    }

    private static bool HasTokenRow(StateSave state)
    {
        foreach (VariableListSave list in state.VariableLists)
        {
            if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null)
            {
                continue;
            }
            foreach (object? item in list.ValueAsIList)
            {
                if (item is string line && !line.StartsWith("//") && line.IndexOf('=') is int equals and > 0
                    && DesignTokenReferences.IsTokenReference(line.Substring(equals + 1)))
                {
                    return true;
                }
            }
        }
        return false;
    }
}
