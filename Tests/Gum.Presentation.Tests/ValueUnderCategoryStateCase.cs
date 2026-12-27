using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;

namespace Gum.Tests.Shared;

/// <summary>
/// A Width that every state of a Forms control's category sets too, for the tests that read it in a game, on the tool's canvas
/// and in <c>gumcli screenshot</c>, and one that checks whether the tool refuses it (#10004). Panel holds the control as <c>Inner</c> and exposes its Width as <c>InnerWidth</c>.
/// </summary>
/// <param name="ShowsOnItself">Whether a game shows the Width the control's component sets.</param>
/// <param name="ShowsOnDerived">The same for a component derived from it.</param>
/// <param name="ShowsInPanel">The same for the Width Panel sets on Inner.</param>
/// <param name="ShowsOnPanelInstance">The same for the InnerWidth a screen sets on its Panel.</param>
/// <param name="PanelSets">A Forms property Panel sets on Inner before the Width.</param>
/// <param name="IsPickUnknown">Whether the tool can't tell which state the control picks, as for a tab in no TabControl, so it
/// refuses nothing and its canvas shows the Width.</param>
public sealed record ValueUnderCategoryStateCase(string Control, string Category, bool ShowsOnItself, bool ShowsOnDerived,
    bool ShowsInPanel, bool ShowsOnPanelInstance, (string Name, object Value)? PanelSets = null, bool IsPickUnknown = false)
{
    public const float InStates = 111;
    public const float Own = 77;

    public static readonly ValueUnderCategoryStateCase[] All =
    {
        new("ButtonStandard", "ButtonCategory", false, false, false, false),
        new("ButtonStandard", "ButtonCategory", false, false, false, false, ("IsEnabled", false)),
        new("CheckBox", "CheckBoxCategory", false, false, false, false),
        new("ComboBox", "ComboBoxCategory", false, false, false, false),
        new("ExpanderStandard", "ExpanderCategory", false, false, false, false),
        new("ItemsControl", "ItemsControlCategory", false, false, false, false),
        new("ListBox", "ListBoxCategory", false, false, false, false),
        new("ListBoxItem", "ListBoxItemCategory", false, false, false, false),
        new("Menu", "MenuCategory", false, false, false, false),
        new("MenuItem", "MenuItemCategory", false, false, false, false),
        new("PasswordBox", "PasswordBoxCategory", false, false, false, false),
        new("RadioButton", "RadioButtonCategory", false, false, false, false),
        // Only a property setter applies this one and LineModeCategory, before the values of the control's owner.
        new("ScrollBar", "OrientationCategory", false, false, true, true),
        new("ScrollBar", "OrientationCategory", false, false, true, true, ("Orientation", "Horizontal")),
        new("ScrollViewer", "ScrollBarVisibility", false, false, false, false),
        new("ScrollViewer", "ScrollViewerCategory", false, false, false, false),
        new("Slider", "SliderCategory", false, false, false, false),
        new("TabItem", "TabItemCategory", false, false, false, false, IsPickUnknown: true),
        new("TabPage", "TabPageCategory", false, false, false, false, IsPickUnknown: true),
        new("TextBox", "LineModeCategory", false, false, true, true),
        new("TextBox", "LineModeCategory", false, false, true, true, ("TextWrapping", "Wrap")),
        new("TextBox", "TextBoxCategory", false, false, false, false),
        new("ToggleButton", "ToggleCategory", false, false, false, false),
        // No Forms control applies this one.
        new("TreeView", "TreeViewCategory", true, true, true, true),
    };

    public static IEnumerable<object[]> Indexes() => Enumerable.Range(0, All.Length).Select(index => new object[] { index });

    /// <summary>Adds the elements, each showing its control alone, and returns the edited one, the instance in it and the row's name.</summary>
    public List<(string Place, ElementSave Element, InstanceSave? Instance, string Row, ScreenSave Screen, bool Shows)> AddTo(GumProjectSave project)
    {
        ComponentSave control = project.Components.Single(item => item.Name == "Controls/" + Control);
        foreach (StateSave state in control.Categories.Single(item => item.Name == Category).States)
        {
            state.SetValue("Width", InStates, "float");
        }
        ComponentSave derived = AddComponent(project, "Derived", control.Name);
        foreach (InstanceSave part in control.Instances)
        {
            derived.Instances.Add(new InstanceSave { Name = part.Name, BaseType = part.BaseType, DefinedByBase = true, ParentContainer = derived });
        }
        ComponentSave panel = AddComponent(project, "Panel", "Container");
        InstanceSave inner = new InstanceSave { Name = "Inner", BaseType = control.Name, ParentContainer = panel };
        panel.Instances.Add(inner);
        if (PanelSets is { } set)
        {
            panel.DefaultState!.SetValue("Inner." + set.Name, set.Value, set.Value is bool ? "bool" : set.Name);
        }
        panel.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Width", Type = "float", ExposedAsName = "InnerWidth" });

        ScreenSave ofPanel = AddScreen(project, "OfPanel", panel.Name);
        return new()
        {
            ("itself", control, null, "Width", AddScreen(project, "OfControl", control.Name), ShowsOnItself),
            ("derived", derived, null, "Width", AddScreen(project, "OfDerived", derived.Name), ShowsOnDerived),
            ("in Panel", panel, inner, "Width", ofPanel, ShowsInPanel),
            ("in Panel, exposed", panel, null, "InnerWidth", ofPanel, ShowsInPanel),
            ("Panel instance", ofPanel, ofPanel.Instances.Single(), "InnerWidth", ofPanel, ShowsOnPanelInstance),
        };
    }

    /// <summary>
    /// Adds a screen that makes its Panel's ScrollBar horizontal through an exposed variable, before or after it sets the
    /// exposed Width. The later one of the two shows.
    /// </summary>
    public static ScreenSave AddExposedOrientationTo(GumProjectSave project, bool isWidthLast)
    {
        ScreenSave screen = All.First(item => item.Control == "ScrollBar").AddTo(project).Last().Screen;
        project.Components.Single(item => item.Name == "Panel").DefaultState!.Variables.Add(
            new VariableSave { Name = "Inner.Orientation", Type = "Orientation", ExposedAsName = "InnerOrientation" });
        List<VariableSave> values = new List<VariableSave>
        {
            new VariableSave { Name = "Box.InnerOrientation", Type = "Orientation", Value = "Horizontal", SetsValue = true },
            new VariableSave { Name = "Box.InnerWidth", Type = "float", Value = Own, SetsValue = true },
        };
        if (!isWidthLast)
        {
            values.Reverse();
        }
        screen.DefaultState!.Variables.AddRange(values);
        return screen;
    }

    /// <summary>Sets <paramref name="row"/> to <see cref="Own"/> in the Default state, as an edit of the row does.</summary>
    public static void SetOwn(ElementSave element, InstanceSave? instance, string row)
    {
        string name = instance != null ? $"{instance.Name}.{row}" : row == "InnerWidth" ? "Inner.Width" : row;
        element.DefaultState!.SetValue(name, Own, "float");
    }

    /// <summary>The visual of the control in <paramref name="screen"/>, the one a screen of <see cref="AddTo"/> builds.</summary>
    public static GraphicalUiElement GetControl(GraphicalUiElement screen) =>
        screen.GetGraphicalUiElementByName("Box.Inner") ?? screen.GetGraphicalUiElementByName("Box")!;

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static ScreenSave AddScreen(GumProjectSave project, string name, string componentName)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = componentName, ParentContainer = screen });
        project.Screens.Add(screen);
        return screen;
    }
}
