using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;
using static MonoGameGum.Tests.Forms.RefreshStylesValueTests;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A hot reload and RefreshStyles decide with the same rule whether a Forms control gets the project's value or keeps the
/// one from code or the player. Every edit here runs through both.
/// </summary>
public class KeptFormsValuesTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // An open screen whose project is edited: in place with a RefreshStyles, or as reloaded files.
    private sealed class OpenScreen<T> where T : FrameworkElement
    {
        private readonly bool _isHotReload;
        private readonly List<Action<StateSave, StateSave>> _edits = new List<Action<StateSave, StateSave>>();
        private readonly string _controlType;
        private GumProjectSave _project;

        public GraphicalUiElement Screen { get; }
        public T Control { get; }

        public OpenScreen(bool isHotReload, string controlType, Action<StateSave, StateSave> author)
        {
            _isHotReload = isHotReload;
            _controlType = controlType;
            _edits.Add(author);
            _project = Load();
            (Screen, Control) = Show<T>(_project);
        }

        private GumProjectSave Load() => Project(_controlType, (component, screen) =>
        {
            foreach (Action<StateSave, StateSave> edit in _edits)
            {
                edit(component.DefaultState!, screen.DefaultState!);
            }
        });

        // The edit gets the default states of the control's component and of the screen.
        public void Edit(Action<StateSave, StateSave> edit, GraphicalUiElement? root = null)
        {
            _edits.Add(edit);
            if (_isHotReload)
            {
                GumProjectSave old = _project;
                _project = Load();
                ObjectFinder.Self.GumProjectSave = _project;
                Gum.GumHotReloadManager.ApplyDiff(new[] { root ?? Screen }, _project, SystemManagers.Default, old);
            }
            else
            {
                edit(_project.Components.Single(component => component.Name == "Controls/" + _controlType).DefaultState!,
                    _project.Screens.Single(screen => screen.Name == "TestScreen").DefaultState!);
                (root ?? Screen).RefreshStyles();
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ComponentValueChangedUnderTheScreensValue_CodeValueStays(bool isHotReload)
    {
        OpenScreen<Slider> open = new OpenScreen<Slider>(isHotReload, "Slider", (component, screen) =>
        {
            Author(component, "Value", 10.0);
            Author(screen, "Control1.Value", 20.0);
        });
        open.Control.Value = 60;

        open.Edit((component, _) => Author(component, "Value", 30.0));
        open.Control.Value.ShouldBe(60);

        open.Edit((_, screen) => Author(screen, "Control1.Value", 40.0));
        open.Control.Value.ShouldBe(40);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MaximumLoweredAndRaised_TheProjectsValueReturns(bool isHotReload)
    {
        OpenScreen<Slider> open = new OpenScreen<Slider>(isHotReload, "Slider", (_, screen) =>
        {
            Author(screen, "Control1.Maximum", 100.0);
            Author(screen, "Control1.Value", 80.0);
        });

        open.Edit((_, screen) => Author(screen, "Control1.Maximum", 50.0));
        open.Control.Value.ShouldBe(50);
        open.Edit((_, screen) => Author(screen, "Control1.Maximum", 100.0));
        open.Control.Value.ShouldBe(80);
    }

    // A TabControl selects its first tab itself when the tabs are added, which counts as a choice made in the game.
    [Theory]
    [InlineData(true, "ListBox", 1)]
    [InlineData(false, "ListBox", 1)]
    [InlineData(true, "ComboBox", 1)]
    [InlineData(false, "ComboBox", 1)]
    [InlineData(true, "TabControl", 0)]
    [InlineData(false, "TabControl", 0)]
    public void SelectedIndexGivenBeforeTheItemsExist_IsAppliedByTheNextEdit(bool isHotReload, string controlType, int expected)
    {
        OpenScreen<FrameworkElement> open = new OpenScreen<FrameworkElement>(isHotReload, controlType,
            (_, screen) => Author(screen, "Control1.SelectedIndex", 1));
        System.Collections.IList items = open.Control is ComboBox comboBox ? comboBox.Items : ((ItemsControl)open.Control).Items;
        items.Add("a");
        items.Add("b");
        items.Add("c");

        open.Edit((_, screen) => Author(screen, "Control1.X", 25f));
        SelectedIndex(open.Control).ShouldBe(expected);

        open.Edit((_, screen) => Author(screen, "Control1.SelectedIndex", 2));
        SelectedIndex(open.Control).ShouldBe(2);
    }

    private static int SelectedIndex(FrameworkElement control) =>
        (int)control.GetType().GetProperty("SelectedIndex")!.GetValue(control)!;

    // Setting what a control already shows cannot be told apart from not setting it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CodeSetsTheValueAlreadyShown_FollowsTheProject(bool isHotReload)
    {
        OpenScreen<Slider> open = new OpenScreen<Slider>(isHotReload, "Slider", (_, screen) =>
        {
            Author(screen, "Control1.Maximum", 50.0);
            Author(screen, "Control1.Value", 80.0);
        });
        open.Control.Value = 50;

        open.Edit((_, screen) => Author(screen, "Control1.Maximum", 100.0));

        open.Control.Value.ShouldBe(80);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ControlUpdatedAlone_KeepsTheScreensValueAndTheCodeValue(bool isHotReload)
    {
        OpenScreen<Slider> open = new OpenScreen<Slider>(isHotReload, "Slider", (component, screen) =>
        {
            Author(component, "Value", 10.0);
            Author(screen, "Control1.Value", 20.0);
        });

        open.Edit((component, _) => Author(component, "Value", 30.0), open.Control.Visual);
        open.Control.Value.ShouldBe(20);

        open.Control.Value = 60;
        open.Edit((component, _) => Author(component, "Value", 40.0), open.Control.Visual);
        open.Control.Value.ShouldBe(60);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ProjectChecksAnotherRadioButton_OnlyThatOneIsChecked(bool isHotReload)
    {
        OpenScreen<RadioButton> open = new OpenScreen<RadioButton>(isHotReload, "RadioButton", (_, screen) =>
        {
            screen.ParentContainer!.Instances.Add(new InstanceSave
                { Name = "Control2", BaseType = "Controls/RadioButton", ParentContainer = screen.ParentContainer });
            Author(screen, "Control1.IsChecked", false);
            Author(screen, "Control2.IsChecked", false);
        });
        RadioButton second = (RadioButton)((InteractiveGue)open.Screen.GetGraphicalUiElementByName("Control2")!).FormsControlAsObject!;
        open.Control.IsChecked = true;

        open.Edit((_, screen) => Author(screen, "Control1.X", 25f));
        (open.Control.IsChecked, second.IsChecked).ShouldBe((true, false));

        open.Edit((_, screen) => Author(screen, "Control2.IsChecked", true));
        (open.Control.IsChecked, second.IsChecked).ShouldBe((false, true));
    }

    // The same random edits of the project and changes by code go to a reloaded and to a refreshed screen.
    [Theory]
    [InlineData("Slider", "Value", "Maximum", 10.0, 80.0, 150.0)]
    [InlineData("CheckBox", "IsChecked", "IsEnabled", true, false)]
    [InlineData("ListBox", "SelectedIndex", "SelectedIndex", 0, 1, 2)]
    [InlineData("ExpanderStandard", "IsExpanded", "IsEnabled", true, false)]
    public void RandomEdits_ReloadAndRefreshShowTheSame(string controlType, string property, string otherProperty, params object[] values)
    {
        for (int seed = 0; seed < SweepScale.Cases(10); seed++)
        {
            string[] afterReload = RunRandomEdits(isHotReload: true, seed, controlType, new[] { property, otherProperty }, values);
            string[] afterRefresh = RunRandomEdits(isHotReload: false, seed, controlType, new[] { property, otherProperty }, values);
            afterRefresh.ShouldBe(afterReload, $"seed {seed}");
        }
    }

    private static string[] RunRandomEdits(bool isHotReload, int seed, string controlType, string[] properties, object[] values)
    {
        Random random = new Random(seed);
        OpenScreen<FrameworkElement> open = new OpenScreen<FrameworkElement>(isHotReload, controlType, (component, screen) =>
        {
            Author(component, properties[0], values[0]);
            Author(screen, "Control1." + properties[0], values[1]);
        });
        if (open.Control is ItemsControl itemsControl)
        {
            itemsControl.Items.Add("a");
            itemsControl.Items.Add("b");
            itemsControl.Items.Add("c");
        }
        List<string> shown = new List<string>();
        for (int step = 0; step < 6; step++)
        {
            string property = properties[random.Next(properties.Length)];
            object value = values[random.Next(values.Length)];
            int target = random.Next(3);
            if (target == 0)
            {
                open.Control.GetType().GetProperty(property)!.SetValue(open.Control, value);
            }
            else
            {
                open.Edit((component, screen) => Author(target == 1 ? component : screen, (target == 1 ? "" : "Control1.") + property, value));
            }
            shown.Add($"{step}: {target} {property} {value} -> " + string.Join(", ",
                properties.Select(name => open.Control.GetType().GetProperty(name)!.GetValue(open.Control))));
        }
        return shown.ToArray();
    }

    // The first control's handler runs while the layers are applied (Visible) or while the kept values are written
    // (IsChecked). It throws or takes the second control off the screen.
    [Theory]
    [InlineData(true, "Visible", true)]
    [InlineData(true, "Visible", false)]
    [InlineData(true, "IsChecked", true)]
    [InlineData(true, "IsChecked", false)]
    [InlineData(false, "Visible", true)]
    [InlineData(false, "Visible", false)]
    [InlineData(false, "IsChecked", true)]
    [InlineData(false, "IsChecked", false)]
    public void HandlerThrowsOrRemovesAControl_NoValueStaysHeld(bool isHotReload, string changed, bool throws)
    {
        OpenScreen<CheckBox> open = new OpenScreen<CheckBox>(isHotReload, "CheckBox", (_, screen) =>
        {
            screen.ParentContainer!.Instances.Add(new InstanceSave
                { Name = "Control2", BaseType = "Controls/Slider", ParentContainer = screen.ParentContainer });
            Author(screen, "Control1.Visible", false);
            Author(screen, "Control1.IsChecked", false);
            Author(screen, "Control2.Value", 10.0);
        });
        GraphicalUiElement second = open.Screen.GetGraphicalUiElementByName("Control2")!;
        Slider slider = (Slider)((InteractiveGue)second).FormsControlAsObject!;
        GraphicalUiElement parent = second.Parent!;
        int calls = 0;
        void Handle()
        {
            calls++;
            if (throws)
            {
                throw new InvalidOperationException("From the handler");
            }
            second.Parent = null;
        }
        open.Control.Visual.VisibleChanged += (_, _) => { if (changed == "Visible" && calls == 0) { Handle(); } };
        open.Control.Checked += (_, _) => { if (changed == "IsChecked" && calls == 0) { Handle(); } };

        Exception? caught = Xunit.Record.Exception(() => open.Edit((_, screen) =>
        {
            Author(screen, "Control1." + changed, true);
            Author(screen, "Control2.Value", 40.0);
        }));

        calls.ShouldBe(1);
        (caught != null).ShouldBe(throws);
        second.SetProperty("Value", 33.0);
        slider.Value.ShouldBe(33);

        if (!throws)
        {
            parent.Children.Add(second);
        }
        open.Edit((_, screen) => Author(screen, "Control2.Value", 45.0));
        slider.Value.ShouldBe(45);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ControlTakenOffTheScreen_IsNotHeldInMemory(bool isHotReload)
    {
        OpenScreen<FrameworkElement> open = new OpenScreen<FrameworkElement>(isHotReload, "Slider",
            (_, screen) => Author(screen, "Control1.Value", 20.0));
        WeakReference removed = AddUpdateAndRemove(open);

        for (int i = 0; i < 5 && removed.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        removed.IsAlive.ShouldBeFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddUpdateAndRemove(OpenScreen<FrameworkElement> open)
    {
        GraphicalUiElement added = ObjectFinder.Self.GumProjectSave!.Components.Single(component => component.Name == "Controls/Slider")
            .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        open.Screen.Children.Add(added);
        open.Edit((component, _) => Author(component, "Value", 30.0));
        open.Screen.Children.Remove(added);
        return new WeakReference(added);
    }
}
