using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Moves an instance among its siblings: the change behind the tool's reorder commands, a drag in the tree and
/// <c>gumcli edit</c>'s <c>moveInstance</c>.
/// </summary>
public interface IInstanceMover
{
    /// <summary>
    /// Moves <paramref name="instance"/> in its element's list so its siblings are drawn in the order asked for. In an
    /// element that gives an inherited instance another parent, the list does not decide every order: a place it cannot
    /// give is refused and nothing changes. <see cref="ReorderPlacement.ToStart"/> and <see cref="ReorderPlacement.ToEnd"/>
    /// go as far as the list can take the instance.
    /// </summary>
    /// <param name="instance">The instance to move. It must be in an element.</param>
    /// <param name="placement">Where it goes.</param>
    /// <param name="anchor">The sibling it goes next to, for <see cref="ReorderPlacement.Before"/> and <see cref="ReorderPlacement.After"/>.</param>
    /// <returns>Why the move was refused and what to do instead, or null when it was not.</returns>
    string? Move(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor);
}

/// <inheritdoc/>
public class InstanceMover : IInstanceMover
{
    /// <inheritdoc/>
    public string? Move(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor)
    {
        ElementSave element = instance.ParentContainer!;
        InstanceSiblingGroups groups = new InstanceSiblingGroups(element);
        List<InstanceSave> siblings = groups.GetGroupOf(instance.Name).ToList();
        if (!groups.IsDrawnOrder || !siblings.Contains(instance) || (anchor != null && !siblings.Contains(anchor)))
        {
            ListMover.Move(element.Instances, instance, placement, anchor);
            return null;
        }

        List<InstanceSave> wanted = siblings.ToList();
        ListMover.Move(wanted, instance, placement, anchor);
        if (wanted.SequenceEqual(siblings))
        {
            return null;
        }

        // Only the siblings the list orders against this one can bring it there, and one of its new neighbors is one.
        int index = wanted.IndexOf(instance);
        List<(ReorderPlacement Placement, InstanceSave? Anchor)> attempts = new() { (placement, anchor) };
        if (index > 0)
        {
            attempts.Add((ReorderPlacement.After, wanted[index - 1]));
        }
        if (index < wanted.Count - 1)
        {
            attempts.Add((ReorderPlacement.Before, wanted[index + 1]));
        }

        InstanceSave[] listBefore = element.Instances.ToArray();
        foreach ((ReorderPlacement Placement, InstanceSave? Anchor) attempt in attempts)
        {
            ListMover.Move(element.Instances, instance, attempt.Placement, attempt.Anchor);
            IReadOnlyList<InstanceSave> result = new InstanceSiblingGroups(element).GetGroupOf(instance.Name);
            if (result.SequenceEqual(wanted) || ((attempt.Placement is ReorderPlacement.ToStart or ReorderPlacement.ToEnd) && !result.SequenceEqual(siblings)))
            {
                return null;
            }
            element.Instances.Clear();
            element.Instances.AddRange(listBefore);
        }
        return DescribeRefusal(element, instance, siblings, index);
    }

    private static string DescribeRefusal(ElementSave element, InstanceSave instance, List<InstanceSave> siblings, int wantedIndex)
    {
        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(element);
        Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chain);
        string parent = places[instance.Name].Parent;
        int level = InstancePlaces.GetLevelThatPlaces(chain, instance.Name);

        int currentIndex = siblings.IndexOf(instance);
        bool isLater = wantedIndex > currentIndex;
        List<InstanceSave> passed = isLater
            ? siblings.GetRange(currentIndex + 1, wantedIndex - currentIndex)
            : Enumerable.Reverse(siblings.GetRange(wantedIndex, currentIndex - wantedIndex)).ToList();
        InstanceSave blocker = passed.FirstOrDefault(item => places[item.Name].Parent != parent
            || InstancePlaces.GetLevelThatPlaces(chain, item.Name) != level) ?? passed[0];
        string refusal = $"\"{instance.Name}\" cannot be moved {(isLater ? "in front of" : "behind")} \"{blocker.Name}\" in \"{element.Name}\". ";

        string blockerParent = places[blocker.Name].Parent;
        if (blockerParent != parent)
        {
            return refusal + $"Their Parents are \"{parent}\" and \"{blockerParent}\", and only instances with the same Parent can be ordered.";
        }

        (InstanceSave drawnLast, InstanceSave drawnFirst) = isLater ? (blocker, instance) : (instance, blocker);
        ElementSave placedBy = chain[System.Math.Max(InstancePlaces.GetLevelThatPlaces(chain, drawnLast.Name), 0)];
        int definedAt = chain.FindIndex(item => item.GetInstance(drawnLast.Name) != null);
        int firstLevel = InstancePlaces.GetLevelThatPlaces(chain, drawnFirst.Name);
        // At the root, the instances no element moved come first: the instance joins them where it is defined.
        ElementSave target = chain[firstLevel < 0 ? definedAt : firstLevel];
        string advice = definedAt > firstLevel && firstLevel >= 0
            ? $"add \"{drawnLast.Name}\" to \"{target.Name}\" instead"
            : parent == ""
                ? $"clear \"{drawnLast.Name}\"'s Parent in \"{target.Name}\""
                : $"set \"{drawnLast.Name}\"'s Parent to \"{parent}\" in \"{target.Name}\"";
        return refusal + $"\"{placedBy.Name}\" sets \"{drawnLast.Name}\"'s Parent, which draws it in front of the instances already there. To order them, {advice}.";
    }
}
