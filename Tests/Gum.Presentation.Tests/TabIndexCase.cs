using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Tests.Shared;

/// <summary>
/// A saved tab control and the tab it selects, for one test that builds it as a game does and one that shows it in the
/// tool. A component <c>Base</c> holds the tab control, the tabs T0, T1... and the pages P0, P1...; <c>Derived</c>
/// inherits from it. Null for an index stores none.
/// </summary>
/// <param name="Selected">The selected tab ("In0" is one the tab control's component holds), "" for none.</param>
/// <param name="Setup">Changes the parts once they are in the project.</param>
/// <param name="State">The state of the shown component's category Mode to show; null for the default state.</param>
/// <param name="Shows">Which component to show: Derived, User (which has an instance Card of Derived), Top (which has an
/// instance Holder of User), or Control.</param>
/// <param name="Page">The page shown, for a case where the pages do not follow the order of the names.</param>
/// <param name="Note">What the case covers.</param>
public sealed record TabIndexCase(string Selected, int? Base = null, int? Derived = null, int? Component = null,
    int Tabs = 2, int Pages = 2, int TabsInComponent = 0, int TabsInDerived = 0, Action<TabIndexParts>? Setup = null,
    string? State = null, TabIndexShown Shows = TabIndexShown.Derived, string? Page = null, string Note = "")
{
    public static readonly TabIndexCase[] All =
    {
        new("T0"),
        new("T1", Base: 1),
        new("T0", Base: 2),
        new("T0", Base: 9),
        new("", Base: -1),
        new("T0", Base: -2),
        new("T1", Base: 9, Component: 1),
        new("", Base: 9, Component: 9),
        new("", Base: 9, Component: -1),
        new("", Component: 9),
        new("T1", Base: 1, Derived: 9),
        new("T1", Base: 1, Derived: -5),
        new("T1", Base: 9, Derived: 1),
        new("T0", Base: 9, Derived: 9),
        new("", Base: -1, Derived: 9),
        new("", Tabs: 0),
        new("", Base: 1, Tabs: 0),
        new("T0", Base: 2, Pages: 3),
        new("T1", Base: 2, TabsInComponent: 1),
        new("In0", Base: 3, TabsInComponent: 1),
        new("T2", Base: 2, TabsInDerived: 1),
        new("T1", Base: 1, Derived: 3, TabsInDerived: 1),
        // Base's 2 had no tab when Base was built, though Derived adds one.
        new("T0", Base: 2, Derived: 9, TabsInDerived: 1),
        new("T1", Base: 2, Derived: 9, Component: 1, TabsInDerived: 1),

        new("T1", Setup: parts => parts.AddMode(1), State: "On", Note: "index in a category state"),
        new("", Setup: parts => parts.AddMode(-1), State: "On", Note: "-1 in a category state"),
        new("T1", Base: 1, Setup: parts => parts.AddMode(9), State: "On", Note: "no tab at the index of a category state"),
        new("T1", Base: 0, Setup: parts => { parts.AddMode(1); parts.AddMode(9, "Look"); parts.Mode("On").Variables.Add(Text("LookState", "On")); },
            State: "On", Note: "a category state that selects another state"),
        new("T1", Setup: parts => { parts.AddMode(1); parts.Set(parts.Derived, "ModeState", "On"); }, Note: "the default state selects a category state"),
        new("T2", Derived: 2, Tabs: 3, Setup: parts => { parts.AddMode(1); parts.Set(parts.Derived, "ModeState", "On"); },
            Note: "an index beside the category state in the default state"),
        new("T2", Base: 2, Tabs: 3, Setup: parts => { parts.AddMode(1); parts.Set(parts.Derived, "ModeState", "On"); },
            Note: "an index in the base and a category state in the derived default state"),
        new("T2", Tabs: 3, Setup: parts => { parts.AddMode(1); parts.AddMode(2, "View"); parts.Set(parts.Derived, "ModeState", "On"); parts.Set(parts.Derived, "ViewState", "On"); },
            Note: "two categories, the last one in the saved (sorted) state wins"),
        new("T1", Tabs: 3, Setup: parts => { parts.AddMode(1); parts.AddMode(2, "Look"); parts.Set(parts.Derived, "LookState", "On"); parts.Set(parts.Derived, "ModeState", "On"); },
            Note: "two categories in the other order"),
        new("T1", Tabs: 3, Setup: parts => { parts.AddMode(1); parts.AddMode(9, "View"); parts.Set(parts.Derived, "ModeState", "On"); parts.Set(parts.Derived, "ViewState", "On"); },
            Note: "two categories, the last one with no tab"),
        new("T1", Base: 0, Setup: parts => { parts.AddMode(1); parts.Set(parts.User, "Card.ModeState", "On"); },
            Shows: TabIndexShown.User, Note: "an instance's category state"),
        new("T1", Base: 0, Tabs: 3, Setup: parts => { parts.AddMode(1); parts.AddMode(2, "Look"); parts.Set(parts.User, "Card.LookState", "On"); parts.Set(parts.User, "Card.ModeState", "On"); },
            Shows: TabIndexShown.User, Note: "two category states of an instance"),
        new("T1", Setup: parts => { parts.Expose(parts.Derived, "Tabs.SelectedIndex", "Page"); parts.Set(parts.User, "Card.Page", 1); },
            Shows: TabIndexShown.User, Note: "an exposed index"),
        new("T1", Setup: parts => { parts.AddMode(1, owner: parts.Control); parts.Set(parts.Derived, "Tabs.ModeState", "On"); },
            Note: "a category state of the tab control's component"),
        new("T1", Setup: parts => { parts.AddMode(1, owner: parts.Control); parts.Set(parts.Control, "ModeState", "On"); },
            Note: "a category state in the default state of the tab control's component"),

        new("T1", Base: 1, Tabs: 3, Setup: parts => parts.Insert("Box", "Container", after: "T0"), Note: "an object after the first tab"),
        new("T2", Base: 2, Tabs: 3, Setup: parts => parts.Insert("Box", "Container", after: "T0"), Note: "an object before the selected tab"),
        new("T0", Base: 3, Tabs: 3, Setup: parts => parts.Insert("Box", "Container", after: "T0"), Note: "no tab at an index an object would fill"),
        new("T2", Base: 1, Tabs: 3, Page: "P1", Setup: parts => { parts.Insert("Box", "Container", after: "T0"); parts.Base.DefaultState!.Variables.Single(item => item.Name == "T1.Parent").Value = "Box"; },
            Note: "a tab in a container in the strip is not a tab of the control"),
        new("T1", Base: 1, Setup: parts => parts.Insert("Box", "Container", after: "P0"), Note: "an object among the pages"),
        new("T1", Base: 1, Tabs: 3, Setup: parts => parts.Insert("Fancy", "TabIndexCaseFancyTab", after: "T1"), Note: "a tab type that inherits from TabItem"),
        new("Fancy", Base: 1, Page: "P1", Setup: parts => parts.Insert("Fancy", "TabIndexCaseFancyTab", after: "T0"), Note: "a selected tab of an inheriting type"),
        new("T1", Base: 1, Setup: parts => parts.Set(parts.Base, "T0.Visible", false), Note: "an invisible tab counts"),

        new("In0", Base: 0, TabsInComponent: 2, Note: "a tab in the component"),
        new("In1", Base: 1, TabsInComponent: 2, Note: "the second tab in the component"),
        new("In1", TabsInComponent: 2, Setup: parts => parts.AddMode(1), State: "On", Note: "a tab in the component, from a category state"),
        new("T0", Base: 1, TabsInComponent: 1, Setup: parts => parts.InsertInControl("Box", "Container"), Note: "an object in the component's strip"),
        new("In1", Component: 1, TabsInComponent: 2, Tabs: 0, Shows: TabIndexShown.Control, Page: "", Note: "the tab control's component itself"),
        new("In1", TabsInComponent: 2, Setup: parts => { parts.AddMode(1); parts.Set(parts.User, "Card.ModeState", "On"); },
            Shows: TabIndexShown.User, Note: "a tab in the component, two levels down"),

        new("", Base: 1, Page: "", Setup: parts => parts.PutInBox("T0", "T1"), Note: "every tab in a container in the strip"),
        new("", Component: 1, Page: "", Setup: parts => parts.PutInBox("T0", "T1"), Note: "every tab in a container, the index from the component"),
        new("T1", Base: 1, Page: "", Setup: parts => parts.PutInBox("P0", "P1"), Note: "every page in a container"),

        new("T2", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.AddUserMode(9); },
            State: "On", Shows: TabIndexShown.User, Note: "an exposed index, and one with no tab in the user's state"),
        new("T1", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.AddUserMode(1); },
            State: "On", Shows: TabIndexShown.User, Note: "an exposed index, and another in the user's state"),
        new("T2", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.AddUserMode(9); parts.Set(parts.User, "ModeState", "On"); },
            Shows: TabIndexShown.User, Note: "an exposed index beside a category state with no tab in the user's default state"),
        new("T0", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.AddMode(0); parts.AddUserMode("Card.ModeState", "On"); },
            State: "On", Shows: TabIndexShown.User, Note: "an exposed index, and a category state of the instance in the user's state"),
        new("T2", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.Expose(parts.User, "Card.Page", "Outer"); parts.Set(parts.Top, "Holder.Outer", 9); },
            Shows: TabIndexShown.Top, Note: "an index with no tab from two components above"),
        new("T1", Tabs: 3, Setup: parts => { parts.ExposePage(2); parts.Expose(parts.User, "Card.Page", "Outer"); parts.Set(parts.Top, "Holder.Outer", 1); },
            Shows: TabIndexShown.Top, Note: "an index from two components above"),
    };

    public static IEnumerable<object[]> Indexes() => Enumerable.Range(0, All.Length).Select(index => new object[] { index });

    public IEnumerable<string> TabNames => Enumerable.Range(0, Tabs + TabsInDerived).Select(i => "T" + i);

    public IEnumerable<string> PageNames => Enumerable.Range(0, Pages).Select(i => "P" + i);

    /// <summary>The page of the selected tab, "" for none.</summary>
    public string SelectedPage
    {
        get
        {
            if (Page != null)
            {
                return Page;
            }
            int index = Enumerable.Range(0, TabsInComponent).Select(i => "In" + i).Concat(TabNames).ToList().IndexOf(Selected);
            return index >= 0 && index < Pages ? "P" + index : "";
        }
    }

    /// <summary>Adds the components to a project made from the Forms template, replacing the ones of an earlier case.</summary>
    public TabIndexParts AddTo(GumProjectSave project)
    {
        project.Components.RemoveAll(item => item.Name.StartsWith("TabIndexCase"));
        ComponentSave control = AddComponent(project, "TabIndexCaseTabs", project.Components.Single(item => item.Name == "Controls/TabControl"));
        SetIndex(control, "SelectedIndex", Component);
        AddInstances(control, "In", 0, TabsInComponent, "Controls/TabItem", "InnerPanelInstance");

        ComponentSave baseComponent = AddComponent(project, "TabIndexCaseBase", null);
        AddInstance(baseComponent, "Tabs", control.Name);
        SetIndex(baseComponent, "Tabs.SelectedIndex", Base);
        AddInstances(baseComponent, "T", 0, Tabs, "Controls/TabItem", "Tabs.InnerPanelInstance");
        AddInstances(baseComponent, "P", 0, Pages, "Controls/TabPage", "Tabs.ContentPanelInstance");

        ComponentSave derived = AddComponent(project, "TabIndexCaseDerived", baseComponent);
        SetIndex(derived, "Tabs.SelectedIndex", Derived);
        AddInstances(derived, "T", Tabs, TabsInDerived, "Controls/TabItem", "Tabs.InnerPanelInstance");

        AddComponent(project, "TabIndexCaseFancyTab", project.Components.Single(item => item.Name == "Controls/TabItem"));
        ComponentSave user = AddComponent(project, "TabIndexCaseUser", null);
        AddInstance(user, "Card", derived.Name);
        ComponentSave top = AddComponent(project, "TabIndexCaseTop", null);
        AddInstance(top, "Holder", user.Name);
        TabIndexParts parts = new TabIndexParts(control, baseComponent, derived, user, top);
        Setup?.Invoke(parts);
        return parts;
    }

    /// <summary>The names of every tab, those in the component and those <see cref="Setup"/> adds included.</summary>
    public IEnumerable<string> AllTabNames => Enumerable.Range(0, TabsInComponent).Select(i => "In" + i).Concat(TabNames).Append("Fancy");

    /// <summary>The component to show.</summary>
    public ComponentSave GetShown(TabIndexParts parts) => Shows switch
    {
        TabIndexShown.User => parts.User,
        TabIndexShown.Top => parts.Top,
        TabIndexShown.Control => parts.Control,
        _ => parts.Derived,
    };

    private static VariableSave Text(string name, string value) =>
        new VariableSave { Type = "string", Name = name, Value = value, SetsValue = true };

    private static ComponentSave AddComponent(GumProjectSave project, string name, ComponentSave? baseComponent)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseComponent?.Name ?? "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (InstanceSave inherited in baseComponent?.Instances ?? new List<InstanceSave>())
        {
            AddInstance(component, inherited.Name, inherited.BaseType).DefinedByBase = true;
        }
        project.Components.Add(component);
        return component;
    }

    private static void AddInstances(ComponentSave owner, string prefix, int start, int count, string type, string parent)
    {
        for (int i = start; i < start + count; i++)
        {
            AddInstance(owner, prefix + i, type);
            owner.DefaultState!.Variables.Add(new VariableSave { Type = "string", Name = $"{prefix}{i}.Parent", Value = parent, SetsValue = true });
        }
    }

    internal static InstanceSave AddInstance(ComponentSave owner, string name, string type)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = type, ParentContainer = owner };
        owner.Instances.Add(instance);
        return instance;
    }

    private static void SetIndex(ComponentSave component, string name, int? index)
    {
        if (index != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Type = "int", Name = name, Value = index, SetsValue = true });
        }
    }
}

