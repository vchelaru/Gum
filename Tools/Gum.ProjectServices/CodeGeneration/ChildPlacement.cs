using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Which parent each of an element's instances ends up in, and in what order, after a series of parent
/// assignments. Follows the runtime: assigning the parent an instance already has does nothing, and any other
/// assignment moves the instance to the end of the new parent's children.
/// </summary>
internal sealed class ChildPlacement
{
    /// <summary>The parent of an instance that sits directly in the element.</summary>
    public const string Root = "";

    private readonly List<Entry> _entries;

    public ChildPlacement()
    {
        _entries = new List<Entry>();
    }

    public void Assign(InstanceSave instance, string parent, VariableSave? parentVariable)
    {
        int index = _entries.FindIndex(item => item.Instance.Name == instance.Name);
        if (index != -1)
        {
            if (_entries[index].Parent == parent)
            {
                return;
            }
            _entries.RemoveAt(index);
        }
        _entries.Add(new Entry(instance, parent, parentVariable));
    }

    /// <summary>
    /// True when every parent has the same children in the same order in both. Instances that only
    /// <paramref name="other"/> has are ignored.
    /// </summary>
    public bool HasSameOrderAs(ChildPlacement other)
    {
        HashSet<string> names = new HashSet<string>(_entries.Select(item => item.Instance.Name));
        ILookup<string, string> otherChildren = other._entries
            .Where(item => names.Contains(item.Instance.Name))
            .ToLookup(item => item.Parent, item => item.Instance.Name);
        return _entries
            .GroupBy(item => item.Parent, item => item.Instance.Name)
            .All(children => children.SequenceEqual(otherChildren[children.Key]));
    }

    /// <summary>
    /// The one assignment per instance that produces this placement, following <paramref name="instances"/> as far as
    /// each parent's own order allows.
    /// </summary>
    public IEnumerable<Entry> GetAssignments(IReadOnlyList<InstanceSave> instances)
    {
        Dictionary<string, Queue<Entry>> remaining = _entries
            .GroupBy(item => item.Parent)
            .ToDictionary(children => children.Key, children => new Queue<Entry>(children));
        foreach (InstanceSave instance in instances)
        {
            Entry entry = _entries.First(item => item.Instance.Name == instance.Name);
            yield return remaining[entry.Parent].Dequeue();
        }
    }

    /// <summary>Where <paramref name="instance"/> ends up.</summary>
    public Entry GetEntry(InstanceSave instance) => _entries.First(item => item.Instance.Name == instance.Name);

    /// <summary>A placement with only the entries <paramref name="isIncluded"/> accepts, in the same order.</summary>
    public ChildPlacement Where(Func<Entry, bool> isIncluded)
    {
        ChildPlacement result = new ChildPlacement();
        result._entries.AddRange(_entries.Where(isIncluded));
        return result;
    }

    /// <summary>
    /// The moves within each parent that put its children in <paramref name="target"/>'s order. Children not in
    /// <paramref name="preferredToMove"/> move only when moving the preferred ones cannot give that order.
    /// </summary>
    public IEnumerable<Move> GetMovesTo(ChildPlacement target, IReadOnlySet<string> preferredToMove)
    {
        foreach (IGrouping<string, Entry> children in target._entries.GroupBy(item => item.Parent))
        {
            List<string> current = _entries.Where(item => item.Parent == children.Key).Select(item => item.Instance.Name).ToList();
            List<Entry> ordered = children.Where(item => current.Contains(item.Instance.Name)).ToList();
            HashSet<int> staying = GetStaying(
                ordered.Select(item => current.IndexOf(item.Instance.Name)).ToList(),
                ordered.Select(item => preferredToMove.Contains(item.Instance.Name) ? 1 : ordered.Count + 1).ToList());

            for (int i = 0; i < ordered.Count; i++)
            {
                if (staying.Contains(i))
                {
                    continue;
                }
                string name = ordered[i].Instance.Name;
                current.Remove(name);
                int index = i == 0 ? 0 : current.IndexOf(ordered[i - 1].Instance.Name) + 1;
                current.Insert(index, name);
                yield return new Move(ordered[i].Instance, children.Key, index, current.Count - 1 - index);
            }
        }
    }

    // The heaviest set of items whose positions already increase.
    private static HashSet<int> GetStaying(IReadOnlyList<int> positions, IReadOnlyList<int> weights)
    {
        int[] totals = new int[positions.Count];
        int[] previous = new int[positions.Count];
        int last = -1;
        for (int i = 0; i < positions.Count; i++)
        {
            previous[i] = -1;
            for (int j = 0; j < i; j++)
            {
                if (positions[j] < positions[i] && totals[j] > (previous[i] == -1 ? 0 : totals[previous[i]]))
                {
                    previous[i] = j;
                }
            }
            totals[i] = weights[i] + (previous[i] == -1 ? 0 : totals[previous[i]]);
            if (last == -1 || totals[i] > totals[last])
            {
                last = i;
            }
        }

        HashSet<int> staying = new HashSet<int>();
        for (int i = last; i != -1; i = previous[i])
        {
            staying.Add(i);
        }
        return staying;
    }

    /// <param name="Instance">The child to move.</param>
    /// <param name="Parent">The Parent path it is in, or <see cref="Root"/>.</param>
    /// <param name="Index">Its new position among the parent's instances.</param>
    /// <param name="FollowingCount">How many of the parent's instances come after it.</param>
    public sealed record Move(InstanceSave Instance, string Parent, int Index, int FollowingCount);

    /// <param name="Instance">The instance.</param>
    /// <param name="Parent">The Parent path, or <see cref="Root"/>.</param>
    /// <param name="ParentVariable">The variable that set the parent, or null for <see cref="Root"/>.</param>
    public sealed record Entry(InstanceSave Instance, string Parent, VariableSave? ParentVariable);
}
