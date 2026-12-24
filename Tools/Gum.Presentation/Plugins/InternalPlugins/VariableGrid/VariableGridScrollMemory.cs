using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Where the Variables grid was scrolled to: the topmost visible row, by member name, and how far the
/// viewport's top sits below that row's top. A name survives categories expanding or collapsing and
/// rows differing between selections, where a pixel offset would not.
/// </summary>
public sealed record VariableGridScrollPosition(string MemberName, double OffsetWithinRow);

/// <summary>
/// Remembers where the user last scrolled the Variables grid for each kind of selection (any instance,
/// an element's state, a state category, a behavior), so moving between two instances, even of
/// different types, keeps showing the same variable.
/// </summary>
public interface IVariableGridScrollMemory
{
    /// <summary>The key of the selection the grid shows; null when it shows nothing worth remembering.</summary>
    string? CurrentKey { get; }

    /// <summary>The key for a selection's kind; null for a multi-selection or nothing selected.</summary>
    string? KeyFor(ElementSave? element, StateSave? state, StateSaveCategory? category,
        IReadOnlyList<InstanceSave> instances, BehaviorSave? behavior);

    /// <summary>
    /// Stores <paramref name="position"/> for <see cref="CurrentKey"/>, called when the user scrolls; null
    /// (scrolled back to the top) forgets it. An instance's row names lose the
    /// <paramref name="instance"/> prefix so they match any other instance.
    /// </summary>
    void Remember(VariableGridScrollPosition? position, InstanceSave? instance);

    /// <summary>
    /// Makes <paramref name="key"/> current and returns its stored position, with row names qualified by
    /// <paramref name="instance"/>; null when none is stored.
    /// </summary>
    VariableGridScrollPosition? SwitchTo(string? key, InstanceSave? instance);

    /// <summary>Forgets every stored position.</summary>
    void Clear();
}

/// <inheritdoc/>
public sealed class VariableGridScrollMemory : IVariableGridScrollMemory
{
    private const string InstanceKey = "Instance";
    private const string StateKey = "State";
    private const string CategoryKey = "Category";
    private const string BehaviorKey = "Behavior";

    private readonly Dictionary<string, VariableGridScrollPosition> _positions;

    public VariableGridScrollMemory()
    {
        _positions = new Dictionary<string, VariableGridScrollPosition>();
    }

    /// <inheritdoc/>
    public string? CurrentKey { get; private set; }

    /// <inheritdoc/>
    public string? KeyFor(ElementSave? element, StateSave? state, StateSaveCategory? category,
        IReadOnlyList<InstanceSave> instances, BehaviorSave? behavior)
    {
        if (instances.Count > 1)
        {
            return null;
        }
        // A category with no state shows the variables its states set, even with an instance selected.
        if (element != null && state == null && category != null)
        {
            return CategoryKey;
        }
        if (instances.Count == 1)
        {
            return InstanceKey;
        }
        if (behavior != null)
        {
            return BehaviorKey;
        }
        return element != null ? StateKey : null;
    }

    /// <inheritdoc/>
    public void Remember(VariableGridScrollPosition? position, InstanceSave? instance)
    {
        if (CurrentKey == null)
        {
            return;
        }
        if (position == null)
        {
            _positions.Remove(CurrentKey);
            return;
        }

        string prefix = instance != null ? instance.Name + "." : "";
        string name = prefix.Length > 0 && position.MemberName.StartsWith(prefix, StringComparison.Ordinal)
            ? position.MemberName.Substring(prefix.Length)
            : position.MemberName;
        _positions[CurrentKey] = position with { MemberName = name };
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _positions.Clear();
        CurrentKey = null;
    }

    /// <inheritdoc/>
    public VariableGridScrollPosition? SwitchTo(string? key, InstanceSave? instance)
    {
        CurrentKey = key;
        if (key == null || !_positions.TryGetValue(key, out VariableGridScrollPosition? position))
        {
            return null;
        }
        return instance != null ? position with { MemberName = instance.Name + "." + position.MemberName } : position;
    }
}
