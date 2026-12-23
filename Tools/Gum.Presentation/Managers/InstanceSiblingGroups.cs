using System.Collections.Generic;
using Gum.DataTypes;
using System.Linq;
using Gum.DataTypes.Variables;
using GumRuntime;

namespace Gum.Managers;

/// <summary>
/// The sibling lists of every instance in one element: the instances that share the instance's parent, in the order
/// they are drawn. That is the element's order, as in <see cref="InstanceExtensionMethods.GetSiblingsIncludingThis"/>,
/// except where the element gives an inherited instance another Parent, which moves it after the ones already there.
/// Each instance's Parent is read once, where calling that method per sibling group reads them all again.
/// </summary>
public class InstanceSiblingGroups
{
    private readonly Dictionary<InstanceSave, List<InstanceSave>> _groupOf = new Dictionary<InstanceSave, List<InstanceSave>>();

    /// <summary>Groups the instances of <paramref name="element"/> by their parent in its default state.</summary>
    public InstanceSiblingGroups(ElementSave element)
    {
        RecursiveVariableFinder finder = new RecursiveVariableFinder(element.DefaultState!);
        // A null key stands for "no parent", which a dictionary cannot hold.
        Dictionary<string, List<InstanceSave>> groupsByParent = new Dictionary<string, List<InstanceSave>>();
        List<InstanceSave> unparented = new List<InstanceSave>();

        foreach (InstanceSave instance in element.Instances)
        {
            string? parent = finder.GetValue($"{instance.Name}.Parent") as string;
            if (parent?.Contains(".") == true)
            {
                parent = parent.Substring(0, parent.IndexOf('.'));
            }
            // A parent that isn't an instance of this element counts as no parent.
            if (element.GetInstance(parent) == null)
            {
                parent = null;
            }

            List<InstanceSave> group;
            if (parent == null)
            {
                group = unparented;
            }
            else if (!groupsByParent.TryGetValue(parent, out group!))
            {
                group = new List<InstanceSave>();
                groupsByParent[parent] = group;
            }
            group.Add(instance);
            _groupOf[instance] = group;
        }

        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(element);
        // Parents set by one element keep its order; only a second one moves instances again.
        if (chain.Count(SetsAParent) > 1)
        {
            Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chain);
            foreach (List<InstanceSave> group in groupsByParent.Values.Append(unparented))
            {
                SortAsDrawn(group, places);
            }
        }
    }

    private static bool SetsAParent(ElementSave element) =>
        element.DefaultState?.Variables.Any(variable => variable.SetsValue && variable.Value is string && variable.GetRootName() == "Parent") == true;

    // Children of Tabs and of Tabs.InnerPanelInstance share a group but not a drawn order, so each keeps its own slots.
    private static void SortAsDrawn(List<InstanceSave> group, Dictionary<string, (string Parent, int Index)> places)
    {
        foreach (List<InstanceSave> together in group.GroupBy(instance => places[instance.Name].Parent).Select(item => item.ToList()).ToList())
        {
            List<int> slots = together.Select(instance => group.IndexOf(instance)).ToList();
            List<InstanceSave> drawn = together.OrderBy(instance => places[instance.Name].Index).ToList();
            for (int i = 0; i < slots.Count; i++)
            {
                group[slots[i]] = drawn[i];
            }
        }
    }

    /// <summary>
    /// The instances sharing <paramref name="instance"/>'s parent, itself included, or null for an
    /// instance not in the element.
    /// </summary>
    public List<InstanceSave>? SiblingsIncludingThis(InstanceSave instance) =>
        _groupOf.TryGetValue(instance, out List<InstanceSave>? group) ? group : null;
}
