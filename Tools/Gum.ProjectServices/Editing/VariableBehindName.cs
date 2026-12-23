using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Wireframe;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The variable an edited name stands for. An instance's exposed variable stands for a variable of an instance inside
/// its component, possibly several levels down; any other name stands for itself.
/// </summary>
public sealed class VariableBehindName
{
    // From the edited instance's type inward: the element, and the instance in it that the name leads to.
    private readonly List<(ElementSave Owner, InstanceSave Instance)> _path;

    /// <summary>The variable's own name on the instance that has it, such as "WidthUnits".</summary>
    public string RootName { get; }

    /// <summary>Whether the name is an exposed one, which stands for another instance's variable.</summary>
    public bool IsExposed => _path.Count > 0;

    /// <summary>The component that has <see cref="Instance"/> in it; null when the name is not exposed.</summary>
    public ElementSave? Owner => _path.Count > 0 ? _path[^1].Owner : null;

    /// <summary>The instance that has the variable; null when the element itself is edited.</summary>
    public InstanceSave? Instance { get; }

    /// <param name="name">The edited variable's name without the instance.</param>
    /// <param name="instance">The edited instance, or null when the element itself is edited.</param>
    public VariableBehindName(string name, InstanceSave? instance)
    {
        _path = new List<(ElementSave Owner, InstanceSave Instance)>();

        ElementSave? owner = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
        while (owner != null &&
            ExposedVariableLookup.GetExposures(owner).FirstOrDefault(item => item.ExposedAsName == name) is { } exposure &&
            FindInstance(owner, exposure.SourceObject) is { } inner)
        {
            _path.Add((owner, inner));
            name = exposure.GetRootName();
            owner = ObjectFinder.Self.GetElementSave(inner);
        }

        RootName = name;
        Instance = _path.Count > 0 ? _path[^1].Instance : instance;
    }

    /// <summary>
    /// The variable behind a row of the Variables tab. An instance's row for an exposed variable is given the variable in
    /// its component, "Content.TextureWidth", which the instance only knows by its exposed name.
    /// </summary>
    /// <param name="variable">The row's variable, as the shown element or the instance's component stores it.</param>
    /// <param name="shownInstance">The instance the row belongs to; null for a row of <paramref name="shownElement"/>.</param>
    /// <param name="shownElement">The element the row belongs to when it is not an instance's.</param>
    public static VariableBehindName ForRow(VariableSave variable, InstanceSave? shownInstance, ElementSave? shownElement)
    {
        if (shownInstance != null)
        {
            return new VariableBehindName(string.IsNullOrEmpty(variable.ExposedAsName) ? variable.Name : variable.ExposedAsName, shownInstance);
        }
        InstanceSave? instance = shownElement == null || string.IsNullOrEmpty(variable.SourceObject) ? null : FindInstance(shownElement, variable.SourceObject);
        return new VariableBehindName(variable.GetRootName(), instance);
    }

    /// <summary>
    /// The name under which the edited instance can store <paramref name="rootName"/>, a variable of the same instance
    /// as this one; null when it is not exposed all the way up.
    /// </summary>
    public string? GetStorableName(string rootName)
    {
        string name = GetOutermostName(rootName, out int hiddenLevels);
        return hiddenLevels == 0 ? name : null;
    }

    /// <summary>
    /// A name to read <paramref name="rootName"/> with from the edited instance, whether it is exposed or not:
    /// the names of the instances that do not expose it, then the outermost name it has. With <paramref name="sibling"/>,
    /// another instance in <see cref="Owner"/>, the name is for that instance's variable.
    /// </summary>
    public string GetReadableName(string rootName, InstanceSave? sibling = null)
    {
        string name = GetOutermostName(rootName, out int hiddenLevels, sibling);
        return string.Concat(_path.Take(hiddenLevels)
            .Select((level, index) => (index == _path.Count - 1 && sibling != null ? sibling : level.Instance).Name + ".")) + name;
    }

    /// <summary>The visual that has the variable, inside <paramref name="editedInstance"/>'s.</summary>
    public GraphicalUiElement? GetVisual(GraphicalUiElement? editedInstance)
    {
        GraphicalUiElement? visual = editedInstance;
        foreach ((_, InstanceSave inner) in _path)
        {
            visual = visual?.ContainedElements.FirstOrDefault(item => item.Name == inner.Name);
        }
        return visual;
    }

    private string GetOutermostName(string rootName, out int hiddenLevels, InstanceSave? sibling = null)
    {
        string name = rootName;
        for (hiddenLevels = _path.Count; hiddenLevels > 0; hiddenLevels--)
        {
            (ElementSave owner, InstanceSave inner) = _path[hiddenLevels - 1];
            if (hiddenLevels == _path.Count && sibling != null)
            {
                inner = sibling;
            }
            if (ExposedVariableLookup.GetExposure(owner, inner, name)?.ExposedAsName is not { } exposedName)
            {
                break;
            }
            name = exposedName;
        }
        return name;
    }

    /// <summary>The instance named <paramref name="name"/> in <paramref name="owner"/> or one of its base elements.</summary>
    public static InstanceSave? FindInstance(ElementSave owner, string? name) =>
        ObjectFinder.Self.GetBaseElements(owner).Prepend(owner)
            .Select(element => element.GetInstance(name!))
            .FirstOrDefault(item => item != null);
}
