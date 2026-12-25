using Gum.DataTypes;
using Gum.Plugins;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Wireframe;

/// <summary>
/// Laid-out visuals of elements the canvas does not show, built once per element on first use, for an edit
/// that has to measure an instance or its parent there. They show each element's default state. Dispose it
/// when the edit ends: the visuals do not follow later changes.
/// </summary>
public sealed class OffCanvasElements : IDisposable
{
    private readonly Func<ElementSave, GraphicalUiElement?> _build;
    private readonly Dictionary<ElementSave, GraphicalUiElement?> _roots;

    public OffCanvasElements(IPluginManager pluginManager)
        : this(pluginManager.CreateGraphicalUiElement)
    {
    }

    /// <param name="build">Builds the visual of an element, or gives null when it can't.</param>
    public OffCanvasElements(Func<ElementSave, GraphicalUiElement?> build)
    {
        _build = build;
        _roots = new Dictionary<ElementSave, GraphicalUiElement?>();
    }

    /// <summary>The visual of <paramref name="element"/>, or null when nothing can build it.</summary>
    public GraphicalUiElement? GetRoot(ElementSave element)
    {
        if (!_roots.TryGetValue(element, out GraphicalUiElement? root))
        {
            root = _build(element);
            root?.UpdateLayout();
            _roots[element] = root;
        }
        return root;
    }

    /// <summary>The visual of <paramref name="instance"/> inside its element's, or null when there is none.</summary>
    public GraphicalUiElement? GetRepresentation(InstanceSave instance) =>
        instance.ParentContainer is { } element
            ? GetRoot(element)?.ContainedElements.FirstOrDefault(item => item.Tag == instance)
            : null;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (GraphicalUiElement? root in _roots.Values)
        {
            root?.RemoveFromManagers();
        }
        _roots.Clear();
    }
}
