using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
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
    /// Moves <paramref name="instance"/> in its element's list so its siblings are drawn in the order asked for. The list
    /// does not decide every order (see <see cref="InstanceSiblingGroups"/>): a place it cannot give is refused and
    /// nothing changes. <see cref="ReorderPlacement.ToStart"/> and <see cref="ReorderPlacement.ToEnd"/> go as far as the
    /// list can take the instance.
    /// </summary>
    /// <param name="instance">The instance to move. It must be in an element.</param>
    /// <param name="placement">Where it goes.</param>
    /// <param name="anchor">The sibling it goes next to, for <see cref="ReorderPlacement.Before"/> and <see cref="ReorderPlacement.After"/>.</param>
    /// <returns>
    /// Why the move was refused, or null when it was not. It also says what to change when one change to a base makes
    /// this same move work.
    /// </returns>
    string? Move(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor);
}

/// <inheritdoc/>
public class InstanceMover : IInstanceMover
{
    /// <inheritdoc/>
    public string? Move(InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor)
    {
        ElementSave element = instance.ParentContainer!;
        List<InstanceSave> siblings = GetSiblings(element, instance);
        if (!siblings.Contains(instance) || (anchor != null && !siblings.Contains(anchor)))
        {
            ListMover.Move(element.Instances, instance, placement, anchor);
            return null;
        }

        List<InstanceSave> wanted = GetWanted(siblings, instance, placement, anchor);
        return TryMove(element, instance, placement, anchor, siblings, wanted) || wanted.SequenceEqual(siblings)
            ? null
            : DescribeRefusal(element, instance, placement, anchor, siblings, wanted.IndexOf(instance));
    }

    private static List<InstanceSave> GetSiblings(ElementSave element, InstanceSave instance) =>
        new InstanceSiblingGroups(element).GetGroupOf(instance.Name).ToList();

    private static List<InstanceSave> GetWanted(List<InstanceSave> siblings, InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor)
    {
        List<InstanceSave> wanted = siblings.ToList();
        ListMover.Move(wanted, instance, placement, anchor);
        return wanted;
    }

