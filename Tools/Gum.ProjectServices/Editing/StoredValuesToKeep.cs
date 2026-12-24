using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Tells a value a behavior line wrote into a state from one the user stored there, for a pass that no edit of that value
/// asked for: a file reloaded from disk, an undo, an edit elsewhere in the element (#9746).
/// </summary>
public abstract class StoredValuesToKeep
{
    /// <summary>
    /// After a reload, or an edit of a component the element has instances of, a line replaces only a value it wrote itself: one it gave for <paramref name="element"/> in the project
    /// <paramref name="before"/> the reload. In a reloaded element, a value the file changed is replaced too, if a Forms
    /// value set in the element decides it.
    /// </summary>
    public static StoredValuesToKeep AfterReload(ProjectBeforeReload before, ElementSave element) => new Reload(before, element);

    /// <summary>
    /// After an undo, or an edit of something else, that changed <paramref name="changedNames"/>: an instance's value stays,
    /// except where a Forms value set for the instance decides it and the value or what its line reads is one of them.
    /// </summary>
    public static StoredValuesToKeep AfterChangeOf(IReadOnlyCollection<string> changedNames) => new Change(changedNames);

    /// <summary>Whether the pass has to leave <paramref name="stored"/>, the value of <paramref name="name"/>, as it is.</summary>
    internal abstract bool Keeps(string name, object stored, BehaviorLineUse line);

    /// <summary>
    /// Whether the pass has to write nothing over <paramref name="inherited"/>, which <paramref name="owner"/>, a base of the
    /// element, stores for <paramref name="name"/>. The element sets no Forms value the line reads.
    /// </summary>
    internal abstract bool KeepsInherited(string name, object inherited, ElementSave owner, BehaviorLineUse line);

    /// <summary>Whether <paramref name="stored"/> is a value a line, since removed, wrote.</summary>
    public abstract bool IsWrittenByLine(string name, object? stored);

    private sealed class Reload : StoredValuesToKeep
    {
        private readonly ProjectBeforeReload _before;
        private readonly ElementSave _element;

        public Reload(ProjectBeforeReload before, ElementSave element)
        {
            _before = before;
            _element = element;
        }

        internal override bool Keeps(string name, object stored, BehaviorLineUse line)
        {
            if (IsWrittenByLine(name, stored))
            {
                return false;
            }
            bool isChangedByTheFile = _before.GetReplacedState(_element) is { } replaced &&
                !ElementSaveExtensions.ValueEquality(replaced.Variables.FirstOrDefault(item => item.Name == name)?.Value, stored);
            return !isChangedByTheFile || line.IsResting || !line.ReadsSetValue;
        }

        internal override bool KeepsInherited(string name, object inherited, ElementSave owner, BehaviorLineUse line) =>
            !_before.IsOrWasWrittenByLine(owner, name, inherited);

        public override bool IsWrittenByLine(string name, object? stored) => _before.IsWrittenByLine(_element, name, stored);
    }

    private sealed class Change : StoredValuesToKeep
    {
        private readonly IReadOnlyCollection<string> _changedNames;

        public Change(IReadOnlyCollection<string> changedNames) => _changedNames = changedNames;

        internal override bool Keeps(string name, object stored, BehaviorLineUse line) =>
            line.IsOfInstance && !line.ReadsPlace &&
            (!line.ReadsSetValue || (!_changedNames.Contains(name) && !line.ReadNames.Any(_changedNames.Contains)));

        internal override bool KeepsInherited(string name, object inherited, ElementSave owner, BehaviorLineUse line) =>
            line.IsOfInstance && !line.ReadsPlace;

        public override bool IsWrittenByLine(string name, object? stored) => true;
    }
}

/// <summary>How a behavior line applies to an element or one of its instances.</summary>
/// <param name="IsOfInstance">Whether the line writes an instance's variable, not the element's own.</param>
/// <param name="IsResting">Whether the line gives its resting value.</param>
/// <param name="ReadsPlace">Whether the line reads where the instance is or its owner.</param>
/// <param name="ReadsSetValue">Whether the line reads a value the element sets.</param>
/// <param name="ReadNames">The names the line reads, qualified with the instance.</param>
internal sealed record BehaviorLineUse(bool IsOfInstance, bool IsResting, bool ReadsPlace, bool ReadsSetValue, IReadOnlyCollection<string> ReadNames);
