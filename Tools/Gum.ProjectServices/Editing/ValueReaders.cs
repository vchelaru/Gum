using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The elements that can see a value of a changed element, and which of their rows read it. A row sees another
/// element's value by naming the element (<c>Components/Styles.Width</c>), or without naming it: through the type of an
/// instance it reads (<c>@Width</c>, <c>Caption.Width</c>) or through the element it inherits from. Both reach any
/// depth, since a value can come through an exposed variable or a base component.
/// </summary>
internal sealed class ValueReaders
{
    private readonly Dictionary<string, ElementSave?> _elementsByTypeName = new Dictionary<string, ElementSave?>();
    private readonly HashSet<ElementSave> _reached = new HashSet<ElementSave>();
    private readonly HashSet<string> _reachedNames = new HashSet<string>();
    private readonly ElementSave _changed;
    private readonly Dictionary<ElementSave, HashSet<ElementSave>> _sources = new Dictionary<ElementSave, HashSet<ElementSave>>();

    /// <summary>
    /// Every element that can see a value of the changed one, each after the elements it takes values from. The changed
    /// element is not included. Elements that take values from each other are each listed once.
    /// </summary>
    public IReadOnlyList<ElementSave> InOrder { get; }

    public ValueReaders(IReadOnlyList<ElementSave> allElements, ElementSave changed)
    {
        _changed = changed;
        Dictionary<string, ElementSave> elementsByQualifiedName = new Dictionary<string, ElementSave>();
        foreach (ElementSave element in allElements)
        {
            elementsByQualifiedName[ObjectFinder.Self.GetQualifiedElementName(element)] = element;
        }

        Dictionary<ElementSave, List<ElementSave>> readers = new Dictionary<ElementSave, List<ElementSave>>();
        foreach (ElementSave element in allElements)
        {
            HashSet<ElementSave> sources = new HashSet<ElementSave>();
            foreach (string? typeName in element.Instances.Select(instance => instance.BaseType).Append(element.BaseType))
            {
                if (FindType(typeName) is { } type)
                {
                    sources.Add(type);
                }
            }
            foreach (string name in ReferenceDependencies.GetElementsRead(element))
            {
                if (elementsByQualifiedName.TryGetValue(name, out ElementSave? read))
                {
                    sources.Add(read);
                }
            }

            _sources[element] = sources;
            foreach (ElementSave source in sources)
            {
                if (!readers.TryGetValue(source, out List<ElementSave>? list))
                {
                    list = new List<ElementSave>();
                    readers.Add(source, list);
                }
                list.Add(element);
            }
        }

        Queue<ElementSave> toVisit = new Queue<ElementSave>();
        toVisit.Enqueue(changed);
        _reached.Add(changed);
        while (toVisit.Count > 0)
        {
            ElementSave element = toVisit.Dequeue();
            _reachedNames.Add(ObjectFinder.Self.GetQualifiedElementName(element));
            foreach (ElementSave reader in readers.TryGetValue(element, out List<ElementSave>? list) ? list : Enumerable.Empty<ElementSave>())
            {
                if (_reached.Add(reader))
                {
                    toVisit.Enqueue(reader);
                }
            }
        }

        List<ElementSave> ordered = new List<ElementSave>();
        HashSet<ElementSave> visited = new HashSet<ElementSave> { changed };
        foreach (ElementSave element in allElements)
        {
            AddAfterSources(element, visited, ordered);
        }
        InOrder = ordered;
    }

    private void AddAfterSources(ElementSave element, HashSet<ElementSave> visited, List<ElementSave> ordered)
    {
        if (!_reached.Contains(element) || !visited.Add(element))
        {
            return;
        }
        foreach (ElementSave source in _sources[element])
        {
            AddAfterSources(source, visited, ordered);
        }
        ordered.Add(element);
    }

    /// <summary>
    /// Whether a row of <paramref name="state"/> names an element that has or can see a changed value. The changed
    /// element is applied first, before its readers have new values, so for it only its own name counts.
    /// </summary>
    public bool NamesReachedElement(ElementSave owner, StateSave state) => ReferenceDependencies.StateReadsAny(state,
        owner == _changed ? new[] { ObjectFinder.Self.GetQualifiedElementName(owner) } : _reachedNames);

    /// <summary>
    /// Whether <paramref name="row"/> of <paramref name="owner"/> reads a variable whose value can come from a reached
    /// element, through the type of the instance it reads or through the element <paramref name="owner"/> inherits from.
    /// </summary>
    public bool ReadsThroughType(ElementSave owner, ReferenceRow row)
    {
        if (row.Reads.Count == 0 || owner == _changed)
        {
            return false;
        }
        return IsReachedType(owner.BaseType) || row.Reads.Any(read =>
            FindReadInstance(owner, read) is { } instance && IsReachedType(instance.BaseType));
    }

    // Caption for Caption.Width, and for the owner's own variable CaptionWidth that exposes Caption.Width.
    private static InstanceSave? FindReadInstance(ElementSave owner, string read)
    {
        int dot = read.IndexOf('.');
        string? instanceName = dot > 0
            ? read.Substring(0, dot)
            : owner.DefaultState?.Variables.FirstOrDefault(variable => variable.ExposedAsName == read)?.SourceObject;
        return instanceName == null ? null : owner.GetInstance(instanceName);
    }

    private bool IsReachedType(string? typeName) => FindType(typeName) is { } type && _reached.Contains(type);

    // ObjectFinder can scan the whole project for one name.
    private ElementSave? FindType(string? typeName)
    {
        if (string.IsNullOrEmpty(typeName))
        {
            return null;
        }
        if (!_elementsByTypeName.TryGetValue(typeName!, out ElementSave? type))
        {
            type = ObjectFinder.Self.GetElementSave(typeName!);
            _elementsByTypeName.Add(typeName!, type);
        }
        return type;
    }
}
