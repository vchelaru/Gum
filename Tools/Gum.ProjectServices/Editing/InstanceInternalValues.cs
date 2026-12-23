using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Undo;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The values the <c>VariableReferences</c> rows of a component give inside its instances. Other has <c>Box</c> with
/// <c>Height = Size</c>; a screen that sets <c>In.Size</c> on its instance <c>In</c> also stores <c>In.Box.Height</c>.
/// A state stores such a value only when it sets something the row reads. The rows come from
/// <see cref="VariableReferenceGraph"/>, so how a row names what it reads makes no difference.
/// </summary>
internal sealed class InstanceInternalValues
{
    private readonly ElementSave _edited;
    private readonly IReadOnlyCollection<string> _removedNames;
    private readonly bool _addsMissing;
    // Null for an element where anything can have changed.
    private readonly Dictionary<ElementSave, HashSet<string>?> _changedIn = new Dictionary<ElementSave, HashSet<string>?>();
    private readonly HashSet<string> _changedElementNames = new HashSet<string>();
    private readonly Dictionary<ElementSave, TypeInfo> _types = new Dictionary<ElementSave, TypeInfo>();

    // What this pass reads repeatedly about one component.
    private sealed class TypeInfo
    {
        public IReadOnlyList<ReferenceRow> Rows { get; init; } = Array.Empty<ReferenceRow>();
        public string QualifiedPrefix { get; init; } = "";
        public Dictionary<string, string> PathByName { get; } = new Dictionary<string, string>();
        public bool HasRowsInside { get; set; }
        public bool HasRowsInInstances { get; set; }
        public Changed? Changed { get; set; }
        // What the rows that Changed reaches read and write.
        public HashSet<string>? AffectedPaths { get; set; }
    }

    // Paths that changed. A new state or type changes every path that starts with one of Prefixes.
    private sealed class Changed
    {
        public HashSet<string> Paths { get; } = new HashSet<string>();
        public HashSet<string> Prefixes { get; } = new HashSet<string>();
        public HashSet<string> RowOwners { get; } = new HashSet<string>();

        public bool IsEmpty => Paths.Count == 0 && Prefixes.Count == 0 && RowOwners.Count == 0;

