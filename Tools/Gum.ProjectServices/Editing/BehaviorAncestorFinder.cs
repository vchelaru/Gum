using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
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

    /// <summary>
    /// <paramref name="right"/>, which <see cref="Resolve"/> gives a value, with <c>Index</c> replaced by one no item has
    /// when <paramref name="instance"/> sits directly on the ancestor (<c>Parent = Tabs</c>) and not in one of its slots
    /// (<c>Tabs.InnerPanelInstance</c>). A game then does not count it as an item, although it has siblings. An ancestor
    /// with no instances of its own has no slots, so what is on it are its items.
    /// </summary>
    /// <returns>Null when that is not the case.</returns>
    public string? ReplaceIndexOutsideSlots(string right, InstanceSave instance, StateSave stateSave)
    {
        string? parent = new RecursiveVariableFinder(stateSave).GetValue(instance.Name + ".Parent") as string;
        if (string.IsNullOrEmpty(parent) || !HasInstances(parent, instance.ParentContainer ?? stateSave.ParentContainer))
        {
            return null;
        }
        bool isOnAncestor = FindAncestorCall.Matches(right).Cast<Match>().Any(match =>
            !match.Groups[1].Success && FindAncestorWithBehavior(instance, stateSave, match.Groups[2].Value) == parent);
        return isOnAncestor && OwnIndex.Matches(right).Cast<Match>().Any(match => !match.Groups[1].Success)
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

            string? name = FindAncestorWithBehavior(instance, stateSave, match.Groups[2].Value);
            if (name == null)
            {
                allFound = false;
                return match.Value;
            }
            return name;
        });
        return allFound ? result : null;
    }

    private bool HasInstances(string name, ElementSave? container) =>
        container != null && FindInstanceInElementOrBase(container, name) is { } instance &&
        ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element &&
        ObjectFinder.Self.GetBaseElements(element).Prepend(element).Any(item => item.Instances.Count > 0);

    /// <summary>The instance named <paramref name="name"/> in <paramref name="container"/> or one of its base elements.</summary>
    public InstanceSave? FindInstanceInElementOrBase(ElementSave container, string name) =>
        FormsBehaviorChain.FindInstanceInElementOrBase(container, name);

    private string? FindAncestorWithBehavior(InstanceSave instance, StateSave stateSave, string behaviorName)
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
                return owner.Name;
            }

            current = owner;
        }

        return null;
    }
}