/// <summary>The component a <see cref="TabIndexCase"/> shows.</summary>
public enum TabIndexShown { Derived, User, Top, Control }

/// <summary>The components of a <see cref="TabIndexCase"/>.</summary>
/// <param name="Control">The tab control's component.</param>
/// <param name="Base">Holds an instance <c>Tabs</c> of it, the tabs and the pages.</param>
/// <param name="Derived">Inherits from Base.</param>
/// <param name="User">Holds an instance <c>Card</c> of Derived.</param>
/// <param name="Top">Holds an instance <c>Holder</c> of User.</param>
public sealed record TabIndexParts(ComponentSave Control, ComponentSave Base, ComponentSave Derived, ComponentSave User, ComponentSave Top)
{
    /// <summary>Adds a category with a state On that sets the index, to Derived unless <paramref name="owner"/> is given.</summary>
    public void AddMode(int index, string category = "Mode", ComponentSave? owner = null)
    {
        owner ??= Derived;
        StateSave state = new StateSave { Name = "On", ParentContainer = owner };
        string name = owner == Control ? "SelectedIndex" : "Tabs.SelectedIndex";
        state.Variables.Add(new VariableSave { Type = "int", Name = name, Value = index, SetsValue = true });
        owner.Categories.Add(new StateSaveCategory { Name = category, States = { state } });
    }

