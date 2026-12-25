using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace GumRuntime;

/// <summary>
/// One <c>VariableReferences</c> assignment, such as <c>Y = Math.Sin(Progress)</c>, with the variables
/// its right side reads.
/// </summary>
public sealed class ReferenceRow
{
    internal ReferenceRow(string? sourceObject, InstanceSave? instance, string left, string line,
        string[] reads, string[] elementReads, bool readsLiveLayout, bool isLiveEvaluable, int authoredIndex, bool needsExpressions)
    {
        SourceObject = sourceObject;
        Instance = instance;
        Left = left;
        WrittenName = string.IsNullOrEmpty(sourceObject) ? left : sourceObject + "." + left;
        Line = line;
        ReadNames = reads;
        ElementReads = elementReads;
        ReadsLiveLayout = readsLiveLayout;
        ReadsSiblingIndex = ReadsAnySiblingIndex(reads);
        IsLiveEvaluable = isLiveEvaluable;
        AuthoredIndex = authoredIndex;
        NeedsExpressions = needsExpressions;
    }

    /// <summary>
    /// The elements the right side reads, by qualified name, such as <c>Components/Styles/Colors</c>.
    /// </summary>
    public IReadOnlyList<string> ElementReads { get; }

    /// <summary>
    /// False for a row that assigns the element's own <c>Name</c> or <c>BaseType</c>. Applying it to a
    /// state changes the element itself, so it is applied once with the rest but never re-evaluated live.
    /// </summary>
    public bool IsLiveEvaluable { get; }

    /// <summary>The instance that owns the row, or null for a row on the element itself.</summary>
    public string? SourceObject { get; }

    /// <summary>The instance named by <see cref="SourceObject"/>, or null for a row on the element itself.</summary>
    public InstanceSave? Instance { get; }

    /// <summary>The variable the row writes, relative to its owner, such as <c>Y</c>.</summary>
    public string Left { get; }

    /// <summary>The variable the row writes, relative to the element, such as <c>Instance.Y</c>.</summary>
    public string WrittenName { get; }

    /// <summary>The full assignment, such as <c>Y = Math.Sin(Progress)</c>.</summary>
    public string Line { get; }

    /// <summary>
    /// The variables the right side reads, relative to the element, such as <c>Progress</c> or
    /// <c>Instance.Width</c>. References to other elements are not listed.
    /// </summary>
    public IReadOnlyList<string> Reads => ReadNames;

    /// <summary>True when the right side reads a value that comes from the laid-out visual, such as <c>AbsoluteWidth</c>.</summary>
    public bool ReadsLiveLayout { get; }

    // True when the right side reads Index, a position that changes when siblings are added, removed or moved.
    internal bool ReadsSiblingIndex { get; }

    // Whether the row re-runs after a layout of its owner: Absolute* and Index change without a variable being set.
    internal bool RerunsAfterLayout => ReadsLiveLayout || ReadsSiblingIndex;

    private static bool ReadsAnySiblingIndex(string[] reads)
    {
        for (int i = 0; i < reads.Length; i++)
        {
            string read = reads[i];
            int start = read.LastIndexOf('.') + 1;
            if (read.Length - start == 5 && string.CompareOrdinal(read, start, "Index", 0, 5) == 0)
            {
                return true;
            }
        }
        return false;
    }

    internal string[] ReadNames { get; }

    // The other names of the variable the row writes: the names that expose it (PicWidth for Pic.Width), and the variable
    // behind the name when the row writes an exposed one.
    internal string[] WrittenAliases { get; set; } = Array.Empty<string>();

    // Whether the row writes the variable, under any of its names.
    internal bool Writes(string variableName) =>
        WrittenName == variableName || Array.IndexOf(WrittenAliases, variableName) >= 0;

    /// <summary>Adds every name of the variable the row writes: its own, and the names that expose it.</summary>
    public void AddWrittenNamesTo(HashSet<string> names)
    {
        names.Add(WrittenName);
        foreach (string alias in WrittenAliases)
        {
            names.Add(alias);
        }
    }

    // What the row reads through Instance.Parent (X for InTxt.Parent.X). The parent can change at runtime, so a change
    // of that member on any instance re-runs the row. Kept out of ReadNames, which order rows and find loops.
    internal string[] ParentMembers { get; set; } = Array.Empty<string>();

    // Whether a change of variableName (Holder2.X) is one of ParentMembers read on some instance.
    internal bool ReadsParentMember(string variableName)
    {
        string[] members = ParentMembers;
        for (int i = 0; i < members.Length; i++)
        {
            string member = members[i];
            int start = variableName.Length - member.Length;
            if (start > 0 && variableName[start - 1] == '.'
                && string.CompareOrdinal(variableName, start, member, 0, member.Length) == 0)
            {
                return true;
            }
        }
        return false;
    }

    // Same as ReadsParentMember(instanceName + "." + memberName), without building the name.
    internal bool ReadsParentMember(string instanceName, string memberName)
    {
        string[] members = ParentMembers;
        for (int i = 0; i < members.Length; i++)
        {
            if (members[i] == memberName)
            {
                return true;
            }
        }
        return false;
    }

    internal int AuthoredIndex { get; }

    // True when the right side is not a plain path, so only Gum.Expressions can evaluate it. Without the package the
    // row never applies, so a change to what it reads skips it.
    internal bool NeedsExpressions { get; }

    // The right side with @ and instance names rewritten, kept from its first evaluation without Gum.Expressions (see
    // ElementSaveExtensions.TryReadReference). The type of the written variable is never kept: a base element can
    // change in place.
    internal string? ResolvedRight { get; set; }

    // What the direct path for plain rows reads (GraphicalUiElement.TryApplyPlainRows): the name, decoded and without
    // its leading !, and how many ! it had. PlainIneligible marks a row that path never takes (an element path).
    internal string? PlainReadName { get; set; }
    internal int PlainNegations { get; set; }
    internal bool PlainIneligible { get; set; }
    // One operator and number applied to the read (Height = GraphicalUiElement.CanvasHeight - 50), see
    // ElementSaveExtensions.TryParsePlainConstant.
    internal bool HasPlainConstant { get; set; }
    internal ElementSaveExtensions.PlainArithmetic PlainConstant { get; set; }

    // What the row writes, with an exposed name replaced by the instance variable it stands for.
    internal VariableReferenceGraph.LineTarget Target { get; set; }

    /// <summary>The element whose state holds the row: a base element for a row the element inherits.</summary>
    internal ElementSave? DeclaredIn { get; set; }

    public override string ToString() => Line;
}

/// <summary>
/// The same-component <c>VariableReferences</c> rows of one element, ordered so that a row runs after
/// every row that writes a variable it reads, and the lookup that finds the rows a changed variable
/// affects. See ADR 0022.
/// </summary>
/// <remarks>
/// Derived data: build it from the rows, never edit it. <see cref="GetFor(ElementSave)"/> keeps one per
/// element and rebuilds it when the rows change. Instances are not thread safe because lookups reuse
/// scratch buffers, matching the rest of the runtime.
/// </remarks>
public sealed class VariableReferenceGraph
{
    private static readonly ConditionalWeakTable<ElementSave, VariableReferenceGraph> _cache =
        new ConditionalWeakTable<ElementSave, VariableReferenceGraph>();

    private static readonly string[] OwnerFolders = new[] { "Components/", "Screens/", "Standards/" };

    private static readonly ReferenceRow[] NoRows = new ReferenceRow[0];

    /// <summary>
    /// The name a row reading <c>global::Localization.CurrentLanguage</c> lists in <see cref="ReferenceRow.Reads"/>.
    /// Report it as changed to re-evaluate those rows when the language switches.
    /// </summary>
    public const string CurrentLanguageReadName = "global::Localization.CurrentLanguage";

    [ThreadStatic]
    private static int _suppressionDepth;

    private readonly ReferenceRow[] _orderedRows;
    private readonly ReferenceRow[] _cyclicRows;
    private readonly ReferenceRow[] _loadOrderRows;
    private readonly ReferenceRow[] _liveRows;
    private readonly bool _hasChains;
    private readonly HashSet<string> _scratch = new HashSet<string>();

    // The last segment of every name a live row reads (Slider.Maximum -> Maximum), so a variable no row reads is rejected
    // with one lookup instead of a walk over every row.
    private readonly HashSet<string> _readMembers = new HashSet<string>();

    // What the graph was built from, so a changed row is noticed without rebuilding every frame.
    private readonly StateSave[] _sourceStates;
    private readonly List<VariableListSave> _sourceLists = new List<VariableListSave>();
    private readonly List<string?[]> _sourceStrings = new List<string?[]>();
    private readonly int[] _sourceListCounts;
    private readonly string?[] _sourceBaseTypes;
    private readonly List<(string ExposedName, string VariableName)> _sourceExposedNames = new List<(string, string)>();
    private int _exposedNamesVersion;
    private int _sourceVariableCount;
    private readonly string? _baseType;

    // Where the element's own default state is in _sourceStates; the states after it are picked category states.
    private int _defaultStateIndex;

    // What the lines write, by instance ("" for the element itself) and variable, with the last state that has a line for it
    // (an index in _sourceStates). A line counts even when it is not evaluated (a design token without a resolver, a loop),
    // since its stored value replaces what it overrides.
    private readonly Dictionary<string, Dictionary<string, int>> _writes = new Dictionary<string, Dictionary<string, int>>();

    /// <summary>What the lines of the picked category states write.</summary>
    internal LineTarget[] PickedTargets { get; private set; } = Array.Empty<LineTarget>();

    private VariableReferenceGraph(ReferenceRow[] ordered, ReferenceRow[] cyclic, StateSave[] sourceStates,
        string? baseType, bool hasChains)
    {
        _hasChains = hasChains;
        _orderedRows = ordered;
        _cyclicRows = cyclic;
        _sourceStates = sourceStates;
        _baseType = baseType;
        _sourceListCounts = new int[sourceStates.Length];
        _sourceBaseTypes = new string?[sourceStates.Length];

        _loadOrderRows = ordered;

        List<ReferenceRow> live = new List<ReferenceRow>(ordered.Length);
        foreach (ReferenceRow row in ordered)
        {
            if (row.IsLiveEvaluable)
            {
                live.Add(row);
            }
        }
        _liveRows = live.ToArray();
        foreach (ReferenceRow row in _liveRows)
        {
            foreach (string read in row.ReadNames)
            {
                _readMembers.Add(read.Substring(read.LastIndexOf('.') + 1));
                if (read.StartsWith("Parent.", StringComparison.Ordinal))
                {
                    ReadsOwnParent = true;
                }
            }
            foreach (string member in row.ParentMembers)
            {
                _readMembers.Add(member.Substring(member.LastIndexOf('.') + 1));
            }
        }
        foreach (ReferenceRow row in _liveRows)
        {
            if (row.RerunsAfterLayout)
            {
                HasLiveLayoutRows = true;
                if (!row.NeedsExpressions)
                {
                    HasPlainLiveLayoutRows = true;
                }
            }
            if (row.ReadsSiblingIndex)
            {
                HasSiblingIndexRows = true;
            }
        }
    }

