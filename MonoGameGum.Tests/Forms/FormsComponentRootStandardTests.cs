using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Forms component built by name keeps its root standard's runtime and renderable whatever its behavior:
/// a Text root is a TextRuntime, a Sprite root draws its Sprite, a Container root keeps its runtime.
/// </summary>
public class FormsComponentRootStandardTests : BaseTestClass
{
    // Every behavior FormsUtilities.RegisterFromFileFormRuntimeDefaults registers, with the control it creates.
    // ComboBox, PasswordBox, Slider, TextBox and Window are left out: they throw on a visual without their named
    // children, whatever the root.
    private static readonly (string Behavior, string Control)[] Behaviors =
    [
        (StandardFormsBehaviorNames.ButtonBehaviorName, "Button"),
        (StandardFormsBehaviorNames.CheckBoxBehaviorName, "CheckBox"),
        (StandardFormsBehaviorNames.ColorPickerBehaviorName, "ColorPicker"),
        (StandardFormsBehaviorNames.DialogBoxBehaviorName, "DialogBox"),
        (StandardFormsBehaviorNames.ExpanderBehaviorName, "Expander"),
        (StandardFormsBehaviorNames.ItemsControlBehaviorName, "ItemsControl"),
        (StandardFormsBehaviorNames.LabelBehaviorName, "Label"),
        (StandardFormsBehaviorNames.ListBoxBehaviorName, "ListBox"),
        (StandardFormsBehaviorNames.ListBoxItemBehaviorName, "ListBoxItem"),
        (StandardFormsBehaviorNames.MenuBehaviorName, "Menu"),
        (StandardFormsBehaviorNames.MenuItemBehaviorName, "MenuItem"),
        (StandardFormsBehaviorNames.PanelBehaviorName, "Panel"),
        (StandardFormsBehaviorNames.ProgressBarBehaviorName, "ProgressBar"),
        (StandardFormsBehaviorNames.RadioButtonBehaviorName, "RadioButton"),
        (StandardFormsBehaviorNames.ScrollBarBehaviorName, "ScrollBar"),
        (StandardFormsBehaviorNames.ScrollViewerBehaviorName, "ScrollViewer"),
        (StandardFormsBehaviorNames.SplitterBehaviorName, "Splitter"),
        (StandardFormsBehaviorNames.StackPanelBehaviorName, "StackPanel"),
        (StandardFormsBehaviorNames.TabControlBehaviorName, "TabControl"),
        (StandardFormsBehaviorNames.TabItemBehaviorName, "TabItem"),
        (StandardFormsBehaviorNames.TabPageBehaviorName, "TabPage"),
        (StandardFormsBehaviorNames.ToggleBehaviorName, "ToggleButton"),
        (StandardFormsBehaviorNames.TooltipBehaviorName, "Tooltip"),
        (StandardFormsBehaviorNames.UserControlBehaviorName, "UserControl"),
    ];

    public static TheoryData<string, string, string> BehaviorsByRoot()
    {
        TheoryData<string, string, string> data = new();
        foreach ((string behavior, string control) in Behaviors)
        {
            foreach (string root in new[] { "Container", "Text", "Sprite" })
            {
                data.Add(behavior, control, root);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(BehaviorsByRoot))]
    public void ByName_KeepsRootStandard_AndCreatesControl(string behavior, string control, string root)
    {
        VariableSave value = root switch
        {
            "Text" => Authored("Text", "string", "hello"),
            "Sprite" => Authored("Red", "int", 40),
            _ => Authored("ClipsChildren", "bool", true),
        };

        GraphicalUiElement visual = Build(root, behavior, value);

        FrameworkElement forms = ((InteractiveGue)visual).FormsControlAsObject.ShouldBeAssignableTo<FrameworkElement>()!;
        forms.GetType().Name.ShouldBe(control);
        forms.Visual.ShouldBeSameAs(visual);
        forms.IsEnabled = false;
        forms.IsEnabled.ShouldBeFalse();

        switch (root)
        {
            case "Text":
                visual.ShouldBeAssignableTo<TextRuntime>();
                visual.RenderableComponent.ShouldBeOfType<Text>().RawText.ShouldBe("hello");
                break;
            case "Sprite":
                visual.ShouldNotBeAssignableTo<ContainerRuntime>();
                visual.RenderableComponent.ShouldBeOfType<Sprite>().Color.R.ShouldBe((byte)40);
                break;
            default:
                visual.ShouldNotBeAssignableTo<TextRuntime>();
                visual.ClipsChildren.ShouldBeTrue();
                break;
        }
    }

    // The generic runtime creates the control by reflection; the control's own exception must surface, not a
    // TargetInvocationException wrapping it.
    [Fact]
    public void ByName_TextBoxOnTextRootWithoutChildren_ThrowsControlsOwnException()
    {
        Exception exception = Should.Throw<Exception>(() =>
            Build("Text", StandardFormsBehaviorNames.TextBoxBehaviorName, Authored("Text", "string", "x")));

        exception.ShouldNotBeOfType<System.Reflection.TargetInvocationException>();
        exception.Message.ShouldContain("TextInstance");
    }

    [Fact]
    public void ByName_LabelOnTextRoot_SetsTextAndAppliesStates()
    {
        GraphicalUiElement visual = Build("Text", StandardFormsBehaviorNames.LabelBehaviorName, Authored("Text", "string", "start"));
        StateSave red = new StateSave { Name = "Red" };
        red.Variables.Add(Authored("Red", "int", 10));

        Label label = ((InteractiveGue)visual).FormsControlAsObject.ShouldBeOfType<Label>();
        label.Text.ShouldBe("start");
        label.Text = "changed";
        visual.RenderableComponent.ShouldBeOfType<Text>().RawText.ShouldBe("changed");

        visual.ApplyState(red);
        ((TextRuntime)visual).Red.ShouldBe(10);
    }

    [Fact]
    public void ByName_LabelDerivedFromTextLabel_IsTextRuntime()
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave baseLabel = new ComponentSave { Name = "BaseTextLabel", BaseType = "Text" };
        baseLabel.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.LabelBehaviorName });
        baseLabel.States.Add(new StateSave { Name = "Default", ParentContainer = baseLabel });
        ComponentSave derived = new ComponentSave { Name = "DerivedTextLabel", BaseType = "BaseTextLabel" };
        derived.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.LabelBehaviorName });
        StateSave derivedDefault = new StateSave { Name = "Default", ParentContainer = derived };
        derivedDefault.Variables.Add(Authored("Text", "string", "derived"));
        derived.States.Add(derivedDefault);
        project.Components.Add(baseLabel);
        project.Components.Add(derived);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement visual = derived.ToGraphicalUiElement();

        visual.ShouldBeAssignableTo<TextRuntime>();
        ((InteractiveGue)visual).FormsControlAsObject.ShouldBeOfType<Label>().Text.ShouldBe("derived");
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static GraphicalUiElement Build(string standard, string behavior, VariableSave value)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = standard + behavior, BaseType = standard };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(value);
        component.States.Add(defaultState);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return component.ToGraphicalUiElement();
    }

    private static string LocateRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GumFull.sln")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not locate GumFull.sln by walking up from {AppContext.BaseDirectory}.");
    }
}
