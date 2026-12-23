using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The tabs and pages of one tab control and which tab is selected, computed from saved data as a game builds it. Only
/// tab items in the strip are tabs, those of the tab control's own component first. <c>SelectedIndex</c> is written by
/// the component, then by each default state, most base first, then by the state on top; a category state is applied
/// where a state selects it. The Forms TabControl ignores an index that has no tab when it is written.
/// </summary>
internal sealed class ShownTabs
{
    /// <summary>The part of a tab control whose children the Forms TabControl takes as its tabs.</summary>
    private const string TabStripName = "InnerPanelInstance";

    private const string PagePanelName = "ContentPanelInstance";

    internal const string VariableName = "SelectedIndex";

    private const int NoSelection = -1;

    private readonly Items _tabs;
    private readonly Items _pages;

    private ShownTabs(Items tabs, Items pages, Selection selection)
    {
        _tabs = tabs;
        _pages = pages;
        SelectedIndex = selection.Index;
        IsFromComponent = selection.IsFromComponent;
    }

    /// <summary>The index of the selected tab, -1 for none.</summary>
    internal int SelectedIndex { get; }

    /// <summary>Whether the tab control's component gives the selection, because no index stored for the instance has a tab.</summary>
    internal bool IsFromComponent { get; }

    /// <summary>The position of a tab among the tabs, or of a page among the pages. Null for another instance.</summary>
    internal int? GetIndex(string instanceName) => _tabs.IndexOf(instanceName) ?? _pages.IndexOf(instanceName);

    /// <summary><see cref="GetIndex"/> for an instance inside the tab control's own component.</summary>
    internal int? GetIndexInComponent(string instanceName) =>
        _tabs.IndexOfInComponent(instanceName) ?? _pages.IndexOfInComponent(instanceName);

