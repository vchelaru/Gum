using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Which elements of a project take values from which others: by naming them in a row, through the type of an instance or
/// through the element they inherit from. The same for every edited element, so it is kept until something in
/// <see cref="GetInputs"/> changes.
/// </summary>
internal sealed class ReaderTable
{
    // Ends the instances of an element in the inputs, so a name can't move over to its rows unseen.
    private static readonly object _endOfInstances = new object();

    private readonly Dictionary<string, ElementSave?> _elementsByTypeName;
    private readonly List<object?> _inputs;

    /// <summary>Every Standard, Component and Screen, in that order.</summary>
    public IReadOnlyList<ElementSave> Elements { get; }

    /// <summary>The elements each element takes values from.</summary>
    public IReadOnlyDictionary<ElementSave, HashSet<ElementSave>> Sources { get; }

    /// <summary>The elements that take values from each element, in the order of <see cref="Elements"/>.</summary>
    public IReadOnlyDictionary<ElementSave, List<ElementSave>> Readers { get; }

    public ReaderTable(GumProjectSave project)
    {
        _elementsByTypeName = new Dictionary<string, ElementSave?>();
        _inputs = GetInputs(project).ToList();
        List<ElementSave> elements = GetElements(project).ToList();
        Elements = elements;

        Dictionary<string, ElementSave> elementsByQualifiedName = new Dictionary<string, ElementSave>();
        foreach (ElementSave element in elements)
        {
            elementsByQualifiedName[ObjectFinder.Self.GetQualifiedElementName(element)] = element;
        }

        Dictionary<ElementSave, HashSet<ElementSave>> allSources = new Dictionary<ElementSave, HashSet<ElementSave>>();
        Dictionary<ElementSave, List<ElementSave>> readers = new Dictionary<ElementSave, List<ElementSave>>();
        foreach (ElementSave element in elements)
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

            allSources[element] = sources;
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
        Sources = allSources;
        Readers = readers;
    }

    /// <summary>Whether a new table for <paramref name="project"/> would be the same as this one.</summary>
    public bool IsCurrent(GumProjectSave project) => GetInputs(project).SequenceEqual(_inputs);

    /// <summary>The element named <paramref name="typeName"/>, or null. ObjectFinder can scan the whole project for one name.</summary>
    public ElementSave? FindType(string? typeName)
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

    private static IEnumerable<ElementSave> GetElements(GumProjectSave project) =>
        project.StandardElements.Concat<ElementSave>(project.Components).Concat(project.Screens);

    /// <summary>
    /// Everything the table is made from. Anything else read while building it has to be added here, or an edit of it
    /// leaves an old table in use.
    /// </summary>
    private static IEnumerable<object?> GetInputs(GumProjectSave project)
    {
        foreach (ElementSave element in GetElements(project))
        {
            yield return element;
            yield return element.Name;
            yield return element.BaseType;
            foreach (InstanceSave instance in element.Instances)
            {
                // The names decide how a dash in a row that reads this element is read (my-box.X).
                yield return instance.Name;
                yield return instance.BaseType;
            }
            yield return _endOfInstances;
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableListSave list in state.VariableLists)
                {
                    if (list.GetRootName() != "VariableReferences")
                    {
                        continue;
                    }
                    foreach (object? row in list.ValueAsIList)
                    {
                        yield return row;
                    }
                }
            }
        }
    }
}