    /// <summary>Adds a category Mode with a state On to User that sets the exposed index of its Card.</summary>
    public void AddUserMode(int index) => AddUserMode("Card.Page", index);

    /// <summary>Adds a category Mode with a state On to User that sets <paramref name="name"/>.</summary>
    public void AddUserMode(string name, object value)
    {
        StateSave state = new StateSave { Name = "On", ParentContainer = User };
        state.Variables.Add(new VariableSave { Type = value is int ? "int" : "string", Name = name, Value = value, SetsValue = true });
        User.Categories.Add(new StateSaveCategory { Name = "Mode", States = { state } });
    }

    /// <summary>Exposes the index as Page on Derived, and sets it on User's Card.</summary>
    public void ExposePage(int index)
    {
        Expose(Derived, "Tabs.SelectedIndex", "Page");
        Set(User, "Card.Page", index);
    }

    /// <summary>Puts the instances of Base in a container that takes the place of the first one.</summary>
    public void PutInBox(params string[] names)
    {
        Insert("Box", "Container", names[0]);
        foreach (string name in names)
        {
            Base.DefaultState!.Variables.Single(item => item.Name == name + ".Parent").Value = "Box";
        }
    }

    public static StateSave Mode(ComponentSave component, string state) =>
        component.Categories.Single(item => item.Name == "Mode").States.Single(item => item.Name == state);

