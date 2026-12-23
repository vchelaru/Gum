using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using GumRuntime;
using System;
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

        (int Step, object? Value) used = FindUsed(chainBaseFirst, tabControlName, component, stateOnTop);
        // Step 0 is the stored value itself.
        return used.Step == 0 || used.Value is not int index ? null : index;
    }

    // The first value a game does not ignore and how many it ignored before that, -1 when it ignores all.
    private static (int Step, object? Value) FindUsed(List<ElementSave> chainBaseFirst, string tabControlName, ElementSave component,
        StateSave? stateOnTop)
    {
        int step = 0;
        foreach ((object? value, List<ElementSave> builtWith) in GetValuesNearestFirst(chainBaseFirst, tabControlName, component, stateOnTop))
        {
            if (value is not int index || index == NoSelection ||
                (index >= 0 && index < CountTabs(builtWith, tabControlName, component, stateOnTop)))
            {
                return (step, value);
            }
            step++;
        }
        return (step, NoSelection);
    }

    /// <summary>
    /// Whether <paramref name="instanceName"/> gets <paramref name="variable"/> from its component: nothing in the chain
    /// stores it, or each <c>SelectedIndex</c> stored there has no tab.
    /// </summary>
    internal static bool IsFromComponent(List<ElementSave> chainBaseFirst, string instanceName, string variable)
    {
        int storedCount = chainBaseFirst.Count(element => element.DefaultState?.GetValue($"{instanceName}.{variable}") != null);
        return storedCount == 0 ||
            (variable == VariableName && FindInstance(chainBaseFirst, instanceName) is { } instance && GetElementWithBehavior(instance) is { } component &&
                FindUsed(chainBaseFirst, instanceName, component, stateOnTop: null).Step >= storedCount);
    }

    /// <summary>
    /// What a tab control's component gives every instance of it: how many children its strip starts with, which shifts
    /// the tabs parented to the instance, and the <c>SelectedIndex</c> it stores. Null for another component.
    /// </summary>
    internal static (int StripCount, object? Index)? GetComponentValues(ElementSave component, Func<ElementSave, ElementSave?> shownAs)
    {
        if (!HasBehavior(component, StandardFormsBehaviorNames.TabControlBehaviorName))
        {
            return null;
        }
        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(component, shownAs);
        return (InstancePlaces.Get(chain).Values.Count(place => place.Parent == TabStripName),
            chain.AsEnumerable().Reverse().Select(element => element.DefaultState?.GetValue(VariableName)).FirstOrDefault(value => value != null));
    }

    /// <summary>The nearest tab control around <paramref name="instanceName"/>, or null.</summary>
    /// <param name="chainBaseFirst">The element and what it inherits from.</param>
    /// <param name="places">Its <see cref="InstancePlaces"/>.</param>
    /// <param name="instanceName">The instance to start from.</param>
    internal static string? FindTabControlAround(List<ElementSave> chainBaseFirst,
        Dictionary<string, (string Parent, int Index)> places, string instanceName) =>
        GetAncestors(places, instanceName).Select(ancestor => ancestor.Name).FirstOrDefault(name =>
            FindInstance(chainBaseFirst, name) is { } instance && GetElementWithBehavior(instance) != null);

    // The index each step of a build applies, the last one first, with the elements whose tabs exist by then: a base is
    // built before an element that inherits from it adds its own. A component and its bases give one value, not one each.
    private static IEnumerable<(object? Value, List<ElementSave> BuiltWith)> GetValuesNearestFirst(List<ElementSave> chainBaseFirst,
        string tabControlName, ElementSave component, StateSave? stateOnTop)
    {
        string name = $"{tabControlName}.{VariableName}";
        bool isNearest = true;
        if (stateOnTop?.GetValue(name) is { } valueOnTop)
        {
            isNearest = false;
            yield return (valueOnTop, chainBaseFirst);
        }
        for (int i = chainBaseFirst.Count - 1; i >= 0; i--)
        {
            if (chainBaseFirst[i].DefaultState is { } state && state != stateOnTop && state.GetValue(name) is { } value)
            {
                yield return (value, isNearest ? chainBaseFirst : chainBaseFirst.Take(i + 1).ToList());
                isNearest = false;
            }
        }

        yield return (ObjectFinder.Self.GetBaseElements(component).Prepend(component)
            .Select(element => element.DefaultState?.GetValue(VariableName))
            .FirstOrDefault(value => value != null)
            ?? FormsBehaviorChain.FindFormsPropertyDeclaration(component, VariableName)?.Value, chainBaseFirst);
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
        ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element && HasBehavior(element, behaviorName) ? element : null;

    private static bool HasBehavior(ElementSave element, string behaviorName) =>
        FormsBehaviorChain.GetBehaviors(element).Any(behavior => behavior.Name == behaviorName);
}
