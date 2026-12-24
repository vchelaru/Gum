using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;
using static MonoGameGum.Tests.Forms.RefreshStylesValueTests;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// RefreshStyles shows what the project gives a Forms control when code set nothing: the value of the outermost element
/// that gives one, also after an element stops giving it.
/// </summary>
public class RefreshStylesProjectValueTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static StateSave ScreenState(GumProjectSave project) =>
        project.Screens.Single(screen => screen.Name == "TestScreen").DefaultState!;

    private static StateSave ComponentState(GumProjectSave project, string controlType) =>
        project.Components.Single(component => component.Name == "Controls/" + controlType).DefaultState!;

    private static void Remove(StateSave state, string name) => state.Variables.RemoveAll(variable => variable.Name == name);

    // A category of the control's component: On gives the property a value, Off says nothing about it.
    private static void AddCategory(ComponentSave component, string property, object valueWhenOn)
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Theme" };
        StateSave on = new StateSave { Name = "On", ParentContainer = component };
        Author(on, property, valueWhenOn);
        category.States.Add(on);
        category.States.Add(new StateSave { Name = "Off", ParentContainer = component });
        component.Categories.Add(category);
    }

    [Fact]
    public void ScreenStopsGivingAValue_TheComponentsValueReturns()
    {
        GumProjectSave project = Project("CheckBox", (component, owner) =>
        {
            Author(component.DefaultState!, "IsEnabled", true);
            Author(owner.DefaultState!, "Control1.IsEnabled", false);
        });
        (GraphicalUiElement screen, CheckBox checkBox) = Show<CheckBox>(project);
        checkBox.IsEnabled.ShouldBeFalse();

        Remove(ScreenState(project), "Control1.IsEnabled");
        screen.RefreshStyles();

        checkBox.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    public void ThemeStateSwitchedAndBack_FollowsTheProjectEachTime()
    {
        GumProjectSave project = Project("CheckBox", (component, owner) =>
        {
            Author(component.DefaultState!, "IsEnabled", true);
            AddCategory(component, "IsEnabled", valueWhenOn: false);
            owner.DefaultState!.SetValue("Control1.ThemeState", "On", "Theme");
        });
        (GraphicalUiElement screen, CheckBox checkBox) = Show<CheckBox>(project);
        List<bool> shown = new List<bool> { checkBox.IsEnabled };

        foreach (string state in new[] { "Off", "On", "Off" })
        {
            ScreenState(project).SetValue("Control1.ThemeState", state, "Theme");
            screen.RefreshStyles();
            shown.Add(checkBox.IsEnabled);
        }

        shown.ShouldBe(new[] { false, true, false, true });
    }

    [Fact]
    public void ReferenceRemoved_TheComponentsValueReturns()
    {
        GumExpressionService.Initialize();
        ComponentSave styles = new ComponentSave { Name = "TestStyles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        Author(styles.DefaultState!, "Width", 30f);
        GumProjectSave project = Project("Slider", (component, owner) =>
        {
            Author(component.DefaultState!, "Value", 5.0);
            VariableListSave<string> rows = new VariableListSave<string> { Name = "Control1.VariableReferences", Type = "string" };
            rows.Value.Add("Value = Components/TestStyles.Width");
            owner.DefaultState!.VariableLists.Add(rows);
        });
        project.Components.Add(styles);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        project.ApplyAllVariableReferences();
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        slider.Value.ShouldBe(30);

        ScreenState(project).VariableLists.Clear();
        Remove(ScreenState(project), "Control1.Value");
        screen.RefreshStyles();

        slider.Value.ShouldBe(5);
    }

    [Fact]
    public void MaximumAndValueRaisedTogether_ValueIsNotLimitedByTheOldMaximum()
    {
        GumProjectSave project = Project("Slider", (component, owner) =>
        {
            Author(component.DefaultState!, "Value", 10.0);
            Author(owner.DefaultState!, "Control1.Maximum", 100.0);
            Author(owner.DefaultState!, "Control1.Value", 50.0);
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);

        Author(ScreenState(project), "Control1.Maximum", 200.0);
        Author(ScreenState(project), "Control1.Value", 150.0);
        screen.RefreshStyles();

        (slider.Maximum, slider.Value).ShouldBe((200, 150));
    }

    // The slider limited Value itself, which is not a value code set.
    [Fact]
    public void MaximumLoweredAndRaised_TheProjectsValueReturns()
    {
        GumProjectSave project = Project("Slider", (_, owner) =>
        {
            Author(owner.DefaultState!, "Control1.Maximum", 100.0);
            Author(owner.DefaultState!, "Control1.Value", 80.0);
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);

        Author(ScreenState(project), "Control1.Maximum", 50.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(50);
        Author(ScreenState(project), "Control1.Maximum", 100.0);
        screen.RefreshStyles();

        slider.Value.ShouldBe(80);
    }

    [Theory]
    [InlineData(false, 30, 20)]
    [InlineData(true, 60, 60)]
    public void ControlRefreshedAloneAndThenItsScreen(bool isSetInCode, double afterControl, double afterScreen)
    {
        GumProjectSave project = Project("Slider", (component, owner) =>
        {
            Author(component.DefaultState!, "Value", 10.0);
            Author(owner.DefaultState!, "Control1.Value", 20.0);
        });
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        if (isSetInCode)
        {
            slider.Value = 60;
        }

        Author(ComponentState(project, "Slider"), "Value", 30.0);
        slider.Visual.RefreshStyles();
        slider.Value.ShouldBe(afterControl);
        screen.RefreshStyles();

        slider.Value.ShouldBe(afterScreen);
    }

    // The control itself selects for its new items: nothing in a ListBox, the first tab in a TabControl.
    [Theory]
    [InlineData("ListBox")]
    [InlineData("ComboBox")]
    [InlineData("TabControl")]
    public void SelectedIndexGivenBeforeTheItemsExist_IsAppliedWhenTheyDo(string controlType)
    {
        GumProjectSave project = Project(controlType, (_, owner) => Author(owner.DefaultState!, "Control1.SelectedIndex", 1));
        (GraphicalUiElement screen, FrameworkElement control) = Show<FrameworkElement>(project);
        AddItems(control);

        screen.RefreshStyles();

        control.GetType().GetProperty("SelectedIndex")!.GetValue(control).ShouldBe(1);
    }

    // The component checks every button and the screen unchecks them, which must not uncheck the player's choice on the way.
    [Fact]
    public void RadioButtonThePlayerChose_StaysTheOnlyCheckedOne()
    {
        GumProjectSave project = Project("RadioButton", (component, owner) =>
        {
            owner.Instances.Add(new InstanceSave { Name = "Control2", BaseType = "Controls/RadioButton", ParentContainer = owner });
            Author(component.DefaultState!, "IsChecked", true);
            Author(owner.DefaultState!, "Control1.IsChecked", false);
            Author(owner.DefaultState!, "Control2.IsChecked", false);
        });
        (GraphicalUiElement screen, RadioButton first) = Show<RadioButton>(project);
        RadioButton second = (RadioButton)Controls(screen)[1];
        // Buttons share a group when they share a parent.
        Gum.GueDeriving.ContainerRuntime group = new Gum.GueDeriving.ContainerRuntime();
        screen.Children.Add(group);
        group.Children.Add(first.Visual);
        group.Children.Add(second.Visual);
        first.IsChecked = true;
        second.IsChecked = true;
        first.IsChecked = true;

        screen.RefreshStyles();

        (first.IsChecked, second.IsChecked).ShouldBe((true, false));
    }

    [Fact]
    public void Clone_KeepsItsOwnValueApartFromTheSource()
    {
        GumProjectSave project = Project("CheckBox", (component, _) => Author(component.DefaultState!, "IsChecked", false));
        Show<CheckBox>(project);
        ComponentSave component = project.Components.Single(item => item.Name == "Controls/CheckBox");
        InteractiveGue source = (InteractiveGue)component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        InteractiveGue clone = (InteractiveGue)source.Clone();
        ToggleButton sourceControl = (ToggleButton)source.FormsControlAsObject!;
        ToggleButton cloneControl = new ToggleButton(clone);

        Author(component.DefaultState!, "IsChecked", true);
        source.RefreshStyles();
        sourceControl.IsChecked = false;
        clone.RefreshStyles();
        source.RefreshStyles();

        (sourceControl.IsChecked, cloneControl.IsChecked).ShouldBe((false, true));
    }

    private static void AddItems(FrameworkElement control)
    {
        System.Collections.IList? items = control switch
        {
            ItemsControl itemsControl => itemsControl.Items,
            ComboBox comboBox => comboBox.Items,
            _ => null,
        };
        for (int i = 0; i < 3; i++)
        {
            items?.Add("item" + i);
        }
    }

    private static readonly (string Control, (string Name, object[] Values)[] Properties)[] _controls =
    {
        ("Slider", new[] { ("Value", new object[] { 10.0, 80.0, 150.0 }), ("Maximum", new object[] { 50.0, 100.0, 200.0 }), ("Minimum", new object[] { 0.0, 20.0 }) }),
        ("ScrollBar", new[] { ("Value", new object[] { 10.0, 80.0, 150.0 }), ("Maximum", new object[] { 50.0, 100.0, 200.0 }) }),
        ("CheckBox", new[] { ("IsChecked", new object[] { true, false }), ("IsEnabled", new object[] { true, false }) }),
        ("RadioButton", new[] { ("IsChecked", new object[] { true, false }), ("IsEnabled", new object[] { true, false }) }),
        ("ToggleButton", new[] { ("IsChecked", new object[] { true, false }), ("IsEnabled", new object[] { true, false }) }),
        ("ListBox", new[] { ("SelectedIndex", new object[] { 0, 1, 2 }), ("IsEnabled", new object[] { true, false }) }),
        ("ComboBox", new[] { ("SelectedIndex", new object[] { 0, 1, 2 }), ("IsEnabled", new object[] { true, false }) }),
        ("TabControl", new[] { ("SelectedIndex", new object[] { 0, 1, 2 }), ("IsEnabled", new object[] { true, false }) }),
        ("ExpanderStandard", new[] { ("IsExpanded", new object[] { true, false }), ("IsEnabled", new object[] { true, false }) }),
    };

    public static IEnumerable<object[]> ControlTypes() => _controls.Select(entry => new object[] { entry.Control });

    // Applies every default state directly, children first, without comparing with earlier values. This is what
    // RefreshStyles did before it kept code values.
    private static void ApplyEverything(GraphicalUiElement root)
    {
        void ForEach(GraphicalUiElement element, Action<GraphicalUiElement> action)
        {
            foreach (GraphicalUiElement child in element.Children.ToList())
            {
                ForEach(child, action);
            }
            action(element);
        }

        void ForEachControl(Action<object>? action) => ForEach(root, element =>
        {
            if (element is InteractiveGue { FormsControlAsObject: object control })
            {
                action?.Invoke(control);
            }
        });

        ForEachControl(GraphicalUiElement.SaveFormsRuntimePropertiesAction);
        ForEach(root, element =>
        {
            if ((element.Tag as ElementSave ?? element.ElementSave) is ElementSave elementSave)
            {
                element.SetVariablesRecursively(elementSave, elementSave.DefaultState!);
            }
        });
        ForEachControl(GraphicalUiElement.UpdateFormsStateAction);
    }

    private static string Describe(FrameworkElement control) => string.Join(", ", control.GetType()
        .GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(property => property.CanRead && property.GetIndexParameters().Length == 0 &&
            (property.PropertyType.IsValueType || property.PropertyType == typeof(string)))
        .OrderBy(property => property.Name, StringComparer.Ordinal)
        .Select(property => property.Name + "=" + property.GetValue(control)));

    // One random edit of the project per step. The same seed makes the same edits.
    private static void Edit(Random random, GumProjectSave project, string controlType, (string Name, object[] Values)[] properties)
    {
        (string name, object[] values) = properties[random.Next(properties.Length)];
        object value = values[random.Next(values.Length)];
        string instance = random.Next(4) == 0 ? "Control2." : "Control1.";
        switch (random.Next(6))
        {
            case 0:
            case 1:
                Author(ScreenState(project), instance + name, value);
                break;
            case 2:
                Remove(ScreenState(project), instance + name);
                break;
            case 3:
                Author(ComponentState(project, controlType), name, value);
                break;
            case 4:
                Remove(ComponentState(project, controlType), name);
                break;
            default:
                ScreenState(project).SetValue(instance + "ThemeState", random.Next(2) == 0 ? "On" : "Off", "Theme");
                break;
        }
    }

    private static GumProjectSave RandomProject(Random random, string controlType, (string Name, object[] Values)[] properties) =>
        Project(controlType, (component, owner) =>
        {
            owner.Instances.Add(new InstanceSave { Name = "Control2", BaseType = "Controls/" + controlType, ParentContainer = owner });
            (string name, object[] values) = properties[random.Next(properties.Length)];
            AddCategory(component, name, values[random.Next(values.Length)]);
            foreach ((string property, object[] options) in properties)
            {
                Author(component.DefaultState!, property, options[random.Next(options.Length)]);
                if (random.Next(2) == 0)
                {
                    Author(owner.DefaultState!, "Control1." + property, options[random.Next(options.Length)]);
                }
            }
        });

    private static FrameworkElement[] Controls(GraphicalUiElement screen) => new[] { "Control1", "Control2" }
        .Select(name => (FrameworkElement)((InteractiveGue)screen.GetGraphicalUiElementByName(name)!).FormsControlAsObject!).ToArray();

    // Two copies of a screen get the same random project edits. One is refreshed, the other has everything applied.
    [Theory]
    [MemberData(nameof(ControlTypes))]
    public void WithoutACodeValue_ShowsTheSameAsApplyingEverything(string controlType)
    {
        (string Name, object[] Values)[] properties = _controls.Single(entry => entry.Control == controlType).Properties;
        for (int seed = 0; seed < SweepScale.Cases(30); seed++)
        {
            Random random = new Random(seed);
            GumProjectSave project = RandomProject(random, controlType, properties);
            GraphicalUiElement refreshed = Show<FrameworkElement>(project).Screen;
            GraphicalUiElement applied = project.Screens.Single(element => element.Name == "TestScreen")
                .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
            foreach (FrameworkElement control in Controls(refreshed).Concat(Controls(applied)))
            {
                AddItems(control);
            }

            for (int step = 0; step < 8; step++)
            {
                Edit(random, project, controlType, properties);
                if (random.Next(5) == 0)
                {
                    Controls(refreshed)[0].Visual.RefreshStyles();
                    ApplyEverything(Controls(applied)[0].Visual);
                }
                else
                {
                    refreshed.RefreshStyles();
                    ApplyEverything(applied);
                }

                Controls(refreshed).Select(Describe).ShouldBe(Controls(applied).Select(Describe), $"seed {seed}, step {step}");
            }
        }
    }

    // The player changes one property of one copy. That property is the only difference, until the project changes it.
    [Theory]
    [MemberData(nameof(ControlTypes))]
    public void WithACodeValue_OnlyThatValueDiffers(string controlType)
    {
        (string Name, object[] Values)[] properties = _controls.Single(entry => entry.Control == controlType).Properties;
        (string name, object[] values) = properties[0];
        for (int seed = 0; seed < SweepScale.Cases(30); seed++)
        {
            Random random = new Random(seed);
            GumProjectSave project = Project(controlType, (component, owner) =>
            {
                Author(component.DefaultState!, name, values[0]);
                Author(owner.DefaultState!, "Control1." + name, values[0]);
            });
            GraphicalUiElement refreshed = Show<FrameworkElement>(project).Screen;
            FrameworkElement control = (FrameworkElement)((InteractiveGue)refreshed.GetGraphicalUiElementByName("Control1")!).FormsControlAsObject!;
            AddItems(control);
            PropertyInfo info = control.GetType().GetProperty(name)!;
            info.SetValue(control, values[1]);

            // A value of the component changes, but the screen still gives the same one.
            Author(ComponentState(project, controlType), name, values[random.Next(values.Length)]);
            bool isEnabled = random.Next(2) == 0;
            Author(ScreenState(project), "Control1.IsEnabled", isEnabled);
            (random.Next(2) == 0 ? refreshed : control.Visual).RefreshStyles();
            refreshed.RefreshStyles();
            (info.GetValue(control), control.IsEnabled).ShouldBe((values[1], isEnabled), $"seed {seed}");

            Remove(ScreenState(project), "Control1." + name);
            Author(ComponentState(project, controlType), name, values[^1]);
            info.SetValue(control, values[1]);
            refreshed.RefreshStyles();
            info.GetValue(control).ShouldBe(
                Equals(values[^1], values[0]) ? values[1] : LimitedTo(control, values[^1]), $"seed {seed}");
        }
    }

    private static object LimitedTo(FrameworkElement control, object value) =>
        control is Gum.Forms.Controls.Primitives.RangeBase range && value is double number ? Math.Min(number, range.Maximum) : value;
}
