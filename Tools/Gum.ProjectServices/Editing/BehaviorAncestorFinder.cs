using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using GumRuntime;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Resolves <c>FindAncestor&lt;BehaviorName&gt;()</c> in a behavior's tool-only reference line to the name of the
/// nearest ancestor instance whose component, or a base component, has that behavior (#7827). Ancestors are
/// found by walking <c>Parent</c> values, so intermediate containers and slot paths
/// (<c>TabControl1.TabStripInstance</c>) count, and the owner may be declared by a base element.
/// </summary>
internal sealed class BehaviorAncestorFinder
{
    // Group 1: a string literal, left untouched. Group 2: the behavior name of a FindAncestor<Name>() call,
    // with or without the @ prefix. A behavior name must be an identifier; anything else never matches, so the
    // line is left as written and evaluates to nothing.
    private static readonly Regex FindAncestorCall =
        new Regex(@"(""(?:[^""\\]|\\.)*"")|@?FindAncestor\s*<\s*(\w+)\s*>\s*\(\s*\)");

    // Group 1: a string literal, left untouched. Otherwise the owner's own Index, not another instance's (Item1.Index).
    private static readonly Regex OwnIndex = new Regex(@"(""(?:[^""\\]|\\.)*"")|(?<![\w.@])@?Index\b");

    // No item has this index, and SelectedIndex gives -1 a meaning of its own.
    private const string NoItemIndex = "(-2147483647)";

    // Group 1: a string literal, left untouched. Otherwise a read of the tab control's index.
    private static readonly Regex TabControlIndex = new Regex(@"(""(?:[^""\\]|\\.)*"")|@?FindAncestor\s*<\s*"
        + StandardFormsBehaviorNames.TabControlBehaviorName + @"\s*>\s*\(\s*\)\s*\.\s*" + StoredTabIndex.VariableName + @"\b");

    /// <summary>
    /// <paramref name="right"/> with the tab control's <c>SelectedIndex</c> replaced by the index a game shows when the
    /// stored one has no tab (<see cref="StoredTabIndex"/>).
    /// </summary>
    /// <param name="right">The right side of the line.</param>
    /// <param name="instance">The instance the line is on.</param>
    /// <param name="stateSave">The state the line reads.</param>
    /// <param name="found">Keeps the result per tab control for the other lines of one pass; null to keep none.</param>
    /// <returns>Null when the line reads no such index.</returns>
    public string? ReplaceTabIndexWithoutTab(string right, InstanceSave instance, StateSave stateSave, Dictionary<string, int?>? found = null)
    {
        if (!TabControlIndex.Matches(right).Cast<Match>().Any(match => !match.Groups[1].Success) ||
            (instance.ParentContainer ?? stateSave.ParentContainer) is not { } container ||
            FindAncestorWithBehavior(instance, stateSave, StandardFormsBehaviorNames.TabControlBehaviorName) is not { } tabControl)
        {
            return null;
        }
        string name = tabControl.Instance.Name;
        int? shown = null;
        if (found?.TryGetValue(name, out shown) != true)
        {
            shown = StoredTabIndex.FindReplacement(InstancePlaces.GetChainBaseFirst(container), name, stateSave);
            found?.Add(name, shown);
        }
        if (shown is not { } index)
        {
            return null;
        }
        return TabControlIndex.Replace(right, match => match.Groups[1].Success ? match.Value : $"({index})");
    }

    /// <summary>
    /// <paramref name="right"/>, which <see cref="Resolve"/> gives a value, with <c>Index</c> replaced by one no item has
    /// when <paramref name="instance"/> is on the ancestor (<c>Parent = Tabs</c>) and not in one of its slots
    /// (<c>Tabs.InnerPanelInstance</c>), or is a tab in a slot other than the tab strip. A game then does not count it as an
    /// item, although it has siblings. An ancestor with no instances of its own has no slots, so what is on it are its items.
    /// </summary>
    /// <returns>Null when that is not the case.</returns>
    public string? ReplaceIndexOutsideSlots(string right, InstanceSave instance, StateSave stateSave)
    {
        bool isOutside = FindAncestorCall.Matches(right).Cast<Match>().Any(match =>
            !match.Groups[1].Success && FindAncestorWithBehavior(instance, stateSave, match.Groups[2].Value) is { } ancestor &&
            IsOutsideItemSlot(instance, ancestor.Instance, ancestor.Slot));
        return isOutside && OwnIndex.Matches(right).Cast<Match>().Any(match => !match.Groups[1].Success)
            ? OwnIndex.Replace(right, match => match.Groups[1].Success ? match.Value : NoItemIndex)
            : null;
    }

