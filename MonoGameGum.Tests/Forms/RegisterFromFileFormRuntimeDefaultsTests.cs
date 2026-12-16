using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class RegisterFromFileFormRuntimeDefaultsTests : BaseTestClass
{
    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void RootButtonComponent_WiresFormsControlAndAppliesToolTip()
    {
        BehaviorSave buttonBehavior = new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName };
        buttonBehavior.FormsProperties.Add(new VariableSave { Type = "string", Name = "ToolTip" });

        ComponentSave buttonComponent = new ComponentSave { Name = "ButtonComponent" };
        StateSave buttonDefaultState = new StateSave { Name = "Default", ParentContainer = buttonComponent };
        buttonDefaultState.Variables.Add(new VariableSave
        {
            Type = "string",
            Name = "ToolTip",
            Value = "Click me",
            SetsValue = true
        });
        buttonComponent.States.Add(buttonDefaultState);
        buttonComponent.Behaviors.Add(new ElementBehaviorReference { BehaviorName = buttonBehavior.Name });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(buttonComponent);
        project.Behaviors.Add(buttonBehavior);
        ObjectFinder.Self.GumProjectSave = project;

        FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        // The Forms-behavior component is itself the root passed to ToGraphicalUiElement
        // (as GumPreview does when previewing a component directly), not a child instance.
        InteractiveGue buttonVisual = buttonComponent.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false)
            .ShouldBeAssignableTo<InteractiveGue>();

        Button button = buttonVisual.FormsControlAsObject.ShouldBeOfType<Button>();
        button.ToolTip.ShouldBe("Click me");
    }

    [Fact]
    public void ScreenWithButtonInstance_WiresFormsControlAndAppliesToolTip()
    {
        BehaviorSave buttonBehavior = new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName };
        buttonBehavior.FormsProperties.Add(new VariableSave { Type = "string", Name = "ToolTip" });

        ComponentSave buttonComponent = new ComponentSave { Name = "ButtonComponent" };
        StateSave buttonDefaultState = new StateSave { Name = "Default", ParentContainer = buttonComponent };
        buttonDefaultState.Variables.Add(new VariableSave
        {
            Type = "string",
            Name = "ToolTip",
            Value = "Click me",
            SetsValue = true
        });
        buttonComponent.States.Add(buttonDefaultState);
        buttonComponent.Behaviors.Add(new ElementBehaviorReference { BehaviorName = buttonBehavior.Name });

        ScreenSave screen = new ScreenSave { Name = "ButtonScreen" };
        InstanceSave buttonInstance = new InstanceSave
        {
            Name = "ButtonInstance",
            BaseType = buttonComponent.Name,
            ParentContainer = screen
        };
        screen.Instances.Add(buttonInstance);
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(buttonComponent);
        project.Behaviors.Add(buttonBehavior);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        InteractiveGue buttonVisual = screenVisual.Children.OfType<InteractiveGue>().ShouldHaveSingleItem();

        Button button = buttonVisual.FormsControlAsObject.ShouldBeOfType<Button>();
        button.ToolTip.ShouldBe("Click me");
    }

    // The runtime picks the Forms control from the behavior alone; the component carries no category.
    [Theory]
    [InlineData("ButtonBehavior", "DefaultFromFileButtonRuntime")]
    [InlineData("CheckBoxBehavior", "DefaultFromFileCheckBoxRuntime")]
    [InlineData("ColorPickerBehavior", "DefaultFromFileColorPickerRuntime")]
    [InlineData("ComboBoxBehavior", "DefaultFromFileComboBoxRuntime")]
    [InlineData("DialogBoxBehavior", "DefaultFromFileDialogBoxRuntime")]
    [InlineData("ExpanderBehavior", "DefaultFromFileExpanderRuntime")]
    [InlineData("ItemsControlBehavior", "DefaultFromFileItemsControlRuntime")]
    [InlineData("LabelBehavior", "DefaultFromFileLabelRuntime")]
    [InlineData("ListBoxBehavior", "DefaultFromFileListBoxRuntime")]
    [InlineData("ListBoxItemBehavior", "DefaultFromFileListBoxItemRuntime")]
    [InlineData("MenuBehavior", "DefaultFromFileMenuRuntime")]
    [InlineData("MenuItemBehavior", "DefaultFromFileMenuItemRuntime")]
    [InlineData("PanelBehavior", "DefaultFromFilePanelRuntime")]
    [InlineData("PasswordBoxBehavior", "DefaultFromFilePasswordBoxRuntime")]
    [InlineData("ProgressBarBehavior", "DefaultFromFileProgressBarRuntime")]
    [InlineData("RadioButtonBehavior", "DefaultFromFileRadioButtonRuntime")]
    [InlineData("ScrollBarBehavior", "DefaultFromFileScrollBarRuntime")]
    [InlineData("ScrollViewerBehavior", "DefaultFromFileScrollViewerRuntime")]
    [InlineData("SliderBehavior", "DefaultFromFileSliderRuntime")]
    [InlineData("SplitterBehavior", "DefaultFromFileSplitterRuntime")]
    [InlineData("StackPanelBehavior", "DefaultFromFileStackPanelRuntime")]
    [InlineData("TabControlBehavior", "DefaultFromFileTabControlRuntime")]
    [InlineData("TabItemBehavior", "DefaultFromFileTabItemRuntime")]
    [InlineData("TabPageBehavior", "DefaultFromFileTabPageRuntime")]
    [InlineData("TextBoxBehavior", "DefaultFromFileTextBoxRuntime")]
    [InlineData("ToggleBehavior", "DefaultFromFileToggleButtonRuntime")]
    [InlineData("TooltipBehavior", "DefaultFromFileTooltipRuntime")]
    [InlineData("UserControlBehavior", "DefaultFromFileUserControlRuntime")]
    [InlineData("WindowBehavior", "DefaultFromFileWindowRuntime")]
    public void BehaviorWithNoCategory_RegistersItsFromFileRuntime(string behaviorName, string runtimeTypeName)
    {
        GraphicalUiElement visual = RegisterAndCreate(categoryName: null, behaviorName);

        visual.GetType().Name.ShouldBe(runtimeTypeName);
    }

    // Projects created before behaviors marked ComboBox and Label by a category; they still load.
    [Theory]
    [InlineData("ComboBoxCategory", "DefaultFromFileComboBoxRuntime")]
    [InlineData("LabelCategory", "DefaultFromFileLabelRuntime")]
    public void LegacyCategoryWithNoBehavior_RegistersItsFromFileRuntime(string categoryName, string runtimeTypeName)
    {
        GraphicalUiElement visual = RegisterAndCreate(categoryName, behaviorName: null);

        visual.GetType().Name.ShouldBe(runtimeTypeName);
    }

    [Theory]
    [InlineData("ComboBoxCategory", "ListBoxBehavior", "DefaultFromFileListBoxRuntime")]
    [InlineData("LabelCategory", "ListBoxBehavior", "DefaultFromFileListBoxRuntime")]
    // A ScrollBar from a project made before ScrollBarBehavior dropped its empty ScrollBarCategory.
    [InlineData("ScrollBarCategory", "ScrollBarBehavior", "DefaultFromFileScrollBarRuntime")]
    public void CategoryAndBehavior_BehaviorDecides(string categoryName, string behaviorName, string runtimeTypeName)
    {
        GraphicalUiElement visual = RegisterAndCreate(categoryName, behaviorName);

        visual.GetType().Name.ShouldBe(runtimeTypeName);
    }

    private static GraphicalUiElement RegisterAndCreate(string? categoryName, string? behaviorName)
    {
        ComponentSave component = new ComponentSave { Name = "ControlComponent", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        GumProjectSave project = new GumProjectSave();
        if (categoryName != null)
        {
            component.Categories.Add(new StateSaveCategory { Name = categoryName });
        }
        if (behaviorName != null)
        {
            component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behaviorName });
            project.Behaviors.Add(new BehaviorSave { Name = behaviorName });
        }
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;

        FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return ElementSaveExtensions.CreateGueForElement(component, fullInstantiation: false);
    }
}
