using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using GumRuntime;
using Gum.StateAnimation.SaveClasses;

namespace Gum.ProjectServices.Editing;

/// <summary>One <c>VariableReferences</c> line to drop, by its index in the list.</summary>
public record MovedReferenceLineDrop(ElementSave Container, StateSave State, VariableListSave List, int Index);

/// <summary>A variable or variable list to remove from a state.</summary>
public record MovedReferenceItemDrop<T>(ElementSave Container, StateSave State, T Item);

/// <summary>
/// One <c>VariableReferences</c> line that reads or writes an exposed moved variable, pointed at the name the
/// replacement exposes it as.
/// </summary>
public record MovedReferenceLineRewrite(ElementSave Container, StateSave State, VariableListSave List, int Index, string Line);

/// <summary>A variable set through an exposed moved variable, renamed to the replacement's exposed variable.</summary>
public record MovedReferenceVariableRename(ElementSave Container, StateSave State, VariableSave Variable, string NewName);

/// <summary>
/// What <see cref="IMovedInstanceReferenceDropLogic.Find"/> found to drop, collected before anything changes so
/// line indexes stay valid.
/// </summary>
public class MovedInstanceReferenceDrops
{
    private readonly HashSet<object> _seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(VariableListSave, int)> _seenLines = new HashSet<(VariableListSave, int)>();

    /// <summary>One entry per dropped reference, plus the default-state lines the move leaves behind.</summary>
    public List<MovedInstanceReference> Reports { get; } = new List<MovedInstanceReference>();

    /// <summary>The <c>VariableReferences</c> lines to remove.</summary>
    public List<MovedReferenceLineDrop> Lines { get; } = new List<MovedReferenceLineDrop>();

    /// <summary>The variables to remove.</summary>
    public List<MovedReferenceItemDrop<VariableSave>> Variables { get; } = new List<MovedReferenceItemDrop<VariableSave>>();

    /// <summary>The variable lists to remove.</summary>
    public List<MovedReferenceItemDrop<VariableListSave>> Lists { get; } = new List<MovedReferenceItemDrop<VariableListSave>>();

    /// <summary>The <c>VariableReferences</c> lines to point at the replacement's exposed variables.</summary>
    public List<MovedReferenceLineRewrite> Rewrites { get; } = new List<MovedReferenceLineRewrite>();

    /// <summary>The variables to rename to the replacement's exposed variables.</summary>
    public List<MovedReferenceVariableRename> Renames { get; } = new List<MovedReferenceVariableRename>();

    /// <summary>The moved instances, and the promoted one, whose sub-animations the source element's animations play.</summary>
    public HashSet<string> InstancesWithSubAnimations { get; } = new HashSet<string>(StringComparer.Ordinal);

    internal void Report(string name, string description)
    {
        MovedInstanceReference report = new MovedInstanceReference(name, description);
        if (!Reports.Contains(report))
        {
            Reports.Add(report);
        }
    }

    internal void AddLine(string name, ElementSave container, StateSave state, VariableListSave list, int index)
    {
        if (_seen.Contains(list) || !_seenLines.Add((list, index)))
        {
            return;
        }
        string line = list.ValueAsIList[index] as string ?? "";
        Lines.Add(new MovedReferenceLineDrop(container, state, list, index));
        Reports.Add(new MovedInstanceReference(name, $"{container.Name} ({state.Name}): {list.Name} line \"{line}\"",
            MovedInstanceReferenceDropLogic.GetKeptValue(state, list, line)));
    }

    internal void AddRewrite(ElementSave container, StateSave state, VariableListSave list, int index, string line)
    {
        if (!_seen.Contains(list) && _seenLines.Add((list, index)))
        {
            Rewrites.Add(new MovedReferenceLineRewrite(container, state, list, index, line));
        }
    }

    internal void AddRename(ElementSave container, StateSave state, VariableSave variable, string newName)
    {
        if (_seen.Add(variable))
        {
            Renames.Add(new MovedReferenceVariableRename(container, state, variable, newName));
        }
    }

    internal void AddVariable(string name, ElementSave container, StateSave state, VariableSave variable, string description)
    {
        if (_seen.Add(variable))
        {
            Variables.Add(new MovedReferenceItemDrop<VariableSave>(container, state, variable));
            Report(name, description);
        }
    }

    internal void AddList(string name, ElementSave container, StateSave state, VariableListSave list, string description)
    {
        if (_seen.Add(list))
        {
            Lists.Add(new MovedReferenceItemDrop<VariableListSave>(container, state, list));
            Report(name, description);
        }
    }
}