    /// <summary>True when the element has at least one reference row.</summary>
    public bool HasRows => _loadOrderRows.Length > 0 || _cyclicRows.Length > 0;

    /// <summary>
    /// True when a re-evaluable row reads a value that changes with layout rather than through a variable:
    /// a laid-out value such as <c>AbsoluteWidth</c>, or <c>Index</c>.
    /// </summary>
    internal bool HasLiveLayoutRows { get; private set; }

    internal bool ReadsOwnParent { get; private set; }

    /// <summary>True when one of the rows of <see cref="HasLiveLayoutRows"/> reads only names, so it applies without Gum.Expressions.</summary>
    internal bool HasPlainLiveLayoutRows { get; private set; }

    /// <summary>True when a re-evaluable row reads <c>Index</c>, which changes when a sibling is added, removed or moved.</summary>
    internal bool HasSiblingIndexRows { get; private set; }

    /// <summary>True when some row reads a variable another row writes.</summary>
    public bool HasChains => _hasChains;

    /// <summary>True when a base component, rather than the element itself, owns at least one row.</summary>
    internal bool HasInheritedRows { get; private set; }

    /// <summary>
    /// Every row in dependency order: a row comes after every row writing a variable it reads. Rows that
    /// are part of a cycle are not included. Live re-evaluation skips the rows with
    /// <see cref="ReferenceRow.IsLiveEvaluable"/> false.
    /// </summary>
    public IReadOnlyList<ReferenceRow> OrderedRows => _orderedRows;

    /// <summary>
    /// Rows that depend on themselves, directly or through other rows. A cycle is never evaluated, at
    /// creation or live, since there is no order to evaluate it in: its rows keep their stored values.
    /// </summary>
    public IReadOnlyList<ReferenceRow> CyclicRows => _cyclicRows;

    /// <summary>
    /// The order to apply the rows when the element is created: dependency order. Cyclic rows are left
    /// out, so they keep their stored values.
    /// </summary>
    internal IReadOnlyList<ReferenceRow> LoadOrderRows => _loadOrderRows;

    /// <summary>True while rows are being re-evaluated, so the writes they make do not trigger further re-evaluation.</summary>
    internal static bool IsSuppressed => _suppressionDepth > 0;

    /// <summary>
    /// Runs <paramref name="action"/> without live re-evaluation of references, for a caller that has
    /// already evaluated them into the values it is about to apply.
    /// </summary>
    public static void RunWithoutReevaluation(Action action)
    {
        BeginSuppression();
        try
        {
            action();
        }
        finally
        {
            EndSuppression();
        }
    }

    internal static void BeginSuppression() => _suppressionDepth++;

    internal static void EndSuppression() => _suppressionDepth--;

    /// <summary>
    /// The graph for <paramref name="element"/>'s own rows and those it inherits from its base elements,
    /// built from each level's default state. Cached per element and rebuilt when the rows change.
    /// </summary>
    public static VariableReferenceGraph GetFor(ElementSave element)
    {
        if (_cache.TryGetValue(element, out VariableReferenceGraph? cached) && cached.IsCurrent(element))
        {
            return cached;
        }

        List<StateSave> states = GetDefaultStates(element);

        // Live evaluation never re-runs a loop through other elements as a unit; the apply paths find it
        // with GetForApply, so a change to another element cannot leave this cached graph stale.
        VariableReferenceGraph graph = Create(element, states, false);
        // AddOrUpdate, not Remove then Add: two threads building the same element would both Add (#8615).
        _cache.AddOrUpdate(element, graph);
        return graph;
    }

    // Graphs with picked category states on top of the default states, one per combination in use.
    private static readonly ConditionalWeakTable<ElementSave, List<VariableReferenceGraph>> _pickedStateCache =
        new ConditionalWeakTable<ElementSave, List<VariableReferenceGraph>>();
    private const int MaximumPickedStateGraphs = 64;

    /// <summary>
    /// Like <see cref="GetFor(ElementSave)"/>, for a visual whose applied category states in
    /// <paramref name="pickedStates"/> (the last applied one last) have lines. Such a line replaces the default-state line
    /// for the same variable. One that replaces nothing is not re-evaluated: the state's stored value stands.
    /// </summary>
    internal static VariableReferenceGraph GetFor(ElementSave element, List<StateSave> pickedStates)
    {
        if (pickedStates.Count == 0)
        {
            return GetFor(element);
        }

        List<VariableReferenceGraph> graphs = _pickedStateCache.GetOrCreateValue(element);
        lock (graphs)
        {
            for (int i = 0; i < graphs.Count; i++)
            {
                if (graphs[i].HasPickedStates(pickedStates))
                {
                    if (graphs[i].IsCurrent(element))
                    {
                        return graphs[i];
                    }
                    graphs.RemoveAt(i);
                    break;
                }
            }

            List<StateSave> states = GetDefaultStates(element);
            int defaultStateIndex = states.Count - 1;
            states.AddRange(pickedStates);
            VariableReferenceGraph graph = Create(element, states, false, defaultStateIndex);
            if (graphs.Count >= MaximumPickedStateGraphs)
            {
                graphs.Clear();
            }
            graphs.Add(graph);
            return graph;
        }
    }

    private bool HasPickedStates(List<StateSave> pickedStates)
    {
        int first = _defaultStateIndex + 1;
        if (_sourceStates.Length - first != pickedStates.Count)
        {
            return false;
        }
        for (int i = 0; i < pickedStates.Count; i++)
        {
            if (!ReferenceEquals(_sourceStates[first + i], pickedStates[i]))
            {
                return false;
            }
        }
        return true;
    }

    // The default state of each base element, the farthest base first, then the element's own.
    private static List<StateSave> GetDefaultStates(ElementSave element)
    {
        List<StateSave> states = new List<StateSave>();
        List<ElementSave> baseElements = ObjectFinder.Self.GetBaseElements(element);
        for (int i = baseElements.Count - 1; i >= 0; i--)
        {
            if (baseElements[i].DefaultState != null)
            {
                states.Add(baseElements[i].DefaultState!);
            }
        }
        if (element.DefaultState != null)
        {
            states.Add(element.DefaultState);
        }
        return states;
    }

