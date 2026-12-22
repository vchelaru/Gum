using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Upgrading;

/// <summary>
/// Puts back, on dispose, the element each built-in default state belongs to. Initializing a project points those
/// shared states at its standards, so work on a copy would otherwise leave the open project's states pointing there.
/// </summary>
internal sealed class BuiltInStateParents : IDisposable
{
    private readonly List<(StateSave State, ElementSave? Parent)> _parents = new List<(StateSave, ElementSave?)>();

    public BuiltInStateParents(GumProjectSave project)
    {
        foreach (StandardElementSave standard in project.StandardElements)
        {
            if (StandardElementsManager.Self.TryGetDefaultStateFor(standard.Name, throwExceptionOnMissing: false) is { } state)
            {
                _parents.Add((state, state.ParentContainer));
            }
        }
    }

    public void Dispose()
    {
        foreach ((StateSave state, ElementSave? parent) in _parents)
        {
            state.ParentContainer = parent!;
        }
    }
}
