using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds the instance or element a name in a <c>VariableReferences</c> line means, including the old name of the object
/// being renamed, which may already carry its new name. Answers are kept, so use one scope for one search of the project.
/// </summary>
public interface IReferenceNameScope
{
    /// <summary>The instance <paramref name="name"/> means inside <paramref name="element"/>, inherited ones included, or null.</summary>
    InstanceSave? FindInstance(ElementSave element, string name);

    /// <summary>The type of <paramref name="instance"/>, or null when the project has no such element.</summary>
    ElementSave? FindType(InstanceSave instance);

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
    private readonly Dictionary<ElementSave, Dictionary<string, InstanceSave>> _instances;
    private readonly Dictionary<string, ElementSave?> _types;
    private readonly Dictionary<(string Subfolder, string Name), ElementSave?> _elements;

    /// <summary>Names mean what the project currently says.</summary>
    public ReferenceNameScope()
    {
        _elementsWithInstance = new List<ElementSave>();
        _instances = new Dictionary<ElementSave, Dictionary<string, InstanceSave>>();
        _types = new Dictionary<string, ElementSave?>();
        _elements = new Dictionary<(string, string), ElementSave?>();
    }

    /// <summary><paramref name="oldName"/> means <paramref name="renamedInstance"/> in each of <paramref name="elementsWithInstance"/>.</summary>
    public ReferenceNameScope(InstanceSave renamedInstance, ICollection<ElementSave> elementsWithInstance, string oldName) : this()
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
        return GetInstances(element).TryGetValue(name, out InstanceSave? instance) ? instance : null;
    }

    private Dictionary<string, InstanceSave> GetInstances(ElementSave element)
    {
        if (!_instances.TryGetValue(element, out Dictionary<string, InstanceSave>? instances))
        {
            instances = new Dictionary<string, InstanceSave>();
            if (_renamedInstance != null && _elementsWithInstance.Contains(element))
            {
                instances[_oldName!] = _renamedInstance;
            }
            foreach (InstanceSave instance in ObjectFinder.Self.GetBaseElements(element).Prepend(element).SelectMany(item => item.Instances))
            {
                instances.TryAdd(instance.Name, instance);
            }
            _instances[element] = instances;
        }
        return instances;
    }

    /// <inheritdoc/>
    public ElementSave? FindType(InstanceSave instance)
    {
        if (!_types.TryGetValue(instance.BaseType ?? "", out ElementSave? type))
        {
            type = ObjectFinder.Self.GetElementSave(instance);
            _types[instance.BaseType ?? ""] = type;
        }
        return type;
    }

    /// <inheritdoc/>
    public ElementSave? FindElement(string subfolder, string name)
    {
        if (_renamedElement != null && name == _oldName && ElementReference.GetQualifiedName(_renamedElement, name) == subfolder + "/" + name)
        {
            return _renamedElement;
        }
        if (_elements.TryGetValue((subfolder, name), out ElementSave? element))
        {
            return element;
        }
        element = subfolder switch
        {
            ElementReference.ComponentSubfolder => ObjectFinder.Self.GetComponent(name),
            ElementReference.ScreenSubfolder => ObjectFinder.Self.GetScreen(name),
            ElementReference.StandardSubfolder => ObjectFinder.Self.GetStandardElement(name),
            _ => null
        };
        _elements[(subfolder, name)] = element;
        return element;
    }

    /// <inheritdoc/>
    public IEnumerable<string> GetInstanceNames(ElementSave element) => GetInstances(element).Keys;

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
                || FindType(instance) is not { } instanceElement)
            {
                return (element, fullName);
            }
            element = instanceElement;
            name = fullName.Substring(dot + 1);
        }
        return (element, name);
    }
}