    public StateSave Mode(string state) => Mode(Derived, state);

    public void Set(ComponentSave component, string name, object value) =>
        component.DefaultState!.Variables.Add(new VariableSave
        {
            Type = value is int ? "int" : value is bool ? "bool" : "string", Name = name, Value = value, SetsValue = true
        });

    public void Expose(ComponentSave component, string name, string exposedAs) =>
        component.DefaultState!.Variables.Add(new VariableSave { Type = "int", Name = name, ExposedAsName = exposedAs });

    /// <summary>Adds an instance to Base, with the parent of the instance <paramref name="after"/> and right after it.</summary>
    public void Insert(string name, string type, string after)
    {
        object parent = Base.DefaultState!.GetValue(after + ".Parent")!;
        foreach (ComponentSave component in new[] { Base, Derived })
        {
            InstanceSave added = TabIndexCase.AddInstance(component, name, type);
            component.Instances.Remove(added);
            component.Instances.Insert(component.Instances.FindIndex(item => item.Name == after) + 1, added);
        }
        Set(Base, name + ".Parent", parent);
    }

    /// <summary>Adds an instance to the strip of the tab control's component, before its tabs.</summary>
    public void InsertInControl(string name, string type)
    {
        InstanceSave added = TabIndexCase.AddInstance(Control, name, type);
        Control.Instances.Remove(added);
        Control.Instances.Insert(Control.Instances.FindIndex(item => item.Name == "In0"), added);
        Set(Control, name + ".Parent", "InnerPanelInstance");
    }
}
