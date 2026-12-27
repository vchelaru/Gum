using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Undo;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What <see cref="IVariableReferenceCascade.ApplyToElementsReading"/> changed.
/// </summary>
/// <param name="Changes">Every stored value the cascade changed.</param>
/// <param name="ChangedElements">The elements that store a changed value, which the caller saves.</param>
/// <param name="ElementsScanned">How many elements were looked at, so a caller can count its work.</param>
public record ReferenceCascadeResult(StoredValueChange[] Changes, IReadOnlyCollection<ElementSave> ChangedElements, int ElementsScanned);

/// <summary>One member an edit set.</summary>
/// <param name="Instance">The instance whose variable was set, or null for the element's own variable.</param>
/// <param name="UnqualifiedMember">The member's name without the instance prefix.</param>
/// <param name="QualifiedName"><c>Instance.Member</c> for an instance's variable, else the member's name.</param>
/// <param name="OldReferenceRows">For an edit of a <c>VariableReferences</c> list, its rows before the edit, so the
/// values that removed rows wrote on an instance inside a component instance can be removed too.</param>
/// <param name="KeepsValue">Whether the set value stays even when a behavior's tool-only line derives another one.</param>
/// <param name="OldValue">The member's value before the edit, for a caller whose snapshot of the state is taken after it.</param>
public record EditedMember(InstanceSave? Instance, string UnqualifiedMember, string QualifiedName,
    IEnumerable<string>? OldReferenceRows = null, bool KeepsValue = false, object? OldValue = null);

/// <summary>What <see cref="IVariableReferenceCascade.ReactToEdit"/> did.</summary>
/// <param name="Cascade">The elements that read the edited element, which the caller saves.</param>
/// <param name="BehaviorLinesScanned">How many behavior tool-only lines were looked at.</param>
/// <param name="DidSetDeepReference">Whether a value inside one of the edited element's instances changed.</param>
/// <param name="ChangedNames">Every name in the edited state whose value the edit or the reaction changed.</param>
public record EditReaction(ReferenceCascadeResult Cascade, int BehaviorLinesScanned, bool DidSetDeepReference,
    IReadOnlyCollection<string> ChangedNames);

/// <summary>
/// Re-applies the variable references that read values an edit changed: the element's other states, the
/// elements that read it, and the instance variables a reference inside an instance's type sets. Shared by the
/// tool's Variables tab and <c>gumcli edit</c>; the tool adds refreshing and saving around it.
/// </summary>
public interface IVariableReferenceCascade
{
    /// <summary>
    /// The whole reaction to a committed edit of <paramref name="state"/>, whoever made it (the tool's Variables
    /// tab or <c>gumcli edit</c>): the state's own references, the behaviors' tool-only lines, the element's other
    /// states, the elements that read this one, and references inside the edited instances' types. The caller
    /// takes <paramref name="valuesBefore"/> with <see cref="VariableReferenceCascade.SnapshotValues"/> before it
    /// edits, and saves <see cref="ReferenceCascadeResult.ChangedElements"/>. <paramref name="beforeInheritingChange"/> gets
    /// an element before a row it inherits changes it, for a caller that records undo. With <paramref name="areRowsApplied"/>
    /// the edits are results of the state's own references, which are not applied again. For <paramref name="layOut"/> see
    /// <see cref="ApplyToElementsReading"/>.
    /// </summary>
    EditReaction ReactToEdit(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit = true,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange = null, bool areRowsApplied = false,
        Func<ElementSave, GraphicalUiElement?>? layOut = null);

    /// <summary>
    /// Applies the rows of <paramref name="state"/> and, for a Default state, the rows <paramref name="element"/> inherits.
    /// An inherited row's result is stored only when it differs from the inherited value. Returns the names whose value
    /// an inherited row changed or removed.
    /// </summary>
    IReadOnlyCollection<string> ApplyRows(ElementSave element, StateSave state, GraphicalUiElement? liveRoot, bool isFullCommit = true);

    /// <summary>
    /// What an edit changed in <paramref name="state"/>: <paramref name="editedNames"/> plus every variable whose
    /// value differs from <paramref name="valuesBefore"/>, the names <see cref="ApplyOtherStatesReading"/> takes.
    /// </summary>
    HashSet<string> GetChangedNames(StateSave state, IReadOnlyDictionary<string, object?> valuesBefore, IEnumerable<string> editedNames);

