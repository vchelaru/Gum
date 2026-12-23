using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using GumRuntime;

namespace Gum.Managers;

/// <summary>
/// The sibling lists of every instance in one element: the one source of the order the tree shows and the reorder
/// commands move through. In an element that inherits instances it is the order the canvas draws them in
/// (<see cref="InstancePlaces"/>), which the list does not always give: each level's children of a parent are drawn after
/// the ones its bases put there. An element that inherits none has its list order. Each instance's Parent is read once for
/// the whole element.
/// </summary>
internal sealed class InstanceSiblingGroups
{
    private readonly ElementSave _element;
    private readonly RecursiveVariableFinder _finder;
    private readonly Dictionary<string, List<InstanceSave>> _groupsByParent;
    // Kept apart because a dictionary cannot hold a null key.
    private readonly List<InstanceSave> _unparented;
    private readonly Dictionary<InstanceSave, List<InstanceSave>> _groupOf;

    /// <summary>Groups the instances of <paramref name="element"/> by their parent in its default state.</summary>
    public InstanceSiblingGroups(ElementSave element)
    {
        _element = element;
        _finder = new RecursiveVariableFinder(element.DefaultState!);
        _groupsByParent = new Dictionary<string, List<InstanceSave>>();
        _unparented = new List<InstanceSave>();
        _groupOf = new Dictionary<InstanceSave, List<InstanceSave>>();

        foreach (InstanceSave instance in element.Instances)
        {
            string? parent = GetParentInstanceName(instance.Name);
            List<InstanceSave> group;
            if (parent == null)
            {
                group = _unparented;
            }
            else if (!_groupsByParent.TryGetValue(parent, out group!))
            {
                group = new List<InstanceSave>();
                _groupsByParent[parent] = group;
            }
            group.Add(instance);
            _groupOf[instance] = group;
        }

        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(element);
        IsDrawnOrder = chain.Take(chain.Count - 1).Any(item => item.Instances.Count > 0);
        if (IsDrawnOrder)
        {
            SortAsDrawn(chain);
        }
    }

    /// <summary>
    /// Whether the lists are in drawn order rather than list order, so moving an instance in the element's list does not
    /// always move it here.
    /// </summary>
    public bool IsDrawnOrder { get; }

    /// <summary>
    /// Every instance of the element: its list, with the places each sibling list has in it filled in that list's order.
    /// </summary>
    public IEnumerable<InstanceSave> InOrder
    {
        get
        {
            Dictionary<List<InstanceSave>, int> next = new Dictionary<List<InstanceSave>, int>();
            foreach (InstanceSave instance in _element.Instances)
            {
                List<InstanceSave> group = _groupOf[instance];
                next.TryGetValue(group, out int index);
                next[group] = index + 1;
                yield return group[index];
            }
        }
    }

    /// <summary>
    /// The instances sharing <paramref name="instance"/>'s parent, itself included, or null for an
    /// instance not in the element.
    /// </summary>
    public List<InstanceSave>? SiblingsIncludingThis(InstanceSave instance) =>
        _groupOf.TryGetValue(instance, out List<InstanceSave>? group) ? group : null;

    /// <summary>The instances sharing the parent the element gives an instance called <paramref name="instanceName"/>.</summary>
    public IReadOnlyList<InstanceSave> GetGroupOf(string instanceName)
    {
        if (GetParentInstanceName(instanceName) is not { } parent)
        {
            return _unparented;
        }
        return _groupsByParent.TryGetValue(parent, out List<InstanceSave>? group) ? group : new List<InstanceSave>();
    }

    // Null at the root. A parent that isn't an instance of this element counts as no parent.
    private string? GetParentInstanceName(string instanceName)
    {
        string? parent = _finder.GetValue($"{instanceName}.Parent") as string;
        if (parent != null)
        {
            parent = InstancePlaces.GetFirstSegment(parent);
        }
        return _element.GetInstance(parent) == null ? null : parent;
    }

    private void SortAsDrawn(List<ElementSave> chain)
    {
        Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chain);
        foreach (List<InstanceSave> group in _groupsByParent.Values.Append(_unparented))
        {
            // Siblings can be in different parts of their parent (Host and Host.Other), so the whole path decides.
            List<(InstanceSave Instance, List<int>? Path)> drawn = group
                .Select(instance => (instance, InstancePlaces.GetIndexPath(chain, places, instance.Name)))
                .ToList();
            List<InstanceSave> sorted = drawn.OrderBy(item => item.Path, _drawOrder).Select(item => item.Instance).ToList();
            group.Clear();
            group.AddRange(sorted);
        }
    }

    private static readonly Comparer<List<int>?> _drawOrder = Comparer<List<int>?>.Create(CompareDrawOrder);

    private static int CompareDrawOrder(List<int>? first, List<int>? second)
    {
        // An instance inside a loop of Parents is not drawn. It goes last.
        if (first == null || second == null)
        {
            return (first == null).CompareTo(second == null);
        }
        for (int i = 0; i < first.Count && i < second.Count; i++)
        {
            if (first[i] != second[i])
            {
                return first[i].CompareTo(second[i]);
            }
        }
        return first.Count.CompareTo(second.Count);
    }
}