    /// <summary>
    /// <paramref name="right"/> with each <c>FindAncestor&lt;Behavior&gt;()</c> replaced by the ancestor's instance
    /// name; unchanged when it has no call; null when any call finds no ancestor.
    /// </summary>
    public string? Resolve(string right, InstanceSave instance, StateSave stateSave)
    {
        if (!FindAncestorCall.IsMatch(right))
        {
            return right;
        }

        bool allFound = true;
        string result = FindAncestorCall.Replace(right, match =>
        {
            if (match.Groups[1].Success)
            {
                return match.Value;
            }

            string? name = FindAncestorWithBehavior(instance, stateSave, match.Groups[2].Value)?.Instance.Name;
            if (name == null)
            {
                allFound = false;
                return match.Value;
            }
            return name;
        });
        return allFound ? result : null;
    }

    private static bool IsOutsideItemSlot(InstanceSave instance, InstanceSave ancestor, string? slot)
    {
        if (ObjectFinder.Self.GetElementSave(ancestor.BaseType) is not { } ancestorElement)
        {
            return false;
        }
        if (slot == null)
        {
            return ObjectFinder.Self.GetBaseElements(ancestorElement).Prepend(ancestorElement).Any(item => item.Instances.Count > 0);
        }
        // A page has the same line as a tab, and its place is the other slot.
        return slot != StoredTabIndex.TabStripName &&
            FormsBehaviorChain.FindInstanceInElementOrBase(ancestorElement, StoredTabIndex.TabStripName) != null &&
            ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element &&
            FormsBehaviorChain.GetBehaviors(element).Any(behavior => behavior.Name == StandardFormsBehaviorNames.TabItemBehaviorName);
    }

    /// <summary>The instance named <paramref name="name"/> in <paramref name="container"/> or one of its base elements.</summary>
    public InstanceSave? FindInstanceInElementOrBase(ElementSave container, string name) =>
        FormsBehaviorChain.FindInstanceInElementOrBase(container, name);

    // Slot is the part of the ancestor the instance is in, directly or through containers, or null when it is in none.
    private (InstanceSave Instance, string? Slot)? FindAncestorWithBehavior(InstanceSave instance, StateSave stateSave, string behaviorName)
    {
        ElementSave? container = instance.ParentContainer ?? stateSave.ParentContainer;
        if (container == null)
        {
            return null;
        }

        RecursiveVariableFinder finder = new RecursiveVariableFinder(stateSave);
        InstanceSave current = instance;
        HashSet<string> visited = new HashSet<string>();
        while (visited.Add(current.Name))
        {
            string? parent = finder.GetValue(current.Name + ".Parent") as string;
            if (string.IsNullOrEmpty(parent))
            {
                return null;
            }

            // "TabControl1.TabStripInstance": the first segment is the instance in this element.
            int dotIndex = parent.IndexOf('.');
            string ownerName = dotIndex < 0 ? parent : parent.Substring(0, dotIndex);
            InstanceSave? owner = FindInstanceInElementOrBase(container, ownerName);
            if (owner == null)
            {
                return null;
            }

            ElementSave? ownerElement = ObjectFinder.Self.GetElementSave(owner.BaseType);
            if (ownerElement != null &&
                FormsBehaviorChain.GetBehaviors(ownerElement).Any(behavior => behavior.Name == behaviorName))
            {
                return (owner, dotIndex < 0 ? null : parent.Substring(dotIndex + 1).Split('.')[0]);
            }

            current = owner;
        }

        return null;
    }
}
