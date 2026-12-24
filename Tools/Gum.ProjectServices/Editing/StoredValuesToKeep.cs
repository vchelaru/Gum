using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Tells a value a behavior line wrote into a state from one the user stored there, for a pass that no edit of that value
/// asked for: a file reloaded from disk, an undo, an edit elsewhere in the element (#9746).
/// </summary>
public abstract class StoredValuesToKeep
{
    /// <summary>
    /// After a reload, a line replaces only a value it wrote itself: the one it gave before the reload.
    /// </summary>
    /// <param name="writtenByLines">What the lines gave before the reload (<see cref="BehaviorToolOnlyReferencesApplier.GetValuesTheLinesStore"/>).</param>
    /// <param name="replacedState">The default state the reload replaced, when the element itself was reloaded. A value the
    /// file changed is replaced too, if a Forms value set in the element decides it.</param>
    public static StoredValuesToKeep AfterReload(IReadOnlyList<(string Name, object Value)> writtenByLines, StateSave? replacedState) =>
        new Reload(writtenByLines, replacedState);

    /// <summary>
    /// After an undo, or an edit of something else, that changed <paramref name="changedNames"/>: an instance's value stays,
    /// except where a Forms value set for the instance decides it and the value or what its line reads is one of them.
    /// </summary>
    public static StoredValuesToKeep AfterChangeOf(IReadOnlyCollection<string> changedNames) => new Change(changedNames);

    /// <summary>Whether the pass has to leave <paramref name="stored"/>, the value of <paramref name="name"/>, as it is.</summary>
    internal abstract bool Keeps(string name, object stored, BehaviorLineUse line);

    /// <summary>Whether <paramref name="stored"/> is a value a line, since removed, wrote.</summary>
    public abstract bool IsWrittenByLine(string name, object? stored);

    private sealed class Reload : StoredValuesToKeep
    {
        private readonly IReadOnlyList<(string Name, object Value)> _writtenByLines;
        private readonly StateSave? _replacedState;

        public Reload(IReadOnlyList<(string Name, object Value)> writtenByLines, StateSave? replacedState)
        {
            _writtenByLines = writtenByLines;
            _replacedState = replacedState;
        }

        internal override bool Keeps(string name, object stored, BehaviorLineUse line)
        {
            if (IsWrittenByLine(name, stored))
            {
                return false;
            }
            bool isChangedByTheFile = _replacedState != null &&
                !ElementSaveExtensions.ValueEquality(_replacedState.Variables.FirstOrDefault(item => item.Name == name)?.Value, stored);
            return !isChangedByTheFile || line.IsResting || !line.ReadsSetValue;
        }

        public override bool IsWrittenByLine(string name, object? stored) =>
            _writtenByLines.Any(item => item.Name == name && ElementSaveExtensions.ValueEquality(item.Value, stored));
    }

    private sealed class Change : StoredValuesToKeep
    {
        private readonly IReadOnlyCollection<string> _changedNames;

        public Change(IReadOnlyCollection<string> changedNames) => _changedNames = changedNames;

        internal override bool Keeps(string name, object stored, BehaviorLineUse line) =>
            line.IsOfInstance && !line.ReadsPlace &&
            (!line.ReadsSetValue || (!_changedNames.Contains(name) && !line.ReadNames.Any(_changedNames.Contains)));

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
