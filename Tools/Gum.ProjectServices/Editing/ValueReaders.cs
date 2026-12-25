using System;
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
    private readonly Dictionary<ElementSave, Dictionary<string, string>> _exposedVariables =
        new Dictionary<ElementSave, Dictionary<string, string>>();
    private readonly InheritedReferenceRows _inheritedRows = new InheritedReferenceRows();
    private readonly HashSet<ElementSave> _reached = new HashSet<ElementSave>();
    private readonly HashSet<string> _reachedNames = new HashSet<string>();
    private readonly ElementSave _changed;
    private HashSet<string>? _pickedStates;
    private readonly Dictionary<ElementSave, List<(StateSave State, ReferenceRow Row)>> _rows =
        new Dictionary<ElementSave, List<(StateSave State, ReferenceRow Row)>>();
    private readonly Dictionary<ElementSave, HashSet<ElementSave>> _sources = new Dictionary<ElementSave, HashSet<ElementSave>>();

    /// <summary>
    /// Every element that can see a value of the changed one, each after the elements it takes values from. The changed
    /// element is not included. Elements that take values from each other are each listed once.
    /// </summary>
    public IReadOnlyList<ElementSave> InOrder { get; }

    /// <summary>
    /// Whether some of these elements take values from each other (Label reads Hud, which has an instance of Label), so
    /// one pass in order can leave an element reading an old value.
    /// </summary>
    public bool HasElementLoop { get; }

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

        HashSet<ElementSave> earlier = new HashSet<ElementSave>();
        foreach (ElementSave element in ordered.Prepend(changed))
        {
            HasElementLoop |= _sources.TryGetValue(element, out HashSet<ElementSave>? sources) &&
                sources.Any(source => source != element && _reached.Contains(source) && !earlier.Contains(source));
            earlier.Add(element);
        }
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
    /// Whether a row of <paramref name="state"/> names an element that has or can see a changed value. On the first pass
    /// the changed element is applied before its readers have new values, so for it only its own name counts.
    /// </summary>
    public bool NamesReachedElement(ElementSave owner, StateSave state, bool isFirstPass) => ReferenceDependencies.StateReadsAny(state,
        owner == _changed && isFirstPass ? new[] { ObjectFinder.Self.GetQualifiedElementName(owner) } : _reachedNames);

    /// <summary>
    /// Whether <paramref name="row"/> of <paramref name="owner"/> reads a variable whose value can come from a reached
    /// element, through the type of the instance it reads or through the element <paramref name="owner"/> inherits from.
    /// <paramref name="changedInBase"/> is what changed in the elements it inherits from, or null when that is not known.
    /// </summary>
    public bool ReadsThroughType(ElementSave owner, ReferenceRow row, IReadOnlyCollection<string>? changedInBase)
    {
        if (row.Reads.Count == 0 || owner == _changed)
        {
            return false;
        }
        return IsReachedType(owner.BaseType) && (changedInBase == null || ChangesAnything(changedInBase))
            || ReadsChanged(owner, row, changedInBase ?? Array.Empty<string>());
    }

    /// <summary>
    /// Whether one of <paramref name="rows"/>, which <paramref name="owner"/> has or inherits, can give another result, or
    /// another choice between storing and inheriting it, now that <paramref name="changedInBase"/> changed in the elements
    /// it inherits from. A value the owner stores itself hides the base's.
    /// </summary>
    public bool CanChange(ElementSave owner, IReadOnlyList<ReferenceRow> rows, IReadOnlyCollection<string> changedInBase)
    {
        StateSave state = owner.DefaultState!;
        return ChangesAnything(changedInBase) || rows.Any(row => row.ElementReads.Count > 0 || ReadsChanged(owner, row, changedInBase) ||
            (changedInBase.Contains(GetVariableName(owner, row.WrittenName)) &&
                (state.GetValue(row.WrittenName) is not { } stored || InheritedReferenceRows.Inherits(state, row.WrittenName, stored))));
    }

    // A changed row, base type or state can change anything.
    private static bool ChangesAnything(IReadOnlyCollection<string> changedNames) => changedNames.Any(name =>
        VariableSave.GetRootName(name) is "VariableReferences" or "BaseType" || name.EndsWith("State", StringComparison.Ordinal));

    private bool ReadsChanged(ElementSave owner, ReferenceRow row, IReadOnlyCollection<string> changedInBase) =>
        row.RerunsAfterLayout || row.Reads.Select(read => GetVariableName(owner, read)).Any(read =>
            (changedInBase.Contains(read) && owner.DefaultState?.GetValue(read) == null) ||
            (FindReadInstance(owner, read) is { } instance && IsReachedType(instance.BaseType)));

    /// <summary>
    /// The variable <paramref name="name"/> stands for in <paramref name="element"/>: <c>Caption.Width</c> for a name that
    /// exposes it there or in a base, else the name itself. A derived component can use a base's name for another variable.
    /// </summary>
    private string GetVariableName(ElementSave element, string name)
    {
        if (!_exposedVariables.TryGetValue(element, out Dictionary<string, string>? variables))
        {
            variables = VariableReferenceGraph.GetFor(element).ExposedVariables;
            _exposedVariables.Add(element, variables);
        }
        return variables.TryGetValue(name, out string? variable) ? variable : name;
    }

    /// <summary>The elements of <see cref="InOrder"/> that hold an instance of the changed element at any depth.</summary>
    public IReadOnlyCollection<ElementSave> GetHolders()
    {
        // The changed element and what inherits from it, whose instances make an element a holder.
        HashSet<ElementSave> types = new HashSet<ElementSave> { _changed };
        List<ElementSave> holders = new List<ElementSave>();
        foreach (ElementSave element in InOrder)
        {
            bool isHolder = element.Instances.Any(instance => FindType(instance.BaseType) is { } type && types.Contains(type));
            if (isHolder)
            {
                holders.Add(element);
            }
            if (isHolder || (GetBase(element) is { } baseElement && types.Contains(baseElement)))
            {
                types.Add(element);
            }
        }
        return holders;
    }

    /// <summary>The element <paramref name="owner"/> inherits from, or null.</summary>
    public ElementSave? GetBase(ElementSave owner) => FindType(owner.BaseType);

    /// <summary>
    /// The rows of <paramref name="state"/> to apply, out of <paramref name="rows"/>: all but those whose value comes back
    /// to themselves through other elements or instance types. Such a row would write another value on every edit, so it
    /// is never applied, like a loop between elements that name each other.
    /// </summary>
    public List<ReferenceRow> WithoutLoops(ElementSave owner, StateSave state, IEnumerable<ReferenceRow> rows) =>
        rows.Where(row => !HasElementLoop || !IsInLoop(owner, state, row)).ToList();

    private bool IsInLoop(ElementSave owner, StateSave state, ReferenceRow start)
    {
        string written = GetVariableName(owner, start.WrittenName);
        HashSet<(ElementSave, string)> visited = new HashSet<(ElementSave, string)>();
        Stack<(ElementSave Element, string Name)> toVisit = new Stack<(ElementSave Element, string Name)>(GetReads(owner, start));
        while (toVisit.Count > 0)
        {
            (ElementSave element, string readName) = toVisit.Pop();
            string name = GetVariableName(element, readName);
            if (!visited.Add((element, name)))
            {
                continue;
            }

            bool isWrittenByRow = false;
            foreach ((StateSave rowState, ReferenceRow row) in GetRows(element).Where(item => GetVariableName(element, item.Row.WrittenName) == name))
            {
                if (element == owner && rowState == state && name == written)
                {
                    return true;
                }
                isWrittenByRow |= rowState == element.DefaultState;
                foreach ((ElementSave, string) read in GetReads(element, row))
                {
                    toVisit.Push(read);
                }
            }

            // A value set here hides the one from the type or the base.
            VariableSave? stored = element.DefaultState?.Variables.FirstOrDefault(variable => variable.Name == name);
            if (isWrittenByRow || stored is { SetsValue: true, Value: not null })
            {
                continue;
            }
            int dot = name.IndexOf('.');
            if (dot > 0 && FindType(element.GetInstance(name.Substring(0, dot))?.BaseType) is { } type)
            {
                toVisit.Push((type, name.Substring(dot + 1)));
            }
            if (FindType(element.BaseType) is { } baseElement)
            {
                toVisit.Push((baseElement, name));
            }
        }
        return false;
    }

    // The names of the states some element or instance picks. No other element sees a value of a state nothing picks.
    private HashSet<string> PickedStates => _pickedStates ??= _sources.Keys
        .SelectMany(element => element.AllStates)
        .SelectMany(state => state.Variables)
        .Where(variable => variable.Name.EndsWith("State", StringComparison.Ordinal))
        .Select(variable => variable.Value).OfType<string>().ToHashSet();

    private List<(StateSave State, ReferenceRow Row)> GetRows(ElementSave element)
    {
        if (!_rows.TryGetValue(element, out List<(StateSave State, ReferenceRow Row)>? rows))
        {
            rows = element.AllStates
                .Where(state => state.VariableLists.Any(list => list.GetRootName() == "VariableReferences"))
                .Where(state => state == element.DefaultState || PickedStates.Contains(state.Name))
                .SelectMany(state => VariableReferenceGraph.GetForState(element, state).OrderedRows.Select(row => (state, row)))
                .ToList();
            if (element.DefaultState is { } defaultState)
            {
                rows.AddRange(_inheritedRows.GetRowsInEffect(element)
                    .Where(row => InheritedReferenceRows.IsInherited(element, row)).Select(row => (defaultState, row)));
            }
            _rows.Add(element, rows);
        }
        return rows;
    }

    // Each variable a row reads, with the element it names or its own.
    private static IEnumerable<(ElementSave Element, string Name)> GetReads(ElementSave owner, ReferenceRow row)
    {
        foreach (string read in row.Reads)
        {
            yield return (owner, read);
        }
        foreach (string qualifiedName in row.ElementReads)
        {
            if (ObjectFinder.Self.GetElementSave(qualifiedName.Substring(qualifiedName.IndexOf('/') + 1)) is not { } element)
            {
                continue;
            }
            string prefix = qualifiedName + ".";
            for (int start = row.Line.IndexOf(prefix, StringComparison.Ordinal); start >= 0;
                start = row.Line.IndexOf(prefix, start + 1, StringComparison.Ordinal))
            {
                string name = new string(row.Line.Skip(start + prefix.Length)
                    .TakeWhile(character => char.IsLetterOrDigit(character) || character is '_' or '.').ToArray());
                yield return (element, name);
            }
        }
    }

    // Caption for Caption.Width.
    private static InstanceSave? FindReadInstance(ElementSave owner, string variableName)
    {
        int dot = variableName.IndexOf('.');
        return dot > 0 ? owner.GetInstance(variableName.Substring(0, dot)) : null;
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
