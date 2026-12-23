using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GumRuntime;

/// <summary>
/// Where each instance of an element sits when the element is built, computed from saved data with nothing displayed.
/// It repeats what the build does: every instance starts at the root in list order, then each default state, most base
/// first, moves the instances it sets a <c>Parent</c> for to the end of that parent.
/// </summary>
internal static class InstancePlaces
{
    private const int MaxDepth = 64;

    /// <summary>
    /// The place of each instance: its <c>Parent</c> value (empty at the root or when it names nothing) and its position
    /// among that parent's children. A tab on <c>Tabs</c> and one on <c>Tabs.InnerPanelInstance</c> have different
    /// parents, and the children the parent's own component gives it come first.
    /// </summary>
    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="GetChainBaseFirst"/>).</param>
    /// <param name="stateOnTop">A state applied after the default states, or null.</param>
    internal static Dictionary<string, (string Parent, int Index)> Get(List<ElementSave> chainBaseFirst, StateSave? stateOnTop = null) =>
        Get(chainBaseFirst, stateOnTop, new HashSet<ElementSave>());

    /// <summary>The place of each instance after <paramref name="moves"/>, instead of the default states' Parents.</summary>
    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="GetChainBaseFirst"/>).</param>
    /// <param name="moves">Each Parent set on an instance, in the order they are set.</param>
    internal static Dictionary<string, (string Parent, int Index)> GetAfter(
        List<ElementSave> chainBaseFirst, IEnumerable<(string Instance, string Parent)> moves)
    {
        IReadOnlyList<InstanceSave> instances = GetInstances(chainBaseFirst);
        return Move(instances, GetListOrder(instances), moves, new HashSet<ElementSave>());
    }

    /// <summary>
    /// Whether an element of the chain gives an instance it inherits another parent. The instance is then drawn after the
    /// ones already there, whatever the element's list says.
    /// </summary>
    internal static bool MovesAnInheritedInstance(List<ElementSave> chainBaseFirst)
    {
        for (int i = 1; i < chainBaseFirst.Count; i++)
        {
            List<string> candidates = chainBaseFirst[i].DefaultState?.Variables
                .Where(variable => variable.SetsValue && variable.Value is string && variable.SourceObject != null
                    && variable.GetRootName() == "Parent"
                    && chainBaseFirst.Take(i).Any(item => item.Instances.Any(instance => instance.Name == variable.SourceObject)))
                .Select(variable => variable.SourceObject!)
                .ToList() ?? new List<string>();
            if (candidates.Count == 0)
            {
                continue;
            }
            Dictionary<string, (string Parent, int Index)> inherited = Get(chainBaseFirst.GetRange(0, i));
            Dictionary<string, (string Parent, int Index)> own = Get(chainBaseFirst.GetRange(0, i + 1));
            if (candidates.Any(name => inherited[name].Parent != own[name].Parent))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The index in the chain of the last element that moves the instance to another parent, or -1 when none does and it
    /// stays at the root. Among one parent's children, a lower level is drawn first.
    /// </summary>
    internal static int GetLevelThatPlaces(List<ElementSave> chainBaseFirst, string instanceName)
    {
        int level = -1;
        string current = "";
        for (int i = 0; i < chainBaseFirst.Count; i++)
        {
            if (Get(chainBaseFirst.GetRange(0, i + 1)).TryGetValue(instanceName, out (string Parent, int Index) place)
                && place.Parent != current)
            {
                level = i;
                current = place.Parent;
            }
        }
        return level;
    }

    /// <summary>
    /// The child index at each step from an element down to <paramref name="path"/> inside it (<c>Host.Other</c>), so
    /// comparing two of these compares when they are drawn. Null when nothing is at the path.
    /// </summary>
    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="GetChainBaseFirst"/>).</param>
    /// <param name="places">The element's places (<see cref="Get(List{ElementSave}, StateSave?)"/>).</param>
    /// <param name="path">A <c>Parent</c> value; empty is the element itself.</param>
    /// <param name="depth">How many steps were taken further out, so Parents that form a loop end.</param>
    internal static List<int>? GetIndexPath(List<ElementSave> chainBaseFirst,
        Dictionary<string, (string Parent, int Index)> places, string path, int depth = 0)
    {
        if (path.Length == 0)
        {
            return new List<int>();
        }
        string first = GetFirstSegment(path);
        if (depth > MaxDepth || !places.TryGetValue(first, out (string Parent, int Index) place)
            || GetIndexPath(chainBaseFirst, places, place.Parent, depth + 1) is not { } indexes)
        {
            return null;
        }
        indexes.Add(place.Index);
        if (first.Length == path.Length)
        {
            return indexes;
        }

        InstanceSave? instance = GetInstances(chainBaseFirst).FirstOrDefault(item => item.Name == first);
        if (instance == null || ObjectFinder.Self.GetElementSave(instance) is not { } element)
        {
            return null;
        }
        List<ElementSave> chain = GetChainBaseFirst(element);
        if (GetIndexPath(chain, Get(chain), path.Substring(first.Length + 1), depth + 1) is not { } inside)
        {
            return null;
        }
        indexes.AddRange(inside);
        return indexes;
    }

    /// <summary>The elements <paramref name="element"/> inherits from, most base first, then itself.</summary>
    /// <param name="element">The element the chain ends with.</param>
    /// <param name="shownAs">Gives the version of an element to read in its place, such as the one before an edit.</param>
    internal static List<ElementSave> GetChainBaseFirst(ElementSave element, Func<ElementSave, ElementSave?>? shownAs = null)
    {
        List<ElementSave> chain = new List<ElementSave>();
        HashSet<ElementSave> visited = new HashSet<ElementSave>();
        ElementSave? current = element;
        while (current != null && visited.Add(current))
        {
            ElementSave shown = shownAs?.Invoke(current) ?? current;
            chain.Add(shown);
            current = string.IsNullOrEmpty(shown.BaseType) ? null : ObjectFinder.Self.GetElementSave(shown.BaseType);
        }
        chain.Reverse();
        return chain;
    }

    // An element lists the instances it inherits. One that is out of step with its base gets the missing ones first,
    // as if it had been brought up to date.
    private static IReadOnlyList<InstanceSave> GetInstances(List<ElementSave> chainBaseFirst)
    {
        List<InstanceSave> own = chainBaseFirst[chainBaseFirst.Count - 1].Instances;
        if (chainBaseFirst.All(item => item.Instances.Count == 0 || item.Instances == own))
        {
            return own;
        }
        HashSet<string> names = new HashSet<string>(own.Select(instance => instance.Name));
        List<InstanceSave> missing = chainBaseFirst.SelectMany(item => item.Instances).Where(instance => names.Add(instance.Name)).ToList();
        return missing.Count == 0 ? own : missing.Concat(own).ToList();
    }

    // building holds the elements being computed further out, so a component that contains itself ends.
    private static Dictionary<string, (string Parent, int Index)> Get(List<ElementSave> chainBaseFirst,
        StateSave? stateOnTop, HashSet<ElementSave> building)
    {
        IReadOnlyList<InstanceSave> instances = GetInstances(chainBaseFirst);
        List<StateSave> statesBaseFirst = chainBaseFirst.Where(item => item.DefaultState != null).Select(item => item.DefaultState!).ToList();
        if (stateOnTop != null && !statesBaseFirst.Contains(stateOnTop))
        {
            statesBaseFirst.Add(stateOnTop);
        }

        Dictionary<string, int> order = GetListOrder(instances);

        // An empty value moves the instance to the root; null moves nothing.
        IEnumerable<(string, string)> moves = statesBaseFirst.SelectMany(state => state.Variables
            .Where(variable => variable.SetsValue && variable.GetRootName() == "Parent" && variable.Value is string
                && variable.SourceObject != null && order.ContainsKey(variable.SourceObject))
            .OrderBy(variable => order[variable.SourceObject!])
            .Select(variable => (variable.SourceObject!, (string)variable.Value!)));
        return Move(instances, order, moves, building);
    }

    private static Dictionary<string, int> GetListOrder(IReadOnlyList<InstanceSave> instances)
    {
        Dictionary<string, int> order = new Dictionary<string, int>();
        foreach (InstanceSave instance in instances)
        {
            if (!order.ContainsKey(instance.Name))
            {
                order.Add(instance.Name, order.Count);
            }
        }
        return order;
    }

    private static Dictionary<string, (string Parent, int Index)> Move(IReadOnlyList<InstanceSave> instances,
        Dictionary<string, int> order, IEnumerable<(string Instance, string Parent)> moves, HashSet<ElementSave> building)
    {
        Dictionary<string, string> parents = order.Keys.ToDictionary(name => name, _ => "");
        Dictionary<string, List<string>> children = new Dictionary<string, List<string>> { [""] = order.Keys.ToList() };
        Dictionary<string, int> ownChildCounts = new Dictionary<string, int> { [""] = 0 };
        foreach ((string name, string parent) in moves)
        {
            if (!parents.TryGetValue(name, out string? oldParent) || oldParent == parent || GetFirstSegment(parent) == name)
            {
                continue;
            }
            if (!children.ContainsKey(parent))
            {
                int ownCount = CountOwnChildren(instances, parent, building);
                if (ownCount < 0)
                {
                    continue;
                }
                ownChildCounts[parent] = ownCount;
                children[parent] = new List<string>();
            }
            children[oldParent].Remove(name);
            children[parent].Add(name);
            parents[name] = parent;
        }

        Dictionary<string, (string Parent, int Index)> places = new Dictionary<string, (string Parent, int Index)>();
        foreach (KeyValuePair<string, List<string>> group in children)
        {
            for (int i = 0; i < group.Value.Count; i++)
            {
                places[group.Value[i]] = (group.Key, ownChildCounts[group.Key] + i);
            }
        }
        return places;
    }

    /// <summary>The instance a <c>Parent</c> value starts with (<c>Tabs</c> in <c>Tabs.InnerPanelInstance</c>).</summary>
    internal static string GetFirstSegment(string parent)
    {
        int dot = parent.IndexOf('.');
        return dot < 0 ? parent : parent.Substring(0, dot);
    }

    // How many children the instance at path has before anything is parented to it here: the ones its component gives it.
    // -1 when path names no instance.
    private static int CountOwnChildren(IReadOnlyList<InstanceSave> instances, string path, HashSet<ElementSave> building)
    {
        string first = GetFirstSegment(path);
        InstanceSave? instance = instances.FirstOrDefault(item => item.Name == first);
        if (instance == null)
        {
            return -1;
        }

        bool isWholePath = first.Length == path.Length;
        ElementSave? element = ObjectFinder.Self.GetElementSave(instance);
        if (element == null || !building.Add(element))
        {
            return isWholePath ? 0 : -1;
        }
        try
        {
            List<ElementSave> chain = GetChainBaseFirst(element);
            string rest = isWholePath ? "" : path.Substring(first.Length + 1);
            int inside = isWholePath ? 0 : CountOwnChildren(GetInstances(chain), rest, building);
            return inside < 0
                ? -1
                : inside + Get(chain, stateOnTop: null, building).Values.Count(place => place.Parent == rest);
        }
        finally
        {
            building.Remove(element);
        }
    }
}
