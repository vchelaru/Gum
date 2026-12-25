using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;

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
/// <param name="RowState">The category state a state of Row1's component stores, which the screen puts Row1 in.</param>
/// <param name="IsSelected">Whether a state of the screen, and not its Default, sets <paramref name="Exposed"/> and picks <paramref name="RowState"/>.</param>
/// <param name="PickedByRow">What a state sets for the property that the Default of Row1's component picks.</param>
/// <param name="IsThroughMiddle">Whether Row1 is in a component between, which exposes its state for the screen to pick <paramref name="RowState"/>.</param>
/// <param name="StoredInDerivedRow">The category state a component derived from the row's stores for Box; Row1 is an instance of that one.</param>
/// <param name="RowStateSets">Another Forms property the state the screen puts Row1 in sets.</param>
/// <param name="IsRowStateSetByScreen">Whether the screen sets <paramref name="RowState"/> and <paramref name="RowStateSets"/> on Row1.Box itself, with no state of the row.</param>
/// <param name="ReplacedPick">What a state sets for the property that Row1's component picks itself, and the screen's pick replaces.</param>
public sealed record StoredCategoryStateCase(string Control, string Category, string Property, string Expected,
    object? Base = null, object? Instance = null, string? Stored = null, bool IsNested = false, object? Exposed = null,
    (string Name, object Value)? Other = null, string? RowState = null, bool IsSelected = false, object? PickedByRow = null,
    bool IsThroughMiddle = false, string? StoredInDerivedRow = null,
    (string Name, object Value)? RowStateSets = null, object? ReplacedPick = null, bool IsRowStateSetByScreen = false)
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
        // A state of the row is applied after the property the row sets.
        new("TextBox", "LineModeCategory", "TextWrapping", "Single", Instance: "Wrap", IsNested: true, RowState: "Single"),
        new("TextBox", "LineModeCategory", "AcceptsReturn", "Single", Instance: true, IsNested: true, RowState: "Single"),
        new("ScrollBar", "OrientationCategory", "Orientation", "Vertical", Instance: "Horizontal", IsNested: true, RowState: "Vertical"),
        new("ScrollViewer", "ScrollBarVisibility", "VerticalScrollBarVisibility", "NoScrollBar", IsNested: true, Exposed: "Hidden",
            Other: ("HorizontalScrollBarVisibility", "Visible"), RowState: "NoScrollBar", IsSelected: true),
        // The Disabled state the exposed value gives does not exist, so the row's state stays.
        new("ScrollViewer", "ScrollViewerCategory", "IsEnabled", "Focused", Instance: true, IsNested: true, Exposed: false, RowState: "Focused"),
        // The row's Default and a state it picks disagree: the Default's own value wins.
        new("Button", "ButtonCategory", "IsEnabled", "Disabled", Instance: false, Stored: "Disabled", IsNested: true, PickedByRow: true),
        // The same with the row's state picked through two components.
        new("TextBox", "LineModeCategory", "TextWrapping", "Single", Instance: "Wrap", Stored: "Multi", IsNested: true, RowState: "Single", IsThroughMiddle: true),
        new("ScrollBar", "OrientationCategory", "Orientation", "Vertical", Instance: "Horizontal", Stored: "Horizontal", IsNested: true,
            RowState: "Vertical", IsThroughMiddle: true),
        new("Button", "ButtonCategory", "IsEnabled", "Highlighted", Instance: true, Stored: "Enabled", IsNested: true,
            RowState: "Highlighted", IsSelected: true, IsThroughMiddle: true),
        // A component derived from the row stores the state after the row's own value.
        new("TextBox", "LineModeCategory", "TextWrapping", "Single", Instance: "Wrap", IsNested: true, StoredInDerivedRow: "Single"),
        new("ScrollBar", "OrientationCategory", "Orientation", "Vertical", Instance: "Horizontal", IsNested: true, StoredInDerivedRow: "Vertical"),
        // The state the screen puts the row in sets the property beside the exposed one.
        new("CheckBox", "CheckBoxCategory", "IsChecked", "EnabledOn", IsNested: true, Exposed: true, Other: ("IsEnabled", false), RowStateSets: ("IsEnabled", true)),
        new("CheckBox", "CheckBoxCategory", "IsEnabled", "EnabledOn", IsNested: true, Exposed: true, Other: ("IsChecked", false), RowStateSets: ("IsChecked", true)),
        new("RadioButton", "RadioButtonCategory", "IsChecked", "EnabledOn", IsNested: true, Exposed: true, Other: ("IsEnabled", false), RowStateSets: ("IsEnabled", true)),
        new("RadioButton", "RadioButtonCategory", "IsEnabled", "EnabledOn", IsNested: true, Exposed: true, Other: ("IsChecked", false), RowStateSets: ("IsChecked", true)),
        new("ScrollViewer", "ScrollBarVisibility", "VerticalScrollBarVisibility", "HorizontalScrollVisible", IsNested: true, Exposed: "Hidden",
            Other: ("HorizontalScrollBarVisibility", "Hidden"), RowStateSets: ("HorizontalScrollBarVisibility", "Visible")),
        new("ScrollViewer", "ScrollBarVisibility", "HorizontalScrollBarVisibility", "VerticalScrollVisible", IsNested: true, Exposed: "Hidden",
            Other: ("VerticalScrollBarVisibility", "Hidden"), RowStateSets: ("VerticalScrollBarVisibility", "Visible")),
        // The state the screen picks replaces one the row picks itself, which has already disabled the control.
        new("Button", "ButtonCategory", "IsEnabled", "Disabled", IsNested: true, RowState: "Highlighted", ReplacedPick: false),
        new("TextBox", "TextBoxCategory", "IsEnabled", "Disabled", IsNested: true, RowState: "Highlighted", ReplacedPick: false),
        // The selected state stores the category state and changes the property, which is set after it.
        new("Button", "ButtonCategory", "IsEnabled", "Disabled", IsNested: true, RowState: "Highlighted", RowStateSets: ("IsEnabled", false), IsSelected: true),
        new("CheckBox", "CheckBoxCategory", "IsEnabled", "EnabledOn", IsNested: true, RowState: "HighlightedOff", RowStateSets: ("IsChecked", true), IsSelected: true),
        // The same with both set by the selected state itself, on the control inside the row.
        new("Button", "ButtonCategory", "IsEnabled", "Disabled", IsNested: true, RowState: "Highlighted", RowStateSets: ("IsEnabled", false), IsSelected: true,
            IsRowStateSetByScreen: true),
        // The control is disabled already, so the state's own value changes nothing.
        new("Button", "ButtonCategory", "IsEnabled", "Highlighted", Instance: false, IsNested: true, RowState: "Highlighted",
            RowStateSets: ("IsEnabled", false), IsSelected: true),
        // Nothing sets the property: its default still picks the state.
        new("Button", "ButtonCategory", "IsEnabled", "Enabled", Stored: "Highlighted"),
        new("Button", "ButtonCategory", "IsEnabled", "Enabled", Stored: "Highlighted", IsNested: true),
        new("ScrollViewer", "ScrollBarVisibility", "VerticalScrollBarVisibility", "NoScrollBar", Stored: "VerticalScrollVisible"),
    };

    public static IEnumerable<object[]> Indexes() => Enumerable.Range(0, All.Length).Select(index => new object[] { index });

    /// <summary>
    /// Every combination of what a <paramref name="control"/> with an <c>IsEnabled</c> line is given: by its component, by the
    /// owner of Box, and by the state the screen puts Row1 in. The expected state is the one a game shows.
    /// </summary>
    public static IEnumerable<StoredCategoryStateCase> GetIsEnabledCombinations(string control, string category)
    {
        object?[] values = { null, false, true };
        string?[] states = { null, "Highlighted" };
        foreach (object? onComponent in values)
        {
            foreach (object? onInstance in values)
            {
                foreach (string? stored in states)
                {
                    yield return new StoredCategoryStateCase(control, category, "IsEnabled", GetEnabledState(onInstance ?? onComponent),
                        onComponent, onInstance, stored);
                    foreach (string? rowState in states)
                    {
                        foreach (object? rowStateSets in values)
                        {
                            foreach ((bool isSelected, bool isThroughMiddle) in new[] { (false, false), (false, true), (true, false), (true, true) })
                            {
                                object before = onInstance ?? onComponent ?? true;
                                // The selected state comes after the control's own, and setting the value the control has does nothing.
                                bool keepsRowState = isSelected && rowState != null && (rowStateSets ?? before).Equals(before);
                                yield return new StoredCategoryStateCase(control, category, "IsEnabled",
                                    keepsRowState ? rowState! : GetEnabledState(rowStateSets ?? before), onComponent, onInstance, stored,
                                    IsNested: true, RowState: rowState, IsSelected: isSelected, IsThroughMiddle: isThroughMiddle,
                                    RowStateSets: rowStateSets == null ? null : ("IsEnabled", rowStateSets));
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Whether the canvas shows <see cref="RowState"/> where a game shows the control's own state: a component's category state
    /// stores it, and nothing sets the property. The canvas keeps it because a Slider's states store its thumb's state this way.
    /// </summary>
    public bool KeepsRowStateOnCanvas => RowState != null && !IsSelected && Base == null && Instance == null && RowStateSets == null &&
        (Stored != null || !IsThroughMiddle);

    private static string GetEnabledState(object? isEnabled) => isEnabled is false ? "Disabled" : "Enabled";

    /// <summary>
    /// Adds the screen to <paramref name="project"/>, and sets <see cref="Base"/> on <paramref name="control"/>.
    /// <paramref name="nameSuffix"/> tells the cases of one project apart.
    /// </summary>
    public ScreenSave AddTo(GumProjectSave project, ComponentSave control, string nameSuffix = "")
    {
        Set(control, Property, Base);
        ScreenSave screen = new ScreenSave { Name = "StoredStateScreen" + nameSuffix };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        project.Screens.Add(screen);

        ElementSave owner = screen;
        if (IsNested)
        {
            owner = AddComponent(project, "StoredStateRow" + nameSuffix, "Container");
        }
        owner.Instances.Add(new InstanceSave { Name = "Box", BaseType = control.Name, ParentContainer = owner });
        ElementSave rowHolder = screen;
        if (IsThroughMiddle)
        {
            rowHolder = AddComponent(project, "StoredStateMiddle" + nameSuffix, "Container");
            screen.Instances.Add(new InstanceSave { Name = "Middle1", BaseType = rowHolder.Name, ParentContainer = screen });
            rowHolder.DefaultState!.Variables.Add(new VariableSave { Name = "Row1.RowCategoryState", Type = "RowCategory", ExposedAsName = "MiddleRowState" });
        }
        if (IsNested)
        {
            string rowType = owner.Name;
            if (StoredInDerivedRow != null)
            {
                ComponentSave derived = AddComponent(project, "StoredStateDerivedRow" + nameSuffix, owner.Name);
                derived.Instances.Add(new InstanceSave { Name = "Box", BaseType = control.Name, DefinedByBase = true, ParentContainer = derived });
                Set(derived, $"Box.{Category}State", StoredInDerivedRow);
                rowType = derived.Name;
            }
            rowHolder.Instances.Add(new InstanceSave { Name = "Row1", BaseType = rowType, ParentContainer = rowHolder });
        }
        StateSave shown = screen.DefaultState!;
        if (IsSelected)
        {
            shown = AddState(screen, "ScreenCategory");
        }
        if (RowState != null || RowStateSets != null)
        {
            StateSave rowState = IsRowStateSetByScreen ? shown : AddState(owner, "RowCategory");
            string box = IsRowStateSetByScreen ? "Row1.Box" : "Box";
            if (RowState != null)
            {
                rowState.Variables.Add(new VariableSave { Name = $"{box}.{Category}State", Type = Category, Value = RowState, SetsValue = true });
            }
            if (RowStateSets is { } set)
            {
                rowState.Variables.Add(new VariableSave { Name = $"{box}.{set.Name}", Type = TypeOf(set.Name, set.Value), Value = set.Value, SetsValue = true });
            }
            if (ReplacedPick != null)
            {
                StateSave replaced = new StateSave { Name = "Replaced", ParentContainer = owner };
                replaced.Variables.Add(new VariableSave { Name = $"Box.{Property}", Type = TypeOf(Property, ReplacedPick), Value = ReplacedPick, SetsValue = true });
                owner.Categories.Single().States.Add(replaced);
                owner.DefaultState!.Variables.Add(new VariableSave { Name = "RowCategoryState", Type = "RowCategory", Value = replaced.Name, SetsValue = true });
            }
            if (!IsRowStateSetByScreen)
            {
                string picker = IsThroughMiddle ? "Middle1.MiddleRowState" : "Row1.RowCategoryState";
                shown.Variables.Add(new VariableSave { Name = picker, Type = "RowCategory", Value = rowState.Name, SetsValue = true });
            }
        }
        if (PickedByRow != null)
        {
            StateSave rowState = AddState(owner, "RowCategory");
            rowState.Variables.Add(new VariableSave { Name = $"Box.{Property}", Type = TypeOf(Property, PickedByRow), Value = PickedByRow, SetsValue = true });
            owner.DefaultState!.Variables.Add(new VariableSave { Name = "RowCategoryState", Type = "RowCategory", Value = rowState.Name, SetsValue = true });
        }
        Set(owner, $"Box.{Property}", Instance);
        Set(owner, $"Box.{Category}State", Stored);
        if (Other is { } other)
        {
            Set(owner, $"Box.{other.Name}", other.Value);
        }
        if (Exposed != null)
        {
            VariableSave? exposure = owner.DefaultState!.Variables.FirstOrDefault(item => item.Name == $"Box.{Property}");
            if (exposure == null)
            {
                exposure = new VariableSave { Name = $"Box.{Property}", Type = TypeOf(Property, Exposed) };
                owner.DefaultState.Variables.Add(exposure);
            }
            exposure.ExposedAsName = "BoxValue";
            shown.Variables.Add(new VariableSave { Name = "Row1.BoxValue", Type = TypeOf(Property, Exposed), Value = Exposed, SetsValue = true });
        }
        return screen;
    }

    /// <summary>The state of <paramref name="screen"/> to show.</summary>
    public StateSave GetShownState(ScreenSave screen) => IsSelected ? screen.Categories.Single().States.Single() : screen.DefaultState!;

    /// <summary>The visual of the control in <paramref name="root"/>, the screen's.</summary>
    public GraphicalUiElement GetBox(GraphicalUiElement root)
    {
        GraphicalUiElement holder = IsThroughMiddle ? root.GetGraphicalUiElementByName("Middle1")! : root;
        GraphicalUiElement owner = IsNested ? holder.GetGraphicalUiElementByName("Row1")! : holder;
        return owner.GetGraphicalUiElementByName("Box")!;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static StateSave AddState(ElementSave element, string categoryName)
    {
        StateSave state = new StateSave { Name = "Picked", ParentContainer = element };
        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        category.States.Add(state);
        element.Categories.Add(category);
        return state;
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
