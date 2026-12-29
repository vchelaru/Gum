using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Every Forms property of a standard behavior that changes what a running game draws previews the same way on
/// the tool canvas (#8741). Each case sets one non-default value on an instance of the Standard theme's control
/// and checks what the canvas shows against the value the runtime control writes, traced from the cited source
/// line. The catalog test makes a new FormsProperty pick a side: a case here, or an entry saying why it draws
/// nothing (or why the canvas cannot follow it yet).
/// </summary>
public class FormsPropertyCanvasPreviewTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public FormsPropertyCanvasPreviewTests()
    {
        GumExpressionService.Initialize();
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new StateSelectionCanvasHarness.RecordingRenderable()
                : null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        base.Dispose();
    }

    /// <summary>
    /// One authored value and what the runtime draws for it. <paramref name="Driven"/> is a variable of the control
    /// (Child.Property, or Property on the control itself). A state variable (*State) is read from the materialized state, any
    /// other variable from the canvas.
    /// </summary>
    public sealed record PreviewCase(string Behavior, string Component, string Property, string Type, object Value, string Driven, object Expected, string Runtime,
        string? AlsoProperty = null, object? AlsoValue = null)
    {
        public override string ToString() => $"{Behavior}.{Property}={Value} -> {Driven}={Expected}";
    }

    private static readonly PreviewCase[] Cases =
    {
        new("ButtonBehavior", "ButtonStandard", "IsEnabled", "bool", false, "ButtonCategoryState", "Disabled", "Button.cs:107"),
        new("CheckBoxBehavior", "CheckBox", "IsEnabled", "bool", false, "CheckBoxCategoryState", "DisabledOff", "CheckBox.cs:27"),
        new("CheckBoxBehavior", "CheckBox", "IsChecked", "bool", true, "CheckBoxCategoryState", "EnabledOn", "CheckBox.cs:27"),
        new("ComboBoxBehavior", "ComboBox", "IsEnabled", "bool", false, "ComboBoxCategoryState", "Disabled", "ComboBox.cs:1419"),
        new("ExpanderBehavior", "ExpanderStandard", "IsEnabled", "bool", false, "ExpanderCategoryState", "DisabledCollapsed", "Expander.cs:157"),
        new("ExpanderBehavior", "ExpanderStandard", "IsExpanded", "bool", true, "ContentContainer.Visible", true, "Expander.cs:39"),
        new("ItemsControlBehavior", "ItemsControl", "IsEnabled", "bool", false, "ItemsControlCategoryState", "Disabled", "ItemsControl.cs:1260 (UpdateState)"),
        new("ItemsControlBehavior", "ItemsControl", "Orientation", "Orientation", "Horizontal", "InnerPanelInstance.ChildrenLayout", ChildrenLayout.LeftToRightStack, "ItemsControl.cs:221"),
        new("ItemsControlBehavior", "ItemsControl", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Visible", "VerticalScrollBarInstance.Visible", true, "ScrollViewer.cs:1466"),
        new("ListBoxBehavior", "ListBox", "IsEnabled", "bool", false, "ListBoxCategoryState", "Disabled", "ListBox.cs:1833"),
        new("ListBoxBehavior", "ListBox", "Orientation", "Orientation", "Horizontal", "InnerPanelInstance.ChildrenLayout", ChildrenLayout.LeftToRightStack, "ItemsControl.cs:221"),
        new("ListBoxBehavior", "ListBox", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Visible", "VerticalScrollBarInstance.Visible", true, "ScrollViewer.cs:1466"),
        new("ListBoxItemBehavior", "ListBoxItem", "IsEnabled", "bool", false, "ListBoxItemCategoryState", "Disabled", "ListBoxItem.cs:295"),
        new("MenuBehavior", "Menu", "IsEnabled", "bool", false, "MenuCategoryState", "Disabled", "Menu.cs:78"),
        new("MenuItemBehavior", "MenuItem", "IsEnabled", "bool", false, "MenuItemCategoryState", "Disabled", "MenuItem.cs:1772"),
        new("PasswordBoxBehavior", "PasswordBox", "IsEnabled", "bool", false, "PasswordBoxCategoryState", "Disabled", "TextBoxBase.cs:1402"),
        new("PasswordBoxBehavior", "PasswordBox", "Placeholder", "string", "Type here", "PlaceholderTextInstance.Text", "Type here", "TextBoxBase.cs:355"),
        new("ProgressBarBehavior", "ProgressBar", "Value", "double", 30.0, "IndicatorInstance.Width", 30f, "ProgressBar.cs:70"),
        new("ProgressBarBehavior", "ProgressBar", "Minimum", "double", -100.0, "IndicatorInstance.Width", 50f, "ProgressBar.cs:70"),
        new("RadioButtonBehavior", "RadioButton", "IsEnabled", "bool", false, "RadioButtonCategoryState", "DisabledOff", "RadioButton.cs:115"),
        new("RadioButtonBehavior", "RadioButton", "IsChecked", "bool", true, "RadioButtonCategoryState", "EnabledOn", "RadioButton.cs:115"),
        new("ScrollBarBehavior", "ScrollBar", "Orientation", "Orientation", "Horizontal", "OrientationCategoryState", "Horizontal", "ScrollBar.cs:636"),
        new("ScrollViewerBehavior", "ScrollViewer", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Hidden", "VerticalScrollBarInstance.Visible", false, "ScrollViewer.cs:1751",
            AlsoProperty: "HorizontalScrollBarVisibility", AlsoValue: "Hidden"),
        new("ScrollViewerBehavior", "ScrollViewer", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Visible", "ScrollBarVisibilityState", "VerticalScrollVisible", "ScrollViewer.cs:1751"),
        new("ScrollViewerBehavior", "ScrollViewer", "HorizontalScrollBarVisibility", "ScrollBarVisibility", "Visible", "ScrollBarVisibilityState", "HorizontalScrollVisible", "ScrollViewer.cs:1751"),
        new("ScrollViewerBehavior", "ScrollViewer", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Visible", "ScrollBarVisibilityState", "BothScrollVisible", "ScrollViewer.cs:1751",
            AlsoProperty: "HorizontalScrollBarVisibility", AlsoValue: "Visible"),
        new("ScrollViewerBehavior", "ScrollViewer", "HorizontalScrollBarVisibility", "ScrollBarVisibility", "Hidden", "ScrollBarVisibilityState", "VerticalScrollVisible", "ScrollViewer.cs:1544",
            AlsoProperty: "VerticalScrollBarVisibility", AlsoValue: "Visible"),
        new("SliderBehavior", "Slider", "Value", "double", 30.0, "ThumbInstance.X", 30f, "Slider.cs:402"),
        new("SliderBehavior", "Slider", "Minimum", "double", -100.0, "ThumbInstance.X", 50f, "Slider.cs:402"),
        new("SliderBehavior", "Slider", "Orientation", "Orientation", "Vertical", "OrientationCategoryState", "Vertical", "ThumbRangeBase.cs:678 (UpdateVisualToOrientation)"),
        new("SliderBehavior", "Slider", "Value", "double", 30.0, "ThumbInstance.Y", 70f, "Slider.cs:446",
            AlsoProperty: "Orientation", AlsoValue: "Vertical"),
        new("StackPanelBehavior", "StackPanel", "Orientation", "Orientation", "Horizontal", "ChildrenLayout", ChildrenLayout.LeftToRightStack, "StackPanel.cs Orientation setter"),
        new("StackPanelBehavior", "StackPanel", "Spacing", "float", 7f, "StackSpacing", 7f, "StackPanel.cs:34"),
        new("TextBoxBehavior", "TextBox", "IsEnabled", "bool", false, "TextBoxCategoryState", "Disabled", "TextBoxBase.cs:1402"),
        new("TextBoxBehavior", "TextBox", "TextWrapping", "TextWrapping", "Wrap", "LineModeCategoryState", "Multi", "TextBoxBase.cs:2048"),
        new("TextBoxBehavior", "TextBox", "AcceptsReturn", "bool", true, "LineModeCategoryState", "Multi", "TextBoxBase.cs:2048"),
        new("TextBoxBehavior", "TextBox", "Placeholder", "string", "Type here", "PlaceholderTextInstance.Text", "Type here", "TextBoxBase.cs:355"),
        new("TextBoxBehavior", "TextBox", "MaxNumberOfLines", "int?", 2, "TextInstance.MaxNumberOfLines", 2, "TextBox.cs:155"),
        new("ToggleBehavior", "ToggleButton", "IsEnabled", "bool", false, "ToggleCategoryState", "DisabledOff", "ToggleButton.cs:213"),
        new("ToggleBehavior", "ToggleButton", "IsChecked", "bool", true, "ToggleCategoryState", "EnabledOn", "ToggleButton.cs:213"),
        new("TreeViewBehavior", "TreeView", "IsEnabled", "bool", false, "TreeViewCategoryState", "Disabled", "FrameworkElement.cs:732 (UpdateState)"),
    };

    /// <summary>Previewed by a dedicated test class that needs more setup than one instance.</summary>
    private static readonly Dictionary<string, string> CoveredElsewhere = new()
    {
        ["ProgressBarBehavior.Maximum"] = nameof(ThemeRangePreviewTests),
        ["SliderBehavior.Maximum"] = nameof(ThemeRangePreviewTests),
        ["TabControlBehavior.SelectedIndex"] = nameof(ThemeTabControlPreviewTests),
    };

    /// <summary>Runtime behavior only: nothing the control draws changes with the value.</summary>
    private static readonly Dictionary<string, string> NoVisualEffect = new()
    {
        ["*.ToolTip"] = "a tooltip shows only on hover",
        ["*.IsEnabled"] = "allowed only when the Standard component has no Disabled state (checked below)",
        ["ItemsControlBehavior.HorizontalScrollBarVisibility"] = "no shipped ItemsControl has a horizontal scroll bar",
        ["ListBoxBehavior.HorizontalScrollBarVisibility"] = "no shipped ListBox has a horizontal scroll bar",
        ["ListBoxBehavior.FrameworkElementTemplate"] = "builds the items a game adds; a ListBox in the tool has none",
        ["PasswordBoxBehavior.AcceptsReturn"] = "the PasswordBox component has no line mode category",
        ["PasswordBoxBehavior.TextWrapping"] = "the PasswordBox component has no line mode category",
        ["PasswordBoxBehavior.IsReadOnly"] = "input only",
        ["PasswordBoxBehavior.AcceptsTab"] = "input only",
        ["PasswordBoxBehavior.MaxLength"] = "input only",
        ["TextBoxBehavior.IsReadOnly"] = "input only (caret hidden while focused, never in the tool)",
        ["TextBoxBehavior.AcceptsTab"] = "input only",
        ["TextBoxBehavior.MaxLength"] = "input only",
        ["RadioButtonBehavior.GroupName"] = "input only",
        ["ScrollBarBehavior.SmallChange"] = "input only",
        ["ScrollBarBehavior.LargeChange"] = "input only",
        ["ScrollViewerBehavior.SmallChange"] = "input only",
        ["ScrollViewerBehavior.LargeChange"] = "input only",
        ["SliderBehavior.SmallChange"] = "input only",
        ["SliderBehavior.LargeChange"] = "input only",
        ["SliderBehavior.TicksFrequency"] = "snaps only values set through input (Slider.ApplyValueConsideringSnapping), not Value",
        ["SliderBehavior.IsSnapToTickEnabled"] = "snaps only values set through input (Slider.ApplyValueConsideringSnapping), not Value",
        ["SplitterBehavior.ResizeBehavior"] = "input only",
        ["WindowBehavior.ResizeMode"] = "input only (border cursors, Window.cs:235)",
    };

    /// <summary>The runtime draws the value but the canvas does not follow it yet.</summary>
    private static readonly Dictionary<string, string> KnownGaps = new()
    {
        ["ScrollBarBehavior.Value"] = "the thumb is placed in pixels from the live track and thumb sizes (ScrollBar.cs:428), which a tool-only reference cannot read",
        ["ScrollBarBehavior.Minimum"] = "see ScrollBarBehavior.Value",
        ["ScrollBarBehavior.Maximum"] = "see ScrollBarBehavior.Value",
        ["ScrollBarBehavior.IsEnabled"] = "the runtime disables the up and down buttons (ScrollBar.cs:587); no reference reaches nested controls",
        ["SliderBehavior.IsEnabled"] = "the runtime disables the thumb (ThumbRangeBase.cs:146); no reference reaches nested controls",
        ["TabItemBehavior.IsEnabled"] = "the behavior's reference sets Selected/Unselected so TabItem components made before the interaction states keep previewing; a reference cannot fall back from DisabledOn to Selected the way TabItem.UpdateState does",
        ["TextBoxBehavior.MaxLettersToShow"] = "TextInstance.MaxLettersToShow (TextBox.cs:129) is not exposed and has no reference",
    };

    public static IEnumerable<object[]> CaseData => Cases.Select(item => new object[] { item });

    [Theory]
    [MemberData(nameof(CaseData))]
    public void Canvas_FormsPropertyOnInstance_PreviewsLikeRuntime(PreviewCase c)
    {
        GumProjectSave project = LoadStandard();
        ScreenSave screen = new ScreenSave { Name = "PreviewScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Ctrl", BaseType = "Controls/" + c.Component, ParentContainer = screen });
        state.Variables.Add(new VariableSave { Type = c.Type, Name = "Ctrl." + c.Property, Value = c.Value, SetsValue = true });
        if (c.AlsoProperty != null)
        {
            state.Variables.Add(new VariableSave { Type = c.Type, Name = "Ctrl." + c.AlsoProperty, Value = c.AlsoValue, SetsValue = true });
        }
        project.Screens.Add(screen);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        if (c.Driven.EndsWith("State"))
        {
            state.GetValue("Ctrl." + c.Driven).ShouldBe(c.Expected, c.Runtime);
            return;
        }
        GraphicalUiElement control = root.GetGraphicalUiElementByName("Ctrl")!;
        string[] parts = c.Driven.Split('.');
        GraphicalUiElement owner = parts.Length == 1 ? control : control.GetGraphicalUiElementByName(parts[0])!;
        System.Reflection.PropertyInfo? property = owner.GetType().GetProperty(parts[^1]);
        if (property == null)
        {
            // The test renderables hold no text. A text property reaches the canvas as the component's exposed
            // variable named like the Forms property, so check that route and the value it carries.
            ComponentSave component = project.Components.Single(item => item.Name == "Controls/" + c.Component);
            component.DefaultState!.Variables.Single(item => item.ExposedAsName == c.Property).Name.ShouldBe(c.Driven);
            state.GetValue("Ctrl." + c.Property).ShouldBe(c.Expected, c.Runtime);
            return;
        }
        property.GetValue(owner).ShouldBe(c.Expected, c.Runtime);
    }

    /// <summary>
    /// The base component sets the property and the instance stores another state: the canvas picks what a game shows
    /// (StoredCategoryStateOnInstanceTests in MonoGameGum.Tests has the same cases). Null keeps the stored state.
    /// </summary>
    [Theory]
    [InlineData("CheckBox", "IsChecked", "bool", true, "CheckBoxCategory", "EnabledOff", "EnabledOn")]
    [InlineData("ToggleButton", "IsChecked", "bool", true, "ToggleCategory", "EnabledOff", "EnabledOn")]
    [InlineData("TextBox", "IsEnabled", "bool", false, "TextBoxCategory", "Enabled", "Disabled")]
    [InlineData("ScrollViewer", "VerticalScrollBarVisibility", "ScrollBarVisibility", "Visible", "ScrollBarVisibility", "NoScrollBar", "VerticalScrollVisible")]
    [InlineData("TextBox", "AcceptsReturn", "bool", true, "LineModeCategory", "Single", null)]
    [InlineData("ScrollBar", "Orientation", "Orientation", "Horizontal", "OrientationCategory", "Vertical", null)]
    [InlineData("TreeView", "IsEnabled", "bool", false, "TreeViewCategory", "Enabled", null)]
    public void Canvas_BaseSetsThePropertyAndInstanceStoresAnotherState_PicksWhatAGameShows(string component, string property,
        string type, object value, string category, string stored, string? expected)
    {
        GumProjectSave project = LoadStandard();
        project.Components.Single(item => item.Name == "Controls/" + component).DefaultState!.Variables
            .Add(new VariableSave { Type = type, Name = property, Value = value, SetsValue = true });
        ScreenSave screen = new ScreenSave { Name = "PreviewScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Ctrl", BaseType = "Controls/" + component, ParentContainer = screen });
        state.Variables.Add(new VariableSave { Type = category, Name = $"Ctrl.{category}State", Value = stored, SetsValue = true });
        project.Screens.Add(screen);

        StateSave picked = BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, selectedState: null);

        picked.Variables.SingleOrDefault(item => item.Name == $"Ctrl.{category}State")?.Value.ShouldBe(expected);
        picked.Variables.Any(item => item.Name == $"Ctrl.{category}State").ShouldBe(expected != null);
    }

    /// <summary>
    /// As above, but a selected state of the screen stores the state: a game applies it after creating the control, so it
    /// shows.
    /// </summary>
    [Theory]
    [InlineData("CheckBox", "IsChecked", "bool", true, "CheckBoxCategory", "EnabledOff")]
    [InlineData("TextBox", "IsEnabled", "bool", false, "TextBoxCategory", "Enabled")]
    public void Canvas_BaseSetsThePropertyAndSelectedStateStoresAnotherState_KeepsTheStoredState(string component, string property,
        string type, object value, string category, string stored)
    {
        GumProjectSave project = LoadStandard();
        project.Components.Single(item => item.Name == "Controls/" + component).DefaultState!.Variables
            .Add(new VariableSave { Type = type, Name = property, Value = value, SetsValue = true });
        ScreenSave screen = new ScreenSave { Name = "PreviewScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Ctrl", BaseType = "Controls/" + component, ParentContainer = screen });
        StateSave lit = new StateSave { Name = "Lit", ParentContainer = screen };
        lit.Variables.Add(new VariableSave { Type = category, Name = $"Ctrl.{category}State", Value = stored, SetsValue = true });
        StateSaveCategory mode = new StateSaveCategory { Name = "ModeCategory" };
        mode.States.Add(lit);
        screen.Categories.Add(mode);
        project.Screens.Add(screen);

        StateSave picked = BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, lit);

        picked.Variables.ShouldNotContain(item => item.Name == $"Ctrl.{category}State");
    }

    /// <summary>
    /// An Auto bar shows at runtime only when the content overflows, which the canvas does not measure, so it
    /// previews the content that fits: no bar, and the content area gets the bar's space.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Hidden")]
    public void Canvas_ScrollViewerWithAutoScrollBar_ShowsNoBar(string? horizontal)
    {
        GumProjectSave project = LoadStandard();
        ScreenSave screen = new ScreenSave { Name = "PreviewScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Ctrl", BaseType = "Controls/ScrollViewer", ParentContainer = screen });
        if (horizontal != null)
        {
            state.Variables.Add(new VariableSave { Type = "ScrollBarVisibility", Name = "Ctrl.HorizontalScrollBarVisibility", Value = horizontal, SetsValue = true });
        }
        project.Screens.Add(screen);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement control = StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Ctrl")!;

        control.GetGraphicalUiElementByName("VerticalScrollBarInstance")!.Visible.ShouldBeFalse();
        control.GetGraphicalUiElementByName("HorizontalScrollBarInstance")!.Visible.ShouldBeFalse();
        control.GetGraphicalUiElementByName("ClipContainerInstance")!.Width.ShouldBe(-4f);
    }

    [Fact]
    public void Catalog_EveryStandardFormsProperty_IsPreviewedOrListed()
    {
        GumProjectSave project = LoadStandard();
        HashSet<string> previewed = Cases.Select(item => $"{item.Behavior}.{item.Property}").Concat(CoveredElsewhere.Keys).ToHashSet();
        List<string> unlisted = new List<string>();

        foreach (BehaviorSave behavior in project.Behaviors)
        {
            foreach (VariableSave property in behavior.FormsProperties)
            {
                string key = $"{behavior.Name}.{property.Name}";
                if (previewed.Contains(key) || NoVisualEffect.ContainsKey(key) || KnownGaps.ContainsKey(key) || property.Name == "ToolTip")
                {
                    continue;
                }
                if (property.Name == "IsEnabled" && !HasDisabledStateOnComponents(project, behavior.Name))
                {
                    continue;
                }
                unlisted.Add(key);
            }
        }

        unlisted.ShouldBeEmpty("each needs a preview case, or a NoVisualEffect or KnownGaps entry");
    }

    private static bool HasDisabledStateOnComponents(GumProjectSave project, string behaviorName) =>
        project.Components
            .Where(component => component.Behaviors.Any(reference => reference.BehaviorName == behaviorName))
            .SelectMany(component => component.Categories)
            .SelectMany(category => category.States)
            .Any(state => state.Name.StartsWith("Disabled"));

    private static GumProjectSave LoadStandard()
    {
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), "FormsTemplate", "GumProject.gumx"));
        result.Success.ShouldBeTrue(result.ErrorMessage);
        ObjectFinder.Self.GumProjectSave = result.Project!;
        return result.Project!;
    }
}
