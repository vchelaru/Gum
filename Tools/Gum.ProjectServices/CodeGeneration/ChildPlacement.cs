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

    /// <param name="Instance">The instance.</param>
    /// <param name="Parent">The Parent path, or <see cref="Root"/>.</param>
    /// <param name="ParentVariable">The variable that set the parent, or null for <see cref="Root"/>.</param>
    public sealed record Entry(InstanceSave Instance, string Parent, VariableSave? ParentVariable);
}
