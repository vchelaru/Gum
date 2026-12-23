using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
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
    /// <summary>
    /// The place of each instance: its <c>Parent</c> value (empty at the root or when it names nothing) and its position
    /// among that parent's children. A tab on <c>Tabs</c> and one on <c>Tabs.InnerPanelInstance</c> have different
    /// parents, and the children the parent's own component gives it come first.
    /// </summary>
    /// <param name="instances">The element's instances, in order.</param>
    /// <param name="statesBaseFirst">The states that are applied, most base first.</param>
    internal static Dictionary<string, (string Parent, int Index)> Get(IReadOnlyList<InstanceSave> instances, IEnumerable<StateSave> statesBaseFirst) =>
        Get(instances, statesBaseFirst, new HashSet<ElementSave>());

    /// <summary>The default states of the elements <paramref name="element"/> inherits from, most base first, then its own.</summary>
    internal static List<StateSave> GetDefaultStatesBaseFirst(ElementSave element)
    {
        List<ElementSave> chain = new List<ElementSave>(ObjectFinder.Self.GetBaseElements(element));
        chain.Remove(element);
        chain.Reverse();
        chain.Add(element);
        return chain.Where(item => item.DefaultState != null).Select(item => item.DefaultState!).ToList();
    }

    // building holds the elements being computed further out, so a component that contains itself ends.
    private static Dictionary<string, (string Parent, int Index)> Get(IReadOnlyList<InstanceSave> instances,
        IEnumerable<StateSave> statesBaseFirst, HashSet<ElementSave> building)
    {
        Dictionary<string, int> order = new Dictionary<string, int>();
        foreach (InstanceSave instance in instances)
        {
            if (!order.ContainsKey(instance.Name))
            {
                order.Add(instance.Name, order.Count);
            }
        }

        Dictionary<string, string> parents = order.Keys.ToDictionary(name => name, _ => "");
        Dictionary<string, List<string>> children = new Dictionary<string, List<string>> { [""] = order.Keys.ToList() };
        Dictionary<string, int> ownChildCounts = new Dictionary<string, int> { [""] = 0 };
        foreach (StateSave state in statesBaseFirst)
        {
            // An empty value moves nothing: the build leaves the instance on the parent a base gave it.
            IEnumerable<VariableSave> moves = state.Variables
                .Where(variable => variable.SetsValue && variable.GetRootName() == "Parent" && variable.Value is string value && value != ""
                    && variable.SourceObject != null && order.ContainsKey(variable.SourceObject))
                .OrderBy(variable => order[variable.SourceObject!]);
            foreach (VariableSave move in moves)
            {
                string name = move.SourceObject!;
                string parent = (string)move.Value!;
                if (parents[name] == parent || GetFirstSegment(parent) == name)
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
                children[parents[name]].Remove(name);
                children[parent].Add(name);
                parents[name] = parent;
            }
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
            string rest = isWholePath ? "" : path.Substring(first.Length + 1);
            int inside = isWholePath ? 0 : CountOwnChildren(element.Instances, rest, building);
            return inside < 0
                ? -1
                : inside + Get(element.Instances, GetDefaultStatesBaseFirst(element), building).Values.Count(place => place.Parent == rest);
        }
        finally
        {
            building.Remove(element);
        }
    }
}
