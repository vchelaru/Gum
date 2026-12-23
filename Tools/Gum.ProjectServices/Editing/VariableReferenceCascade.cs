using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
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
public record EditedMember(InstanceSave? Instance, string UnqualifiedMember, string QualifiedName,
    IEnumerable<string>? OldReferenceRows = null, bool KeepsValue = false);

/// <summary>What <see cref="IVariableReferenceCascade.ReactToEdit"/> did.</summary>
/// <param name="Cascade">The elements that read the edited element, which the caller saves.</param>
/// <param name="BehaviorLinesScanned">How many behavior tool-only lines were looked at.</param>
/// <param name="DidSetDeepReference">Whether a reference inside an instance's type had a deeper value written.</param>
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
    /// an element before a row it inherits changes it, for a caller that records undo.
    /// </summary>
    EditReaction ReactToEdit(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit = true,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange = null);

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
    /// </summary>
    ReferenceCascadeResult ApplyToElementsReading(ElementSave element, Func<ElementSave, GraphicalUiElement?> liveRootFor,
        bool isFullCommit, IReadOnlyCollection<ElementSave>? restored = null, IReadOnlyCollection<string>? changedNames = null);

    /// <summary>
    /// When setting <paramref name="unqualifiedVariableName"/> on <paramref name="instance"/> also sets a variable
    /// inside the instance's type through a reference there, writes that deeper value into
    /// <paramref name="stateSave"/>. Returns whether anything was written.
    /// </summary>
    bool ApplyToInstanceInternals(ElementSave container, InstanceSave? instance, StateSave stateSave,
        string unqualifiedVariableName, object? newValue);
}