    // Leaves the list as it was when it cannot give the order.
    private static bool TryMove(ElementSave element, InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor,
        List<InstanceSave> siblings, List<InstanceSave> wanted)
    {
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
            List<InstanceSave> result = GetSiblings(element, instance);
            if (result.SequenceEqual(wanted) || ((attempt.Placement is ReorderPlacement.ToStart or ReorderPlacement.ToEnd) && !result.SequenceEqual(siblings)))
            {
                return true;
            }
            Restore(element.Instances, listBefore);
        }
        return false;
    }

    private static string DescribeRefusal(ElementSave element, InstanceSave instance, ReorderPlacement placement, InstanceSave? anchor,
        List<InstanceSave> siblings, int wantedIndex)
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

        // Nothing orders two parts of a parent, so one in another part decides whatever else is on the way.
        if (passed.FirstOrDefault(item => places[item.Name].Parent != parent) is { } elsewhere)
        {
            return DescribeStart(elsewhere)
                + $"Their Parents are \"{GetParentValue(element, instance)}\" and \"{GetParentValue(element, elsewhere)}\", and only instances with the same Parent can be ordered.";
        }

        List<InstanceSave> blockers = passed.Where(item => InstancePlaces.GetLevelThatPlaces(chain, item.Name) != level).ToList();
        InstanceSave blocker = blockers.FirstOrDefault() ?? passed[0];
        InstanceSave drawnLast = isLater ? blocker : instance;
        ElementSave placedBy = chain[Math.Max(InstancePlaces.GetLevelThatPlaces(chain, drawnLast.Name), 0)];
        string reason = DescribeStart(blocker)
            + $"\"{placedBy.Name}\" sets \"{drawnLast.Name}\"'s Parent, which draws it in front of the instances already there.";

        string? advice = blockers
            .Select(item => isLater
                ? GetAdvice(chain, parent, drawnLast: item, drawnFirst: instance, Works)
                : GetAdvice(chain, parent, drawnLast: instance, drawnFirst: item, Works))
            .FirstOrDefault(item => item != null);
        return advice == null ? reason : $"{reason} To order them, {advice}.";

        string DescribeStart(InstanceSave passedInstance) =>
            $"\"{instance.Name}\" cannot be moved {(isLater ? "in front of" : "behind")} \"{passedInstance.Name}\" in \"{element.Name}\". ";

        // Whether the same move gives exactly the order asked for, with every sibling still where it was parented.
        bool Works()
        {
            List<InstanceSave> siblingsNow = GetSiblings(element, instance);
            Dictionary<string, (string Parent, int Index)> placesNow = InstancePlaces.Get(chain);
            if (!siblingsNow.ToHashSet().SetEquals(siblings) || siblings.Any(item => placesNow[item.Name].Parent != places[item.Name].Parent))
            {
                return false;
            }
            InstanceSave[] listBefore = element.Instances.ToArray();
            List<InstanceSave> wanted = GetWanted(siblingsNow, instance, placement, anchor);
            bool works = TryMove(element, instance, placement, anchor, siblingsNow, wanted) && GetSiblings(element, instance).SequenceEqual(wanted);
            Restore(element.Instances, listBefore);
            return works;
        }
    }

    private static string GetParentValue(ElementSave element, InstanceSave instance) =>
        new RecursiveVariableFinder(element.DefaultState!).GetValue(instance.Name + ".Parent") as string ?? "";

    // The one change that puts drawnLast where the element that placed drawnFirst can order the two. Each is tried on the
    // elements and taken back, because another Parent on the way can undo it. Null when none makes the move work.
    private static string? GetAdvice(List<ElementSave> chain, string parent, InstanceSave drawnLast, InstanceSave drawnFirst, Func<bool> works)
    {
        string name = drawnLast.Name;
        int firstLevel = InstancePlaces.GetLevelThatPlaces(chain, drawnFirst.Name);
        int definedAt = chain.FindIndex(item => item.GetInstance(name) != null);
        if (parent != "" && firstLevel >= 0)
        {
            ElementSave target = chain[firstLevel];
            List<ElementSave> targetChain = chain.GetRange(0, firstLevel + 1);
            // Not when the parent is inside the instance there.
            bool WorksInTarget() => InstancePlaces.GetIndexPath(targetChain, InstancePlaces.Get(targetChain), name) != null && works();

            if (definedAt <= firstLevel)
            {
                if (WithParent(target, name, parent, WorksInTarget))
                {
                    return $"set \"{name}\"'s Parent to \"{parent}\" in \"{target.Name}\"";
                }
            }
            // The Parent set where it was defined can go with it or stay.
            else if (WithInstance(target, drawnLast, () => WithParent(target, name, parent, () =>
                WorksInTarget() && WithParent(chain[definedAt], name, null, WorksInTarget))))
            {
                return $"define \"{name}\" in \"{target.Name}\" with Parent \"{parent}\" instead";
            }
        }

        // Cleared can mean set to nothing or no longer set, which differ when a base sets it too.
        ElementSave? toClear = chain.FirstOrDefault(item =>
            item.DefaultState?.Variables.Any(variable => variable.Name == name + ".Parent" && variable.SetsValue && variable.Value is string { Length: > 0 }) == true
            && WithParent(item, name, "", works) && WithParent(item, name, null, works));
        return toClear == null ? null : $"clear \"{name}\"'s Parent in \"{toClear.Name}\"";
    }

    // Runs check with the instance's Parent in the element's default state replaced, or removed for null.
    private static bool WithParent(ElementSave element, string instanceName, string? parent, Func<bool> check)
    {
        List<VariableSave> variables = element.DefaultState!.Variables;
        VariableSave[] before = variables.ToArray();
        string variableName = instanceName + ".Parent";
        variables.RemoveAll(variable => variable.Name == variableName);
        if (parent != null)
        {
            variables.Add(new VariableSave { Name = variableName, Type = "string", Value = parent, SetsValue = true });
        }
        try
        {
            return check();
        }
        finally
        {
            Restore(variables, before);
        }
    }

    private static bool WithInstance(ElementSave element, InstanceSave instance, Func<bool> check)
    {
        InstanceSave[] before = element.Instances.ToArray();
        element.Instances.Add(new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, ParentContainer = element });
        try
        {
            return check();
        }
        finally
        {
            Restore(element.Instances, before);
        }
    }

    private static void Restore<T>(List<T> list, T[] before)
    {
        list.Clear();
        list.AddRange(before);
    }
}
