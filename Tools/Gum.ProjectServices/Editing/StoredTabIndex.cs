using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using GumRuntime;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Which tab a tab control shows when its stored <c>SelectedIndex</c> has no tab. The Forms TabControl ignores such an
/// index, so a game keeps the index applied before it: the one a base element stores, else the one the tab control's
/// component stores, else the behavior's default. When the last of these has no tab either, no tab is selected.
/// </summary>
internal static class StoredTabIndex
{
    /// <summary>The part of a tab control whose children the Forms TabControl takes as its tabs.</summary>
    internal const string TabStripName = "InnerPanelInstance";

    internal const string VariableName = "SelectedIndex";

    private const int NoSelection = -1;

    /// <summary>
    /// The index a game shows in place of the one stored for <paramref name="tabControlName"/>, -1 for no tab. Null when
    /// the stored index is used as it is, or when the name is not a tab control's.
    /// </summary>
    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="InstancePlaces.GetChainBaseFirst"/>).</param>
    /// <param name="tabControlName">The tab control's instance name in the element.</param>
    /// <param name="stateOnTop">A state applied after the default states, or null.</param>
    internal static int? FindReplacement(List<ElementSave> chainBaseFirst, string tabControlName, StateSave? stateOnTop = null)
    {
        if (FindInstance(chainBaseFirst, tabControlName) is not { } tabControl || GetElementWithBehavior(tabControl) is not { } component)
        {
            return null;
        }

        int tabCount = -1;
        bool isStored = true;
        foreach (object? value in GetValuesNearestFirst(chainBaseFirst, tabControlName, component, stateOnTop))
        {
            if (value is not int index)
            {
                return null;
            }
            if (index != NoSelection && tabCount < 0)
            {
                tabCount = CountTabs(chainBaseFirst, tabControlName, component, stateOnTop);
            }
            if (IsUsed(index, tabCount))
            {
                return isStored ? null : index;
            }
            isStored = false;
        }
        return isStored ? null : NoSelection;
    }

    /// <summary>
    /// Whether <paramref name="instanceName"/> gets <paramref name="variable"/> from its component: nothing in the chain
    /// stores it, or each <c>SelectedIndex</c> stored there has no tab.
    /// </summary>
    internal static bool IsFromComponent(List<ElementSave> chainBaseFirst, string instanceName, string variable)
    {
        List<object> stored = chainBaseFirst.Select(element => element.DefaultState?.GetValue($"{instanceName}.{variable}")).OfType<object>().ToList();
        if (stored.Count == 0)
        {
            return true;
        }
        if (variable != VariableName || FindInstance(chainBaseFirst, instanceName) is not { } instance || GetElementWithBehavior(instance) is not { } component)
        {
            return false;
        }
        int tabCount = CountTabs(chainBaseFirst, instanceName, component, stateOnTop: null);
        return stored.All(value => value is int index && !IsUsed(index, tabCount));
    }

    private static bool IsUsed(int index, int tabCount) => index == NoSelection || (index >= 0 && index < tabCount);

    /// <summary>The nearest tab control around <paramref name="instanceName"/>, or null.</summary>
    /// <param name="chainBaseFirst">The element and what it inherits from.</param>
    /// <param name="places">Its <see cref="InstancePlaces"/>.</param>
    /// <param name="instanceName">The instance to start from.</param>
    internal static string? FindTabControlAround(List<ElementSave> chainBaseFirst,
        Dictionary<string, (string Parent, int Index)> places, string instanceName) =>
        GetAncestors(places, instanceName).Select(ancestor => ancestor.Name).FirstOrDefault(name =>
            FindInstance(chainBaseFirst, name) is { } instance && GetElementWithBehavior(instance) != null);

    // The index each step of a build applies, the last one first. A component and its bases give one value, not one each.
    private static IEnumerable<object?> GetValuesNearestFirst(List<ElementSave> chainBaseFirst, string tabControlName,
        ElementSave component, StateSave? stateOnTop)
    {
        string name = $"{tabControlName}.{VariableName}";
        IEnumerable<StateSave?> states = chainBaseFirst.AsEnumerable().Reverse().Select(element => element.DefaultState).Prepend(stateOnTop);
        foreach (StateSave? state in states)
        {
            if (state?.GetValue(name) is { } value)
            {
                yield return value;
            }
        }

        yield return ObjectFinder.Self.GetBaseElements(component).Prepend(component)
            .Select(element => element.DefaultState?.GetValue(VariableName))
            .FirstOrDefault(value => value != null)
            ?? FormsBehaviorChain.FindFormsPropertyDeclaration(component, VariableName)?.Value;
    }

    private static int CountTabs(List<ElementSave> chainBaseFirst, string tabControlName, ElementSave component, StateSave? stateOnTop)
    {
        List<ElementSave> componentChain = InstancePlaces.GetChainBaseFirst(component);
        bool hasStrip = FindInstance(componentChain, TabStripName) != null;

        Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chainBaseFirst, stateOnTop);
        List<string> tabs = places.Keys.Where(name => IsTab(chainBaseFirst, name)).ToList();
        int count = tabs.Count(name => IsInTabControl(places[name].Parent));
        if (hasStrip)
        {
            // Tabs the tab control's own component holds.
            count += InstancePlaces.Get(componentChain).Count(place => place.Value.Parent == TabStripName && IsTab(componentChain, place.Key));
        }
        // The lines of tabs in a container inside the strip count them as the strip's.
        return count > 0 ? count : tabs.Count(name => GetAncestors(places, name).Any(ancestor => IsInTabControl(ancestor.ParentValue)));

        bool IsInTabControl(string parent) => hasStrip
            ? parent == $"{tabControlName}.{TabStripName}"
            : parent != "" && InstancePlaces.GetFirstSegment(parent) == tabControlName;
    }

    // Each instance the named one is in, nearest first, with the Parent value of the ancestor itself.
    private static IEnumerable<(string Name, string ParentValue)> GetAncestors(
        Dictionary<string, (string Parent, int Index)> places, string instanceName)
    {
        HashSet<string> visited = new HashSet<string> { instanceName };
        string current = instanceName;
        while (places.TryGetValue(current, out (string Parent, int Index) place) && place.Parent != "")
        {
            current = InstancePlaces.GetFirstSegment(place.Parent);
            if (!visited.Add(current))
            {
                yield break;
            }
            yield return (current, places.TryGetValue(current, out (string Parent, int Index) own) ? own.Parent : "");
        }
    }

    private static InstanceSave? FindInstance(List<ElementSave> chainBaseFirst, string name) =>
        chainBaseFirst.AsEnumerable().Reverse().Select(element => element.GetInstance(name)).FirstOrDefault(instance => instance != null);

    private static bool IsTab(List<ElementSave> chainBaseFirst, string name) =>
        FindInstance(chainBaseFirst, name) is { } instance &&
        GetElementWithBehavior(instance, StandardFormsBehaviorNames.TabItemBehaviorName) != null;

    private static ElementSave? GetElementWithBehavior(InstanceSave instance,
        string behaviorName = StandardFormsBehaviorNames.TabControlBehaviorName) =>
        ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element &&
        FormsBehaviorChain.GetBehaviors(element).Any(behavior => behavior.Name == behaviorName)
            ? element
            : null;
}