/// <summary>
/// Finds and drops what breaks when Create Component moves instances out of their element and into a new
/// component: references from outside the moved subtree that name a moved instance. A dropped
/// <c>VariableReferences</c> line leaves behind the value it last resolved to, the same as the references inside
/// the subtree that the move carries as plain values. Undo, saving and animation keyframes stay with the caller.
/// </summary>
public interface IMovedInstanceReferenceDropLogic
{
    /// <summary>
    /// Finds each reference that stops applying once <paramref name="movedInstances"/> leave
    /// <paramref name="sourceElement"/>, with one report per reference, grouped by the moved instance it names. The
    /// reports also list, without dropping them, the <c>VariableReferences</c> lines the moved instances and
    /// <paramref name="promotedInstance"/> own in the default state that read from outside the subtree: the move
    /// leaves those behind and carries their values. Changes nothing.
    /// </summary>
    /// <param name="animations">The source element's animations, or null to leave animations out.</param>
    MovedInstanceReferenceDrops Find(ElementSave sourceElement, InstanceSave promotedInstance,
        IReadOnlyCollection<InstanceSave> movedInstances, ElementAnimationsSave? animations);

    /// <summary>
    /// Repoints the lines and renames the variables that go through an exposed moved variable, then removes the
    /// lines, variables and lists in <paramref name="drops"/>. A list left with no lines is removed.
    /// </summary>
    void Drop(MovedInstanceReferenceDrops drops);
}