        public bool Contains(string path) => Paths.Contains(path) || Prefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal));

        public void Add(string path)
        {
            Paths.Add(path);
            string rootName = path.Substring(path.LastIndexOf('.') + 1);
            string owner = path.Substring(0, path.Length - rootName.Length);
            // An undo names only the list, not whose it is.
            if (rootName == "VariableReferences" && owner.Length == 0)
            {
                Prefixes.Add("");
            }
            else if (rootName == "VariableReferences")
            {
                RowOwners.Add(owner);
            }
            else if (rootName == "BaseType" || rootName.EndsWith("State", StringComparison.Ordinal))
            {
                Prefixes.Add(owner);
            }
        }

        public void Union(Changed other)
        {
            Paths.UnionWith(other.Paths);
            Prefixes.UnionWith(other.Prefixes);
            RowOwners.UnionWith(other.RowOwners);
        }

        // What changed inside one instance.
        public Changed Inside(string instancePrefix)
        {
            Changed inside = new Changed();
            inside.Paths.UnionWith(Strip(Paths, instancePrefix));
            inside.Prefixes.UnionWith(Strip(Prefixes, instancePrefix));
            if (Prefixes.Any(prefix => instancePrefix.StartsWith(prefix, StringComparison.Ordinal)))
            {
                inside.Prefixes.Add("");
            }
            return inside;
        }

        private static IEnumerable<string> Strip(IEnumerable<string> paths, string prefix) =>
            paths.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)).Select(path => path.Substring(prefix.Length));
    }

    /// <param name="edited">The edited element.</param>
    /// <param name="changedNames">What changed in it, or null when the caller does not know.</param>
    /// <param name="changes">What changed in the elements that read it.</param>
    /// <param name="removedNames">The variables the rows removed from <paramref name="edited"/> wrote.</param>
    /// <param name="addsMissing">False after an undo or redo, which only corrects what is stored: a file from an older version
    /// can lack a value, and undoing an edit that did not add it must not add it either.</param>
    public InstanceInternalValues(ElementSave edited, IReadOnlyCollection<string>? changedNames, IEnumerable<StoredValueChange> changes,
        IReadOnlyCollection<string> removedNames, bool addsMissing)
    {
        _addsMissing = addsMissing;
        _edited = edited;
        _removedNames = removedNames;
        _changedIn[edited] = changedNames == null ? null : new HashSet<string>(changedNames);
        _changedElementNames.Add(ObjectFinder.Self.GetQualifiedElementName(edited));
        foreach (StoredValueChange change in changes)
        {
            AddChange(change.Element, change.VariableName);
        }
    }

    private void AddChange(ElementSave element, string name)
    {
        if (!_changedIn.TryGetValue(element, out HashSet<string>? names))
        {
            _changedIn[element] = names = new HashSet<string>();
            _changedElementNames.Add(ObjectFinder.Self.GetQualifiedElementName(element));
        }
        names?.Add(name);
        if (_types.TryGetValue(element, out TypeInfo? info))
        {
            info.Changed = null;
            info.AffectedPaths = null;
        }
    }

    /// <summary>
    /// Brings what the states of <paramref name="container"/> store inside its instances up to date with what changed.
    /// Call it for an element after the elements it takes values from.
    /// </summary>
    /// <param name="container">The element that holds the instances.</param>
    /// <param name="beforeChange">Called before the first change.</param>
    /// <returns>Every value written, and every one removed, with a null value.</returns>
    public List<StoredValueChange> Refresh(ElementSave container, Action? beforeChange)
    {
        List<StoredValueChange> changes = new List<StoredValueChange>();
        Changed changedHere = GetChanged(container);
        List<(InstanceSave Instance, ElementSave Type, Changed Changed, bool IsOnlyInType)> affected =
            new List<(InstanceSave, ElementSave, Changed, bool)>();
        foreach (InstanceSave instance in container.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is not ComponentSave type || !GetType(type).HasRowsInside)
            {
                continue;
            }
            Changed changed = changedHere.Inside(instance.Name + ".");
            bool isOnlyInType = changed.IsEmpty;
            changed.Union(GetChanged(type));
            if (!changed.IsEmpty || GetType(type).Rows.Any(ReadsChangedElement) || HasNestedChange(type))
            {
                affected.Add((instance, type, changed, isOnlyInType));
            }
        }
        if (affected.Count == 0)
        {
            return changes;
        }

        // The states of the bases, then the Default state, each split by instance so that one is not searched per instance.
        List<ILookup<string, VariableSave>> defaults = Enumerable.Reverse(CategoryVariablePropagator.GetDefaultStates(container)).Select(SplitByInstance).ToList();
        foreach (StateSave state in container.AllStates)
        {
            ILookup<string, VariableSave> own = state == container.DefaultState ? defaults[defaults.Count - 1] : SplitByInstance(state);
            foreach ((InstanceSave instance, ElementSave type, Changed changed, bool isOnlyInType) in affected)
            {
                if (isOnlyInType && IsUnaffected(type, instance.Name, own, defaults))
                {
                    continue;
                }
                List<AppliedValue> ownValues = GetApplied(container, own, instance.Name);
                if (ownValues.Count == 0)
                {
                    continue;
                }
                IEnumerable<AppliedValue> values = defaults.Where(item => item != own).SelectMany(item => GetApplied(container, item, instance.Name)).Concat(ownValues);
                Dictionary<string, object> view = new Dictionary<string, object>();
                foreach (AppliedValue value in values)
                {
                    view[value.Path.Substring(instance.Name.Length + 1)] = value.Value;
                }
                Dictionary<string, object?> results = new Dictionary<string, object?>();
                Evaluate(type, instance.Name + ".", view, ownValues.Select(value => value.Path.Substring(instance.Name.Length + 1)).ToHashSet(), changed, results);
                foreach ((string name, object? result) in results)
                {
                    object? stored = state.GetValue(name);
                    if (VariableReferenceCascade.IsSameValue(stored, result) || (stored == null && !_addsMissing))
                    {
                        continue;
                    }
                    if (changes.Count == 0)
                    {
                        beforeChange?.Invoke();
                    }
                    string? variableType = null;
                    if (result == null)
                    {
                        state.Variables.RemoveAll(variable => variable.Name == name);
                    }
                    else
                    {
                        variableType = ObjectFinder.Self.GetRootVariable(name.Substring(instance.Name.Length + 1), type)?.Type;
                        state.SetValue(name, result, variableType: variableType);
                    }
                    string? category = container.Categories.FirstOrDefault(item => item.States.Contains(state))?.Name;
                    changes.Add(new StoredValueChange(container, category, state.Name, name, variableType, result));
                }
            }
        }
        foreach (StoredValueChange change in changes)
        {
            AddChange(container, change.VariableName);
        }
        return changes;
    }

    // A quick no for an instance that sets nothing the affected rows read or write, or that sets everything that changed
    // itself, so that an edit of a component many elements use stays fast. It answers false when it can't tell. For a change in the type only.
    private bool IsUnaffected(ElementSave type, string instanceName, ILookup<string, VariableSave> own, List<ILookup<string, VariableSave>> defaults)
    {
        TypeInfo info = GetType(type);
        Changed changed = GetChanged(type);
        static bool IsSelector(VariableSave variable) => variable.Name.EndsWith("State", StringComparison.Ordinal);
        if (changed.Prefixes.Count > 0 || changed.RowOwners.Count > 0 || info.HasRowsInInstances ||
            defaults.Append(own).Any(variables => variables[""].Any(IsSelector) || variables[instanceName].Any(IsSelector)))
        {
            return false;
        }
        info.AffectedPaths ??= FindAffectedPaths(type, info, changed);
        HashSet<string> ownPaths = own[instanceName].Where(variable => variable.SetsValue && variable.Value != null)
            .Select(variable => GetPath(type, variable.Name.Substring(instanceName.Length + 1))).ToHashSet();
        return !ownPaths.Overlaps(info.AffectedPaths) || (!info.Rows.Any(ReadsChangedElement) &&
            changed.Paths.All(path => ownPaths.Contains(path) || !info.AffectedPaths.Contains(path)));
    }

    private HashSet<string> FindAffectedPaths(ElementSave type, TypeInfo info, Changed changed)
    {
        HashSet<string> reached = new HashSet<string>(changed.Paths);
        HashSet<string> paths = new HashSet<string>();
        foreach (ReferenceRow row in info.Rows)
        {
            string written = GetPath(type, row.WrittenName);
            List<string> reads = row.Reads.Select(read => GetPath(type, read)).ToList();
            if (reached.Contains(written) || ReadsChangedElement(row) || reads.Any(reached.Contains))
            {
                reached.Add(written);
                paths.Add(written);
                paths.UnionWith(reads);
            }
        }
        return paths;
    }

    // Reads and writes are paths in type. view has the values set on the instance from outside, own the paths of those that the
    // state being refreshed sets itself. results gets what to store by its full name, or null for a value to remove.
    private void Evaluate(ElementSave type, string prefix, Dictionary<string, object> view, HashSet<string> own, Changed changed,
        Dictionary<string, object?> results)
    {
        TypeInfo info = GetType(type);
        IReadOnlyList<ReferenceRow> rows = GetRowsInEffect(type, info, view);
        foreach (string removed in IsOrInherits(type, _edited) ? _removedNames : Array.Empty<string>())
        {
            if (IsInternal(prefix + removed) && rows.All(row => row.WrittenName != removed))
            {
                string path = GetPath(type, removed);
                results[prefix + removed] = null;
                changed.Add(path);
                view.Remove(path);
                own.Remove(path);
            }
        }

        foreach (ReferenceRow row in rows)
        {
            // Such a row takes its value from a layout, and there is none for an instance that is not displayed.
            if (row.RerunsAfterLayout || !row.IsLiveEvaluable)
            {
                continue;
            }
            string written = GetPath(type, row.WrittenName);
            List<(string Name, string Path)> reads = row.Reads.Select(read => (read, GetPath(type, read))).ToList();
            bool isAffected = changed.Contains(written) || ReadsChangedElement(row) || reads.Any(read => changed.Contains(read.Path)) ||
                changed.RowOwners.Contains(row.SourceObject is { Length: > 0 } owner ? owner + "." : "");
            string name = prefix + row.WrittenName;
            // An unaffected row stores nothing, but still runs: a later row can read its result.
            bool isStored = isAffected && IsInternal(name);
            if (isAffected)
            {
                changed.Add(written);
            }
            if (!reads.Any(read => own.Contains(read.Path)))
            {
                if (isStored)
                {
                    results[name] = null;
                }
                own.Remove(written);
                if (!reads.Any(read => view.ContainsKey(read.Path)))
                {
                    view.Remove(written);
                    continue;
                }
            }
            // A row with no value keeps what is stored.
            if (EvaluateRow(type, info, row, reads, view) is { } value)
            {
                view[written] = value;
                if (reads.Any(read => own.Contains(read.Path)))
                {
                    own.Add(written);
                    if (isStored)
                    {
                        results[name] = value;
                    }
                }
            }
        }

        foreach (InstanceSave inner in type.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(inner) is not ComponentSave innerType || !GetType(innerType).HasRowsInside)
            {
                continue;
            }
            string innerPrefix = inner.Name + ".";
            HashSet<string> innerOwn = Inside(own, innerPrefix).ToHashSet();
            if (innerOwn.Count == 0)
            {
                continue;
            }
            Changed innerChanged = changed.Inside(innerPrefix);
            innerChanged.Union(GetChanged(innerType));

            Dictionary<string, object> innerView = new Dictionary<string, object>();
            foreach (StateSave state in Enumerable.Reverse(CategoryVariablePropagator.GetDefaultStates(type)))
            {
                foreach (AppliedValue value in AppliedStateValues.Get(type, state, inner.Name).Where(item => item.Path.StartsWith(innerPrefix, StringComparison.Ordinal)))
                {
                    innerView[value.Path.Substring(innerPrefix.Length)] = value.Value;
                }
            }
            foreach (string path in Inside(view.Keys, innerPrefix))
            {
                innerView[path] = view[innerPrefix + path];
            }
            Evaluate(innerType, prefix + innerPrefix, innerView, innerOwn, innerChanged, results);
        }
    }

    private static object? EvaluateRow(ElementSave type, TypeInfo info, ReferenceRow row, List<(string Name, string Path)> reads,
        Dictionary<string, object> view)
    {
        StateSave state = new StateSave { Name = "Default", ParentContainer = type };
        foreach ((string readName, string path) in reads)
        {
            if (view.TryGetValue(path, out object? value))
            {
                state.Variables.Add(new VariableSave { Name = readName, Value = value, SetsValue = true });
            }
        }
        // The state holds the instance's values; the element's name would lead to the component's own.
        string line = row.Line.Replace(info.QualifiedPrefix, "");
        return ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, line, state).NewValue;
    }

    // Lines of a state picked on the instance count where they replace one of the Default state.
    private static IReadOnlyList<ReferenceRow> GetRowsInEffect(ElementSave type, TypeInfo info, Dictionary<string, object> view)
    {
        List<StateSave> picked = view.Where(item => item.Key.EndsWith("State", StringComparison.Ordinal) && item.Key.IndexOf('.') < 0)
            .Select(item => type.GetStateSelectedBy(item.Key, item.Value as string)).OfType<StateSave>()
            .Where(VariableReferenceGraph.HasReferenceLines).ToList();
        return picked.Count == 0 ? info.Rows : VariableReferenceGraph.GetFor(type, picked).LoadOrderRows;
    }

    // Nothing lets a person set or clear a value inside a component instance; one on the instance itself is theirs.
    private static bool IsInternal(string name) => name.IndexOf('.') != name.LastIndexOf('.');

    private static IEnumerable<string> Inside(IEnumerable<string> paths, string prefix) =>
        paths.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)).Select(path => path.Substring(prefix.Length)).ToList();

    private static bool IsOrInherits(ElementSave type, ElementSave from) => type == from || ObjectFinder.Self.GetBaseElements(type).Contains(from);

    private bool ReadsChangedElement(ReferenceRow row) => row.ElementReads.Any(_changedElementNames.Contains);

    // Whether something changed in the type of an instance at any depth.
    private bool HasNestedChange(ElementSave type) => type.Instances.Any(inner =>
        ObjectFinder.Self.GetElementSave(inner) is ComponentSave innerType && GetType(innerType) is { HasRowsInside: true } info &&
        (!GetChanged(innerType).IsEmpty || info.Rows.Any(ReadsChangedElement) || HasNestedChange(innerType)));

    // What changed in the type and its bases.
    private Changed GetChanged(ElementSave type)
    {
        TypeInfo info = GetType(type);
        if (info.Changed is { } known)
        {
            return known;
        }
        Changed changed = new Changed();
        foreach (ElementSave element in ObjectFinder.Self.GetBaseElements(type).Prepend(type))
        {
            if (!_changedIn.TryGetValue(element, out HashSet<string>? names))
            {
                continue;
            }
            if (names == null)
            {
                changed.Prefixes.Add("");
                continue;
            }
            foreach (string name in names)
            {
                changed.Add(GetPath(type, name));
            }
        }
        info.Changed = changed;
        return changed;
    }

    private TypeInfo GetType(ElementSave type)
    {
        if (!_types.TryGetValue(type, out TypeInfo? info))
        {
            info = new TypeInfo
            {
                Rows = type is ComponentSave && type.DefaultState is { } state
                    ? VariableReferenceGraph.GetForApply(type, state).LoadOrderRows.Where(row => row.DeclaredIn is not StandardElementSave).ToList()
                    : Array.Empty<ReferenceRow>(),
                QualifiedPrefix = ObjectFinder.Self.GetQualifiedElementName(type) + ".",
            };
            // Added first, so a component that contains itself ends here.
            _types.Add(type, info);
            info.HasRowsInInstances = type.Instances.Any(inner =>
                ObjectFinder.Self.GetElementSave(inner) is ComponentSave innerType && GetType(innerType).HasRowsInside);
            // Removing the last row leaves none, and what it stored still has to go.
            info.HasRowsInside = info.Rows.Count > 0 || info.HasRowsInInstances || (_removedNames.Count > 0 && IsOrInherits(type, _edited));
        }
        return info;
    }

    private string GetPath(ElementSave type, string name)
    {
        Dictionary<string, string> paths = GetType(type).PathByName;
        if (!paths.TryGetValue(name, out string? path))
        {
            string underlying = name.IndexOf('.') > 0 ? name : CategoryVariablePropagator.GetNameInType(type, name);
            path = AppliedStateValues.GetPath(type, underlying);
            paths.Add(name, path);
        }
        return path;
    }

    private static ILookup<string, VariableSave> SplitByInstance(StateSave state) =>
        state.Variables.ToLookup(variable => variable.SourceObject ?? "");

    // What the state applies to the instance. A state the element itself selects can set a variable of any instance.
    private static List<AppliedValue> GetApplied(ElementSave container, ILookup<string, VariableSave> variables, string instanceName)
    {
        StateSave state = new StateSave { ParentContainer = container };
        state.Variables.AddRange(variables[instanceName]);
        state.Variables.AddRange(variables[""].Where(variable => variable.Name.EndsWith("State", StringComparison.Ordinal)));
        return state.Variables.Count == 0
            ? new List<AppliedValue>()
            : AppliedStateValues.Get(container, state, instanceName)
                .Where(value => value.Path.StartsWith(instanceName + ".", StringComparison.Ordinal)).ToList();
    }
}
