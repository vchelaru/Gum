using System.Collections.Generic;
using System.Linq;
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
/// Remembers the Variables grid's scroll position for recently shown selections, so returning to one
/// shows the grid where the user left it.
/// </summary>
public interface IVariableGridScrollMemory
{
    /// <summary>The key of the selection the grid shows; null when it shows nothing worth remembering.</summary>
    string? CurrentKey { get; }

    /// <summary>
    /// The key for a selection: element and instance, element and state, a state category (with its
    /// element and instance), or a behavior (and its instance). Null for a multi-selection or nothing selected.
    /// </summary>
    string? KeyFor(ElementSave? element, StateSave? state, StateSaveCategory? category,
        IReadOnlyList<InstanceSave> instances, BehaviorSave? behavior);

    /// <summary>
    /// Stores <paramref name="position"/> for <see cref="CurrentKey"/>; null (the grid is at the top)
    /// forgets it.
    /// </summary>
    void Remember(VariableGridScrollPosition? position);

    /// <summary>Makes <paramref name="key"/> current and returns its stored position, or null for the top.</summary>
    VariableGridScrollPosition? SwitchTo(string? key);
}

/// <inheritdoc/>
public sealed class VariableGridScrollMemory : IVariableGridScrollMemory
{
    /// <summary>How many selections are remembered; the least recently used is dropped past it.</summary>
    public const int Capacity = 20;

    // Most recently used last.
    private readonly List<KeyValuePair<string, VariableGridScrollPosition>> _entries;

    public VariableGridScrollMemory()
    {
        _entries = new List<KeyValuePair<string, VariableGridScrollPosition>>();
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
        InstanceSave? instance = instances.FirstOrDefault();

        if (behavior != null)
        {
            return "Behaviors/" + behavior.Name + (instance != null ? "#" + instance.Name : "");
        }
        if (element == null)
        {
            return null;
        }

        string elementKey = element switch
        {
            ScreenSave => "Screens/",
            ComponentSave => "Components/",
            _ => "Standards/",
        } + element.Name;

        string selectionKey = instance != null ? elementKey + "#" + instance.Name : elementKey;

        // A category with no state shows the variables its states set, even with an instance selected.
        if (state == null && category != null)
        {
            return selectionKey + "@category:" + category.Name;
        }
        // An instance shows the same rows in every state, so its state is not part of its key.
        if (instance == null && state != null)
        {
            return selectionKey + "@state:" + (category != null ? category.Name + "/" : "") + state.Name;
        }
        return selectionKey;
    }

    /// <inheritdoc/>
    public void Remember(VariableGridScrollPosition? position)
    {
        if (CurrentKey == null)
        {
            return;
        }

        RemoveEntry(CurrentKey);
        if (position == null)
        {
            return;
        }

        _entries.Add(new KeyValuePair<string, VariableGridScrollPosition>(CurrentKey, position));
        if (_entries.Count > Capacity)
        {
            _entries.RemoveAt(0);
        }
    }

    /// <inheritdoc/>
    public VariableGridScrollPosition? SwitchTo(string? key)
    {
        CurrentKey = key;
        if (key == null)
        {
            return null;
        }

        int index = _entries.FindIndex(entry => entry.Key == key);
        if (index < 0)
        {
            return null;
        }

        KeyValuePair<string, VariableGridScrollPosition> entry = _entries[index];
        _entries.RemoveAt(index);
        _entries.Add(entry);
        return entry.Value;
    }

    private void RemoveEntry(string key)
    {
        int index = _entries.FindIndex(entry => entry.Key == key);
        if (index >= 0)
        {
            _entries.RemoveAt(index);
        }
    }
}