/// <inheritdoc/>
public class VariableReferenceCascade : IVariableReferenceCascade
{
    private readonly InheritedReferenceRows _inheritedRows = new InheritedReferenceRows();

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
        names.UnionWith(seedRows.Select(row => row.WrittenName));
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
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange = null)
    {
        ObjectFinder.Self.EnableCache();
        try
        {
            return ReactToEditWithCache(element, state, valuesBefore, edits, liveRootFor, isFullCommit, beforeInheritingChange);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private EditReaction ReactToEditWithCache(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange)
    {
        GraphicalUiElement? liveRoot = liveRootFor(element);
        HashSet<ElementSave> propagatedInto = new HashSet<ElementSave>();
        foreach (EditedMember edit in edits)
        {
            if (edit.OldReferenceRows != null)
            {
                RemoveValuesOfRemovedNestedRows(element, state, edit.Instance, edit.QualifiedName, edit.OldReferenceRows);
                IEnumerable<string> currentRows = state.GetVariableListSave(edit.QualifiedName)?.ValueAsIList?.OfType<string>()
                    ?? Enumerable.Empty<string>();
                propagatedInto.UnionWith(SyncPropagatedValues(element, edit.Instance, edit.OldReferenceRows, currentRows));
                if (state == element.DefaultState)
                {
                    HashSet<string> removed = GetWrittenNames(element, edit.Instance, edit.OldReferenceRows);
                    removed.ExceptWith(GetWrittenNames(element, edit.Instance, currentRows));
                    propagatedInto.UnionWith(_inheritedRows.RemoveResults(element, removed, isFullCommit, beforeInheritingChange));
                }
            }
        }
        ValueReaders? readers = CreateReaders(element, out int elementCount);
        IReadOnlyCollection<string> changedByInheritedRows = ApplyRows(element, state, GetInheritedRowsInEffect(element, state), readers,
            readers == null ? null : FindRowsOutsideLoops(readers, element, state), liveRoot, isFullCommit, beforeInheritingChange: null);
        HashSet<string> changedNames = GetChangedNames(state, valuesBefore,
            edits.Select(item => item.QualifiedName).Concat(changedByInheritedRows));
        // Only the instances the edit reached derive again; the others keep what they saved (#8753). What the
        // behavior lines write is added to changedNames, so the other states that read it follow.
        List<string> keptNames = edits.Where(item => item.KeepsValue).Select(item => item.QualifiedName).ToList();
        int behaviorLinesScanned = BehaviorToolOnlyReferencesApplier.ApplyAffectedBy(element, state, changedNames, keptNames);

        ApplyOtherStatesReading(element, state, changedNames, liveRoot, isFullCommit);
        ReferenceCascadeResult cascade = ApplyToElementsReading(element, readers, elementCount, liveRootFor, isFullCommit, restored: null,
            beforeInheritingChange, WithExposedNames(element, changedNames));
        if (propagatedInto.Count > 0)
        {
            cascade = cascade with { ChangedElements = cascade.ChangedElements.Concat(propagatedInto).Distinct().ToArray() };
        }

        // A tunneled variable may need its value carried one level deeper, into the instance's type. A cleared
        // variable removes the deeper value, which the type's own reference then sets again.
        bool didSetDeepReference = false;
        // Each lookup scans the project, and one edit can write the same variable on many instances of a type.
        Dictionary<ElementSave, List<TypedElementReference>> referencesByType = new Dictionary<ElementSave, List<TypedElementReference>>();
        foreach (EditedMember edit in edits)
        {
            bool isStored = state.Variables.Any(variable => variable.Name == edit.QualifiedName && variable.Value != null);
            didSetDeepReference |= ApplyToInstanceInternals(element, edit.Instance, state, edit.UnqualifiedMember,
                isStored ? state.GetValueRecursive(edit.QualifiedName) : null, referencesByType);
        }

        return new EditReaction(cascade, behaviorLinesScanned, didSetDeepReference, changedNames);
    }

    /// <summary>
    /// Removes from <paramref name="state"/> the value each row of <paramref name="oldRows"/> wrote when the row is no
    /// longer in the list <paramref name="listName"/> and its target is on an instance inside a component instance
    /// (<c>InnerInst.Box.X</c>). Nothing lets a person set such a value by hand, so it would otherwise stay with no
    /// way to remove it. A value on the element or one of its own instances stays, editable in the Variables tab.
    /// </summary>
    public static void RemoveValuesOfRemovedNestedRows(ElementSave element, StateSave state, InstanceSave? owner,
        string listName, IEnumerable<string> oldRows)
    {
        // Instance.Variable is a value on one of the element's own instances; a second dot reaches inside it.
        HashSet<string> removed = GetWrittenNames(element, owner, oldRows);
        removed.RemoveWhere(name => name.Count(character => character == '.') < 2);
        if (removed.Count == 0)
        {
            return;
        }

        IEnumerable<string> currentRows = state.GetVariableListSave(listName)?.ValueAsIList?.OfType<string>()
            ?? Enumerable.Empty<string>();
        removed.ExceptWith(GetWrittenNames(element, owner, currentRows));
        state.Variables.RemoveAll(variable => removed.Contains(variable.Name));
    }

    /// <summary>
    /// Keeps the values <see cref="ApplyToInstanceInternals"/> carried into containers in step with the rows of
    /// <paramref name="rowOwner"/> in <paramref name="element"/>. A row like <c>Width = Components/Inner.Width</c> on
    /// <c>Box</c> makes a container that stores <c>InnerInst.Width</c> also store <c>InnerInst.Box.Width</c>. For a
    /// removed row that value is removed from every state of every container; for an added row it is written where the
    /// container stores the variable the row reads. Returns the containers that changed.
    /// </summary>
    public static List<ElementSave> SyncPropagatedValues(ElementSave element, InstanceSave? rowOwner,
        IEnumerable<string> oldRows, IEnumerable<string> currentRows)
    {
        List<ElementSave> changed = new List<ElementSave>();
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        if (rowOwner == null || project == null)
        {
            return changed;
        }

        HashSet<(string Left, string Read)> before = GetPropagatingRows(element, oldRows);
        HashSet<(string Left, string Read)> after = GetPropagatingRows(element, currentRows);
        List<(string Left, string Read)> removed = before.Except(after).ToList();
        List<(string Left, string Read)> added = after.Except(before).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return changed;
        }

        foreach (ElementSave container in project.Components.Cast<ElementSave>().Concat(project.Screens))
        {
            bool didChange = false;
            foreach (InstanceSave instance in container.Instances.Where(item => ObjectFinder.Self.GetElementSave(item) == element))
            {
                string prefix = instance.Name + "." + rowOwner.Name + ".";
                foreach (StateSave state in container.AllStates)
                {
                    foreach ((string left, _) in removed)
                    {
                        didChange |= state.Variables.RemoveAll(item => item.Name == prefix + left) > 0;
                    }
                    foreach ((string left, string read) in added)
                    {
                        object? value = state.Variables.FirstOrDefault(item => item.Name == instance.Name + "." + read)?.Value;
                        if (value != null)
                        {
                            didChange |= SetInstanceInternal(state, instance, element, rowOwner.Name + "." + left, value);
                        }
                    }
                }
            }
            if (didChange)
            {
                changed.Add(container);
            }
        }
        return changed;
    }

    // Stores value for name ("Box.Height") inside instance, as the type name has in the instance's type. A null value, or one
    // that type can't hold, removes what was stored. Returns whether anything was written or removed.
    private static bool SetInstanceInternal(StateSave state, InstanceSave instance, ElementSave instanceType, string name, object? value)
    {
        string? declaredType = ObjectFinder.Self.GetRootVariable(name, instanceType)?.Type;
        object? cast = value == null
            ? null
            : EvaluatedSyntax.CastValue(value, ElementSaveExtensions.GetReferenceCastType(declaredType, name, instanceType));
        string qualifiedName = instance.Name + "." + name;
        if (cast == null)
        {
            return state.Variables.RemoveAll(item => item.Name == qualifiedName) > 0;
        }
        state.SetValue(qualifiedName, cast, declaredType);
        return true;
    }

    // Rows whose right side is one of the element's own variables, which ApplyToInstanceInternals carries deeper.
    private static HashSet<(string Left, string Read)> GetPropagatingRows(ElementSave element, IEnumerable<string> rows)
    {
        HashSet<(string, string)> result = new HashSet<(string, string)>();
        string qualifiedPrefix = ObjectFinder.Self.GetQualifiedElementName(element) + ".";
        foreach (string row in rows)
        {
            int equalsIndex = row.IndexOf('=');
            if (row.TrimStart().StartsWith("//") || equalsIndex < 0)
            {
                continue;
            }
            string left = row.Substring(0, equalsIndex).Trim();
            string right = row.Substring(equalsIndex + 1).Trim();
            if (right.StartsWith(qualifiedPrefix))
            {
                right = right.Substring(qualifiedPrefix.Length);
            }
            if (left.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(right, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                result.Add((left, right));
            }
        }
        return result;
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

    // A row reads PicWidth or the Pic.Width it exposes; both are the same value.
    private static HashSet<string> WithExposedNames(ElementSave element, IEnumerable<string> changedNames)
    {
        HashSet<string> names = new HashSet<string>(changedNames);
        foreach (VariableSave variable in element.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>())
        {
            if (!string.IsNullOrEmpty(variable.ExposedAsName) && (names.Contains(variable.Name) || names.Contains(variable.ExposedAsName)))
            {
                names.Add(variable.Name);
                names.Add(variable.ExposedAsName);
            }
        }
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

    private static ValueReaders? CreateReaders(ElementSave element, out int elementCount)
    {
        List<ElementSave> allElements = new List<ElementSave>();
        if (ObjectFinder.Self.GumProjectSave is { } project)
        {
            allElements.AddRange(project.StandardElements);
            allElements.AddRange(project.Components);
            allElements.AddRange(project.Screens);
        }
        elementCount = allElements.Count;
        return elementCount == 0 ? null : new ValueReaders(allElements, element);
    }

    /// <inheritdoc/>
    public ReferenceCascadeResult ApplyToElementsReading(ElementSave element, Func<ElementSave, GraphicalUiElement?> liveRootFor,
        bool isFullCommit, IReadOnlyCollection<ElementSave>? restored = null, IReadOnlyCollection<string>? changedNames = null)
    {
        // The reaction looks up elements by name for every reader, and each lookup would scan the project.
        ObjectFinder.Self.EnableCache();
        try
        {
            ValueReaders? readers = CreateReaders(element, out int elementCount);
            return ApplyToElementsReading(element, readers, elementCount, liveRootFor, isFullCommit, restored, beforeInheritingChange: null,
                changedNames == null ? null : WithExposedNames(element, changedNames));
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private ReferenceCascadeResult ApplyToElementsReading(ElementSave element, ValueReaders? readers, int elementCount,
        Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit, IReadOnlyCollection<ElementSave>? restored,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange, HashSet<string>? changedNames)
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
                inherits: reader != element, beforeInheritingChange, changedIn);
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
                        inherits: reader != element, beforeInheritingChange, changedIn: null);
                }
            }
        }

        return new ReferenceCascadeResult(changes.ToArray(), changedElements, elementCount);
    }

    // inherits is false for the edited element, whose inherited rows its own edit applied.
    private void ApplyStatesReading(ElementSave owner, ValueReaders readers, HashSet<ElementSave> changedElements,
        List<StoredValueChange> changes, Func<ElementSave, GraphicalUiElement?> liveRootFor, bool isFullCommit,
        bool isFirstPass, bool inherits, Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange,
        Dictionary<ElementSave, HashSet<string>>? changedIn)
    {
        HashSet<string>? changedInBase = readers.GetBase(owner) is { } baseElement ? changedIn?.GetValueOrDefault(baseElement) : null;
        // What changed in the owner so far. Its Default state comes first, and its other states can read that.
        HashSet<string> changedNames = new HashSet<string>();
        foreach (StateSave state in owner.AllStates)
        {
            IReadOnlyList<ReferenceRow> rows = inherits && state == owner.DefaultState
                ? _inheritedRows.GetRowsInEffect(owner)
                : Array.Empty<ReferenceRow>();
            bool appliesInherited = rows.Count > 0 && (changedInBase == null || readers.CanChange(owner, rows, changedInBase));
            if (!appliesInherited && !state.VariableLists.Any(list => list.GetRootName() == "VariableReferences"))
            {
                continue;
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
                onlyRows = FindRowsToApply(graph, WithExposedNames(owner, changedNames),
                    graph.OrderedRows.Where(row => readers.ReadsThroughType(owner, row, changedInBase)).ToList());
                onlyRows = new HashSet<ReferenceRow>(readers.WithoutLoops(owner, state, onlyRows));
            }
            if (onlyRows?.Count == 0 && !appliesInherited)
            {
                continue;
            }

            Dictionary<string, object?> before = SnapshotValues(state);
            string? categoryName = owner.Categories.FirstOrDefault(item => item.States.Contains(state))?.Name;
            if (appliesInherited)
            {
                IReadOnlyCollection<string> changed = ApplyRows(owner, state, rows, readers, onlyRows, liveRootFor(owner), isFullCommit, beforeInheritingChange);
                foreach (string removed in changed.Where(name => state.Variables.All(variable => variable.Name != name)))
                {
                    changes.Add(new StoredValueChange(owner, categoryName, state.Name, removed, null, null));
                    changedElements.Add(owner);
                    changedNames.Add(removed);
                }
            }
            else
            {
                ElementSaveExtensions.ApplyVariableReferences(owner, state, liveRootFor(owner), isFullCommit, onlyRows: onlyRows);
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

        if (changedIn != null && inherits && (changedInBase != null || changedNames.Count > 0))
        {
            changedIn[owner] = changedNames.Count == 0 ? changedInBase! : new HashSet<string>(WithExposedNames(owner, changedNames).Concat(changedInBase ?? Enumerable.Empty<string>()));
        }
    }

    /// <inheritdoc/>
    public bool ApplyToInstanceInternals(ElementSave container, InstanceSave? instance, StateSave stateSave,
        string unqualifiedVariableName, object? newValue) =>
        ApplyToInstanceInternals(container, instance, stateSave, unqualifiedVariableName, newValue,
            new Dictionary<ElementSave, List<TypedElementReference>>());

    private bool ApplyToInstanceInternals(ElementSave container, InstanceSave? instance, StateSave stateSave,
        string unqualifiedVariableName, object? newValue, Dictionary<ElementSave, List<TypedElementReference>> referencesByType)
    {
        var didAssignDeepReference = false;
        ElementSave? instanceElement = null;
        if (instance != null)
        {
            instanceElement = ObjectFinder.Self.GetElementSave(instance);
        }
        if (instance != null && instanceElement != null)
        {
            // Equivalent to the tool-only ElementSaveExtensionMethodsGumTool.GetVariableFromThisOrBase(element,
            // variable, forceDefault: true) expansion, without depending on that Locator-touching, Gum-only file.
            var variableOnInstance = instanceElement.GetDefaultStateOrThrow().GetVariableRecursive(unqualifiedVariableName);

            if (!referencesByType.TryGetValue(instanceElement, out List<TypedElementReference>? references))
            {
                references = ObjectFinder.Self.GetVariableReferencesToThis(instanceElement);
                referencesByType.Add(instanceElement, references);
            }

            if (variableOnInstance != null)
            {
                foreach (var reference in references)
                {
                    if (reference.ReferencingObject is VariableListSave variableListSave &&
                        variableListSave.ValueAsIList is List<string> stringList)
                    {
                        foreach (var assignment in stringList)
                        {
                            if (assignment.Contains("="))
                            {
                                var leftSide = assignment.Substring(0, assignment.IndexOf("=")).Trim();
                                var rightSide = assignment.Substring(assignment.IndexOf("=") + 1).Trim();

                                var simplifiedRightSide = rightSide;

                                var instanceElementQualified = ObjectFinder.Self.GetQualifiedElementName(instanceElement);

                                if (rightSide.StartsWith(instanceElementQualified + "."))
                                {
                                    simplifiedRightSide = rightSide.Substring(instanceElementQualified.Length
                                        // +1 to take off the period before the variable name
                                        + 1);
                                }

                                var didAssignReferencedVariable = simplifiedRightSide == variableOnInstance.Name ||
                                    simplifiedRightSide == variableOnInstance.ExposedAsName;

                                if (didAssignReferencedVariable)
                                {
                                    var ownerOfVariableReferenceName = variableListSave.SourceObject;

                                    var ownerOfVariableReferenceInstanceSave = instanceElement.GetInstance(ownerOfVariableReferenceName);

                                    if (ownerOfVariableReferenceInstanceSave != null)
                                    {
                                        // Setting this variable results in ownerOfVariableReferenceInstanceSave.leftSide also being assigned
                                        // but ownerOfVariableReferenceInstanceSave is inside of instanceElement, so we need to find all instances
                                        // of instanceElement in container, and assign those.
                                        var qualifiedNameInInstanceElement = ownerOfVariableReferenceInstanceSave.Name + "." + leftSide;

                                        didAssignDeepReference |= SetInstanceInternal(stateSave, instance, instanceElement,
                                            qualifiedNameInInstanceElement, newValue);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        return didAssignDeepReference;
    }
}