    /// <summary>The tabs of the instance <paramref name="tabControlName"/>, or null when it is not a tab control.</summary>
    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="InstancePlaces.GetChainBaseFirst"/>).</param>
    /// <param name="tabControlName">The tab control's instance name in the element.</param>
    /// <param name="stateOnTop">A state applied after the default states, or null.</param>
    /// <param name="places">The <see cref="InstancePlaces"/> of both, when the caller has them.</param>
    internal static ShownTabs? Find(List<ElementSave> chainBaseFirst, string tabControlName, StateSave? stateOnTop = null,
        Dictionary<string, (string Parent, int Index)>? places = null)
    {
        if (FindInstance(chainBaseFirst, tabControlName) is not { } tabControl || GetTabControl(tabControl) is not { } component)
        {
            return null;
        }

        List<ElementSave> componentChain = InstancePlaces.GetChainBaseFirst(component);
        Dictionary<string, (string Parent, int Index)> componentPlaces = InstancePlaces.Get(componentChain);
        Items tabsInComponent = Items.InComponent(componentChain, componentPlaces, TabStripName);
        Items pagesInComponent = Items.InComponent(componentChain, componentPlaces, PagePanelName);
        Selection selection = GetSelectionOfComponent(componentChain, tabsInComponent.Count);

        places ??= InstancePlaces.Get(chainBaseFirst, stateOnTop);
        Items tabs = tabsInComponent.With(chainBaseFirst, places, tabControlName);
        Dictionary<string, string> exposed = GetExposedNames(chainBaseFirst, tabControlName);
        ElementSave owner = chainBaseFirst[chainBaseFirst.Count - 1];
        bool hasStateOnTop = stateOnTop != null && chainBaseFirst.All(element => element.DefaultState != stateOnTop);
        int? countInDefault = hasStateOnTop ? null : tabs.Count;

        for (int i = 0; i < chainBaseFirst.Count; i++)
        {
            List<int> writes = GetWrites(chainBaseFirst[i].DefaultState, owner, tabControlName, component, exposed);
            if (writes.Count > 0)
            {
                // A base is built before an element that inherits from it adds its own tabs.
                int count = i == chainBaseFirst.Count - 1 ? CountInDefault() : CountTabs(chainBaseFirst.Take(i + 1).ToList());
                writes.ForEach(index => selection.Write(index, count));
            }
        }

        // The build ends by writing the instance's own value again, over what a category state set.
        string name = $"{tabControlName}.{VariableName}";
        if (GetNearestValue(chainBaseFirst, name) is int stored)
        {
            selection.Write(stored, CountInDefault());
        }
        if (hasStateOnTop)
        {
            GetWrites(stateOnTop, owner, tabControlName, component, exposed).ForEach(index => selection.Write(index, tabs.Count));
        }
        selection.SelectWaiting(tabs.Count);
        return new ShownTabs(tabs, pagesInComponent.With(chainBaseFirst, places, tabControlName), selection);

        int CountInDefault() => countInDefault ??= CountTabs(chainBaseFirst);

        int CountTabs(List<ElementSave> chain) => tabsInComponent.With(chain, InstancePlaces.Get(chain), tabControlName).Count;
    }

    /// <summary>The tabs <paramref name="component"/> holds itself when it is built on its own, or null when it is not a tab control.</summary>
    internal static ShownTabs? FindOwn(ElementSave component, StateSave? stateOnTop)
    {
        if (!IsTabControl(component))
        {
            return null;
        }
        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(component);
        Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chain, stateOnTop);
        Items tabs = Items.InComponent(chain, places, TabStripName);
        Selection selection = GetSelectionOfComponent(chain, tabs.Count);
        if (stateOnTop != null && stateOnTop != component.DefaultState)
        {
            GetWrites(stateOnTop, component, "", component, new Dictionary<string, string>()).ForEach(index => selection.Write(index, tabs.Count));
        }
        return new ShownTabs(tabs, Items.InComponent(chain, places, PagePanelName), selection);
    }

    /// <summary>
    /// What a tab control's component gives every instance of it: how many children, tabs and pages it starts with, which
    /// shifts those of the instance, and its selection. Null for another component.
    /// </summary>
    /// <param name="component">The component.</param>
    /// <param name="shownAs">Gives the version of an element to read in its place, such as the one before an edit.</param>
    internal static object? GetComponentValues(ElementSave component, Func<ElementSave, ElementSave?> shownAs)
    {
        if (!IsTabControl(component))
        {
            return null;
        }
        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(component, shownAs);
        Dictionary<string, (string Parent, int Index)> places = InstancePlaces.Get(chain);
        int tabCount = Items.InComponent(chain, places, TabStripName).Count;
        return (places.Values.Count(place => place.Parent == TabStripName), places.Values.Count(place => place.Parent == PagePanelName),
            tabCount, Items.InComponent(chain, places, PagePanelName).Count, GetSelectionOfComponent(chain, tabCount));
    }

    /// <summary>
    /// The names of the <c>SelectedIndex</c> values that setting <paramref name="variableName"/> on <paramref name="element"/>
    /// can change: those the states of a category it selects from write.
    /// </summary>
    internal static IEnumerable<string> GetIndexesSetByCategory(ElementSave element, string variableName)
    {
        string? instanceName = VariableSave.GetSourceObject(variableName);
        ElementSave? owner = string.IsNullOrEmpty(instanceName)
            ? element
            : FormsBehaviorChain.FindInstanceInElementOrBase(element, instanceName!) is { } instance ? GetTabControl(instance) : null;
        IEnumerable<string> written = (owner == null ? null : FindCategory(owner, VariableSave.GetRootName(variableName)))?.States
            .SelectMany(state => state.Variables)
            .Where(variable => variable.SetsValue && variable.GetRootName() == VariableName)
            .Select(variable => variable.Name).Distinct() ?? Enumerable.Empty<string>();
        return string.IsNullOrEmpty(instanceName)
            ? written
            : written.Where(name => name == VariableName).Select(name => $"{instanceName}.{name}");
    }

    internal static bool IsTabControl(ElementSave element) => HasBehavior(element, StandardFormsBehaviorNames.TabControlBehaviorName);

    /// <summary>Each instance the named one is in, nearest first.</summary>
    internal static IEnumerable<string> GetAncestors(Dictionary<string, (string Parent, int Index)> places, string instanceName) =>
        GetParents(places, instanceName).Select(InstancePlaces.GetFirstSegment);

    /// <summary>The instance in the element or the nearest base that has it.</summary>
    internal static InstanceSave? FindInstance(List<ElementSave> chainBaseFirst, string name)
    {
        for (int i = chainBaseFirst.Count - 1; i >= 0; i--)
        {
            if (chainBaseFirst[i].GetInstance(name) is { } instance)
            {
                return instance;
            }
        }
        return null;
    }

    /// <summary>The component of <paramref name="instance"/> when it is a tab control, else null.</summary>
    internal static ElementSave? GetTabControl(InstanceSave instance) =>
        ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element && IsTabControl(element) ? element : null;

    // The selection a component's own build ends with. The control is created after the default states were applied, and
    // takes the last index they wrote, then the component's value or the behavior's default.
    private static Selection GetSelectionOfComponent(List<ElementSave> chainBaseFirst, int tabCount)
    {
        ElementSave component = chainBaseFirst[chainBaseFirst.Count - 1];
        Dictionary<string, string> noneExposed = new Dictionary<string, string>();
        List<int> writes = chainBaseFirst.SelectMany(element => GetWrites(element.DefaultState, component, "", component, noneExposed)).ToList();
        Selection selection = new Selection(NoSelection);
        if (writes.Count > 0)
        {
            selection.Write(writes[writes.Count - 1], tabCount);
        }
        object? value = component.DefaultState?.GetValueRecursive(VariableName) ?? GetNearestValue(chainBaseFirst, VariableName)
            ?? FormsBehaviorChain.FindFormsPropertyDeclaration(component, VariableName)?.Value;
        if (value is int index)
        {
            if (index >= tabCount)
            {
                selection.Waiting = index;
            }
            else
            {
                selection.Write(index, tabCount);
            }
        }
        selection.IsFromComponent = true;
        return selection;
    }

    private static object? GetNearestValue(List<ElementSave> chainBaseFirst, string name)
    {
        for (int i = chainBaseFirst.Count - 1; i >= 0; i--)
        {
            if (chainBaseFirst[i].DefaultState?.GetValue(name) is { } value)
            {
                return value;
            }
        }
        return null;
    }

    // The names the element exposes variables of the tab control as, with the variable's own name.
    private static Dictionary<string, string> GetExposedNames(List<ElementSave> chainBaseFirst, string tabControlName)
    {
        Dictionary<string, string> names = new Dictionary<string, string>();
        foreach (VariableSave variable in chainBaseFirst.SelectMany(element => element.DefaultState?.Variables ?? new List<VariableSave>()))
        {
            if (!string.IsNullOrEmpty(variable.ExposedAsName) && variable.SourceObject == tabControlName)
            {
                names[variable.ExposedAsName!] = variable.Name;
            }
        }
        return names;
    }

    // The indexes that applying state writes to the tab control (tabControlName in owner, "" for owner itself), in order.
    private static List<int> GetWrites(StateSave? state, ElementSave owner, string tabControlName, ElementSave component,
        Dictionary<string, string> exposed)
    {
        List<int> writes = new List<int>();
        if (state != null)
        {
            AddWrites(state, owner, tabControlName, component, exposed, writes, new HashSet<StateSave>());
        }
        return writes;
    }

    // As StateApplyOrder does, category states come before the plain variables.
    private static void AddWrites(StateSave state, ElementSave owner, string tabControlName, ElementSave component,
        Dictionary<string, string> exposed, List<int> writes, HashSet<StateSave> applying)
    {
        if (!applying.Add(state))
        {
            return;
        }
        List<int> plain = new List<int>();
        foreach (VariableSave variable in state.Variables)
        {
            if (!variable.SetsValue || variable.Value == null)
            {
                continue;
            }
            string name = exposed.TryGetValue(variable.Name, out string? inner) ? inner : variable.Name;
            string source = VariableSave.GetSourceObject(name) ?? "";
            if (source != "" && source != tabControlName)
            {
                continue;
            }
            string rootName = VariableSave.GetRootName(name);
            if (source == tabControlName && rootName == VariableName)
            {
                if (variable.Value is int index)
                {
                    plain.Add(index);
                }
            }
            else if (variable.Value is string stateName)
            {
                bool isOnTabControl = source == tabControlName;
                ElementSave categoryOwner = isOnTabControl ? component : owner;
                if (FindCategory(categoryOwner, rootName)?.States.FirstOrDefault(item => item.Name == stateName) is { } selected)
                {
                    AddWrites(selected, categoryOwner, isOnTabControl ? "" : tabControlName, component, exposed, writes, applying);
                }
            }
        }
        writes.AddRange(plain);
        applying.Remove(state);
    }

    private static StateSaveCategory? FindCategory(ElementSave element, string variableName) =>
        variableName.EndsWith("State", StringComparison.Ordinal)
            ? InheritedCategories.GetCategories(element).FirstOrDefault(category => category.Name + "State" == variableName)
            : null;

    // The Parent value of the named instance, then of each instance it is in.
    private static IEnumerable<string> GetParents(Dictionary<string, (string Parent, int Index)> places, string instanceName)
    {
        HashSet<string> visited = new HashSet<string>();
        string current = instanceName;
        while (visited.Add(current) && places.TryGetValue(current, out (string Parent, int Index) place) && place.Parent != "")
        {
            yield return place.Parent;
            current = InstancePlaces.GetFirstSegment(place.Parent);
        }
    }

    private static bool HasBehavior(ElementSave element, string behaviorName) =>
        FormsBehaviorChain.GetBehaviors(element).Any(behavior => behavior.Name == behaviorName);

    // The selection while the writes of a build are replayed.
    private record struct Selection(int Index)
    {
        /// <summary>The component's index when it had no tab yet. The first tab at that index is selected, unless another write came first.</summary>
        public int? Waiting { get; set; }

        public bool IsFromComponent { get; set; }

        public void Write(int index, int tabCount)
        {
            if (index == NoSelection || (index >= 0 && index < tabCount))
            {
                Index = index;
                Waiting = null;
                IsFromComponent = false;
            }
        }

        public void SelectWaiting(int tabCount)
        {
            if (Waiting < tabCount)
            {
                Index = Waiting.Value;
            }
        }
    }

    // The tabs in the strip or the pages in the page panel: the ones in the tab control's component, then its owner's.
    private sealed class Items
    {
        private readonly string _slot;
        private readonly bool _hasSlot;
        private readonly bool _hasInstances;
        private readonly List<string> _inComponent;
        private readonly List<string> _inOwner;

        private Items(string slot, bool hasSlot, bool hasInstances, List<string> inComponent, List<string> inOwner)
        {
            _slot = slot;
            _hasSlot = hasSlot;
            _hasInstances = hasInstances;
            _inComponent = inComponent;
            _inOwner = inOwner;
        }

        public int Count => _inComponent.Count + _inOwner.Count;

        public int? IndexOf(string name) => _inOwner.IndexOf(name) is int index and >= 0 ? _inComponent.Count + index : null;

        public int? IndexOfInComponent(string name) => _inComponent.IndexOf(name) is int index and >= 0 ? index : null;

        public static Items InComponent(List<ElementSave> componentChain, Dictionary<string, (string Parent, int Index)> places, string slot) =>
            new Items(slot, FindInstance(componentChain, slot) != null, componentChain.Any(element => element.Instances.Count > 0),
                GetOrdered(componentChain, places, slot, parent => parent == slot), new List<string>());

        public Items With(List<ElementSave> chainBaseFirst, Dictionary<string, (string Parent, int Index)> places, string tabControlName)
        {
            List<string> inOwner = GetOrdered(chainBaseFirst, places, _slot, IsInSlot);
            if (inOwner.Count == 0 && _inComponent.Count == 0)
            {
                // Tabs that are all in containers inside the strip count as the strip's.
                inOwner = places.Keys.Where(name => IsItem(chainBaseFirst, name, _slot) && GetParents(places, name).Any(IsInSlot)).ToList();
            }
            return new Items(_slot, _hasSlot, _hasInstances, _inComponent, inOwner);

            // A component without the part takes what is in any part of it, or on it when it has none.
            bool IsInSlot(string parent) => _hasSlot
                ? parent == $"{tabControlName}.{_slot}"
                : InstancePlaces.GetFirstSegment(parent) == tabControlName && (parent != tabControlName || !_hasInstances);
        }

        private static List<string> GetOrdered(List<ElementSave> chainBaseFirst, Dictionary<string, (string Parent, int Index)> places,
            string slot, Func<string, bool> isInSlot) =>
            places.Where(place => place.Value.Parent != "" && isInSlot(place.Value.Parent) && IsItem(chainBaseFirst, place.Key, slot))
                .OrderBy(place => place.Value.Index).Select(place => place.Key).ToList();

        private static bool IsItem(List<ElementSave> chainBaseFirst, string name, string slot) =>
            FindInstance(chainBaseFirst, name) is { } instance && ObjectFinder.Self.GetElementSave(instance.BaseType) is { } element &&
            HasBehavior(element, slot == TabStripName ? StandardFormsBehaviorNames.TabItemBehaviorName : StandardFormsBehaviorNames.TabPageBehaviorName);
    }
}

