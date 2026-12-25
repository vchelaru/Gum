using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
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

    // The canvas runs the same two in StateSelectionCanvasPrecedenceTests (#9747).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreshLoad_DefaultOfAnOwnerFurtherOutStoresACategoryState_NothingSetsIsEnabled_ShowsEnabled(bool isBaseScreen)
    {
        GumProjectSave project = LoadTheme("");
        List<ScreenSave> screens = project.Screens.ToList();
        List<ComponentSave> components = project.Components.ToList();
        try
        {
            ElementSave owner = isBaseScreen ? new ScreenSave { Name = "Owner" } : new ComponentSave { Name = "Owner", BaseType = "Container" };
            owner.States.Add(new StateSave { Name = "Default", ParentContainer = owner });
            owner.Instances.Add(new InstanceSave { Name = "Play", BaseType = ComponentName(project, "Button"), ParentContainer = owner });
            ScreenSave shown = new ScreenSave { Name = "Shown" };
            shown.States.Add(new StateSave { Name = "Default", ParentContainer = shown });
            project.Screens.Add(shown);
            VariableSave stored = new VariableSave { Name = "Play.ButtonCategoryState", Type = "ButtonCategory", Value = "Pushed", SetsValue = true };
            if (owner is ScreenSave baseScreen)
            {
                project.Screens.Add(baseScreen);
                shown.BaseType = owner.Name;
                shown.Instances.Add(new InstanceSave { Name = "Play", BaseType = ComponentName(project, "Button"), DefinedByBase = true, ParentContainer = shown });
                owner.DefaultState!.Variables.Add(stored);
            }
            else
            {
                project.Components.Add((ComponentSave)owner);
                shown.Instances.Add(new InstanceSave { Name = "Row1", BaseType = owner.Name, ParentContainer = shown });
                stored.Name = "Row1." + stored.Name;
                shown.DefaultState!.Variables.Add(stored);
            }

            GraphicalUiElement visual = shown.ToGraphicalUiElement();

            visual.GetGraphicalUiElementByName(isBaseScreen ? "Play" : "Row1.Play")!.GetAppliedState("ButtonCategory").ShouldBe("Enabled");
        }
        finally
        {
            project.Screens.Clear();
            project.Screens.AddRange(screens);
            project.Components.Clear();
            project.Components.AddRange(components);
        }
    }

    [Fact]
    public void SliderStateStoresItsThumbsState_ThumbShowsIt()
    {
        GumProjectSave project = LoadTheme("");
        ScreenSave screen = new ScreenSave { Name = "SliderScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = ComponentName(project, "Slider"), ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.IsEnabled", Type = "bool", Value = false, SetsValue = true });
        screen.DefaultState.Variables.Add(new VariableSave { Name = "Box.SliderCategoryState", Type = "SliderCategory", Value = "Disabled", SetsValue = true });
        project.Screens.Add(screen);

        GraphicalUiElement root = screen.ToGraphicalUiElement();

        root.GetGraphicalUiElementByName("Box")!.GetGraphicalUiElementByName("ThumbInstance")!.GetAppliedState("ButtonCategory").ShouldBe("Disabled");
    }

    // The canvas runs the same cases in StoredCategoryStateCanvasTests (#9747).
    [Theory]
    [MemberData(nameof(StoredCategoryStateCase.Indexes), MemberType = typeof(StoredCategoryStateCase))]
    public void FreshLoad_FormsPropertyAndStoredStateDisagree_ShowsTheExpectedState(int caseIndex)
    {
        StoredCategoryStateCase stateCase = StoredCategoryStateCase.All[caseIndex];

        ShowInGame(stateCase).ShouldBe(stateCase.Expected, stateCase.ToString());
    }

    /// <summary>The state a game shows for <paramref name="stateCase"/>. The shared project is put back afterwards.</summary>
    private string? ShowInGame(StoredCategoryStateCase stateCase)
    {
        GumProjectSave project = LoadTheme("");
        ComponentSave control = project.Components.Single(item => item.Name == ComponentName(project, stateCase.Control));
        // The project is shared between tests.
        List<VariableSave> controlVariables = control.DefaultState!.Variables.ToList();
        List<ComponentSave> components = project.Components.ToList();
        List<ScreenSave> screens = project.Screens.ToList();
        try
        {
            ScreenSave screen = stateCase.AddTo(project, control);

            GraphicalUiElement visual = screen.ToGraphicalUiElement();
            if (stateCase.IsSelected)
            {
                visual.ApplyState(stateCase.GetShownState(screen));
            }

            return stateCase.GetBox(visual).GetAppliedState(stateCase.Category);
        }
        finally
        {
            control.DefaultState.Variables.Clear();
            control.DefaultState.Variables.AddRange(controlVariables);
            project.Components.Clear();
            project.Components.AddRange(components);
            project.Screens.Clear();
            project.Screens.AddRange(screens);
        }
    }
    [Theory]
    [InlineData("Button", "ButtonCategory")]
    [InlineData("TextBox", "TextBoxCategory")]
    public void EveryIsEnabledAndStoredStateCombination_ShowsTheExpectedState(string control, string category)
    {
        List<string> differences = new List<string>();
        int index = 0;
        foreach (StoredCategoryStateCase stateCase in StoredCategoryStateCase.GetIsEnabledCombinations(control, category))
        {
            if (!SweepScale.Includes(index++))
            {
                continue;
            }
            string? expected = stateCase.Expected;
            string? shown = ShowInGame(stateCase);
            if (shown != expected)
            {
                differences.Add($"{shown} instead of {expected}: {stateCase}");
            }
        }

        differences.ShouldBeEmpty();
    }
}
