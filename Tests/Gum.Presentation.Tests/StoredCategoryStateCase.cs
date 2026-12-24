using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Tests.Shared;

/// <summary>
/// A Forms property and a stored category state on one control, for one test that builds it as a game does and one that
/// shows it in the tool (#9747). The control is an instance <c>Box</c> of the screen, or of a component the screen has an
/// instance <c>Row1</c> of.
/// </summary>
/// <param name="Expected">The state of <paramref name="Category"/> shown.</param>
/// <param name="Base">What the control's component sets for <paramref name="Property"/>; null for nothing.</param>
/// <param name="Instance">What the owner of Box sets for it.</param>
/// <param name="Stored">The category state the owner of Box stores.</param>
/// <param name="Exposed">What the screen sets for it through a variable the component of Row1 exposes.</param>
/// <param name="Other">Another Forms property the owner of Box sets.</param>
public sealed record StoredCategoryStateCase(string Control, string Category, string Property, string Expected,
    object? Base = null, object? Instance = null, string? Stored = null, bool IsNested = false, object? Exposed = null,
    (string Name, object Value)? Other = null)
{
    public static readonly StoredCategoryStateCase[] All =
    {
        // The property is set back to its default: the control still applies its state last.
        new("Button", "ButtonCategory", "IsEnabled", "Enabled", Base: false, Instance: true, Stored: "Highlighted", IsNested: true),
        new("ScrollViewer", "ScrollBarVisibility", "VerticalScrollBarVisibility", "NoScrollBar", Base: "Hidden", Stored: "VerticalScrollVisible"),
        // Only the setter applies these: a new value replaces the stored state, the value it already has does not.
        new("TextBox", "LineModeCategory", "TextWrapping", "Multi", Instance: "Wrap", Stored: "Single", IsNested: true),
        new("ScrollBar", "OrientationCategory", "Orientation", "Horizontal", Instance: "Horizontal", Stored: "Vertical", IsNested: true),
        new("ScrollBar", "OrientationCategory", "Orientation", "Vertical", Base: "Horizontal", Instance: "Horizontal", Stored: "Vertical", IsNested: true),
        // A text box that takes line breaks without wrapping.
        new("TextBox", "LineModeCategory", "AcceptsReturn", "MultiNoWrap", Base: true),
        new("TextBox", "LineModeCategory", "AcceptsReturn", "MultiNoWrap", Instance: true, Stored: "Multi"),
        new("TextBox", "LineModeCategory", "AcceptsReturn", "Multi", Instance: true, Other: ("TextWrapping", "Wrap")),
        // The category has no Disabled state.
        new("ScrollViewer", "ScrollViewerCategory", "IsEnabled", "Enabled", Instance: false),
        // The value the component sets beside the exposed one counts.
        new("CheckBox", "CheckBoxCategory", "IsEnabled", "DisabledOn", IsNested: true, Exposed: false, Other: ("IsChecked", true)),
        // Nothing sets the property, and the owner of the text box picked a state only a setter would replace.
        new("TextBox", "LineModeCategory", "TextWrapping", "Multi", Stored: "Multi", IsNested: true),
    };

    public static IEnumerable<object[]> Indexes() => Enumerable.Range(0, All.Length).Select(index => new object[] { index });

    /// <summary>Adds the screen to <paramref name="project"/>, and sets <see cref="Base"/> on <paramref name="control"/>.</summary>
    public ScreenSave AddTo(GumProjectSave project, ComponentSave control)
    {
        Set(control, Property, Base);
        ScreenSave screen = new ScreenSave { Name = "StoredStateScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        project.Screens.Add(screen);

        ElementSave owner = screen;
        if (IsNested)
        {
            ComponentSave row = new ComponentSave { Name = "StoredStateRow", BaseType = "Container" };
            row.States.Add(new StateSave { Name = "Default", ParentContainer = row });
            project.Components.Add(row);
            screen.Instances.Add(new InstanceSave { Name = "Row1", BaseType = row.Name, ParentContainer = screen });
            owner = row;
        }
        owner.Instances.Add(new InstanceSave { Name = "Box", BaseType = control.Name, ParentContainer = owner });
        Set(owner, $"Box.{Property}", Instance);
        Set(owner, $"Box.{Category}State", Stored);
        if (Other is { } other)
        {
            Set(owner, $"Box.{other.Name}", other.Value);
        }
        if (Exposed != null)
        {
            owner.DefaultState!.Variables.Add(new VariableSave { Name = $"Box.{Property}", Type = TypeOf(Property, Exposed), ExposedAsName = "BoxValue" });
            screen.DefaultState!.Variables.Add(new VariableSave { Name = "Row1.BoxValue", Type = TypeOf(Property, Exposed), Value = Exposed, SetsValue = true });
        }
        return screen;
    }

    private static void Set(ElementSave element, string name, object? value)
    {
        if (value != null)
        {
            element.DefaultState!.Variables.RemoveAll(item => item.Name == name);
            element.DefaultState.Variables.Add(new VariableSave { Name = name, Type = TypeOf(name.Split('.').Last(), value), Value = value, SetsValue = true });
        }
    }

    private static string TypeOf(string property, object value) =>
        value is bool ? "bool" : property.EndsWith("ScrollBarVisibility") ? "ScrollBarVisibility" : property.EndsWith("CategoryState") ? property[..^"State".Length] : property;
}