/// <summary>Where the tabs and pages of one element are in their tab controls (<see cref="ShownTabs"/>), each tab control computed once.</summary>
internal sealed class TabPlaces
{
    private readonly List<ElementSave> _chainBaseFirst;
    private readonly StateSave? _stateOnTop;
    private readonly ShownTabs? _own;
    private readonly Dictionary<string, ShownTabs?> _tabControls;
    private Dictionary<string, (string Parent, int Index)>? _places;

    /// <param name="chainBaseFirst">The element and what it inherits from (<see cref="InstancePlaces.GetChainBaseFirst"/>).</param>
    /// <param name="stateOnTop">A state applied after the default states, or null.</param>
    /// <param name="own">The tabs of the element itself, when it is a tab control whose own tabs count.</param>
    public TabPlaces(List<ElementSave> chainBaseFirst, StateSave? stateOnTop = null, ShownTabs? own = null)
    {
        _chainBaseFirst = chainBaseFirst;
        _stateOnTop = stateOnTop;
        _own = own;
        _tabControls = new Dictionary<string, ShownTabs?>();
    }

    private Dictionary<string, (string Parent, int Index)> Places => _places ??= InstancePlaces.Get(_chainBaseFirst, _stateOnTop);

    /// <summary>The tabs of the instance <paramref name="name"/>, or null when it is not a tab control.</summary>
    public ShownTabs? GetTabControl(string name)
    {
        if (!_tabControls.TryGetValue(name, out ShownTabs? shown))
        {
            shown = ShownTabs.Find(_chainBaseFirst, name, _stateOnTop, Places);
            _tabControls.Add(name, shown);
        }
        return shown;
    }

    /// <summary>
    /// The selected index of the tab control nearest around <paramref name="instanceName"/>, and the instance's own index
    /// there, null when it is not one of its tabs or pages. Null when it is in no tab control.
    /// </summary>
    public (int Selected, int? Index)? Find(string instanceName)
    {
        foreach (string ancestor in ShownTabs.GetAncestors(Places, instanceName))
        {
            if (GetTabControl(ancestor) is { } shown)
            {
                return (shown.SelectedIndex, shown.GetIndex(instanceName));
            }
        }
        return _own?.GetIndexInComponent(instanceName) is { } index ? (_own.SelectedIndex, index) : null;
    }
}
