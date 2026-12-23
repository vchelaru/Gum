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
public sealed record TabIndexCase(string Selected, int? Base = null, int? Derived = null, int? Component = null,
    int Tabs = 2, int Pages = 2, int TabsInComponent = 0, int TabsInDerived = 0)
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
    };

    public static IEnumerable<object[]> Indexes() => Enumerable.Range(0, All.Length).Select(index => new object[] { index });

    public IEnumerable<string> TabNames => Enumerable.Range(0, Tabs + TabsInDerived).Select(i => "T" + i);

    public IEnumerable<string> PageNames => Enumerable.Range(0, Pages).Select(i => "P" + i);

    /// <summary>The page of the selected tab, "" for none.</summary>
    public string SelectedPage
    {
        get
        {
            int index = Enumerable.Range(0, TabsInComponent).Select(i => "In" + i).Concat(TabNames).ToList().IndexOf(Selected);
            return index >= 0 && index < Pages ? "P" + index : "";
        }
    }

    /// <summary>Adds the components to a project made from the Forms template, replacing the ones of an earlier case.</summary>
    /// <returns>Base and Derived.</returns>
    public (ComponentSave Base, ComponentSave Derived) AddTo(GumProjectSave project)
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
        return (baseComponent, derived);
    }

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

    private static InstanceSave AddInstance(ComponentSave owner, string name, string type)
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