    /// <summary>True when the state has a non-empty <c>VariableReferences</c> list.</summary>
    internal static bool HasReferenceLines(StateSave state)
    {
        List<VariableListSave> lists = state.VariableLists;
        for (int i = 0; i < lists.Count; i++)
        {
            if (lists[i].GetRootName() == "VariableReferences" && lists[i].ValueAsIList.Count > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a line writes the variable of the instance, or of the element itself when it is null.</summary>
    internal bool Writes(string? instanceName, string variableName) => GetWriterIndex(instanceName, variableName) >= 0;

    /// <summary><see cref="Writes"/> for the lines of the picked category states only.</summary>
    internal bool PickedStateWrites(string? instanceName, string variableName) =>
        GetWriterIndex(instanceName, variableName) > _defaultStateIndex;

    /// <summary>The state whose line for the variable is in force, or null when no line writes it.</summary>
    internal StateSave? GetWriter(in LineTarget target)
    {
        int index = GetWriterIndex(target.InstanceName, target.VariableName);
        return index < 0 ? null : _sourceStates[index];
    }

    private int GetWriterIndex(string? instanceName, string variableName) =>
        _writes.TryGetValue(instanceName ?? "", out Dictionary<string, int>? names)
            && names.TryGetValue(variableName, out int index) ? index : -1;

    /// <summary>The re-evaluable row that writes the variable, or null.</summary>
    internal ReferenceRow? FindRowWriting(string? instanceName, string variableName)
    {
        for (int i = _liveRows.Length - 1; i >= 0; i--)
        {
            if (_liveRows[i].Target.InstanceName == instanceName && _liveRows[i].Target.VariableName == variableName)
            {
                return _liveRows[i];
            }
        }
        return null;
    }

    /// <summary>The row, and the rows that read its result, in evaluation order.</summary>
    internal void FindRowAndReaders(ReferenceRow first, List<ReferenceRow> results, bool skipRowsNeedingExpressions,
        GraphicalUiElement liveRoot)
    {
        results.Clear();
        if (skipRowsNeedingExpressions && first.NeedsExpressions)
        {
            return;
        }
        results.Add(first);
        _scratch.Clear();
        first.AddWrittenNamesTo(_scratch);
        for (int i = Array.IndexOf(_liveRows, first) + 1; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if ((!skipRowsNeedingExpressions || !row.NeedsExpressions) && ReadsAny(row, _scratch)
                && !liveRoot.IsWrittenFromOutside(row.SourceObject, row.Left))
            {
                results.Add(row);
                row.AddWrittenNamesTo(_scratch);
            }
        }
    }

    /// <summary>
    /// Whether the row reads, directly or through other rows of <paramref name="liveRoot"/>, one of the changed variables,
    /// each given as <see cref="GraphicalUiElement.ResolveVariable"/> finds it. The results of the rows in between are added.
    /// </summary>
    internal bool IsRowDrivenBy(ReferenceRow target, HashSet<(GraphicalUiElement? Owner, string VariableName)> changed,
        GraphicalUiElement liveRoot)
    {
        foreach (ReferenceRow row in _liveRows)
        {
            bool isDriven = false;
            for (int i = 0; i < row.ReadNames.Length && !isDriven; i++)
            {
                isDriven = changed.Contains(liveRoot.ResolveVariable(row.ReadNames[i]));
            }
            foreach (string member in row.ParentMembers)
            {
                // Any instance can be the parent at runtime.
                foreach ((GraphicalUiElement? _, string variableName) in changed)
                {
                    isDriven |= variableName == member;
                }
            }
            if (isDriven)
            {
                if (row == target)
                {
                    return true;
                }
                changed.Add(liveRoot.ResolveVariable(row.WrittenName));
            }
        }
        return false;
    }

    // Whether the type's own lines write the variable, through an exposed name too.
    private static bool TypeWrites(ElementSave? type, string variableName)
    {
        if (type == null || type is StandardElementSave)
        {
            return false;
        }
        if (GetFor(type).Writes(null, variableName))
        {
            return true;
        }
        if (!GetExposedNames(GetDefaultStates(type)).TryGetValue(variableName, out VariableSave? exposed))
        {
            return false;
        }
        string instanceName = exposed.SourceObject!;
        string innerName = exposed.GetRootName();
        InstanceSave? instance = type.GetInstance(instanceName);
        return GetFor(type).Writes(instanceName, innerName)
            || (instance != null && TypeWrites(ObjectFinder.Self.GetElementSave(instance), innerName));
    }

    private Dictionary<string, string>? _exposedVariables;

    /// <summary>The variable (<c>Instance.Variable</c>) behind each name the element exposes, its base elements' included.</summary>
    internal Dictionary<string, string> ExposedVariables
    {
        get
        {
            if (_exposedVariables == null)
            {
                Dictionary<string, string> exposedVariables = new Dictionary<string, string>();
                foreach (KeyValuePair<string, VariableSave> exposed in GetExposedNames(_sourceStates))
                {
                    exposedVariables[exposed.Key] = exposed.Value.Name;
                }
                _exposedVariables = exposedVariables;
            }
            return _exposedVariables;
        }
    }

    // The instance variable each exposed name stands for; a later state's wins.
    private static Dictionary<string, VariableSave> GetExposedNames(IReadOnlyList<StateSave> states)
    {
        Dictionary<string, VariableSave> exposedNames = new Dictionary<string, VariableSave>();
        for (int i = 0; i < states.Count; i++)
        {
            foreach (VariableSave variable in states[i].Variables)
            {
                if (!string.IsNullOrEmpty(variable.ExposedAsName) && !string.IsNullOrEmpty(variable.SourceObject))
                {
                    exposedNames[variable.ExposedAsName!] = variable;
                }
            }
        }
        return exposedNames;
    }

    private static void FindWrittenAliases(ElementSave element, List<ReferenceRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }
        // Names are exposed in default states, also for the rows of another state.
        Dictionary<string, VariableSave> exposedNames = GetExposedNames(GetDefaultStates(element));
        if (exposedNames.Count == 0)
        {
            return;
        }

        Dictionary<string, List<string>> namesByVariable = new Dictionary<string, List<string>>();
        foreach (KeyValuePair<string, VariableSave> exposed in exposedNames)
        {
            if (!namesByVariable.TryGetValue(exposed.Value.Name, out List<string>? names))
            {
                names = new List<string> { exposed.Value.Name };
                namesByVariable[exposed.Value.Name] = names;
            }
            names.Add(exposed.Key);
        }
        foreach (ReferenceRow row in rows)
        {
            string variable = exposedNames.TryGetValue(row.WrittenName, out VariableSave? behind) ? behind.Name : row.WrittenName;
            if (namesByVariable.TryGetValue(variable, out List<string>? allNames))
            {
                row.WrittenAliases = allNames.FindAll(name => name != row.WrittenName).ToArray();
            }
        }
    }

    // A variable a line writes and the state (as an index in the states given to Create) that holds the line.
    internal struct LineTarget
    {
        public string? InstanceName;
        public string VariableName;
        public int StateIndex;
        // The variable relative to the element, such as Instance.Width.
        public string WrittenName;
        // The line reads an instance the element does not have, so it never gives a value and overrides nothing.
        public bool IsBroken;
    }

    // A plain path is Instance.Variable; anything else with a dot can name a type (Math.PI), which only Gum.Expressions knows.
    private static bool ReadsMissingInstance(ElementSave element, string right, List<string> reads)
    {
        if (reads.Count == 0 || ElementSaveExtensions.NeedsExpressions(right))
        {
            return false;
        }
        string read = reads[0];
        int dot = read.IndexOf('.');
        if (dot <= 0 || LiveReferenceNames.IsLiveName(read))
        {
            return false;
        }
        string owner = read.Substring(0, dot);
        return owner != "Parent" && element.GetInstance(owner) == null;
    }

    // Leaves one state's lines per variable, the last one's: the lines it overrides don't run. A picked state's line that
    // overrides nothing is left out too, see GetFor(ElementSave, IReadOnlyList<StateSave>).
    private static void RemoveOverriddenRows(ElementSave element, List<ReferenceRow> rows, List<int> rowTargets,
        List<LineTarget> targets, int defaultStateIndex)
    {
        Dictionary<(string, string), int> lastState = new Dictionary<(string, string), int>();
        Dictionary<(string, string), int> firstState = new Dictionary<(string, string), int>();
        foreach (LineTarget target in targets)
        {
            if (target.IsBroken)
            {
                continue;
            }
            // Targets are in state order.
            (string, string) key = (target.InstanceName ?? "", target.VariableName);
            lastState[key] = target.StateIndex;
            if (!firstState.ContainsKey(key))
            {
                firstState[key] = target.StateIndex;
            }
        }

        int kept = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            LineTarget target = targets[rowTargets[i]];
            if (target.IsBroken)
            {
                rows[kept++] = rows[i];
                continue;
            }
            (string, string) key = (target.InstanceName ?? "", target.VariableName);
            bool runs = lastState[key] == target.StateIndex;
            if (runs && target.StateIndex > defaultStateIndex && firstState[key] > defaultStateIndex)
            {
                InstanceSave? instance = target.InstanceName == null ? null : element.GetInstance(target.InstanceName);
                runs = instance != null && TypeWrites(ObjectFinder.Self.GetElementSave(instance), target.VariableName);
            }
            if (runs)
            {
                rows[kept++] = rows[i];
            }
        }
        rows.RemoveRange(kept, rows.Count - kept);
    }

    /// <summary>
    /// The graph for the rows on a single <paramref name="state"/> of <paramref name="element"/>, such
    /// as the state an animation preview is applying.
    /// </summary>
    public static VariableReferenceGraph GetForState(ElementSave element, StateSave state)
    {
        return Create(element, new[] { state });
    }

    /// <summary>
    /// The graph to apply the rows of <paramref name="state"/> with: like <see cref="GetFor(ElementSave)"/>
    /// for the default state and <see cref="GetForState"/> otherwise, with rows in a loop through other
    /// elements (<c>Panel.A</c> reads <c>Other.B</c>, which reads <c>Panel.A</c>) in <see cref="CyclicRows"/>.
    /// </summary>
    internal static VariableReferenceGraph GetForApply(ElementSave element, StateSave state)
    {
        if (state != element.DefaultState)
        {
            return GetForState(element, state);
        }

        VariableReferenceGraph cached = GetFor(element);
        if (!cached.HasElementReads)
        {
            return cached;
        }

        HashSet<string>? loopRows = DetectCrossElementLoops ? GetCrossLoopRows(element) : null;
        if (loopRows == null || loopRows.Count == 0)
        {
            return cached;
        }

        return Create(element, GetDefaultStates(element), true);
    }

    /// <summary>True when some row reads another element.</summary>
    internal bool HasElementReads { get; private set; }

    /// <summary>
    /// Builds a graph from the rows on <paramref name="states"/>, the least specific state first: a line of a later state
    /// replaces the lines earlier states have for the same variable. Prefer <see cref="GetFor(ElementSave)"/>, which caches.
    /// </summary>
    public static VariableReferenceGraph Create(ElementSave element, IReadOnlyList<StateSave> states) =>
        Create(element, states, true);

    /// <summary>False only in tests, to compare against what applying gave before loops were detected.</summary>
    internal static bool DetectCrossElementLoops = true;

    internal static VariableReferenceGraph Create(ElementSave element, IReadOnlyList<StateSave> states, bool findCrossElementLoops) =>
        Create(element, states, findCrossElementLoops, states.Count - 1);

    private static VariableReferenceGraph Create(ElementSave element, IReadOnlyList<StateSave> states, bool findCrossElementLoops,
        int defaultStateIndex)
    {
        List<ReferenceRow> rows = new List<ReferenceRow>();
        List<LineTarget> targets = new List<LineTarget>();
        // The index in targets of each row's variable.
        List<int> rowTargets = new List<int>();
        Dictionary<string, VariableSave>? exposedNames = null;
        IEnumerable<string> instanceNames = ElementSaveExtensions.GetReferencableInstanceNames(element);
        bool hasInheritedRows = false;
        List<string>? missingInstances = null;
        bool mayNameOwnInstance = false;
        List<(string Name, ElementSave? Element)> elementsLookedUp = new List<(string Name, ElementSave? Element)>();

        for (int stateIndex = 0; stateIndex < states.Count; stateIndex++)
        {
            int rowCountBeforeState = rows.Count;
            foreach (VariableListSave list in states[stateIndex].VariableLists)
            {
                if (list.GetRootName() != "VariableReferences" || list.ValueAsIList.Count == 0)
                {
                    continue;
                }

                string? sourceObject = list.SourceObject;
                InstanceSave? instance = null;
                if (!string.IsNullOrEmpty(sourceObject))
                {
                    instance = element.GetInstance(sourceObject);
                    if (instance == null)
                    {
                        // The instance is gone, or a base has it and this element does not have its copy yet, so there is
                        // nothing for the row to write to.
                        (missingInstances ??= new List<string>()).Add(sourceObject!);
                        continue;
                    }
                }

                ElementSave? channelOwner = instance != null ? ObjectFinder.Self.GetElementSave(instance) : element;

                foreach (object? item in list.ValueAsIList)
                {
                    if (item is not string referenceString)
                    {
                        continue;
                    }

                    foreach (string line in ElementSaveExtensions.ExpandCompositeReferenceLine(referenceString, channelOwner, list.ValueAsIList))
                    {
                        int equalsIndex = line.IndexOf('=');
                        if (line.StartsWith("//") || equalsIndex < 0)
                        {
                            continue;
                        }

                        string left = line.Substring(0, equalsIndex).Trim();
                        string right = line.Substring(equalsIndex + 1).Trim();
                        if (left.Length == 0 || right.Length == 0)
                        {
                            continue;
                        }
                        LineTarget target = new LineTarget { InstanceName = instance?.Name, VariableName = left, StateIndex = stateIndex };
                        if (instance == null && states.Count > 1
                            && (exposedNames ??= GetExposedNames(states)).TryGetValue(left, out VariableSave? exposed))
                        {
                            target.InstanceName = exposed.SourceObject;
                            target.VariableName = exposed.GetRootName();
                        }
                        target.WrittenName = target.InstanceName == null
                            ? target.VariableName
                            : target.InstanceName + "." + target.VariableName;
                        targets.Add(target);
                        if (DesignTokenReferences.IsTokenReference(right))
                        {
                            // A design token row is resolved and baked by the tool; the runtime never evaluates it. A
                            // token reads nothing in the project, so it is scanned as a number.
                            if (ElementSaveExtensions.CustomResolveDesignTokens == null)
                            {
                                continue;
                            }
                            right = DesignTokenReferences.ReplaceTokens(right, (_, _) => "0")!;
                        }

                        mayNameOwnInstance |= ElementSaveExtensions.MayNameInstanceWithDash(right);
                        right = ElementSaveExtensions.ResolveOwnerPrefix(right, sourceObject, instanceNames, true, elementsLookedUp);
                        right = StripOwnElementQualifier(right, element);

                        List<string> reads = new List<string>();
                        List<string> elementReads = new List<string>();
                        bool readsLiveLayout = ScanReads(right, reads, elementReads);
                        string[] parentMembers = Array.Empty<string>();
                        if (ElementSaveExtensions.ReadsParent(right))
                        {
                            // A parent changes with no variable set (AddChild, Parent = ...), and its layout follows,
                            // so the row re-runs after each layout of its owner like an Absolute* row.
                            readsLiveLayout = true;
                            parentMembers = AddParentReads(right, states[stateIndex], reads);
                        }

                        target.IsBroken = ReadsMissingInstance(element, right, reads);
                        targets[targets.Count - 1] = target;

                        // Assigning these through a state renames the element itself, which a live
                        // re-evaluation must never do.
                        bool isLiveEvaluable = !(instance == null && (left == "Name" || left == "BaseType"));

                        rows.Add(new ReferenceRow(sourceObject, instance, left, line, reads.ToArray(),
                            elementReads.ToArray(), readsLiveLayout, isLiveEvaluable, rows.Count, ElementSaveExtensions.NeedsExpressions(right))
                        {
                            Target = target,
                            DeclaredIn = states[stateIndex].ParentContainer,
                            ParentMembers = parentMembers
                        });
                        rowTargets.Add(targets.Count - 1);
                    }
                }
            }

            // Rows a base component owns were evaluated against that component's values when the base
            // state was applied, so a derived element overriding what they read needs them again.
            // A standard element's rows are styling, which stays explicit.
            if (rows.Count > rowCountBeforeState && stateIndex < defaultStateIndex &&
                states[stateIndex].ParentContainer is not StandardElementSave)
            {
                hasInheritedRows = true;
            }
        }

        if (states.Count > 1 && rows.Count > 0)
        {
            RemoveOverriddenRows(element, rows, rowTargets, targets, defaultStateIndex);
        }

        FindWrittenAliases(element, rows);
        Order(rows, out ReferenceRow[] ordered, out ReferenceRow[] cyclic, out bool hasChains);

        bool hasElementReads = rows.Exists(row => row.ElementReads.Count > 0);
        if (findCrossElementLoops && hasElementReads && DetectCrossElementLoops)
        {
            MoveCrossElementLoopRows(element, ref ordered, ref cyclic);
        }

        StateSave[] sourceStates = new StateSave[states.Count];
        for (int i = 0; i < states.Count; i++)
        {
            sourceStates[i] = states[i];
        }

        VariableReferenceGraph graph = new VariableReferenceGraph(ordered, cyclic, sourceStates, element.BaseType, hasChains);
        graph.HasInheritedRows = hasInheritedRows;
        graph.HasElementReads = hasElementReads;
        graph._defaultStateIndex = defaultStateIndex;
        targets.RemoveAll(target => target.IsBroken);
        foreach (LineTarget target in targets)
        {
            // Targets are in state order, so the last state's index stays.
            string instanceName = target.InstanceName ?? "";
            if (!graph._writes.TryGetValue(instanceName, out Dictionary<string, int>? names))
            {
                names = new Dictionary<string, int>();
                graph._writes[instanceName] = names;
            }
            names[target.VariableName] = target.StateIndex;
        }
        targets.RemoveAll(target => target.StateIndex <= defaultStateIndex);
        graph.PickedTargets = targets.ToArray();
        graph._missingInstances = missingInstances;
        graph.RecordSources();
        if (mayNameOwnInstance)
        {
            graph.RecordInstanceNames(null, element);
        }
        foreach ((string name, ElementSave? lookedUp) in elementsLookedUp)
        {
            graph.RecordInstanceNames(name, lookedUp);
        }
        return graph;
    }

    /// <summary>
    /// Finds the rows affected when the given variables change: rows that read one of them, and rows that
    /// read a variable written by an affected row. Results are in evaluation order. Existing contents of
    /// <paramref name="results"/> are replaced.
    /// </summary>
    /// <param name="changed">The variables that changed. Only their names are used.</param>
    /// <param name="results">Receives the affected rows.</param>
    /// <param name="includeLiveLayoutRows">When true, rows reading a laid-out value such as
    /// <c>AbsoluteWidth</c> are always affected, since any change can move the layout.</param>
    public void FindAffectedRows(IReadOnlyList<VariableSave> changed, List<ReferenceRow> results,
        bool includeLiveLayoutRows = true) =>
        FindAffectedRows(changed, results, includeLiveLayoutRows, skipRowsNeedingExpressions: false);

    // skipRowsNeedingExpressions: leave out the rows only Gum.Expressions can evaluate, and the rows reached only through them,
    // for a live update without the package, where those rows never apply.
    // liveRoot: leave out the rows a line outside this visual overrides, and the rows reached only through them.
    internal void FindAffectedRows(IReadOnlyList<VariableSave> changed, List<ReferenceRow> results,
        bool includeLiveLayoutRows, bool skipRowsNeedingExpressions, GraphicalUiElement? liveRoot = null)
    {
        results.Clear();
        if (_liveRows.Length == 0)
        {
            return;
        }

        _scratch.Clear();
        for (int i = 0; i < changed.Count; i++)
        {
            _scratch.Add(changed[i].Name);
        }
        Select(results, false, includeLiveLayoutRows, skipRowsNeedingExpressions, liveRoot);
    }

    /// <inheritdoc cref="FindAffectedRows(IReadOnlyList{VariableSave}, List{ReferenceRow}, bool)"/>
    public void FindAffectedRows(IEnumerable<string> changedNames, List<ReferenceRow> results,
        bool includeLiveLayoutRows = true)
    {
        results.Clear();
        if (_liveRows.Length == 0)
        {
            return;
        }

        _scratch.Clear();
        foreach (string name in changedNames)
        {
            _scratch.Add(name);
        }
        Select(results, false, includeLiveLayoutRows);
    }

    /// <summary>
    /// The rows that read a laid-out value or <c>Index</c>, and the rows reading a result of one of those, in
    /// evaluation order. <paramref name="skipRowsNeedingExpressions"/> leaves out rows only Gum.Expressions evaluates, and
    /// <paramref name="liveRoot"/> the rows a line outside that visual overrides.
    /// </summary>
    internal void FindLiveLayoutRows(List<ReferenceRow> results, bool skipRowsNeedingExpressions = false,
        GraphicalUiElement? liveRoot = null)
    {
        results.Clear();
        _scratch.Clear();
        for (int i = 0; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if (skipRowsNeedingExpressions && row.NeedsExpressions)
            {
                continue;
            }
            if ((row.RerunsAfterLayout || ReadsAny(row, _scratch))
                && liveRoot?.IsWrittenFromOutside(row.SourceObject, row.Left) != true)
            {
                results.Add(row);
                row.AddWrittenNamesTo(_scratch);
            }
        }
    }

    /// <summary>
    /// Finds the rows affected when a single variable changes. See
    /// <see cref="FindAffectedRows(IReadOnlyList{VariableSave}, List{ReferenceRow}, bool)"/>.
    /// </summary>
    public void FindAffectedRows(string changedName, List<ReferenceRow> results, bool includeLiveLayoutRows = true)
    {
        results.Clear();
        if (_liveRows.Length == 0)
        {
            return;
        }

        _scratch.Clear();
        _scratch.Add(changedName);
        Select(results, false, includeLiveLayoutRows);
    }

    /// <summary>
    /// Evaluates every row in dependency order onto <paramref name="liveRoot"/>, so a row reading another
    /// row's result sees it whatever order the rows are written in. Rows in a cycle, and rows a line of an applied
    /// category state overrides, are skipped. Rows are
    /// read from the element's authored values. The authored data is not changed.
    /// </summary>
    /// <param name="element">The element the graph was built for.</param>
    /// <param name="liveRoot">The visual for <paramref name="element"/>.</param>
    public void ApplyAll(ElementSave element, GraphicalUiElement liveRoot)
    {
        StateSave evaluationState = new StateSave { Name = "References", ParentContainer = element };
        IReadOnlyList<ReferenceRow> rows = _liveRows;
        if (HasElementReads && element.DefaultState != null)
        {
            // A loop through other elements is not evaluated, like a loop within this one.
            IReadOnlyList<ReferenceRow> crossLoops = GetForApply(element, element.DefaultState).CyclicRows;
            List<ReferenceRow> withoutLoops = new List<ReferenceRow>(_liveRows.Length);
            foreach (ReferenceRow row in _liveRows)
            {
                bool inLoop = false;
                foreach (ReferenceRow loopRow in crossLoops)
                {
                    if (loopRow.WrittenName == row.WrittenName && loopRow.Line == row.Line)
                    {
                        inLoop = true;
                        break;
                    }
                }
                if (!inLoop)
                {
                    withoutLoops.Add(row);
                }
            }
            rows = withoutLoops;
        }
        if (liveRoot.HasPickedReferenceStates)
        {
            List<ReferenceRow> running = new List<ReferenceRow>(rows.Count);
            foreach (ReferenceRow row in rows)
            {
                if (!liveRoot.IsWrittenByPickedState(row.SourceObject, row.Left))
                {
                    running.Add(row);
                }
            }
            rows = running;
        }
        Evaluate(rows, evaluationState, liveRoot);
    }

    /// <summary>
    /// Every re-evaluable row in evaluation order, for a caller that cannot tell which variables changed.
    /// </summary>
    public void FindAllRows(List<ReferenceRow> results)
    {
        results.Clear();
        results.AddRange(_liveRows);
    }

    /// <summary>
    /// Same as <see cref="IsAffectedBy(string)"/>. <paramref name="includeLiveLayout"/> is ignored: rows reading a
    /// laid-out value used to count as affected by every name, and now re-run after a layout of their owner.
    /// </summary>
    // Obsoleted 2026-12-05 (#8890); keep until at least 2027-06-05.
    [System.Obsolete("includeLiveLayout is ignored: rows reading a laid-out value re-run after layout, not on every set. Call the overload without it. Obsolete since December 2026.")]
    public bool IsAffectedBy(string variableName, bool includeLiveLayout) => IsAffectedBy(variableName);

    /// <summary>
    /// Same as <see cref="IsAffectedBy(string, string)"/>. <paramref name="includeLiveLayout"/> is ignored, as in
    /// <see cref="IsAffectedBy(string, bool)"/>.
    /// </summary>
    // Obsoleted 2026-12-05 (#8890); keep until at least 2027-06-05.
    [System.Obsolete("includeLiveLayout is ignored: rows reading a laid-out value re-run after layout, not on every set. Call the overload without it. Obsolete since December 2026.")]
    public bool IsAffectedBy(string instanceName, string memberName, bool includeLiveLayout) =>
        IsAffectedBy(instanceName, memberName);

    /// <summary>
    /// True when changing the variable can affect a row because a row reads it. A cheap check that avoids
    /// building anything for a change no row cares about. Rows reading a laid-out value or <c>Index</c> re-run
    /// after a layout of their owner instead, not on every set.
    /// </summary>
    public bool IsAffectedBy(string variableName) => IsAffectedByLive(variableName, skipRowsNeedingExpressions: false);

    // skipRowsNeedingExpressions: as in FindAffectedRows, for a live update without Gum.Expressions.
    internal bool IsAffectedByLive(string variableName, bool skipRowsNeedingExpressions)
    {
        if (variableName.IndexOf('.') < 0 && !_readMembers.Contains(variableName))
        {
            return false;
        }

        for (int i = 0; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if (skipRowsNeedingExpressions && row.NeedsExpressions)
            {
                continue;
            }
            string[] reads = row.ReadNames;
            for (int j = 0; j < reads.Length; j++)
            {
                if (string.Equals(reads[j], variableName, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            if (row.ReadsParentMember(variableName))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// <see cref="IsAffectedBy(string)"/> for the variable <c>instanceName.memberName</c>, without building the name.
    /// </summary>
    public bool IsAffectedBy(string instanceName, string memberName) =>
        IsAffectedByLive(instanceName, memberName, skipRowsNeedingExpressions: false);

    // skipRowsNeedingExpressions: as in FindAffectedRows, for a live update without Gum.Expressions.
    internal bool IsAffectedByLive(string instanceName, string memberName, bool skipRowsNeedingExpressions) =>
        FindReadName(instanceName, memberName, skipRowsNeedingExpressions) != null
        || ReadsParentMember(instanceName, memberName, skipRowsNeedingExpressions);

    // Whether a row reads memberName through Instance.Parent, so a change on any instance can be its parent's.
    private bool ReadsParentMember(string instanceName, string memberName, bool skipRowsNeedingExpressions)
    {
        if (!_readMembers.Contains(memberName))
        {
            return false;
        }
        for (int i = 0; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if ((!skipRowsNeedingExpressions || !row.NeedsExpressions) && row.ReadsParentMember(instanceName, memberName))
            {
                return true;
            }
        }
        return false;
    }

    // The name instanceName.memberName as a row reads it, so a report can use that string instead of building one.
    // Null when no live row reads it.
    internal string? FindReadName(string instanceName, string memberName, bool skipRowsNeedingExpressions)
    {
        if (!_readMembers.Contains(memberName))
        {
            return null;
        }

        for (int i = 0; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if (skipRowsNeedingExpressions && row.NeedsExpressions)
            {
                continue;
            }
            string[] reads = row.ReadNames;
            for (int j = 0; j < reads.Length; j++)
            {
                string read = reads[j];
                if (read.Length == instanceName.Length + 1 + memberName.Length
                    && read[instanceName.Length] == '.'
                    && string.CompareOrdinal(read, 0, instanceName, 0, instanceName.Length) == 0
                    && string.CompareOrdinal(read, instanceName.Length + 1, memberName, 0, memberName.Length) == 0)
                {
                    return read;
                }
            }
        }
        return null;
    }

    private void Select(List<ReferenceRow> results, bool all, bool includeLiveLayoutRows, bool skipRowsNeedingExpressions = false,
        GraphicalUiElement? liveRoot = null)
    {
        for (int i = 0; i < _liveRows.Length; i++)
        {
            ReferenceRow row = _liveRows[i];
            if (skipRowsNeedingExpressions && row.NeedsExpressions)
            {
                continue;
            }
            if ((all || (includeLiveLayoutRows && row.ReadsLiveLayout) || ReadsAny(row, _scratch))
                && liveRoot?.IsWrittenFromOutside(row.SourceObject, row.Left) != true)
            {
                results.Add(row);
                row.AddWrittenNamesTo(_scratch);
            }
        }
    }

    private static bool ReadsAny(ReferenceRow row, HashSet<string> names)
    {
        string[] reads = row.ReadNames;
        for (int i = 0; i < reads.Length; i++)
        {
            if (names.Contains(reads[i]))
            {
                return true;
            }
        }
        if (row.ParentMembers.Length > 0)
        {
            foreach (string name in names)
            {
                if (row.ReadsParentMember(name))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Evaluates each row against <paramref name="evaluationState"/>, in order, writing every result back
    /// into that state so later rows read it, and, when <paramref name="liveRoot"/> is given, onto the
    /// live visual.
    /// </summary>
    /// <param name="rows">The rows to evaluate, in dependency order, such as from <see cref="FindAffectedRows(string, List{ReferenceRow}, bool)"/>.</param>
    /// <param name="evaluationState">Holds the values the rows should read in place of the authored ones.
    /// Its <c>ParentContainer</c> must be the element the rows belong to. It is modified.</param>
    /// <param name="liveRoot">The visual for the element, or null to update only the state.</param>
    public static void Evaluate(IReadOnlyList<ReferenceRow> rows, StateSave evaluationState, GraphicalUiElement? liveRoot)
    {
        BeginSuppression();
        try
        {
            for (int i = 0; i < rows.Count; i++)
            {
                ReferenceRow row = rows[i];
                ElementSaveExtensions.VariableReferenceAssignmentResult result =
                    ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(
                        row.Instance, row.Line, evaluationState, liveRoot, propagateNull: true, readFormsInputs: false, row);

                if (liveRoot == null || (result.NewValue == null && !result.AssignsNull) || result.VariableName == null)
                {
                    continue;
                }

                GraphicalUiElement? owner = string.IsNullOrEmpty(row.SourceObject)
                    ? liveRoot
                    : liveRoot.GetGraphicalUiElementByName(row.SourceObject);
                if (owner == null)
                {
                    continue;
                }

                owner.SetProperty(row.Left, result.NewValue);
                owner.RecordReferenceInput(row.Left, result.NewValue);

                // The write above reports to nobody (see BeginSuppression). A child component's own
                // rows that read what this row just wrote still need it; the child's rows cannot lead
                // back here, so this does not loop.
                if (owner != liveRoot)
                {
                    owner.NotifyVariableChanged(row.Left, result.NewValue);
                }
            }
        }
        finally
        {
            EndSuppression();
        }
    }

    // Kahn's algorithm, always taking the earliest-written ready row, so rows with no dependency between
    // them keep their written order and an already-ordered list comes out unchanged.
    private static void Order(List<ReferenceRow> rows, out ReferenceRow[] ordered, out ReferenceRow[] cyclic,
        out bool hasChains)
    {
        hasChains = false;
        int count = rows.Count;
        if (count == 0)
        {
            ordered = NoRows;
            cyclic = NoRows;
            return;
        }

        Dictionary<string, List<int>> writersByName = new Dictionary<string, List<int>>();
        for (int i = 0; i < count; i++)
        {
            AddWriter(writersByName, rows[i], i);
        }

        // dependents[w] = rows that must run after row w
        List<int>[] dependents = new List<int>[count];
        int[] waitingOn = new int[count];
        for (int i = 0; i < count; i++)
        {
            dependents[i] = new List<int>();
        }
        for (int reader = 0; reader < count; reader++)
        {
            HashSet<int> writersOfReader = new HashSet<int>();
            foreach (string read in rows[reader].ReadNames)
            {
                if (writersByName.TryGetValue(read, out List<int>? writers))
                {
                    foreach (int writer in writers)
                    {
                        writersOfReader.Add(writer);
                    }
                }
            }
            foreach (int writer in writersOfReader)
            {
                dependents[writer].Add(reader);
                waitingOn[reader]++;
                hasChains = true;
            }
        }

        bool[] done = new bool[count];
        List<ReferenceRow> orderedList = new List<ReferenceRow>(count);
        while (true)
        {
            int next = -1;
            for (int i = 0; i < count; i++)
            {
                if (!done[i] && waitingOn[i] == 0)
                {
                    next = i;
                    break;
                }
            }
            if (next < 0)
            {
                break;
            }
            done[next] = true;
            orderedList.Add(rows[next]);
            foreach (int dependent in dependents[next])
            {
                waitingOn[dependent]--;
            }
        }

        // What is left is on a cycle or downstream of one. Rows downstream of a cycle (nothing in the
        // remainder reads them) can still be ordered, last to first, once the cycle is set aside.
        List<ReferenceRow> downstream = new List<ReferenceRow>();
        bool peeled = true;
        while (peeled)
        {
            peeled = false;
            for (int i = count - 1; i >= 0; i--)
            {
                if (done[i])
                {
                    continue;
                }
                bool hasRemainingDependent = false;
                foreach (int dependent in dependents[i])
                {
                    if (!done[dependent] && dependent != i)
                    {
                        hasRemainingDependent = true;
                        break;
                    }
                }
                if (!hasRemainingDependent && !dependents[i].Contains(i))
                {
                    done[i] = true;
                    downstream.Add(rows[i]);
                    peeled = true;
                }
            }
        }
        downstream.Reverse();
        orderedList.AddRange(downstream);

        List<ReferenceRow> cyclicList = new List<ReferenceRow>();
        for (int i = 0; i < count; i++)
        {
            if (!done[i])
            {
                cyclicList.Add(rows[i]);
            }
        }

        ordered = orderedList.ToArray();
        cyclic = cyclicList.ToArray();
    }

    // Lists the writer under every name of the variable it writes.
    private static void AddWriter(Dictionary<string, List<int>> writersByName, ReferenceRow row, int writer)
    {
        Add(row.WrittenName);
        foreach (string alias in row.WrittenAliases)
        {
            Add(alias);
        }

        void Add(string name)
        {
            if (!writersByName.TryGetValue(name, out List<int>? writers))
            {
                writers = new List<int>();
                writersByName[name] = writers;
            }
            writers.Add(writer);
        }
    }

    // A variable path read from another element, such as "Components/Other.B.Width": group 1 the element,
    // group 2 the variable path after it. For encoded text, see GetElementPathReads.
    private static readonly Regex QualifiedReadRegex = new Regex(
        @"(?<![\w.])(?:global::)?((?:Components|Screens|Standards)/[\w/]+)((?:\.\w+)*)", RegexOptions.Compiled);

    /// <summary>
    /// The variables <paramref name="line"/> reads from elements it names: <c>Components/my-card</c> and <c>Box.X</c>
    /// for <c>X = Components/my-card.Box.X</c>.
    /// </summary>
    internal static IEnumerable<(string QualifiedElementName, string VariablePath)> GetElementPathReads(string line)
    {
        int equalsIndex = line.IndexOf('=');
        if (equalsIndex < 0 || line.IndexOf('/', equalsIndex) < 0)
        {
            yield break;
        }
        foreach (Match match in QualifiedReadRegex.Matches(ElementSaveExtensions.ResolveOwnerPrefix(line.Substring(equalsIndex + 1), null)))
        {
            if (match.Groups[2].Length > 0)
            {
                yield return (ElementSaveExtensions.DecodeOwnerName(match.Groups[1].Value),
                    ElementSaveExtensions.DecodeOwnerName(match.Groups[2].Value.Substring(1)));
            }
        }
    }

    // Rows of a loop through other elements are not ordered by Order, which sees one element. They move
    // from the ordered rows to the cyclic rows, so every apply path leaves them at their stored values.
    private static void MoveCrossElementLoopRows(ElementSave element, ref ReferenceRow[] ordered, ref ReferenceRow[] cyclic)
    {
        HashSet<string>? loopRows = GetCrossLoopRows(element);
        if (loopRows == null || loopRows.Count == 0)
        {
            return;
        }

        List<ReferenceRow> remaining = new List<ReferenceRow>();
        List<ReferenceRow> moved = new List<ReferenceRow>(cyclic);
        bool movedAny = false;
        foreach (ReferenceRow row in ordered)
        {
            if (loopRows.Contains(LoopKey(row)))
            {
                moved.Add(row);
                movedAny = true;
            }
            else
            {
                remaining.Add(row);
            }
        }
        if (!movedAny)
        {
            return;
        }
        moved.Sort((first, second) => first.AuthoredIndex.CompareTo(second.AuthoredIndex));
        ordered = remaining.ToArray();
        cyclic = moved.ToArray();
    }

    // A row is told apart by the instance it writes through and its text, not by the variable it writes:
    // another row writing the same variable (an override in a state or a derived element) is a different row.
    private static string LoopKey(ReferenceRow row) => row.SourceObject + "|" + row.Line;

    // Every default-state row of the project that is in a loop through two or more elements, found once
    // with one pass over all rows (Tarjan), and kept until a row anywhere changes.
    private sealed class CrossLoopIndex
    {
        public GumProjectSave Project = null!;
        public ElementSave[] Elements = null!;
        public VariableReferenceGraph[] Graphs = null!;
        public Dictionary<ElementSave, HashSet<string>> LoopRows = null!;
    }

    private static CrossLoopIndex? _crossLoopIndex;
    // Per thread: a pass on one thread must not hand its index to a pass on another.
    [ThreadStatic]
    private static CrossLoopIndex? _batchIndex;
    [ThreadStatic]
    private static int _batchDepth;
    private static readonly object CrossLoopLock = new object();

    /// <summary>
    /// Work done finding loops through other elements (elements checked, rows and edges indexed, edges walked),
    /// so tests can assert it stays linear without timing it. Only changed under <see cref="CrossLoopLock"/>.
    /// </summary>
    internal static long CrossLoopSteps;

    /// <summary>
    /// Holds the project's loop index fixed until <see cref="EndBatch"/>, so a pass that applies every
    /// element (rows are not edited during it) checks the index once instead of once per element.
    /// </summary>
    internal static void BeginBatch()
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        lock (CrossLoopLock)
        {
            if (_batchDepth++ == 0 && project != null)
            {
                _batchIndex = GetIndexLocked(project);
            }
        }
    }

    internal static void EndBatch()
    {
        lock (CrossLoopLock)
        {
            if (--_batchDepth == 0)
            {
                _batchIndex = null;
            }
        }
    }

    private static CrossLoopIndex GetIndexLocked(GumProjectSave project)
    {
        CrossLoopIndex? index = _crossLoopIndex;
        if (index == null || !IsCurrent(index, project))
        {
            index = BuildCrossLoopIndex(project);
            _crossLoopIndex = index;
        }
        return index;
    }

    private static HashSet<string>? GetCrossLoopRows(ElementSave element)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        if (project == null)
        {
            return null;
        }

        lock (CrossLoopLock)
        {
            CrossLoopIndex index = _batchIndex != null && ReferenceEquals(_batchIndex.Project, project)
                ? _batchIndex
                : GetIndexLocked(project);
            return index.LoopRows.TryGetValue(element, out HashSet<string>? rows) ? rows : null;
        }
    }

    private static int ProjectElementCount(GumProjectSave project) =>
        project.Screens.Count + project.Components.Count + project.StandardElements.Count;

    private static ElementSave ProjectElementAt(GumProjectSave project, int index)
    {
        if (index < project.Screens.Count)
        {
            return project.Screens[index];
        }
        index -= project.Screens.Count;
        if (index < project.Components.Count)
        {
            return project.Components[index];
        }
        return project.StandardElements[index - project.Components.Count];
    }

    private static bool IsCurrent(CrossLoopIndex index, GumProjectSave project)
    {
        if (!ReferenceEquals(index.Project, project) || index.Elements.Length != ProjectElementCount(project))
        {
            return false;
        }
        for (int i = 0; i < index.Elements.Length; i++)
        {
            CrossLoopSteps++;
            ElementSave element = ProjectElementAt(project, i);
            if (!ReferenceEquals(index.Elements[i], element) || !ReferenceEquals(GetFor(element), index.Graphs[i]))
            {
                return false;
            }
        }
        return true;
    }

    private static CrossLoopIndex BuildCrossLoopIndex(GumProjectSave project)
    {
        int elementCount = ProjectElementCount(project);
        CrossLoopIndex index = new CrossLoopIndex
        {
            Project = project,
            Elements = new ElementSave[elementCount],
            Graphs = new VariableReferenceGraph[elementCount],
            LoopRows = new Dictionary<ElementSave, HashSet<string>>()
        };

        // One node per row (an element's rows, told apart by LoopKey), with the nodes writing each variable.
        // Resolves a name the way ObjectFinder.GetElementSave does without its cache: the first screen, then
        // the first component (both ignoring case), then the first standard element (exact), by name alone.
        Dictionary<string, int> screenByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> componentByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> standardByName = new Dictionary<string, int>(StringComparer.Ordinal);
        List<Dictionary<string, List<int>>> writers = new List<Dictionary<string, List<int>>>();
        List<int> nodeElement = new List<int>();
        List<string> nodeKey = new List<string>();
        List<ReferenceRow> nodeRows = new List<ReferenceRow>();
        for (int e = 0; e < elementCount; e++)
        {
            ElementSave element = ProjectElementAt(project, e);
            index.Elements[e] = element;
            index.Graphs[e] = GetFor(element);
            Dictionary<string, int> byName = element is ScreenSave ? screenByName
                : element is ComponentSave ? componentByName
                : standardByName;
            if (!byName.ContainsKey(element.Name))
            {
                byName[element.Name] = e;
            }
            Dictionary<string, List<int>> writersOfElement = new Dictionary<string, List<int>>();
            writers.Add(writersOfElement);
            HashSet<string> keys = new HashSet<string>();
            foreach (IReadOnlyList<ReferenceRow> rows in new[] { index.Graphs[e].OrderedRows, index.Graphs[e].CyclicRows })
            {
                foreach (ReferenceRow row in rows)
                {
                    string key = LoopKey(row);
                    if (!keys.Add(key))
                    {
                        continue;
                    }
                    CrossLoopSteps++;
                    int node = nodeElement.Count;
                    nodeElement.Add(e);
                    nodeKey.Add(key);
                    nodeRows.Add(row);
                    AddWriter(writersOfElement, row, node);
                }
            }
        }

        // A row reads the rows writing the variables it names: in its own element, or in another.
        List<HashSet<int>> edges = new List<HashSet<int>>(nodeRows.Count);
        bool anyCrossEdge = false;
        for (int node = 0; node < nodeRows.Count; node++)
        {
            HashSet<int> targets = new HashSet<int>();
            edges.Add(targets);
            ReferenceRow row = nodeRows[node];
            CrossLoopSteps += row.Reads.Count + row.ElementReads.Count;
            int element = nodeElement[node];
            foreach (string read in row.Reads)
            {
                if (writers[element].TryGetValue(read, out List<int>? found))
                {
                    targets.UnionWith(found);
                }
            }
            if (row.ElementReads.Count == 0)
            {
                continue;
            }
            foreach ((string qualified, string variablePath) in GetElementPathReads(row.Line))
            {
                string referencedName = qualified.Substring(qualified.IndexOf('/') + 1);
                if ((screenByName.TryGetValue(referencedName, out int otherElement)
                        || componentByName.TryGetValue(referencedName, out otherElement)
                        || standardByName.TryGetValue(referencedName, out otherElement))
                    && otherElement != element && writers[otherElement].TryGetValue(variablePath, out List<int>? found))
                {
                    targets.UnionWith(found);
                    anyCrossEdge = true;
                }
            }
        }

        if (anyCrossEdge)
        {
            MarkLoops(index, edges, nodeElement, nodeKey);
        }
        return index;
    }

    // Iterative Tarjan: a chain thousands of elements long must not overflow the stack.
    private static void MarkLoops(CrossLoopIndex index, List<HashSet<int>> edges, List<int> nodeElement, List<string> nodeKey)
    {
        int count = edges.Count;
        int[] order = new int[count];
        int[] low = new int[count];
        bool[] onStack = new bool[count];
        int next = 1;
        Stack<int> stack = new Stack<int>();
        Stack<(int Node, IEnumerator<int> Targets)> work = new Stack<(int, IEnumerator<int>)>();

        for (int root = 0; root < count; root++)
        {
            if (order[root] != 0)
            {
                continue;
            }
            order[root] = low[root] = next++;
            stack.Push(root);
            onStack[root] = true;
            work.Push((root, edges[root].GetEnumerator()));

            while (work.Count > 0)
            {
                (int node, IEnumerator<int> targets) = work.Peek();
                if (targets.MoveNext())
                {
                    CrossLoopSteps++;
                    int target = targets.Current;
                    if (order[target] == 0)
                    {
                        order[target] = low[target] = next++;
                        stack.Push(target);
                        onStack[target] = true;
                        work.Push((target, edges[target].GetEnumerator()));
                    }
                    else if (onStack[target])
                    {
                        low[node] = Math.Min(low[node], order[target]);
                    }
                    continue;
                }

                work.Pop();
                if (work.Count > 0)
                {
                    int parent = work.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[node]);
                }
                if (low[node] != order[node])
                {
                    continue;
                }

                List<int> component = new List<int>();
                int member;
                do
                {
                    member = stack.Pop();
                    onStack[member] = false;
                    component.Add(member);
                }
                while (member != node);

                // A loop within one element is already in that element's cyclic rows.
                bool spansElements = false;
                foreach (int item in component)
                {
                    if (nodeElement[item] != nodeElement[component[0]])
                    {
                        spansElements = true;
                        break;
                    }
                }
                if (!spansElements)
                {
                    continue;
                }
                foreach (int item in component)
                {
                    ElementSave element = index.Elements[nodeElement[item]];
                    if (!index.LoopRows.TryGetValue(element, out HashSet<string>? names))
                    {
                        names = new HashSet<string>();
                        index.LoopRows[element] = names;
                    }
                    names.Add(nodeKey[item]);
                }
            }
        }
    }

    /// <summary>
    /// The rows of a loop that leads from <paramref name="start"/> through other elements' rows back to a
    /// row of <paramref name="owner"/> writing the same variable, each with the element that holds it, or
    /// null when there is none. For naming the loop; finding the rows to skip is done once per project.
    /// </summary>
    public static List<KeyValuePair<ElementSave, ReferenceRow>>? FindCrossElementLoop(ElementSave owner, ReferenceRow start)
    {
        Dictionary<ElementSave, ReferenceRow[]> rowsByElement = new Dictionary<ElementSave, ReferenceRow[]>();
        List<KeyValuePair<ElementSave, ReferenceRow>> path = new List<KeyValuePair<ElementSave, ReferenceRow>>();
        HashSet<ReferenceRow> visited = new HashSet<ReferenceRow>();
        return SearchLoop(owner, start, owner, start, path, visited, rowsByElement) ? path : null;
    }

    private static bool SearchLoop(ElementSave startOwner, ReferenceRow start, ElementSave owner, ReferenceRow current,
        List<KeyValuePair<ElementSave, ReferenceRow>> path, HashSet<ReferenceRow> visited,
        Dictionary<ElementSave, ReferenceRow[]> rowsByElement)
    {
        path.Add(new KeyValuePair<ElementSave, ReferenceRow>(owner, current));
        visited.Add(current);

        List<KeyValuePair<ElementSave, string>> reads = new List<KeyValuePair<ElementSave, string>>();
        foreach (string read in current.Reads)
        {
            reads.Add(new KeyValuePair<ElementSave, string>(owner, read));
        }
        foreach ((string qualified, string variablePath) in GetElementPathReads(current.Line))
        {
            ElementSave? referenced = ObjectFinder.Self.GetElementSave(qualified.Substring(qualified.IndexOf('/') + 1));
            if (referenced != null && referenced != owner)
            {
                reads.Add(new KeyValuePair<ElementSave, string>(referenced, variablePath));
            }
        }

        foreach (KeyValuePair<ElementSave, string> read in reads)
        {
            if (!rowsByElement.TryGetValue(read.Key, out ReferenceRow[]? rows))
            {
                VariableReferenceGraph graph = GetFor(read.Key);
                List<ReferenceRow> all = new List<ReferenceRow>(graph.OrderedRows);
                all.AddRange(graph.CyclicRows);
                rows = all.ToArray();
                rowsByElement[read.Key] = rows;
            }

            foreach (ReferenceRow next in rows)
            {
                if (!next.Writes(read.Value))
                {
                    continue;
                }
                if (read.Key == startOwner && next.WrittenName == start.WrittenName)
                {
                    if (path.Exists(step => step.Key != startOwner))
                    {
                        return true;
                    }
                }
                else if (!visited.Contains(next) && SearchLoop(startOwner, start, read.Key, next, path, visited, rowsByElement))
                {
                    return true;
                }
            }
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }

    // The tool writes same-element references qualified with the element's own name, as in
    // "Components/Foo.WaveValue". Dropping that qualifier leaves the plain variable path the changed
    // names are written in.
    private static string StripOwnElementQualifier(string right, ElementSave element)
    {
        string elementName = ElementSaveExtensions.EncodeElementName(element.Name);
        foreach (string folder in OwnerFolders)
        {
            right = right.Replace("global::" + folder + elementName + ".", string.Empty);
            right = right.Replace(folder + elementName + ".", string.Empty);
        }
        return right;
    }

    // Instance.Parent.X also reads Instance.Parent (a new parent) and, through the saved parent, Holder.X, so a set of
    // either re-runs the row and the row runs after the one writing Holder.X. Returns what is read through each
    // Instance.Parent (X), which a change on whatever instance is the parent at runtime also re-runs.
    private static string[] AddParentReads(string right, StateSave state, List<string> reads)
    {
        string resolved = ElementSaveExtensions.ResolveParentPaths(right, state, null, out _);
        if (!ReferenceEquals(resolved, right))
        {
            ScanReads(resolved, reads, null);
        }
        List<string>? members = null;
        const string parentSegment = ".Parent";
        for (int i = reads.Count - 1; i >= 0; i--)
        {
            string read = reads[i];
            int firstDot = read.IndexOf('.');
            int afterParent = firstDot + parentSegment.Length;
            if (firstDot > 0 && string.CompareOrdinal(read, firstDot, parentSegment, 0, parentSegment.Length) == 0
                && read.Length > afterParent + 1 && read[afterParent] == '.')
            {
                string parentRead = read.Substring(0, afterParent);
                if (!reads.Contains(parentRead))
                {
                    reads.Add(parentRead);
                }
                (members ??= new List<string>()).Add(read.Substring(afterParent + 1));
            }
        }
        return members?.ToArray() ?? Array.Empty<string>();
    }

    /// <summary>
    /// Lists the variable paths an expression reads. Function names, literals and references to other
    /// elements are skipped. Returns true when a path ends in a laid-out value such as
    /// <c>AbsoluteWidth</c>.
    /// </summary>
    /// <remarks>
    /// This is a scan rather than a parse so it works without the optional Roslyn package. It may list
    /// a path that is not a variable, which only costs an unneeded re-evaluation, and never misses one.
    /// </remarks>
    internal static bool ScanReads(string expression, List<string> reads) => ScanReads(expression, reads, null);

    /// <summary>
    /// Lists the variable paths an expression reads, and when <paramref name="elementReads"/> is given,
    /// the qualified names of the other elements it reads, such as <c>Components/Styles/Colors</c> for
    /// <c>Components/Styles/Colors.Red</c> (also written <c>global::Components/Styles/Colors.Red</c>).
    /// </summary>
    internal static bool ScanReads(string expression, List<string> reads, List<string>? elementReads)
    {
        bool readsLiveLayout = false;
        int i = 0;
        while (i < expression.Length)
        {
            char c = expression[i];
            if (c == '"' || c == '\'')
            {
                i = SkipQuoted(expression, i);
            }
            else if (char.IsDigit(c))
            {
                i = SkipNumber(expression, i);
            }
            else if (IsIdentifierStart(c))
            {
                int start = i;
                i = ReadPath(expression, i);
                string path = expression.Substring(start, i - start);

                if (path == "global" && i + 1 < expression.Length && expression[i] == ':' && expression[i + 1] == ':')
                {
                    if (IsCurrentLanguagePath(expression, i + 2))
                    {
                        reads.Add(CurrentLanguageReadName);
                        i += 2 + CurrentLanguagePath.Length;
                        continue;
                    }

                    i = ReadElementReference(expression, i + 2, elementReads);
                    continue;
                }

                if (i < expression.Length && expression[i] == '/' && IsElementFolder(path))
                {
                    i = ReadElementReference(expression, start, elementReads);
                    continue;
                }

                int next = i;
                while (next < expression.Length && expression[next] == ' ')
                {
                    next++;
                }
                bool isCall = next < expression.Length && expression[next] == '(';
                if (isCall || path == "true" || path == "false" || path == "null")
                {
                    continue;
                }

                string decoded = ElementSaveExtensions.DecodeOwnerName(path);
                reads.Add(decoded);
                // Sprite.Texture.Width changes when Sprite.SourceFile does.
                if (LiveReferenceNames.IsTexturePath(decoded, out int ownerLength, out _))
                {
                    reads.Add(ownerLength == 0 ? SourceFileName : decoded.Substring(0, ownerLength + 1) + SourceFileName);
                }
                if (IsLiveLayoutPath(decoded))
                {
                    readsLiveLayout = true;
                }
            }
            else
            {
                i++;
            }
        }
        return readsLiveLayout;
    }

    private const string SourceFileName = "SourceFile";

    private const string CurrentLanguagePath = "Localization.CurrentLanguage";

    // The text after "global::" is the reserved language identifier and not a longer name that starts with it.
    private static bool IsCurrentLanguagePath(string expression, int index)
    {
        int end = index + CurrentLanguagePath.Length;
        return string.CompareOrdinal(expression, index, CurrentLanguagePath, 0, CurrentLanguagePath.Length) == 0
            && (end >= expression.Length || !IsIdentifierChar(expression[end]));
    }

    /// <summary>
    /// The element part of a path such as <c>Components/Folder/Button.Width</c>, up to the dot after the element name. Only the
    /// element folders start one: any other slash divides, with or without spaces around it.
    /// </summary>
    internal static readonly Regex ElementPath = new Regex(
        @"(?<![\w.]|::)(?:global::(?<folder>Components|Screens|Standards)[./]|(?<folder>Components|Screens|Standards)/)(?<name>[\w/-]*)",
        RegexOptions.Compiled);

    private static bool IsElementFolder(string path)
    {
        return path == "Components" || path == "Screens" || path == "Standards";
    }

    /// <summary>The name a reference reads the canvas width by, as game code does.</summary>
    public const string CanvasWidthReadName = "GraphicalUiElement.CanvasWidth";

    /// <summary>The name a reference reads the canvas height by, as game code does.</summary>
    public const string CanvasHeightReadName = "GraphicalUiElement.CanvasHeight";

    private static bool IsLiveLayoutPath(string path)
    {
        // The canvas size changes with no variable set; a resize lays the tree out again.
        if (path == CanvasWidthReadName || path == CanvasHeightReadName)
        {
            return true;
        }

        int lastDot = path.LastIndexOf('.');
        string last = lastDot < 0 ? path : path.Substring(lastDot + 1);
        switch (last)
        {
            case "AbsoluteX":
            case "AbsoluteY":
            case "AbsoluteLeft":
            case "AbsoluteTop":
            case "AbsoluteRight":
            case "AbsoluteBottom":
            case "AbsoluteWidth":
            case "AbsoluteHeight":
                return true;
            default:
                return false;
        }
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    // Reads identifier segments joined by '.', such as "Instance.Width".
    private static int ReadPath(string text, int index)
    {
        int i = index;
        while (i < text.Length)
        {
            if (IsIdentifierChar(text[i]))
            {
                i++;
            }
            else if (text[i] == '.' && i + 1 < text.Length && IsIdentifierStart(text[i + 1]))
            {
                i++;
            }
            else
            {
                break;
            }
        }
        return i;
    }

    // A path into another element, such as "Components/Other.Width". Not a same-component read. The
    // element's name ends at the first '.'; a path with no '.' names no variable and is not a read.
    private static int ReadElementReference(string text, int index, List<string>? elementReads)
    {
        int i = index;
        while (i < text.Length && (IsIdentifierChar(text[i]) || text[i] == '/' || text[i] == '-'))
        {
            i++;
        }

        if (i < text.Length && text[i] == '.' && i + 1 < text.Length && IsIdentifierStart(text[i + 1]))
        {
            elementReads?.Add(ElementSaveExtensions.DecodeOwnerName(text.Substring(index, i - index)));
            i = ReadPath(text, i + 1);
        }
        return i;
    }

    private static int SkipNumber(string text, int index)
    {
        int i = index;
        while (i < text.Length && (IsIdentifierChar(text[i]) || text[i] == '.'))
        {
            i++;
        }
        return i;
    }

    private static int SkipQuoted(string text, int index)
    {
        char quote = text[index];
        int i = index + 1;
        while (i < text.Length && text[i] != quote)
        {
            i += text[i] == '\\' ? 2 : 1;
        }
        return Math.Min(i + 1, text.Length);
    }

    // Whether the source states still expose the same variables under the same names. The states are walked only when some
    // exposed name changed anywhere, or a variable was added or removed.
    private bool AreExposedNamesCurrent()
    {
        int version = VariableSave.ExposedNamesVersion;
        int variableCount = CountSourceVariables();
        if (version == _exposedNamesVersion && variableCount == _sourceVariableCount)
        {
            return true;
        }

        int index = 0;
        foreach (StateSave state in _sourceStates)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (string.IsNullOrEmpty(variable.ExposedAsName))
                {
                    continue;
                }
                if (index >= _sourceExposedNames.Count || _sourceExposedNames[index] != (variable.ExposedAsName!, variable.Name))
                {
                    return false;
                }
                index++;
            }
        }
        if (index != _sourceExposedNames.Count)
        {
            return false;
        }
        _exposedNamesVersion = version;
        _sourceVariableCount = variableCount;
        return true;
    }

    private int CountSourceVariables()
    {
        int count = 0;
        for (int i = 0; i < _sourceStates.Length; i++)
        {
            count += _sourceStates[i].Variables.Count;
        }
        return count;
    }

    private void RecordSources()
    {
        _exposedNamesVersion = VariableSave.ExposedNamesVersion;
        _sourceVariableCount = CountSourceVariables();
        foreach (StateSave state in _sourceStates)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (!string.IsNullOrEmpty(variable.ExposedAsName))
                {
                    _sourceExposedNames.Add((variable.ExposedAsName!, variable.Name));
                }
            }
        }
        for (int stateIndex = 0; stateIndex < _sourceStates.Length; stateIndex++)
        {
            StateSave state = _sourceStates[stateIndex];
            _sourceListCounts[stateIndex] = state.VariableLists.Count;
            _sourceBaseTypes[stateIndex] = state.ParentContainer?.BaseType;
            foreach (VariableListSave list in state.VariableLists)
            {
                if (list.GetRootName() != "VariableReferences")
                {
                    continue;
                }

                _sourceLists.Add(list);
                // The lines, then the list's name: renaming an instance renames its list in place.
                string?[] strings = new string?[list.ValueAsIList.Count + 1];
                strings[strings.Length - 1] = list.Name;
                for (int i = 0; i < strings.Length - 1; i++)
                {
                    strings[i] = list.ValueAsIList[i] as string;
                }
                _sourceStrings.Add(strings);
            }
        }
    }

    // An element whose instance names decided how a row's text was read (Components/Holder.my-box.X is an instance's X or
    // a subtraction), with each instance's name and type at that time.
    private sealed class InstanceNameSource
    {
        // The name to find the element by, or null for the graph's own element and its bases.
        public string? LookupName;
        public ElementSave? Element;
        public string? BaseType;
        public string?[] NamesAndTypes = Array.Empty<string?>();

        public bool IsCurrent()
        {
            if (LookupName != null && !ReferenceEquals(ObjectFinder.Self.GetElementSave(LookupName), Element))
            {
                return false;
            }
            if (Element == null)
            {
                return true;
            }
            List<InstanceSave> instances = Element.Instances;
            if (Element.BaseType != BaseType || instances.Count * 2 != NamesAndTypes.Length)
            {
                return false;
            }
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i].Name != NamesAndTypes[i * 2] || instances[i].BaseType != NamesAndTypes[i * 2 + 1])
                {
                    return false;
                }
            }
            return true;
        }
    }

    private readonly List<InstanceNameSource> _instanceNameSources = new List<InstanceNameSource>();

    /// <summary>
    /// Whether <see cref="IsCurrent"/> compares instance names. It runs on every apply, so only a row that may name an
    /// instance with a dash in its name makes it do so.
    /// </summary>
    internal bool ChecksInstanceNames => _instanceNameSources.Count > 0;

    private void RecordInstanceNames(string? lookupName, ElementSave? element)
    {
        while (true)
        {
            InstanceNameSource source = new InstanceNameSource { LookupName = lookupName, Element = element, BaseType = element?.BaseType };
            _instanceNameSources.Add(source);
            if (element == null)
            {
                return;
            }
            source.NamesAndTypes = new string?[element.Instances.Count * 2];
            for (int i = 0; i < element.Instances.Count; i++)
            {
                source.NamesAndTypes[i * 2] = element.Instances[i].Name;
                source.NamesAndTypes[i * 2 + 1] = element.Instances[i].BaseType;
            }

            ElementSave? baseElement = ObjectFinder.Self.GetBaseElement(element);
            if (baseElement == null)
            {
                return;
            }
            lookupName = lookupName == null ? null : element.BaseType;
            element = baseElement;
        }
    }

    // The instances whose rows were left out because the element did not have them, or null.
    private List<string>? _missingInstances;

    // True when the rows and exposed names this graph was built from are unchanged. Compares references and strings
    // only, so it is cheap enough to run before every use.
    internal bool IsCurrent(ElementSave element)
    {
        if (!IsFor(element))
        {
            return false;
        }

        // A loop, not a lambda: capturing element would allocate on every call.
        for (int i = 0; _missingInstances != null && i < _missingInstances.Count; i++)
        {
            if (element.GetInstance(_missingInstances[i]) != null)
            {
                return false;
            }
        }

        for (int i = 0; i < _instanceNameSources.Count; i++)
        {
            if (!_instanceNameSources[i].IsCurrent())
            {
                return false;
            }
        }

        int listIndex = 0;
        for (int stateIndex = 0; stateIndex < _sourceStates.Length; stateIndex++)
        {
            List<VariableListSave> lists = _sourceStates[stateIndex].VariableLists;
            if (lists.Count != _sourceListCounts[stateIndex] ||
                _sourceStates[stateIndex].ParentContainer?.BaseType != _sourceBaseTypes[stateIndex])
            {
                return false;
            }

            for (int i = 0; i < lists.Count; i++)
            {
                if (listIndex < _sourceLists.Count && ReferenceEquals(lists[i], _sourceLists[listIndex]))
                {
                    System.Collections.IList values = lists[i].ValueAsIList;
                    string?[] recorded = _sourceStrings[listIndex];
                    if (values.Count != recorded.Length - 1 || !ReferenceEquals(lists[i].Name, recorded[recorded.Length - 1]))
                    {
                        return false;
                    }
                    for (int j = 0; j < recorded.Length - 1; j++)
                    {
                        if (!string.Equals(values[j] as string, recorded[j], StringComparison.Ordinal))
                        {
                            return false;
                        }
                    }
                    listIndex++;
                }
            }
        }

        return listIndex == _sourceLists.Count && AreExposedNamesCurrent();
    }

    // A visual keeps its graph when hot reload gives it a new element of the same name, so the
    // graph must also be for this element's states and not an earlier copy's.
    internal bool IsFor(ElementSave element) => _baseType == element.BaseType
        && (_sourceStates.Length == 0 || element.DefaultState == null
            || ReferenceEquals(_sourceStates[_defaultStateIndex], element.DefaultState));
}
