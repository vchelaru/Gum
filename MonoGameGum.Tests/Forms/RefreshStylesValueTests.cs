using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// RefreshStyles keeps what code or the player gave a Forms control when the project also authors the property, and still
/// brings a value the project changed.
/// </summary>
public class RefreshStylesValueTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // The Forms template and a screen that shows one of its controls as Control1.
    internal static GumProjectSave Project(string controlType, Action<ComponentSave, ScreenSave>? edit = null)
    {
        DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "GumFull.sln")))
        {
            directory = directory.Parent!;
        }
        GumProjectSave project = GumProjectSave.Load(Path.Combine(
            directory.FullName, "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx"), out _)!;
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Control1", BaseType = "Controls/" + controlType, ParentContainer = screen });
        project.Screens.Add(screen);
        edit?.Invoke(project.Components.Single(component => component.Name == "Controls/" + controlType), screen);
        project.Initialize();
        return project;
    }

    internal static void Author(StateSave state, string name, object value) => state.SetValue(name, value, value switch
    {
        bool => "bool",
        int => "int",
        double => "double",
        float => "float",
        _ => "string",
    });

    internal static (GraphicalUiElement Screen, T Control) Show<T>(GumProjectSave project) where T : FrameworkElement
    {
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        ElementSaveExtensions.RegisterGueInstantiation("ColoredRectangle", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new TextRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("NineSlice", () => new NineSliceRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () => new SpriteRuntime());
        GraphicalUiElement screen = project.Screens.Single(element => element.Name == "TestScreen")
            .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        return (screen, (T)((InteractiveGue)screen.GetGraphicalUiElementByName("Control1")!).FormsControlAsObject!);
    }

    // Subscribes to every public event of the control, whatever its delegate type.
    private static List<string> Record(FrameworkElement control)
    {
        List<string> raised = new List<string>();
        foreach (EventInfo info in control.GetType().GetEvents(BindingFlags.Instance | BindingFlags.Public))
        {
            // These announce the refresh itself, or are a diagnostic hook.
            if (info.Name is "BeforeRefreshStyles" or "AfterRefreshStyles" or "SelectionVisualsUpdated")
            {
                continue;
            }

            string name = info.Name;
            Action record = () => raised.Add(name);
            ParameterExpression[] parameters = info.EventHandlerType!.GetMethod("Invoke")!.GetParameters()
                .Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
            info.AddEventHandler(control, Expression.Lambda(
                info.EventHandlerType, Expression.Invoke(Expression.Constant(record)), parameters).Compile());
        }
        return raised;
    }

    public static IEnumerable<object[]> Values()
    {
        (string Control, string Property, object Authored, object FromCode)[] values =
        {
            ("CheckBox", "IsChecked", false, true),
            ("CheckBox", "IsEnabled", true, false),
            ("RadioButton", "IsChecked", false, true),
            ("ToggleButton", "IsChecked", false, true),
            ("Slider", "Value", 10.0, 60.0),
            ("Slider", "Maximum", 100.0, 200.0),
            ("ScrollBar", "Value", 10.0, 60.0),
            ("ComboBox", "SelectedIndex", 0, 1),
            ("ListBox", "SelectedIndex", 0, 1),
            ("TabControl", "SelectedIndex", 0, 1),
            ("ExpanderStandard", "IsExpanded", false, true),
            ("ListBoxItem", "IsSelected", false, true),
            ("MenuItem", "IsSelected", false, true),
        };
        foreach ((string control, string property, object authored, object fromCode) in values)
        {
            yield return new object[] { control, property, authored, fromCode, true };
            yield return new object[] { control, property, authored, fromCode, false };
        }
        yield return new object[] { "PasswordBox", "Password", "authored", "code", true };
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void ValueSetInCodeOverAnAuthoredOne_IsKeptWithoutAnEvent(
        string controlType, string property, object authored, object fromCode, bool isAuthoredInScreen)
    {
        (GraphicalUiElement screen, FrameworkElement control) = Show<FrameworkElement>(Project(controlType, (component, owner) =>
            Author(isAuthoredInScreen ? owner.DefaultState! : component.DefaultState!, isAuthoredInScreen ? "Control1." + property : property, authored)));
        if (control is ListBox or TabControl)
        {
            ((ItemsControl)control).Items.Add("a");
            ((ItemsControl)control).Items.Add("b");
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.Items.Add("a");
            comboBox.Items.Add("b");
        }
        PropertyInfo info = control.GetType().GetProperty(property)!;
        info.SetValue(control, fromCode);
        List<string> raised = Record(control);

        screen.RefreshStyles();
        control.Visual.RefreshStyles();

        info.GetValue(control).ShouldBe(fromCode);
        raised.ShouldBeEmpty();
    }

    // A value the project changed replaces one set in code, in a reload and in RefreshStyles.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AuthoredValueChanged_ReachesTheControlOnce(bool isHotReload, bool isSetInCode)
    {
        GumProjectSave project = Project("Slider", (_, screenSave) => Author(screenSave.DefaultState!, "Control1.Value", 10.0));
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        if (isSetInCode)
        {
            slider.Value = 60;
        }

        if (isHotReload)
        {
            GumProjectSave edited = Project("Slider", (_, screenSave) => Author(screenSave.DefaultState!, "Control1.Value", 20.0));
            ObjectFinder.Self.GumProjectSave = edited;
            Gum.GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default);
        }
        else
        {
            Author(project.Screens.Single(element => element.Name == "TestScreen").DefaultState!, "Control1.Value", 20.0);
            screen.RefreshStyles();
        }
        slider.Value.ShouldBe(20);

        slider.Value = 70;
        screen.RefreshStyles();
        slider.Value.ShouldBe(70);
    }

    [Fact]
    public void RefreshStylesAfterAHotReload_KeepsTheReloadedValues()
    {
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(Project("Slider",
            (_, screenSave) => Author(screenSave.DefaultState!, "Control1.X", 10f)));
        GumProjectSave edited = Project("Slider", (_, screenSave) => Author(screenSave.DefaultState!, "Control1.X", 20f));
        ObjectFinder.Self.GumProjectSave = edited;
        Gum.GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default);

        screen.RefreshStyles();

        slider.X.ShouldBe(20);
    }

    [Fact]
    public void ComponentValueChanged_DoesNotReplaceWhatTheScreenAuthorsOrCodeSet()
    {
        GumProjectSave project = Project("Slider", (component, screenSave) =>
        {
            Author(component.DefaultState!, "Value", 10.0);
            Author(screenSave.DefaultState!, "Control1.Value", 20.0);
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        slider.Value.ShouldBe(20);
        StateSave componentState = project.Components.Single(component => component.Name == "Controls/Slider").DefaultState!;

        Author(componentState, "Value", 30.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(20);

        slider.Value = 60;
        Author(componentState, "Value", 40.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(60);
    }

    // The screen picks a category state of the control's component, and the state holds the value.
    [Fact]
    public void ValueFromACategoryState_IsKeptUntilTheStateChanges()
    {
        StateSave picked = new StateSave { Name = "Loud" };
        GumProjectSave project = Project("Slider", (component, screenSave) =>
        {
            picked.ParentContainer = component;
            Author(picked, "Value", 30.0);
            StateSaveCategory category = new StateSaveCategory { Name = "Volume" };
            category.States.Add(picked);
            component.Categories.Add(category);
            screenSave.DefaultState!.SetValue("Control1.VolumeState", "Loud", "Volume");
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        slider.Value.ShouldBe(30);

        slider.Value = 60;
        screen.RefreshStyles();
        slider.Value.ShouldBe(60);

        Author(picked, "Value", 40.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(40);
    }

    [Fact]
    public void ValueFromACategoryStateAppliedInCode_IsKept()
    {
        GumProjectSave project = Project("Slider", (_, screenSave) =>
        {
            Author(screenSave.DefaultState!, "Control1.Value", 10.0);
            StateSave loud = new StateSave { Name = "Loud", ParentContainer = screenSave };
            Author(loud, "Control1.Value", 30.0);
            StateSaveCategory category = new StateSaveCategory { Name = "Volume" };
            category.States.Add(loud);
            screenSave.Categories.Add(category);
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);

        screen.SetProperty("VolumeState", "Loud");
        screen.RefreshStyles();

        slider.Value.ShouldBe(30);
    }

    // Control1.Value follows a variable of a Styles component, and Reader.X reads the live slider.
    [Fact]
    public void ValueFromAVariableReference_IsKeptUntilTheReferenceGivesAnotherOne()
    {
        GumExpressionService.Initialize();
        ComponentSave styles = new ComponentSave { Name = "TestStyles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        Author(styles.DefaultState!, "Width", 10f);
        GumProjectSave project = Project("Slider", (_, screenSave) =>
        {
            screenSave.Instances.Add(new InstanceSave { Name = "Reader", BaseType = "Container", ParentContainer = screenSave });
            foreach ((string instance, string row) in new[]
                { ("Control1", "Value = Components/TestStyles.Width"), ("Reader", "X = Control1.Value") })
            {
                VariableListSave<string> rows = new VariableListSave<string> { Name = instance + ".VariableReferences", Type = "string" };
                rows.Value.Add(row);
                screenSave.DefaultState!.VariableLists.Add(rows);
            }
        });
        project.Components.Add(styles);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        project.ApplyAllVariableReferences();
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        GraphicalUiElement reader = screen.GetGraphicalUiElementByName("Reader")!;
        (slider.Value, reader.X).ShouldBe((10, 10));

        slider.Value = 60;
        reader.X.ShouldBe(60);
        project.ApplyAllVariableReferences();
        screen.RefreshStyles();
        (slider.Value, reader.X).ShouldBe((60, 60));

        Author(styles.DefaultState!, "Width", 20f);
        project.ApplyAllVariableReferences();
        screen.RefreshStyles();
        (slider.Value, reader.X).ShouldBe((20, 20));
    }
}