/// <inheritdoc/>
public class MovedInstanceReferenceDropLogic : IMovedInstanceReferenceDropLogic
{
    private static readonly HashSet<string> InstanceNamingVariableRootNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "Parent", "RenderTargetTextureSource"
    };

    private readonly IReferenceFinder _referenceFinder;
    private readonly IReferenceLineParser _lineParser;

    public MovedInstanceReferenceDropLogic(IReferenceFinder referenceFinder)
    {
        _referenceFinder = referenceFinder;
        _lineParser = new ReferenceLineParser();
    }

    /// <inheritdoc/>
    public MovedInstanceReferenceDrops Find(ElementSave sourceElement, InstanceSave promotedInstance,
        IReadOnlyCollection<InstanceSave> movedInstances, ElementAnimationsSave? animations)
    {
        MovedInstanceReferenceDrops drops = new MovedInstanceReferenceDrops();
        HashSet<string> insideNames = new HashSet<string>(movedInstances.Select(item => item.Name), StringComparer.Ordinal)
        {
            promotedInstance.Name
        };
        StateSave defaultState = sourceElement.GetDefaultStateOrThrow();
        // The replacement carries these under the names the source exposes, so what reads or sets them is repointed.
        ExposedNameMap exposedNames = new ExposedNameMap(sourceElement,
            ComponentExtractionLogic.GetExposedVariableNamesOnReplacement(defaultState, promotedInstance.Name,
                movedInstances.Select(item => item.Name)),
            movedInstances.Select(item => item.Name));

        foreach (InstanceSave moved in movedInstances)
        {
            FindReferencesTo(moved.Name, sourceElement, promotedInstance.Name, insideNames, exposedNames, defaultState,
                drops);
            FindSubAnimationsOf(moved.Name, sourceElement, animations, drops);
        }
        // The new component has no animations, so the replacement has none to play.
        FindSubAnimationsOf(promotedInstance.Name, sourceElement, animations, drops);

        drops.Reports.AddRange(GetLinesReadingOutside(sourceElement, defaultState, insideNames));
        return drops;
    }

    /// <inheritdoc/>
    public void Drop(MovedInstanceReferenceDrops drops)
    {
        // Before the line drops, which shift indexes.
        foreach (MovedReferenceLineRewrite rewrite in drops.Rewrites)
        {
            rewrite.List.ValueAsIList[rewrite.Index] = rewrite.Line;
        }
        foreach (MovedReferenceVariableRename rename in drops.Renames)
        {
            rename.State.Variables.RemoveAll(item => item.Name == rename.NewName && item != rename.Variable);
            rename.Variable.Name = rename.NewName;
        }

        foreach (IGrouping<VariableListSave, MovedReferenceLineDrop> linesInList in drops.Lines.GroupBy(item => item.List))
        {
            MovedReferenceLineDrop first = linesInList.First();
            foreach (int index in linesInList.Select(item => item.Index).Distinct().OrderByDescending(item => item))
            {
                first.List.ValueAsIList.RemoveAt(index);
            }
            if (first.List.ValueAsIList.Count == 0)
            {
                first.State.VariableLists.Remove(first.List);
            }
        }

        foreach (MovedReferenceItemDrop<VariableSave> drop in drops.Variables)
        {
            drop.State.Variables.Remove(drop.Item);
        }

        foreach (MovedReferenceItemDrop<VariableListSave> drop in drops.Lists)
        {
            drop.State.VariableLists.Remove(drop.Item);
        }
    }

    private void FindReferencesTo(string name, ElementSave sourceElement, string promotedName, HashSet<string> insideNames,
        ExposedNameMap exposedNames, StateSave defaultState, MovedInstanceReferenceDrops drops)
    {
        InstanceSave moved = sourceElement.GetInstance(name)!;
        InstanceReferences references = _referenceFinder.GetReferencesToInstance(sourceElement, moved, name);
        ICollection<ElementSave> derivedElements = ObjectFinder.Self.GetElementsInheritingFrom(sourceElement);

        foreach (VariableReferenceChange change in references.VariableReferenceChanges)
        {
            StateSave state = change.Container.AllStates.First(item => item.VariableLists.Contains(change.VariableReferenceList));
            string? owner = change.VariableReferenceList.SourceObject;
            bool isOwnedInsideSubtree = owner != null && insideNames.Contains(owner) &&
                (change.Container == sourceElement || derivedElements.Contains(change.Container));
            // Only the default state moves into the component, and a moved instance's lists anywhere
            // else are dropped whole below. The promoted instance stays, so its other lists stay too.
            bool isCarriedOrDroppedWhole = isOwnedInsideSubtree &&
                (owner != promotedName || (change.Container == sourceElement && state == defaultState));
            if (isCarriedOrDroppedWhole)
            {
                continue;
            }
            string line = change.VariableReferenceList.ValueAsIList[change.LineIndex] as string ?? "";
            if (exposedNames.Repoint(line) is { } repointed)
            {
                drops.AddRewrite(change.Container, state, change.VariableReferenceList, change.LineIndex, repointed);
            }
            else
            {
                drops.AddLine(name, change.Container, state, change.VariableReferenceList, change.LineIndex);
            }
        }

        foreach ((ElementSave container, VariableSave variable) in references.ParentVariablesInOtherElements)
        {
            StateSave state = container.AllStates.First(item => item.Variables.Contains(variable));
            drops.AddVariable(name, container, state, variable, $"{container.Name}: {variable.Name} = {variable.Value}");
        }

        foreach (StateSave state in sourceElement.AllStates)
        {
            bool isDefault = state == defaultState;
            foreach (VariableSave variable in state.Variables)
            {
                if (variable.SourceObject == name)
                {
                    if (!isDefault && !exposedNames.Contains(variable.Name))
                    {
                        drops.AddVariable(name, sourceElement, state, variable,
                            $"{sourceElement.Name} ({state.Name}): {variable.Name} = {variable.Value}");
                    }
                }
                else if (isDefault && variable.GetRootName() == "Parent" && variable.Value as string == name)
                {
                    // A child: it moves too, or a base defines it and removing its parent moves it up one level.
                }
                else if (!insideNames.Contains(variable.SourceObject ?? "") &&
                    InstanceNamingVariableRootNames.Contains(variable.GetRootName()) &&
                    variable.Value is string value && (value == name || value.StartsWith(name + ".", StringComparison.Ordinal)))
                {
                    drops.AddVariable(name, sourceElement, state, variable,
                        $"{sourceElement.Name} ({state.Name}): {variable.Name} = {value}");
                }
                else if (variable.Name == "DefaultChildContainer" && variable.Value as string == name)
                {
                    drops.AddVariable(name, sourceElement, state, variable, $"{sourceElement.Name}: DefaultChildContainer = {name}");
                }
            }
            if (!isDefault)
            {
                foreach (VariableListSave variableList in state.VariableLists.Where(item => item.SourceObject == name))
                {
                    drops.AddList(name, sourceElement, state, variableList, $"{sourceElement.Name} ({state.Name}): {variableList.Name}");
                }
            }
        }

        // A derived element's overrides of the moved instance lose the instance they set, unless the replacement
        // exposes the variable they set.
        foreach (ElementSave derived in derivedElements)
        {
            foreach (StateSave state in derived.AllStates)
            {
                foreach (VariableSave variable in state.Variables.Where(item => item.SourceObject == name))
                {
                    if (exposedNames.GetNewName(variable.Name) is { } newName)
                    {
                        drops.AddRename(derived, state, variable, newName);
                    }
                    else
                    {
                        drops.AddVariable(name, derived, state, variable, $"{derived.Name} ({state.Name}): {variable.Name} = {variable.Value}");
                    }
                }
                foreach (VariableListSave variableList in state.VariableLists.Where(item => item.SourceObject == name))
                {
                    drops.AddList(name, derived, state, variableList, $"{derived.Name} ({state.Name}): {variableList.Name}");
                }
            }
        }
    }

    private static void FindSubAnimationsOf(string name, ElementSave sourceElement, ElementAnimationsSave? animations,
        MovedInstanceReferenceDrops drops)
    {
        if (animations != null)
        {
            foreach (AnimationSave animation in animations.Animations)
            {
                foreach (AnimationReferenceSave subAnimation in animation.Animations.Where(item => item.SourceObject == name))
                {
                    drops.Report(name, $"{sourceElement.Name}: animation {animation.Name} plays {subAnimation.Name}");
                    drops.InstancesWithSubAnimations.Add(name);
                }
            }
        }
    }

    /// <summary>
    /// The default-state lines owned by an instance inside the subtree whose right side reads from
    /// outside it. The move drops the whole list and carries each line's stored value.
    /// </summary>
    private IEnumerable<MovedInstanceReference> GetLinesReadingOutside(ElementSave sourceElement, StateSave defaultState,
        HashSet<string> insideNames)
    {
        ReferenceNameScope scope = new ReferenceNameScope();
        foreach (VariableListSave list in defaultState.VariableLists)
        {
            if (list.GetRootName() != "VariableReferences" || list.SourceObject is not { } owner || !insideNames.Contains(owner))
            {
                continue;
            }
            foreach (object item in list.ValueAsIList)
            {
                if (item is not string line || _lineParser.Parse(sourceElement, defaultState, list, line, scope) is not { } parsed)
                {
                    continue;
                }
                string rightSide = line.Substring(line.IndexOf('=') + 1).Trim();
                string read = DesignTokenReferences.RemoveStatePrefix(rightSide, out _);
                // A row reading only tokens moves with its instance (ComponentExtractionLogic), so nothing is lost.
                bool readsOnlyInside = parsed.Right.Count > 0 && parsed.Right.All(path => path.ElementName == null
                    && path.Names.FirstOrDefault() is { IsInstance: true } first && first.Owner == sourceElement && insideNames.Contains(first.Text));
                if (!DesignTokenReferences.ReadsOnlyTokens(read) && !readsOnlyInside)
                {
                    yield return new MovedInstanceReference(owner,
                        $"{sourceElement.Name} ({defaultState.Name}): {list.Name} line \"{line}\"", GetKeptValue(defaultState, list, line));
                }
            }
        }
    }

    /// <summary>
    /// The exposed variables of the moved subtree and their names on the replacement, from
    /// <see cref="ComponentExtractionLogic.GetExposedVariableNamesOnReplacement"/>, applied to what names them.
    /// </summary>
    private class ExposedNameMap
    {
        private readonly IReadOnlyDictionary<string, string> _newNames;
        private readonly List<(Regex Pattern, string NewName)> _repoints;
        private readonly List<Regex> _movedReads;

        public ExposedNameMap(ElementSave sourceElement, IReadOnlyDictionary<string, string> newNames,
            IEnumerable<string> movedNames)
        {
            _newNames = newNames;
            // Another element names the source's instances through the element, as in Components/Card.Title.Text.
            string qualifier = Regex.Escape(ElementReference.GetQualifiedName(sourceElement, sourceElement.Name));
            string prefix = $@"(?<![\w./])({qualifier}\.)?";
            _repoints = newNames
                .Where(pair => pair.Key != pair.Value)
                .Select(pair => (new Regex(prefix + Regex.Escape(pair.Key) + @"(?!\w)"), pair.Value))
                .ToList();
            _movedReads = movedNames.Select(moved => new Regex(prefix + Regex.Escape(moved) + @"\.")).ToList();
        }

        public bool Contains(string variableName) => _newNames.ContainsKey(variableName);

        public string? GetNewName(string variableName) => _newNames.TryGetValue(variableName, out string? newName) ? newName : null;

        /// <summary>
        /// <paramref name="line"/> with each exposed moved variable it names pointed at the replacement, or null when
        /// it names none, or still names a moved instance afterwards and so cannot apply.
        /// </summary>
        public string? Repoint(string line)
        {
            string repointed = line;
            foreach ((Regex pattern, string newName) in _repoints)
            {
                repointed = pattern.Replace(repointed, match => match.Groups[1].Value + newName);
            }
            return repointed == line || _movedReads.Any(pattern => pattern.IsMatch(repointed)) ? null : repointed;
        }
    }

    internal static string? GetKeptValue(StateSave state, VariableListSave list, string line)
    {
        int equalIndex = line.IndexOf('=');
        if (equalIndex < 0)
        {
            return null;
        }
        string leftSide = line.Substring(0, equalIndex).Trim();
        string qualified = string.IsNullOrEmpty(list.SourceObject) ? leftSide : $"{list.SourceObject}.{leftSide}";
        VariableSave? stored = state.Variables.FirstOrDefault(item => item.Name == qualified);
        return stored == null ? null : $"{qualified} = {stored.Value}";
    }
}
