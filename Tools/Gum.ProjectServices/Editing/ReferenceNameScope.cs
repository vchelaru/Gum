using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds the instance or element a name in a <c>VariableReferences</c> line means, including the old name of the object
/// being renamed, which may already carry its new name.
/// </summary>
public interface IReferenceNameScope
{
    /// <summary>The instance <paramref name="name"/> means inside <paramref name="element"/>, inherited ones included, or null.</summary>
    InstanceSave? FindInstance(ElementSave element, string name);

    /// <summary>The element of <paramref name="subfolder"/> (<c>Components</c>, <c>Screens</c>, <c>Standards</c>) with the name, or null.</summary>
    ElementSave? FindElement(string subfolder, string name);

    /// <summary>The names <see cref="FindInstance"/> knows in <paramref name="element"/>.</summary>
    IEnumerable<string> GetInstanceNames(ElementSave element);

    /// <summary>What <paramref name="instance"/>'s <c>Parent</c> is set to in <paramref name="state"/>, or null.</summary>
    string? GetParent(StateSave state, InstanceSave instance);

    /// <summary>
    /// The element and variable behind <paramref name="name"/> on <paramref name="element"/>, following exposed names:
    /// <c>Mood</c> on a Card exposing <c>Front.ModeState</c> as <c>Mood</c> is <c>ModeState</c> on Front's type.
    /// </summary>
    (ElementSave Element, string Name) FindExposedVariable(ElementSave element, string name);
}

/// <inheritdoc/>
public class ReferenceNameScope : IReferenceNameScope
{
    private readonly ICollection<ElementSave> _elementsWithInstance;
    private readonly InstanceSave? _renamedInstance;
    private readonly ElementSave? _renamedElement;
    private readonly string? _oldName;

    /// <summary>Names mean what the project currently says.</summary>
    public ReferenceNameScope()
    {
        _elementsWithInstance = new List<ElementSave>();
    }

    /// <summary><paramref name="oldName"/> means <paramref name="renamedInstance"/> in each of <paramref name="elementsWithInstance"/>.</summary>
    public ReferenceNameScope(InstanceSave renamedInstance, ICollection<ElementSave> elementsWithInstance, string oldName)
    {
        _renamedInstance = renamedInstance;
        _elementsWithInstance = elementsWithInstance;
        _oldName = oldName;
    }

    /// <summary><paramref name="oldName"/> means <paramref name="renamedElement"/>.</summary>
    public ReferenceNameScope(ElementSave renamedElement, string oldName) : this()
    {
        _renamedElement = renamedElement;
        _oldName = oldName;
    }

    /// <inheritdoc/>
    public InstanceSave? FindInstance(ElementSave element, string name)
    {
        if (_renamedInstance != null && name == _oldName && _elementsWithInstance.Contains(element))
        {
            return _renamedInstance;
        }
        return element.GetInstance(name)
            ?? ObjectFinder.Self.GetBaseElements(element).Select(item => item.GetInstance(name)).FirstOrDefault(item => item != null);
    }

    /// <inheritdoc/>
    public ElementSave? FindElement(string subfolder, string name)
    {
        if (_renamedElement != null && name == _oldName && ElementReference.GetQualifiedName(_renamedElement, name) == subfolder + "/" + name)
        {
            return _renamedElement;
        }
        return subfolder switch
        {
            ElementReference.ComponentSubfolder => ObjectFinder.Self.GetComponent(name),
            ElementReference.ScreenSubfolder => ObjectFinder.Self.GetScreen(name),
            ElementReference.StandardSubfolder => ObjectFinder.Self.GetStandardElement(name),
            _ => null
        };
    }

    /// <inheritdoc/>
    public IEnumerable<string> GetInstanceNames(ElementSave element)
    {
        IEnumerable<string> names = GumRuntime.ElementSaveExtensions.GetReferencableInstanceNames(element);
        return _renamedInstance != null && _elementsWithInstance.Contains(element) ? names.Append(_oldName!) : names;
    }

    /// <inheritdoc/>
    public string? GetParent(StateSave state, InstanceSave instance)
    {
        // The variable is stored under the old name until the rename reaches it.
        return state.GetValueRecursive(instance.Name + ".Parent") as string
            ?? (instance == _renamedInstance ? state.GetValueRecursive(_oldName + ".Parent") as string : null);
    }

    /// <inheritdoc/>
    public (ElementSave Element, string Name) FindExposedVariable(ElementSave element, string name)
    {
        // Each step goes one instance deeper, so a project whose elements contain each other must not go on forever.
        for (int depth = 0; depth < 32; depth++)
        {
            string fullName = ObjectFinder.Self.GetBaseElements(element).Prepend(element)
                .SelectMany(item => item.DefaultState?.Variables ?? new List<VariableSave>())
                .FirstOrDefault(item => item.ExposedAsName == name)?.Name ?? name;
            int dot = fullName.IndexOf('.');
            if (dot < 0 || FindInstance(element, fullName.Substring(0, dot)) is not { } instance
                || ObjectFinder.Self.GetElementSave(instance) is not { } instanceElement)
            {
                return (element, fullName);
            }
            element = instanceElement;
            name = fullName.Substring(dot + 1);
        }
        return (element, name);
    }
}