    /// <summary>
    /// Re-reads the rows of <paramref name="element"/>'s other states that read <paramref name="changedNames"/>.
    /// A row that reads nothing that changed is left alone, and a row in a loop is never evaluated.
    /// </summary>
    void ApplyOtherStatesReading(ElementSave element, StateSave editedState, ICollection<string> changedNames,
        GraphicalUiElement? liveRoot, bool isFullCommit);

    /// <summary>
    /// Re-applies every state that reads <paramref name="element"/> or an element downstream of it, in dependency
    /// order, including <paramref name="element"/>'s own states that read it through its qualified name. A state also
    /// reads an element through the type of an instance (<c>Height = @Width</c>) or through inheritance.
    /// <paramref name="liveRootFor"/> returns an element's displayed tree, or null when nothing is displayed.
    /// Elements in <paramref name="restored"/>, which an undo or redo just restored, keep the values it gave them.
    /// <paramref name="changedNames"/> is what changed in <paramref name="element"/>: an element that inherits from it
    /// re-reads only the rows that depend on those. Null when the caller does not know, which re-reads all of them.
    /// It also brings up to date what these elements store inside their component instances (<c>In.Box.Height</c>), and
    /// adds such a value only for an edit whose <paramref name="changedNames"/> are known, never for a reload or an undo.
    /// <paramref name="layOut"/> builds an element's laid-out tree from what is stored now. It is called only for an element
    /// whose Default state has a row that reads a layout result, and that state then stores what the finished layout gives.
    /// Without it such rows keep their values. <paramref name="beforeDependentChange"/> gets an element before it changes this
    /// way, for a caller that records undo.
    /// </summary>
    ReferenceCascadeResult ApplyToElementsReading(ElementSave element, Func<ElementSave, GraphicalUiElement?> liveRootFor,
        bool isFullCommit, IReadOnlyCollection<ElementSave>? restored = null, IReadOnlyCollection<string>? changedNames = null,
        Func<ElementSave, GraphicalUiElement?>? layOut = null, Action<IReadOnlyCollection<ElementSave>>? beforeDependentChange = null);

    /// <summary>
    /// Whether an element that can see a value of <paramref name="element"/> has a row in its Default state that reads a
    /// layout result, which any change of <paramref name="element"/> can move.
    /// </summary>
    bool HasLayoutReader(ElementSave element);
}

/// <inheritdoc/>
public class VariableReferenceCascade : IVariableReferenceCascade
{
    private readonly InheritedReferenceRows _inheritedRows = new InheritedReferenceRows();
    private ReaderTable? _readerTable;

    /// <summary>How many times the table of which element reads which was made, so a test can count the work.</summary>
    internal int ReaderTablesMade { get; private set; }

    /// <summary>
    /// The rows to re-read when <paramref name="changedNames"/> changed: <paramref name="seedRows"/> (rows that
    /// were added) and every row that reads a changed variable or the result of an affected row.
    /// </summary>
    public static HashSet<ReferenceRow> FindRowsToApply(VariableReferenceGraph graph, IEnumerable<string> changedNames,
        List<ReferenceRow> seedRows)
    {
        HashSet<string> names = new HashSet<string>(changedNames);
        // Another state picked on an instance (Caption.SizeState), or another type, changes any variable read from it.
        List<string> pickedOn = names.Where(name => name.IndexOf('.') > 0 &&
                (name.EndsWith("State", StringComparison.Ordinal) || name.EndsWith(".BaseType", StringComparison.Ordinal)))
            .Select(name => name.Substring(0, name.IndexOf('.') + 1)).Distinct().ToList();
        if (pickedOn.Count > 0)
        {
            seedRows = seedRows.Concat(graph.OrderedRows.Where(row =>
                row.Reads.Any(read => pickedOn.Any(prefix => read.StartsWith(prefix, StringComparison.Ordinal))))).ToList();
        }
        // The element's own new base type can change every inherited value.
        if (names.Contains("BaseType"))
        {
            seedRows = graph.OrderedRows.ToList();
        }
        foreach (ReferenceRow row in seedRows)
        {
            row.AddWrittenNamesTo(names);
        }
        List<ReferenceRow> affected = new List<ReferenceRow>();
        graph.FindAffectedRows(names, affected, includeLiveLayoutRows: false);
        return new HashSet<ReferenceRow>(seedRows.Concat(affected));
    }

