using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// The state a game shows for an instance that stores a category state of its own while its base component sets the
/// Forms property that drives it: the control applies its own state last, whatever is stored, except for a state only a
/// property setter applies (#9717). A state of the screen applied later shows the state it stores. The Gum tool's
/// canvas follows this (StateSelectionCanvasPrecedenceTests in Gum.Presentation.Tests).
/// </summary>
public class StoredCategoryStateOnInstanceTests : FileThemeInputTestBase
{
    [Theory]
    [InlineData("Button", "ButtonCategory", "IsEnabled", false, null, "Disabled")]
    [InlineData("Button", "ButtonCategory", "IsEnabled", false, "Enabled", "Disabled")]
    [InlineData("Button", "ButtonCategory", "IsEnabled", false, "Highlighted", "Disabled")]
    [InlineData("Button", "ButtonCategory", "IsEnabled", true, "Highlighted", "Enabled")]
    [InlineData("CheckBox", "CheckBoxCategory", "IsChecked", true, null, "EnabledOn")]
    [InlineData("CheckBox", "CheckBoxCategory", "IsChecked", true, "EnabledOff", "EnabledOn")]
    [InlineData("CheckBox", "CheckBoxCategory", "IsChecked", true, "HighlightedOff", "EnabledOn")]
    [InlineData("RadioButton", "RadioButtonCategory", "IsChecked", true, "EnabledOff", "EnabledOn")]
    [InlineData("TextBox", "TextBoxCategory", "IsEnabled", false, "Enabled", "Disabled")]
    [InlineData("ToggleButton", "ToggleCategory", "IsChecked", true, "EnabledOff", "EnabledOn")]
    [InlineData("ComboBox", "ComboBoxCategory", "IsEnabled", false, "Enabled", "Disabled")]
    [InlineData("ListBox", "ListBoxCategory", "IsEnabled", false, "Enabled", "Disabled")]
    [InlineData("Slider", "SliderCategory", "IsEnabled", false, "Enabled", "Disabled")]
    [InlineData("Expander", "ExpanderCategory", "IsEnabled", false, "EnabledCollapsed", "DisabledCollapsed")]
    [InlineData("ScrollViewer", "ScrollBarVisibility", "VerticalScrollBarVisibility", "Visible", "NoScrollBar", "VerticalScrollVisible")]
    // Only the property's setter applies these two, before the instance's stored values, so the stored state stays.
    [InlineData("TextBox", "LineModeCategory", "AcceptsReturn", true, "Single", "Single")]
    [InlineData("ScrollBar", "OrientationCategory", "Orientation", "Horizontal", "Vertical", "Vertical")]
    // No Forms control applies this one.
    [InlineData("TreeView", "TreeViewCategory", "IsEnabled", false, "Focused", "Focused")]
    public void FreshLoad_BaseSetsTheFormsProperty_ShowsTheExpectedState(string control, string category,
        string property, object baseValue, string? stored, string expected)
    {
        GumProjectSave project = LoadTheme("");
        ComponentSave component = project.Components.Single(item => item.Name == ComponentName(project, control));
        StateSave componentDefault = component.DefaultState!;
        VariableSave authored = new VariableSave { Name = property, Type = baseValue is bool ? "bool" : property, Value = baseValue, SetsValue = true };
        componentDefault.Variables.Add(authored);
        try
        {
            ScreenSave screen = new ScreenSave { Name = "AloneScreen" };
            screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
            screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = component.Name, ParentContainer = screen });
            if (stored != null)
            {
                screen.DefaultState!.Variables.Add(new VariableSave { Name = $"Box.{category}State", Type = category, Value = stored, SetsValue = true });
            }
            project.Screens.Add(screen);

            // Not added to the root, so the cursor highlights nothing.
            GraphicalUiElement screenVisual = screen.ToGraphicalUiElement();

            screenVisual.GetGraphicalUiElementByName("Box")!.GetAppliedState(category).ShouldBe(expected);
        }
        finally
        {
            componentDefault.Variables.Remove(authored);
        }
    }

    [Theory]
    [InlineData("Button", "ButtonCategory", "IsEnabled", false, "Highlighted", "Disabled")]
    [InlineData("CheckBox", "CheckBoxCategory", "IsChecked", true, "EnabledOff", "EnabledOn")]
    public void ApplyingAScreenState_ThatStoresACategoryState_BaseSetsTheFormsProperty_ShowsTheStoredState(string control,
        string category, string property, bool baseValue, string stored, string expectedBefore)
    {
        GumProjectSave project = LoadTheme("");
        ComponentSave component = project.Components.Single(item => item.Name == ComponentName(project, control));
        StateSave componentDefault = component.DefaultState!;
        VariableSave authored = new VariableSave { Name = property, Type = "bool", Value = baseValue, SetsValue = true };
        componentDefault.Variables.Add(authored);
        try
        {
            ScreenSave screen = new ScreenSave { Name = "AloneScreen" };
            screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
            screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = component.Name, ParentContainer = screen });
            StateSave lit = new StateSave { Name = "Lit", ParentContainer = screen };
            lit.Variables.Add(new VariableSave { Name = $"Box.{category}State", Type = category, Value = stored, SetsValue = true });
            StateSaveCategory mode = new StateSaveCategory { Name = "ModeCategory" };
            mode.States.Add(lit);
            screen.Categories.Add(mode);
            project.Screens.Add(screen);
            GraphicalUiElement screenVisual = screen.ToGraphicalUiElement();
            GraphicalUiElement box = screenVisual.GetGraphicalUiElementByName("Box")!;
            box.GetAppliedState(category).ShouldBe(expectedBefore);

            screenVisual.ApplyState(lit);

            box.GetAppliedState(category).ShouldBe(stored);
        }
        finally
        {
            componentDefault.Variables.Remove(authored);
        }
    }

    // The canvas runs the same cases in StoredCategoryStateCanvasTests (#9747).
    [Theory]
    [MemberData(nameof(StoredCategoryStateCase.Indexes), MemberType = typeof(StoredCategoryStateCase))]
    public void FreshLoad_FormsPropertyAndStoredStateDisagree_ShowsTheExpectedState(int caseIndex)
    {
        StoredCategoryStateCase stateCase = StoredCategoryStateCase.All[caseIndex];
        GumProjectSave project = LoadTheme("");
        ComponentSave control = project.Components.Single(item => item.Name == ComponentName(project, stateCase.Control));
        // The project is shared between tests.
        List<VariableSave> controlVariables = control.DefaultState!.Variables.ToList();
        List<ComponentSave> components = project.Components.ToList();
        try
        {
            ScreenSave screen = stateCase.AddTo(project, control);

            GraphicalUiElement visual = screen.ToGraphicalUiElement();
            if (stateCase.IsSelected)
            {
                visual.ApplyState(stateCase.GetShownState(screen));
            }

            GraphicalUiElement owner = stateCase.IsNested ? visual.GetGraphicalUiElementByName("Row1")! : visual;
            owner.GetGraphicalUiElementByName("Box")!.GetAppliedState(stateCase.Category).ShouldBe(stateCase.Expected, stateCase.ToString());
        }
        finally
        {
            control.DefaultState.Variables.Clear();
            control.DefaultState.Variables.AddRange(controlVariables);
            project.Components.Clear();
            project.Components.AddRange(components);
        }
    }
}