    /// <summary>The values of <paramref name="state"/> before an edit, for <see cref="IVariableReferenceCascade.ReactToEdit"/>.</summary>
    public static Dictionary<string, object?> SnapshotValues(StateSave state)
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        foreach (VariableSave variable in state.Variables)
        {
            values[variable.Name] = variable.Value;
        }
        return values;
    }

    /// <inheritdoc/>
    public EditReaction ReactToEdit(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit = true,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange = null, bool areRowsApplied = false,
        Func<ElementSave, GraphicalUiElement?>? layOut = null)
    {
        ObjectFinder.Self.EnableCache();
        try
        {
            return ReactToEditWithCache(element, state, valuesBefore, edits, liveRootFor, isFullCommit, beforeInheritingChange, areRowsApplied, layOut);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private EditReaction ReactToEditWithCache(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange, bool areRowsApplied, Func<ElementSave, GraphicalUiElement?>? layOut)
    {
        GraphicalUiElement? liveRoot = liveRootFor(element);
        HashSet<ElementSave> inheritingChanged = new HashSet<ElementSave>();
        HashSet<string> removedNames = new HashSet<string>();
        foreach (EditedMember edit in edits)
        {
            if (edit.OldReferenceRows != null)
            {
                RemoveValuesOfRemovedNestedRows(element, state, edit.Instance, edit.QualifiedName, edit.OldReferenceRows);
                IEnumerable<string> currentRows = state.GetVariableListSave(edit.QualifiedName)?.ValueAsIList?.OfType<string>()
                    ?? Enumerable.Empty<string>();
                HashSet<string> removed = GetWrittenNames(element, edit.Instance, edit.OldReferenceRows);
                removed.ExceptWith(GetWrittenNames(element, edit.Instance, currentRows));
                removedNames.UnionWith(removed);
                if (state == element.DefaultState)
                {
                    inheritingChanged.UnionWith(_inheritedRows.RemoveResults(element, removed, isFullCommit, beforeInheritingChange));
                }
            }
        }
        ValueReaders? readers = CreateReaders(element, out int elementCount);
        IReadOnlyCollection<string> changedByInheritedRows = areRowsApplied ? Array.Empty<string>() : ApplyRows(element, state, GetInheritedRowsInEffect(element, state), readers,
            readers == null ? null : FindRowsOutsideLoops(readers, element, state), liveRoot, isFullCommit, beforeInheritingChange: null);
        HashSet<string> changedNames = GetChangedNames(state, valuesBefore,
            edits.Select(item => item.QualifiedName).Concat(changedByInheritedRows));
        // Only the instances the edit reached derive again; the others keep what they saved (#8753). What the
        // behavior lines write is added to changedNames, so the other states that read it follow.
        List<string> keptNames = edits.Where(item => item.KeepsValue).Select(item => item.QualifiedName).ToList();
        int behaviorLinesScanned = BehaviorToolOnlyReferencesApplier.ApplyAffectedBy(element, state, changedNames, keptNames);

        ApplyOtherStatesReading(element, state, changedNames, liveRoot, isFullCommit);
        if (readers != null && beforeInheritingChange != null && edits.Any(edit => edit.OldReferenceRows != null))
        {
            // Undoing a line has to take back the values it added inside instances, which no other line derives again.
            beforeInheritingChange(readers.GetHolders());
        }
        ReferenceCascadeResult cascade = ApplyToElementsReading(element, readers, elementCount, liveRootFor, isFullCommit, restored: null,
            beforeInheritingChange, WithExposedNames(element, changedNames), layOut, removedNames);
        if (inheritingChanged.Count > 0)
        {
            cascade = cascade with { ChangedElements = cascade.ChangedElements.Concat(inheritingChanged).Distinct().ToArray() };
        }

        bool didSetDeepReference = cascade.Changes.Any(change => change.Element == element && IsInsideInstance(change.VariableName));
        return new EditReaction(cascade, behaviorLinesScanned, didSetDeepReference, changedNames);
    }

    // Instance.Variable is a value on one of the element's own instances; a second dot reaches inside it.
    private static bool IsInsideInstance(string name) => name.IndexOf('.') != name.LastIndexOf('.');

    /// <summary>
    /// Removes from <paramref name="state"/> the value each row of <paramref name="oldRows"/> wrote when the row is no
    /// longer in the list <paramref name="listName"/> and its target is on an instance inside a component instance
    /// (<c>InnerInst.Box.X</c>). Nothing lets a person set such a value by hand, so it would otherwise stay with no
    /// way to remove it. A value on the element or one of its own instances stays, editable in the Variables tab.
    /// </summary>
    public static void RemoveValuesOfRemovedNestedRows(ElementSave element, StateSave state, InstanceSave? owner,
        string listName, IEnumerable<string> oldRows)
    {
        HashSet<string> removed = GetWrittenNames(element, owner, oldRows);
        removed.RemoveWhere(name => !IsInsideInstance(name));
        if (removed.Count == 0)
        {
            return;
        }

        IEnumerable<string> currentRows = state.GetVariableListSave(listName)?.ValueAsIList?.OfType<string>()
            ?? Enumerable.Empty<string>();
        removed.ExceptWith(GetWrittenNames(element, owner, currentRows));
        state.Variables.RemoveAll(variable => removed.Contains(variable.Name));
    }

    // The variables the rows of owner write, relative to element.
    private static HashSet<string> GetWrittenNames(ElementSave element, InstanceSave? owner, IEnumerable<string> rows)
    {
        HashSet<string> names = new HashSet<string>();
        ElementSave? channelOwner = owner != null ? ObjectFinder.Self.GetElementSave(owner) : element;
        foreach (string row in rows)
        {
            foreach (string line in ElementSaveExtensions.ExpandCompositeReferenceLine(row, channelOwner, rows))
            {
                int equalsIndex = line.IndexOf('=');
                if (line.TrimStart().StartsWith("//") || equalsIndex < 0)
                {
                    continue;
                }
                string left = line.Substring(0, equalsIndex).Trim();
                names.Add(owner == null ? left : owner.Name + "." + left);
            }
        }
        return names;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> ApplyRows(ElementSave element, StateSave state, GraphicalUiElement? liveRoot, bool isFullCommit = true) =>
        ApplyRows(element, state, GetInheritedRowsInEffect(element, state), readers: null, onlyOwnRows: null, liveRoot, isFullCommit, beforeInheritingChange: null);

    /// <summary>Applies one row in effect on <paramref name="state"/>, as <see cref="ApplyRows(ElementSave, StateSave, GraphicalUiElement?, bool)"/> applies them all.</summary>
    internal void ApplyRow(ElementSave element, StateSave state, ReferenceRow row, GraphicalUiElement? liveRoot, bool isFullCommit)
    {
        if (state == element.DefaultState && InheritedReferenceRows.IsInherited(element, row))
        {
            _inheritedRows.Apply(element, new[] { row }, liveRoot, isFullCommit);
            return;
        }
        ElementSaveExtensions.VariableReferenceAssignmentResult result =
            ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, state, liveRoot);
        if (!string.IsNullOrEmpty(result.VariableName) && !ElementSaveExtensions.ValueEquality(result.OldValue, result.NewValue))
        {
            InheritedReferenceRows.NotifyChanged(element, result.VariableName!, result.OldValue, isFullCommit);
        }
    }

    private IReadOnlyList<ReferenceRow> GetInheritedRowsInEffect(ElementSave element, StateSave state) =>
        state == element.DefaultState ? _inheritedRows.GetRowsInEffect(element) : Array.Empty<ReferenceRow>();

    // rows is empty when the state only has its own. onlyOwnRows limits those; null applies them all.
    private IReadOnlyCollection<string> ApplyRows(ElementSave element, StateSave state, IReadOnlyList<ReferenceRow> rows, ValueReaders? readers,
        ICollection<ReferenceRow>? onlyOwnRows, GraphicalUiElement? liveRoot, bool isFullCommit,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange)
    {
        if (rows.Count > 0 && readers != null)
        {
            rows = readers.WithoutLoops(element, state, rows);
        }
        if (rows.Count == 0)
        {
            ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot, isFullCommit, onlyRows: onlyOwnRows);
            return Array.Empty<string>();
        }

        // GetRowsInEffect leaves out a row that sets the element's own Name or BaseType.
        List<ReferenceRow> elementRows = VariableReferenceGraph.GetForState(element, state).LoadOrderRows
            .Where(row => !row.IsLiveEvaluable && onlyOwnRows?.Contains(row) != false).ToList();
        if (elementRows.Count > 0)
        {
            ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot, isFullCommit, onlyRows: elementRows);
        }
        return _inheritedRows.Apply(element, rows.Where(row => InheritedReferenceRows.IsInherited(element, row) || onlyOwnRows == null ||
            onlyOwnRows.Any(own => own.Line == row.Line && own.SourceObject == row.SourceObject)), liveRoot, isFullCommit, beforeInheritingChange);
    }

    /// <summary>
    /// Whether two stored values are the same. <see cref="ElementSaveExtensions.ValueEquality"/> gives false for two nulls,
    /// and a variable that never had a value (an unset <c>{Category}State</c>) did not change.
    /// </summary>
    public static bool IsSameValue(object? first, object? second) =>
        (first == null && second == null) || ElementSaveExtensions.ValueEquality(first, second);

    /// <inheritdoc/>
    public HashSet<string> GetChangedNames(StateSave state, IReadOnlyDictionary<string, object?> valuesBefore, IEnumerable<string> editedNames)
    {
        HashSet<string> changedNames = new HashSet<string>(editedNames);
        foreach (VariableSave variable in state.Variables)
        {
            if (!valuesBefore.TryGetValue(variable.Name, out object? oldValue) || !IsSameValue(oldValue, variable.Value))
            {
                changedNames.Add(variable.Name);
            }
        }
        return changedNames;
    }

    /// <inheritdoc/>
    public void ApplyOtherStatesReading(ElementSave element, StateSave editedState, ICollection<string> changedNames,
        GraphicalUiElement? liveRoot, bool isFullCommit)
    {
        foreach (StateSave state in element.AllStates)
        {
            if (state == editedState)
            {
                continue;
            }

            VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, state);
            if (!graph.HasRows)
            {
                continue;
            }

            HashSet<ReferenceRow> toApply = FindRowsToApply(graph, WithExposedNames(element, changedNames), new List<ReferenceRow>());
            if (toApply.Count > 0)
            {
                ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot, isFullCommit, onlyRows: toApply);
            }
        }
    }

    /// <summary>
    /// The changed names with their exposed or underlying counterparts: a row reads <c>PicWidth</c> or the
    /// <c>Pic.Width</c> it exposes, and both are the same value. A base can be the one that exposes it.
    /// </summary>
    public static HashSet<string> WithExposedNames(ElementSave element, IEnumerable<string> changedNames)
    {
        HashSet<string> names = new HashSet<string>(changedNames);
        Dictionary<string, string> exposedVariables = VariableReferenceGraph.GetFor(element).ExposedVariables;
        names.UnionWith(exposedVariables.Where(exposed => names.Contains(exposed.Key)).Select(exposed => exposed.Value).ToList());
        names.UnionWith(exposedVariables.Where(exposed => names.Contains(exposed.Value)).Select(exposed => exposed.Key).ToList());
        return names;
    }

    // Null when no row is in a loop, which applies every row.
    private static HashSet<ReferenceRow>? FindRowsOutsideLoops(ValueReaders readers, ElementSave element, StateSave state)
    {
        if (!readers.HasElementLoop)
        {
            return null;
        }
        IReadOnlyList<ReferenceRow> rows = VariableReferenceGraph.GetForState(element, state).OrderedRows;
        List<ReferenceRow> outside = readers.WithoutLoops(element, state, rows);
        return outside.Count == rows.Count ? null : new HashSet<ReferenceRow>(outside);
    }

    private ValueReaders? CreateReaders(ElementSave element, out int elementCount)
    {
        elementCount = 0;
        if (ObjectFinder.Self.GumProjectSave is not { } project)
        {
            return null;
        }
        if (_readerTable?.IsCurrent(project) != true)
        {
            _readerTable = new ReaderTable(project);
            ReaderTablesMade++;
        }
        elementCount = _readerTable.Elements.Count;
        return elementCount == 0 ? null : new ValueReaders(_readerTable, element);
    }

    /// <inheritdoc/>
    public ReferenceCascadeResult ApplyToElementsReading(ElementSave element, Func<ElementSave, GraphicalUiElement?> liveRootFor,
        bool isFullCommit, IReadOnlyCollection<ElementSave>? restored = null, IReadOnlyCollection<string>? changedNames = null,
        Func<ElementSave, GraphicalUiElement?>? layOut = null, Action<IReadOnlyCollection<ElementSave>>? beforeDependentChange = null)
    {
        // The reaction looks up elements by name for every reader, and each lookup would scan the project.
        ObjectFinder.Self.EnableCache();
        try
        {
            ValueReaders? readers = CreateReaders(element, out int elementCount);
            return ApplyToElementsReading(element, readers, elementCount, liveRootFor, isFullCommit, restored, beforeDependentChange,
                changedNames == null ? null : WithExposedNames(element, changedNames), layOut);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    /// <inheritdoc/>
    public bool HasLayoutReader(ElementSave element)
    {
        ObjectFinder.Self.EnableCache();
        try
        {
            return CreateReaders(element, out _) is { } readers &&
                readers.InOrder.Any(reader => reader.DefaultState is { } state && LayoutReferences.Find(reader, state) != null);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private ReferenceCascadeResult ApplyToElementsReading(ElementSave element, ValueReaders? readers, int elementCount,
        Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit, IReadOnlyCollection<ElementSave>? restored,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange, HashSet<string>? changedNames,
        Func<ElementSave, GraphicalUiElement?>? layOut, IReadOnlyCollection<string>? removedNames = null)
    {
        if (readers == null)
        {
            return new ReferenceCascadeResult(Array.Empty<StoredValueChange>(), Array.Empty<ElementSave>(), 0);
        }

        // Every state that reads this element or an element downstream of it, whichever of its values
        // changed; simpler than tracking which references read the changed variable. Elements are
        // applied in dependency order, so a reader of two changed elements sees both new values.
        HashSet<ElementSave> changedElements = new HashSet<ElementSave>();
        List<StoredValueChange> changes = new List<StoredValueChange>();

        // What changed in each element so far, with what changed in its bases. Null when the caller does not know.
        Dictionary<ElementSave, HashSet<string>>? changedIn = changedNames == null
            ? null
            : new Dictionary<ElementSave, HashSet<string>> { [element] = changedNames };

        // The edited element can read itself through its qualified name.
        List<ElementSave> inOrder = readers.InOrder.Where(reader => restored?.Contains(reader) != true).ToList();
        foreach (ElementSave reader in readers.InOrder.Prepend(element))
        {
            if (reader != element && restored?.Contains(reader) == true)
            {
                // It keeps its values, and the elements that inherit from it still need to know what changed above them.
                if (readers.GetBase(reader) is { } baseElement && changedIn?.GetValueOrDefault(baseElement) is { } changedInBase)
                {
                    changedIn[reader] = changedInBase;
                }
                continue;
            }
            ApplyStatesReading(reader, readers, changedElements, changes, liveRootFor, isFullCommit, isFirstPass: true,
                inherits: reader != element, beforeInheritingChange, changedIn, reader == element ? null : layOut);
        }

        // Elements that read each other settle in more passes, at most one per element: no row in a loop is applied.
        if (readers.HasElementLoop)
        {
            if (restored?.Contains(element) != true)
            {
                inOrder.Insert(0, element);
            }
            int changesBefore = 0;
            for (int pass = 0; pass < inOrder.Count && changes.Count > changesBefore; pass++)
            {
                changesBefore = changes.Count;
                foreach (ElementSave reader in inOrder)
                {
                    ApplyStatesReading(reader, readers, changedElements, changes, liveRootFor, isFullCommit, isFirstPass: false,
                        inherits: reader != element, beforeInheritingChange, changedIn: null, layOut: null);
                }
            }
        }

        InstanceInternalValues internals = new InstanceInternalValues(element, changedNames, changes, removedNames ?? Array.Empty<string>(),
            addsMissing: restored == null && changedNames != null);
        foreach (ElementSave container in readers.InOrder.Prepend(element).Where(item => restored?.Contains(item) != true))
        {
            // An undo derives again what the rows above changed, so its baseline must not be taken after them.
            List<StoredValueChange> written = internals.Refresh(container,
                changedElements.Contains(container) || container == element ? null : () => beforeInheritingChange?.Invoke(new[] { container }));
            if (written.Count > 0)
            {
                changes.AddRange(written);
                changedElements.Add(container);
            }
        }

        return new ReferenceCascadeResult(changes.ToArray(), changedElements, elementCount);
    }

    // inherits is false for the edited element, whose inherited rows its own edit applied. layOut is null when the rows that
    // read a layout result are not settled: the canvas does it for the edited element, and each other one is laid out once per edit.
    private void ApplyStatesReading(ElementSave owner, ValueReaders readers, HashSet<ElementSave> changedElements,
        List<StoredValueChange> changes, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit,
        bool isFirstPass, bool inherits, Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange,
        Dictionary<ElementSave, HashSet<string>>? changedIn, Func<ElementSave, GraphicalUiElement?>? layOut)
    {
        LayoutReferences? layoutLines = layOut != null && owner.DefaultState is { } defaultState
            ? LayoutReferences.Find(owner, defaultState, rows => readers.WithoutLoops(owner, defaultState, rows))
            : null;
        if (layoutLines != null)
        {
            // Undo restores the element whole, so this comes before the first change.
            beforeInheritingChange?.Invoke(new[] { owner });
        }
        HashSet<string>? changedInBase = readers.GetBase(owner) is { } baseElement ? changedIn?.GetValueOrDefault(baseElement) : null;
        // What changed in the owner so far. Its Default state comes first, and its other states can read that.
        HashSet<string> changedNames = new HashSet<string>();
        foreach (StateSave state in owner.AllStates)
        {
            ApplyState(state);
            if (layoutLines != null && state == owner.DefaultState && layOut!(owner) is { } root)
            {
                Dictionary<string, object?> before = SnapshotValues(state);
                RecordChanges(state, before, layoutLines.Settle(() => root, isFullCommit));
            }
        }

        if (changedIn != null && inherits && (changedInBase != null || changedNames.Count > 0))
        {
            changedIn[owner] = changedNames.Count == 0 ? changedInBase! : new HashSet<string>(WithExposedNames(owner, changedNames).Concat(changedInBase ?? Enumerable.Empty<string>()));
        }

        void ApplyState(StateSave state)
        {
            IReadOnlyList<ReferenceRow> rows = inherits && state == owner.DefaultState
                ? _inheritedRows.GetRowsInEffect(owner)
                : Array.Empty<ReferenceRow>();
            bool appliesInherited = rows.Count > 0 && (changedInBase == null || readers.CanChange(owner, rows, changedInBase));
            if (!appliesInherited && !state.VariableLists.Any(list => list.GetRootName() == "VariableReferences"))
            {
                return;
            }

            // Null applies every row.
            HashSet<ReferenceRow>? onlyRows;
            if (readers.NamesReachedElement(owner, state, isFirstPass))
            {
                onlyRows = FindRowsOutsideLoops(readers, owner, state);
            }
            else
            {
                VariableReferenceGraph graph = VariableReferenceGraph.GetForState(owner, state);
                // The inherited rows are applied in the same go, and an own row can read what they write.
                IEnumerable<string> written = appliesInherited
                    ? rows.Where(row => InheritedReferenceRows.IsInherited(owner, row)).Select(row => row.WrittenName)
                    : Enumerable.Empty<string>();
                onlyRows = FindRowsToApply(graph, WithExposedNames(owner, changedNames.Concat(written)),
                    graph.OrderedRows.Where(row => readers.ReadsThroughType(owner, row, changedInBase)).ToList());
                onlyRows = new HashSet<ReferenceRow>(readers.WithoutLoops(owner, state, onlyRows));
            }
            if (onlyRows?.Count == 0 && !appliesInherited)
            {
                return;
            }

            Dictionary<string, object?> before = SnapshotValues(state);
            IReadOnlyCollection<string> changed = Array.Empty<string>();
            if (appliesInherited)
            {
                changed = ApplyRows(owner, state, rows, readers, onlyRows, liveRootFor(owner), isFullCommit, beforeInheritingChange);
            }
            else
            {
                ElementSaveExtensions.ApplyVariableReferences(owner, state, liveRootFor(owner), isFullCommit, onlyRows: onlyRows);
            }
            RecordChanges(state, before, changed);
        }

        // changed: the names that may have been removed.
        void RecordChanges(StateSave state, Dictionary<string, object?> before, IReadOnlyCollection<string> changed)
        {
            string? categoryName = owner.Categories.FirstOrDefault(item => item.States.Contains(state))?.Name;
            foreach (string removed in changed.Where(name => state.Variables.All(variable => variable.Name != name)))
            {
                changes.Add(new StoredValueChange(owner, categoryName, state.Name, removed, null, null));
                changedElements.Add(owner);
                changedNames.Add(removed);
            }

            foreach (VariableSave variable in state.Variables)
            {
                if (!before.TryGetValue(variable.Name, out object? oldValue) || !Equals(oldValue, variable.Value))
                {
                    changes.Add(new StoredValueChange(owner, categoryName, state.Name, variable.Name, variable.Type, variable.Value));
                    changedElements.Add(owner);
                    changedNames.Add(variable.Name);
                }
            }
        }
    }
}
