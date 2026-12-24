using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Games;
using Gum.Input;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;
using Keys = Gum.Forms.Input.Keys;
using MouseButton = Gum.Automation.MouseButton;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// RefreshStyles without a change in the project leaves every part of a control as it was, whatever state the player
/// brought the control in.
/// </summary>
public class RefreshStylesKeepsPartsTests : FileThemeInputTestBase
{
    // The variables are values the project sets on the control's instance.
    private const string ToolTipComponent = "ToolTipOfThisTest";

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave?.Components.RemoveAll(item => item.Name == ToolTipComponent);
        base.Dispose();
    }

    private T Control<T>(string name, params (string Type, string Name, object Value)[] variables) where T : FrameworkElement =>
        Place<T>(LoadTheme(""), name, (screen, instance) =>
        {
            foreach ((string type, string variable, object value) in variables)
            {
                screen.DefaultState!.Variables.Add(new VariableSave { Type = type, Name = instance.Name + "." + variable, Value = value, SetsValue = true });
            }
        });

    private void Hover(FrameworkElement control) { Driver.MoveTo(control.Visual); Driver.Step(2); }

    private void Hold(FrameworkElement control) { Hover(control); Driver.SetButton(MouseButton.Primary, held: true); Driver.Step(2); }

    private void HoldThumb(FrameworkElement control, int moveX, int moveY)
    {
        GraphicalUiElement thumb = Part(control, "ThumbInstance");
        (int x, int y) = Driver.CenterOf(thumb);
        Driver.MoveTo(thumb);
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.MoveTo(x + moveX, y + moveY);
        Driver.Step(2);
    }

    private void Focus(FrameworkElement control) { control.IsFocused = true; Driver.Step(2); }

    private static GraphicalUiElement Part(FrameworkElement control, string name) => control.Visual.GetGraphicalUiElementByName(name)!;

    // The states a player can reach, each brought about the way a game and its player do.
    private Dictionary<string, Action> States() => new Dictionary<string, Action>
    {
        ["Button"] = () => Control<Button>("Button").Text = "From code",
        ["Button hover"] = () => Hover(Control<Button>("Button")),
        ["Button held"] = () => Hold(Control<Button>("Button")),
        ["Button focus"] = () => Focus(Control<Button>("Button")),
        ["CheckBox"] = () => Control<CheckBox>("CheckBox"),
        ["CheckBox hover"] = () => Hover(Control<CheckBox>("CheckBox")),
        ["RadioButton"] = () => Control<RadioButton>("RadioButton"),
        ["RadioButton checked"] = () => Control<RadioButton>("RadioButton").IsChecked = true,
        ["ToggleButton"] = () => Control<ToggleButton>("ToggleButton"),
        ["ToggleButton checked"] = () => Control<ToggleButton>("ToggleButton").IsChecked = true,
        ["Label"] = () => Control<Label>("Label").Text = "From code",
        ["ProgressBar"] = () => Control<ProgressBar>("ProgressBar").Value = 40,
        ["ColorPicker"] = () => Control<ColorPicker>("ColorPicker").SelectedColor = System.Drawing.Color.FromArgb(40, 90, 160),
        ["Slider"] = () => Control<Slider>("Slider").Value = 40,
        ["Slider at maximum, focus"] = () => { Slider slider = Control<Slider>("Slider"); slider.Value = 100; Focus(slider); },
        ["Slider held"] = () => Hold(Control<Slider>("Slider")),
        ["Slider thumb dragged"] = () => HoldThumb(Control<Slider>("Slider"), 20, 0),
        ["ListBox thumb dragged"] = () => HoldThumb(ListScrollBar(), 0, 20),
        ["ListBox thumb dragged, cursor beside"] = () => HoldThumb(ListScrollBar(), 300, 20),
        ["ScrollBar"] = () => Control<ScrollBar>("ScrollBar").Value = 40,
        ["ScrollBar horizontal"] = () => { ScrollBar bar = Control<ScrollBar>("ScrollBar"); bar.Orientation = Orientation.Horizontal; bar.Value = 40; },
        ["ScrollBar horizontal in the project"] = () => Control<ScrollBar>("ScrollBar", ("Orientation", "Orientation", Orientation.Horizontal), ("float", "Width", 300f), ("DimensionUnitType", "WidthUnits", DimensionUnitType.Absolute)).Value = 40,
        ["TextBox empty"] = () => Control<TextBox>("TextBox"),
        ["TextBox text"] = () => Control<TextBox>("TextBox").Text = "Hello",
        ["TextBox placeholder"] = () => Control<TextBox>("TextBox").Placeholder = "Name",
        ["TextBox typing"] = () => { Focus(Control<TextBox>("TextBox")); Driver.Type("Hello"); Driver.Step(2); },
        ["TextBox scrolled"] = () => { Focus(Control<TextBox>("TextBox")); Driver.Type(string.Concat(Enumerable.Repeat("Hello world ", 10))); Driver.Step(2); },
        ["TextBox selection"] = () =>
        {
            TextBox box = Control<TextBox>("TextBox");
            Focus(box);
            Driver.Type("Hello");
            box.SelectionStart = 1;
            box.SelectionLength = 3;
            Driver.Step(2);
        },
        ["TextBox lines in the project"] = () =>
            Control<TextBox>("TextBox", ("float", "Height", 60f), ("TextWrapping", "TextWrapping", TextWrapping.Wrap)).Text = "Two\nlines",
        ["TextBox lines, scrolled"] = () =>
        {
            TextBox box = Control<TextBox>("TextBox", ("float", "Height", 60f));
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            Focus(box);
            box.Text = string.Join("\n", Enumerable.Range(1, 12).Select(i => "Line " + i));
            box.CaretIndex = box.Text.Length;
            Driver.Step(2);
        },
        ["PasswordBox"] = () => Control<PasswordBox>("PasswordBox").Password = "secret",
        ["PasswordBox typing"] = () => { Focus(Control<PasswordBox>("PasswordBox")); Driver.Type("secret"); Driver.Step(2); },
        ["ComboBox"] = () => Control<ComboBox>("ComboBox"),
        ["ComboBox selected"] = () => FillCombo(),
        ["ComboBox open"] = () => { FillCombo().IsDropDownOpen = true; Driver.Step(2); },
        ["ComboBox open, taller than the screen and scrolled"] = () =>
        {
            ComboBox combo = FillCombo(60);
            combo.IsDropDownOpen = true;
            Driver.Step(2);
            combo.ListBox.VerticalScrollBarValue = 200;
            Driver.Step(2);
            combo.ListBox.VerticalScrollBarValue.ShouldBe(200);
        },
        ["ComboBox open in a modal"] = () =>
        {
            ComboBox combo = FillCombo();
            GraphicalUiElement screen = combo.Visual.Parent!;
            screen.Parent = null;
            Gum.GumService.Default.ModalRoot.Children.Add(screen);
            Driver.Step(2);
            combo.IsDropDownOpen = true;
            Driver.Step(2);
            combo.ListBox.Visual.Parent.ShouldBe(Gum.GumService.Default.ModalRoot);
        },
        ["ComboBox closed again"] = () =>
        {
            ComboBox combo = FillCombo();
            combo.IsDropDownOpen = true;
            Driver.Step(2);
            combo.IsDropDownOpen = false;
            Driver.Step(2);
        },
        ["ListBox"] = () => FillList(),
        ["ListBox scrolled"] = () => { ListBox list = FillList(); list.SelectedIndex = 25; list.ScrollIndexIntoView(25); Driver.Step(2); },
        ["ListBox row hover"] = () => { ListBox list = FillList(); Hover(list.ListBoxItems[1]); },
        ["ItemsControl"] = () => { ItemsControl items = Control<ItemsControl>("ItemsControl"); for (int i = 0; i < 30; i++) { items.Items!.Add("Item " + i); } Driver.Step(2); },
        ["ScrollViewer scrolled"] = () =>
        {
            ScrollViewer viewer = Control<ScrollViewer>("ScrollViewer");
            for (int i = 0; i < 30; i++) { viewer.AddChild(new Label { Text = "Row " + i }); }
            Driver.Step(2);
            Driver.Scroll(viewer.Visual, -3);
            Driver.Step(2);
        },
        ["Expander open"] = () => { Expander expander = Control<Expander>("Expander"); expander.Header = "Head"; expander.IsExpanded = true; Driver.Step(2); },
        ["Expander closed"] = () => { Expander expander = Control<Expander>("Expander"); expander.IsExpanded = false; Driver.Step(2); },
        ["Menu"] = () => FillMenu(),
        ["Menu open"] = () => { Menu menu = FillMenu(); Driver.Click(menu.MenuItems[0].Visual); Driver.Step(2); },
        ["Submenu open"] = () =>
        {
            Menu menu = FillMenu();
            Driver.Click(menu.MenuItems[0].Visual);
            Driver.Step(2);
            Driver.Click(((MenuItem)menu.MenuItems[0].Items![1]!).Visual);
            Driver.Step(2);
            Gum.GumService.Default.PopupRoot.Children.Count.ShouldBe(2);
        },
        ["TabControl"] = () =>
        {
            TabControl tabs = Control<TabControl>("TabControl");
            tabs.Items.Add("One");
            tabs.Items.Add("Two");
            tabs.SelectedIndex = 1;
            Driver.Step(2);
        },
        ["DialogBox"] = () => { DialogBox dialog = Control<DialogBox>("DialogBox"); dialog.LettersPerSecond = 0; dialog.Show("Hello there"); Driver.Step(2); },
        ["DialogBox typing"] = () => { DialogBox dialog = Control<DialogBox>("DialogBox"); dialog.LettersPerSecond = 20; dialog.Show("Hello there, traveler"); Driver.Step(10); },
        ["DialogBox dismissed"] = () => { DialogBox dialog = Control<DialogBox>("DialogBox"); dialog.LettersPerSecond = 0; dialog.Show("Hello there"); Driver.Step(2); dialog.Dismiss(); Driver.Step(2); },
        ["Window"] = () => Control<Window>("Window"),
        ["Window moved"] = () =>
        {
            Window window = Control<Window>("Window");
            GraphicalUiElement title = Part(window, "TitleBarInstance");
            (int X, int Y) center = Driver.CenterOf(title);
            Driver.Drag(title, center.X + 40, center.Y + 30);
            Driver.Step(2);
            window.Visual.X.ShouldNotBe(0);
        },
        ["Window resized"] = () =>
        {
            Window window = Control<Window>("Window");
            GraphicalUiElement border = Part(window, "BorderRightInstance");
            (int X, int Y) center = Driver.CenterOf(border);
            float width = window.Visual.Width;
            Driver.Drag(border, center.X + 40, center.Y);
            Driver.Step(2);
            window.Visual.Width.ShouldNotBe(width);
        },
        ["Splitter"] = () => Control<Splitter>("Splitter"),
        ["Splitter dragged"] = () =>
        {
            ScreenSave screen = new ScreenSave { Name = "SplitterScreen" };
            screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
            GumProjectSave project = LoadTheme("");
            foreach (string name in new[] { "Host", "First", "Bar", "Second" })
            {
                string component = name switch { "Host" => "StackPanel", "Bar" => "Splitter", _ => "Panel" };
                screen.Instances.Add(new InstanceSave { Name = name, BaseType = ComponentName(project, component), ParentContainer = screen });
                if (name != "Host")
                {
                    screen.DefaultState!.Variables.Add(new VariableSave { Type = "string", Name = name + ".Parent", Value = "Host", SetsValue = true });
                }
            }
            screen.DefaultState!.Variables.Add(new VariableSave { Type = "float", Name = "Host.Height", Value = 500f, SetsValue = true });
            screen.DefaultState!.Variables.Add(new VariableSave { Type = "float", Name = "Bar.Width", Value = 100f, SetsValue = true });
            screen.DefaultState!.Variables.Add(new VariableSave { Type = "DimensionUnitType", Name = "Bar.WidthUnits", Value = DimensionUnitType.Absolute, SetsValue = true });
            project.Screens.Add(screen);
            GraphicalUiElement visual = screen.ToGraphicalUiElement();
            visual.AddToRoot();
            Driver.Step(2);
            GraphicalUiElement first = visual.GetGraphicalUiElementByName("First")!;
            GraphicalUiElement bar = visual.GetGraphicalUiElementByName("Bar")!;
            float height = first.Height;
            (int X, int Y) center = Driver.CenterOf(bar);
            Driver.Drag(bar, center.X, center.Y + 20);
            Driver.Step(2);
            first.Height.ShouldNotBe(height);
        },
        ["StackPanel horizontal"] = () => { StackPanel panel = Control<StackPanel>("StackPanel"); panel.Orientation = Orientation.Horizontal; panel.AddChild(new Button()); panel.AddChild(new Button()); Driver.Step(2); },
        ["StackPanel horizontal in the project"] = () => { StackPanel panel = Control<StackPanel>("StackPanel", ("Orientation", "Orientation", Orientation.Horizontal), ("float", "Spacing", 5f)); panel.AddChild(new Button()); panel.AddChild(new Button()); Driver.Step(2); },
        ["Panel"] = () => Control<Panel>("Panel"),
        ["ToolTip"] = () =>
        {
            Button button = Control<Button>("Button");
            button.ToolTip = "Tip";
            Hover(button);
            // The driver's frames take no time; a tooltip opens after half a second.
            ToolTipTestHarness.TickTo(100);
            ToolTipTestHarness.TickTo(101);
            Driver.Step(2);
            Gum.GumService.Default.PopupRoot.Children.Count.ShouldBe(1);
        },
        ["ComboBox without a list in its component, open"] = () =>
        {
            ComponentSave component = LoadTheme("").Components.Single(item => item.Name == "Controls/ComboBox");
            InstanceSave list = component.Instances.Single(item => item.Name == "ListBoxInstance");
            component.Instances.Remove(list);
            ComboBox combo;
            try { combo = FillCombo(); }
            finally { component.Instances.Add(list); }
            combo.IsDropDownOpen = true;
            Driver.Step(2);
            combo.ListBox.Visual.ElementGueContainingThis.ShouldBeNull();
        },
        ["ToolTip from the project"] = () =>
        {
            GumProjectSave project = LoadTheme("");
            ComponentSave component = new ComponentSave { Name = ToolTipComponent, BaseType = "Container" };
            component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
            component.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = "Text", ParentContainer = component });
            component.DefaultState!.Variables.Add(new VariableSave { Type = "string", Name = "TextInstance.Text", Value = "From the project", SetsValue = true });
            component.DefaultState!.Variables.Add(new VariableSave { Type = "float", Name = "X", Value = 7f, SetsValue = true });
            project.Components.Add(component);
            InteractiveGue visual = new InteractiveGue();
            component.SetGraphicalUiElement(visual, RenderingLibrary.SystemManagers.Default);
            Tooltip tooltip = new Tooltip(visual) { Content = "Tip" };
            tooltip.Show(100, 100);
            Driver.Step(2);
            tooltip.IsOpen.ShouldBeTrue();
        },
        ["TreeView"] = () => PlaceComponent(LoadTheme(""), LoadTheme("").Components.Single(item => item.Name == "Controls/TreeView")),
        ["SettingsView"] = () => PlaceComponent(LoadTheme(""), LoadTheme("").Components.Single(item => item.Name == "Controls/SettingsView")),
        ["Keyboard"] = () => PlaceComponent(LoadTheme(""), LoadTheme("").Components.Single(item => item.Name == "Controls/Keyboard")),
    };

    private ComboBox FillCombo(int count = 5)
    {
        ComboBox combo = Control<ComboBox>("ComboBox");
        for (int i = 0; i < count; i++) { combo.Items!.Add("Item " + i); }
        combo.SelectedIndex = 2;
        Driver.Step(2);
        return combo;
    }

    private ListBox FillList()
    {
        ListBox list = Control<ListBox>("ListBox");
        for (int i = 0; i < 30; i++) { list.Items!.Add("Item " + i); }
        list.SelectedIndex = 2;
        Driver.Step(2);
        return list;
    }

    private FrameworkElement ListScrollBar() =>
        (FrameworkElement)((InteractiveGue)Part(FillList(), "VerticalScrollBarInstance")).FormsControlAsObject!;

    private Menu FillMenu()
    {
        Menu menu = Control<Menu>("Menu");
        for (int i = 0; i < 2; i++)
        {
            MenuItem item = new MenuItem { Header = "Menu " + i };
            item.Items!.Add(new MenuItem { Header = "Sub 1" });
            MenuItem nested = new MenuItem { Header = "Sub 2" };
            nested.Items!.Add(new MenuItem { Header = "Deep" });
            item.Items.Add(nested);
            menu.Items!.Add(item);
        }
        Driver.Step(2);
        return menu;
    }

    private static bool IsSimple(Type type) => type.IsPrimitive || type.IsEnum || type == typeof(string)
        || type.IsValueType && type.Namespace is "Microsoft.Xna.Framework" or "System" or "System.Drawing" or "System.Numerics"
        || typeof(Microsoft.Xna.Framework.Graphics.Texture2D).IsAssignableFrom(type) || type == typeof(BitmapFont);

    private static bool IsLayoutResult(object target, string property) => target is GraphicalUiElement
        ? property.StartsWith("Absolute")
        : property is "X" or "Y" or "Width" or "Height" or "EffectiveWidth" or "EffectiveHeight";

    private static Dictionary<string, object?> ReadParts()
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        void ReadObject(string path, object target, bool isHidden)
        {
            foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length > 0 || !property.CanRead || !IsSimple(property.PropertyType)) { continue; }
                // Whether the text's font loads at its next draw; a hidden text waits with that.
                if (property.Name == "IsFontDirty") { continue; }
                // A hidden part is laid out when it is shown, so only what layout computes for it can be old.
                if (isHidden && IsLayoutResult(target, property.Name)) { continue; }
                // The same goes for the thumb a hidden scroll bar sizes to its track.
                if (isHidden && path.EndsWith("ScrollBarInstance/2:TrackInstance/1:ThumbInstance") && property.Name is ("Width" or "Height")) { continue; }
                try { values[path + "." + property.Name] = property.GetValue(target); }
                catch (TargetInvocationException) { }
            }
        }
        void Read(string path, GraphicalUiElement element)
        {
            bool isHidden = !element.AbsoluteVisible;
            ReadObject(path, element, isHidden);
            if (element.RenderableComponent != null) { ReadObject(path + "(" + element.RenderableComponent.GetType().Name + ")", element.RenderableComponent, isHidden); }
            for (int i = 0; i < element.Children.Count; i++) { Read(path + "/" + i + ":" + element.Children[i].Name, element.Children[i]); }
        }
        Gum.GumService service = Gum.GumService.Default;
        Read("Root", service.Root);
        Read("Popup", service.PopupRoot);
        Read("Modal", service.ModalRoot);
        return values;
    }

    // All but the last are left out until issue #9792 is decided: values code set on the control or its visual, which a
    // refresh takes back to the project's, and what is drawn from them. Each of these still changes, so an entry can't
    // outlive its reason.
    private Dictionary<string, Action> StatesLeftOut() => new Dictionary<string, Action>
    {
        // IsChecked; the ToggleButton and RadioButton of this template show no change.
        ["CheckBox checked"] = () => Control<CheckBox>("CheckBox").IsChecked = true,
        // Spacing is the visual's StackSpacing.
        ["StackPanel Spacing"] = () => Control<StackPanel>("StackPanel").Spacing = 5,
        // X and Height are the visual's own.
        ["Window placed by code"] = () => Control<Window>("Window").X = 40,
        ["TextBox Height"] = () => Control<TextBox>("TextBox").Height = 60,
        // The template's SliderCategory states set the thumb's state too. Off the slider, that Enabled covers the thumb's
        // own Pushed until something updates the thumb, and a refresh does.
        ["Slider thumb dragged, cursor below"] = () => HoldThumb(Control<Slider>("Slider"), 20, 200),
    };

    public static IEnumerable<object[]> StateNames() => Names(test => test.States());

    public static IEnumerable<object[]> StateNamesLeftOut() => Names(test => test.StatesLeftOut());

    private static IEnumerable<object[]> Names(Func<RefreshStylesKeepsPartsTests, Dictionary<string, Action>> states)
    {
        using RefreshStylesKeepsPartsTests test = new RefreshStylesKeepsPartsTests();
        return states(test).Keys.Select(name => new object[] { name }).ToList();
    }

    private static List<string> ChangesOfRefresh()
    {
        Dictionary<string, object?> before = ReadParts();
        Gum.GumService.Default.RefreshStyles();
        Dictionary<string, object?> after = ReadParts();
        return before.Keys.Union(after.Keys)
            .Where(key => !Equals(before.GetValueOrDefault(key), after.GetValueOrDefault(key)))
            .Select(key => key + ": " + before.GetValueOrDefault(key) + " -> " + after.GetValueOrDefault(key))
            .ToList();
    }

    [Theory]
    [MemberData(nameof(StateNames))]
    public void RefreshStyles_NothingChangedInTheProject_LeavesEveryPart(string state)
    {
        States()[state]();

        ChangesOfRefresh().ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(StateNamesLeftOut))]
    public void RefreshStyles_StateLeftOut_StillChanges(string state)
    {
        StatesLeftOut()[state]();

        ChangesOfRefresh().ShouldNotBeEmpty();
    }

    private void Clear()
    {
        Driver.SetButton(MouseButton.Primary, held: false);
        InteractiveGue.CurrentInputReceiver = null;
        Gum.GumService service = Gum.GumService.Default;
        service.Root.Children.Clear();
        service.PopupRoot.Children.Clear();
        service.ModalRoot.Children.Clear();
        Driver.MoveTo(790, 590);
        Driver.Step(2);
    }

    private static List<FrameworkElement> AllControls()
    {
        List<FrameworkElement> controls = new List<FrameworkElement>();
        Gum.GumService service = Gum.GumService.Default;
        foreach (GraphicalUiElement root in new GraphicalUiElement[] { service.Root, service.PopupRoot, service.ModalRoot })
        {
            CollectControls(root, controls);
        }
        return controls;
    }

    // A state's own checks can fail when another state is already on the screen; such a screen is skipped.
    private bool TryBringAbout(params string[] states)
    {
        Clear();
        try
        {
            foreach (string state in states) { States()[state](); }
        }
        catch (Exception exception) when (exception is ShouldAssertException or InvalidOperationException or ArgumentException or NullReferenceException)
        {
            return false;
        }
        Driver.Step(1);
        return true;
    }

    [Fact]
    public void RefreshStyles_ThreeRandomStatesOnOneScreen_LeavesEveryPartAndRaisesNoEvents()
    {
        string[] names = States().Keys.ToArray();
        List<string> failures = new List<string>();
        int screens = 0;
        for (int seed = 0; seed < SweepScale.Cases(100); seed++)
        {
            Random random = new Random(seed);
            string[] picked = Enumerable.Range(0, 3).Select(_ => names[random.Next(names.Length)]).ToArray();
            if (!TryBringAbout(picked)) { continue; }
            screens++;
            List<FrameworkElement> controls = AllControls();
            foreach (FrameworkElement control in controls) { control.UpdateState(); }
            List<string> raised = RecordEvents(controls.Distinct().ToArray());
            string label = seed + " [" + string.Join(" + ", picked) + "] ";
            failures.AddRange(ChangesOfRefresh().Take(4).Select(change => label + change));
            failures.AddRange(raised.Distinct().Select(name => label + "raised " + name));
            failures.AddRange(ChangesOfRefresh().Take(4).Select(change => label + "second " + change));
        }

        failures.ShouldBeEmpty();
        screens.ShouldBeGreaterThan(10);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefreshStyles_CursorOverTheControl_LeavesEveryPart(bool focus)
    {
        List<string> failures = new List<string>();
        int index = 0;
        foreach (string state in States().Keys)
        {
            if (!SweepScale.Includes(index++) || !TryBringAbout(state)) { continue; }
            Driver.SetButton(MouseButton.Primary, held: false);
            FrameworkElement? box = AllControls().FirstOrDefault(item => item.Visual.Name == "Box");
            if (box == null) { continue; }
            if (focus && box is IInputReceiver && InteractiveGue.CurrentInputReceiver == null) { box.IsFocused = true; }
            Driver.MoveTo((int)(box.Visual.AbsoluteLeft + Math.Min(30, box.Visual.AbsoluteWidth / 2)),
                (int)(box.Visual.AbsoluteTop + Math.Min(12, box.Visual.AbsoluteHeight / 2)));
            Driver.Step(3);
            foreach (FrameworkElement control in AllControls()) { control.UpdateState(); }
            failures.AddRange(ChangesOfRefresh().Take(3).Select(change => "[" + state + "] " + change));
        }

        failures.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(20)]
    [InlineData(60)]
    public void RefreshStyles_CursorOverAnOpenDropDown_KeepsItsFocusFrame(int rows)
    {
        ComboBox combo = FillCombo(rows);
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        Driver.MoveTo((int)combo.ListBox.Visual.AbsoluteLeft + 60, (int)combo.ListBox.Visual.AbsoluteTop + 40);
        Driver.Step(3);
        Part(combo.ListBox, "FocusedIndicator").Visible.ShouldBeTrue();

        Gum.GumService.Default.RefreshStyles();

        Part(combo.ListBox, "FocusedIndicator").Visible.ShouldBeTrue();
    }

    [Fact]
    public void ClickOnThumbOutsideTrack_AfterRefresh_StillMovesTheSlider()
    {
        Slider slider = Control<Slider>("Slider");
        slider.Value = 40;
        // A thumb as tall as this one reaches below its track.
        GraphicalUiElement thumb = Part(slider, "ThumbInstance");
        GraphicalUiElement track = Part(slider, "TrackInstance");
        track.Height = 4;
        track.HeightUnits = DimensionUnitType.Absolute;
        Driver.Step(2);
        Gum.GumService.Default.RefreshStyles();
        track.Height = 4;
        track.HeightUnits = DimensionUnitType.Absolute;
        Driver.Step(2);
        int y = (int)slider.Visual.AbsoluteBottom - 3;
        y.ShouldBeGreaterThan((int)track.AbsoluteBottom);
        int x = (int)(thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2);

        Driver.MoveTo(x, y);
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.MoveTo(x + 40, y);
        Driver.MoveTo(x + 40, y);
        Driver.SetButton(MouseButton.Primary, held: false);

        slider.Value.ShouldBeGreaterThan(40);
    }

    // Sets the variable in the component's default state for one refresh, the way a theme switch does.
    private static void RefreshWith(string component, string variable, object value, Action check)
    {
        StateSave state = LoadTheme("").Components.Single(item => item.Name == "Controls/" + component).DefaultState!;
        VariableSave? existing = state.Variables.FirstOrDefault(item => item.Name == variable);
        object? previous = existing?.Value;
        bool setValue = existing?.SetsValue == true;
        VariableSave changed = existing ?? new VariableSave { Name = variable, Type = value.GetType().Name, SetsValue = true };
        changed.Value = value;
        changed.SetsValue = true;
        if (existing == null) { state.Variables.Add(changed); }
        try
        {
            Gum.GumService.Default.RefreshStyles();
            check();
        }
        finally
        {
            changed.Value = previous;
            changed.SetsValue = setValue;
            if (existing == null) { state.Variables.Remove(changed); }
        }
    }

    [Fact]
    public void RefreshStyles_TextPlaceChangedInProject_ScrolledTextBoxFollows()
    {
        States()["TextBox scrolled"]();
        GraphicalUiElement text = Gum.GumService.Default.Root.FindByName("TextInstance")!;
        GraphicalUiElement caret = Gum.GumService.Default.Root.FindByName("CaretInstance")!;
        float textX = text.X;
        float caretX = caret.X;

        RefreshWith("TextBox", "TextInstance.X", 14f, () =>
        {
            text.X.ShouldBe(textX + 10);
            caret.X.ShouldBe(caretX + 10);
        });
    }

    [Fact]
    public void RefreshStyles_ColorChangedInProject_ReachesOpenAndClosedDropDown()
    {
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        GraphicalUiElement background = Part(combo.ListBox, "Background");

        RefreshWith("ListBox", "Background.Alpha", 17, () => Driver.Read(background, "Alpha").ShouldBe(17));
        combo.IsDropDownOpen = false;
        Driver.Step(2);
        RefreshWith("ListBox", "Background.Alpha", 18, () => Driver.Read(background, "Alpha").ShouldBe(18));
    }

    [Fact]
    public void RefreshStyles_PlaceOfDropDownChangedInProject_OpenDropDownFollows()
    {
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        float top = combo.ListBox.Visual.AbsoluteTop;

        RefreshWith("ComboBox", "ListBoxInstance.Y", 38f, () => combo.ListBox.Visual.AbsoluteTop.ShouldBe(top + 10));
    }

    [Fact]
    public void RefreshStyles_ColorChangedInProject_ReachesDraggedWindowAndShownDialog()
    {
        States()["Window moved"]();
        GraphicalUiElement background = Gum.GumService.Default.Root.FindByName("Background")!;
        RefreshWith("Window", "Background.Alpha", 17, () => Driver.Read(background, "Alpha").ShouldBe(17));

        Gum.GumService.Default.Root.Children.Clear();
        States()["DialogBox"]();
        GraphicalUiElement text = Gum.GumService.Default.Root.FindByName("TextInstance")!;
        RefreshWith("DialogBox", "TextInstance.Alpha", 17, () => Driver.Read(text, "Alpha").ShouldBe(17));
    }

    [Fact]
    public void RefreshStyles_WindowPlacedByCodeAfterDrag_GoesBackToTheProject()
    {
        States()["Window moved"]();
        GraphicalUiElement window = Gum.GumService.Default.Root.FindByName("Box")!;
        window.X = 77;

        Gum.GumService.Default.RefreshStyles();

        window.X.ShouldBe(0);
    }

    [Fact]
    public void RefreshStyles_DialogHiddenByCode_GoesBackToTheProject()
    {
        States()["DialogBox"]();
        GraphicalUiElement dialog = Gum.GumService.Default.Root.FindByName("Box")!;
        dialog.Visible = false;

        Gum.GumService.Default.RefreshStyles();

        dialog.Visible.ShouldBeTrue();
    }

    [Fact]
    public void RefreshStyles_ControlTheGameTookOffTheScreen_IsLeftAlone()
    {
        CheckBox box = Control<CheckBox>("CheckBox");
        box.IsChecked = true;
        box.X = 40;
        int uncheckedCount = 0;
        box.Unchecked += (_, _) => uncheckedCount++;
        box.Visual.Parent = null;

        Gum.GumService.Default.RefreshStyles();

        box.IsChecked.ShouldBe(true);
        box.X.ShouldBe(40);
        uncheckedCount.ShouldBe(0);
    }

    [Fact]
    public void RefreshStyles_ListBoxTheGameReplacedInAComboBox_IsLeftAlone()
    {
        ComboBox combo = FillCombo();
        ListBox replaced = combo.ListBox;
        combo.ListBox = new ListBox();
        replaced.X = 40;

        Gum.GumService.Default.RefreshStyles();

        replaced.X.ShouldBe(40);
    }

    [Theory]
    [InlineData("ScrollBar", "OrientationCategory", "Horizontal")]
    [InlineData("TextBox", "LineModeCategory", "Multi")]
    [InlineData("TextBox", "LineModeCategory", "MultiNoWrap")]
    public void RefreshStyles_CategoryStateChangedInProject_ReachesTheControl(string control, string category, string state)
    {
        GraphicalUiElement visual = control == "ScrollBar" ? Control<ScrollBar>(control).Visual : Control<TextBox>(control).Visual;
        visual.GetAppliedState(category).ShouldNotBe(state);

        RefreshWith(control, category + "State", state, () => visual.GetAppliedState(category).ShouldBe(state));
    }

    [Theory]
    [InlineData("ScrollBar", "OrientationCategory", "Vertical", "Horizontal")]
    [InlineData("TextBox", "LineModeCategory", "Single", "Multi")]
    public void RefreshStyles_CategoryStateChangedInTheScreen_ReachesTheControl(string control, string category, string state, string changed)
    {
        string variable = category + "State";
        GraphicalUiElement visual = control == "ScrollBar"
            ? Control<ScrollBar>(control, ("string", variable, state)).Visual
            : Control<TextBox>(control, ("string", variable, state)).Visual;
        ObjectFinder.Self.GumProjectSave!.Screens.Last().DefaultState!.Variables.Single(item => item.Name == "Box." + variable).Value = changed;

        Gum.GumService.Default.RefreshStyles();

        visual.GetAppliedState(category).ShouldBe(changed);
    }

    [Fact]
    public void RefreshStyles_LayoutChangedInProject_ReachesAStackPanel()
    {
        StackPanel panel = Control<StackPanel>("StackPanel");
        panel.Orientation = Orientation.Horizontal;

        RefreshWith("StackPanel", "ChildrenLayout", ChildrenLayout.AutoGridHorizontal, () =>
            panel.Visual.ChildrenLayout.ShouldBe(ChildrenLayout.AutoGridHorizontal));
    }

    [Fact]
    public void RefreshStyles_DraggedPlaceChangedInProject_ProjectWins()
    {
        States()["Window moved"]();
        GraphicalUiElement window = Gum.GumService.Default.Root.FindByName("Box")!;
        float draggedY = window.Y;
        draggedY.ShouldNotBe(0);

        RefreshWith("Window", "X", 90f, () =>
        {
            window.X.ShouldBe(90);
            window.Y.ShouldBe(draggedY);
        });
    }

    [Fact]
    public void RefreshStyles_OtherVariableOfADraggedWindowChangedInProject_WindowStays()
    {
        States()["Window moved"]();
        GraphicalUiElement window = Gum.GumService.Default.Root.FindByName("Box")!;
        float draggedX = window.X;

        RefreshWith("Window", "Height", 333f, () =>
        {
            window.Height.ShouldBe(333);
            window.X.ShouldBe(draggedX);
        });
    }

    [Fact]
    public void RefreshStyles_WindowPlacedByCodeThenDragged_StaysWhereThePlayerPutIt()
    {
        Window control = Control<Window>("Window");
        control.X = 77;
        Driver.Step(2);
        GraphicalUiElement title = Part(control, "TitleBarInstance");
        (int X, int Y) center = Driver.CenterOf(title);
        Driver.Drag(title, center.X + 40, center.Y + 30);
        Driver.Step(2);
        float dragged = control.Visual.X;
        dragged.ShouldBeGreaterThan(77);

        Gum.GumService.Default.RefreshStyles();
        Gum.GumService.Default.RefreshStyles();

        control.Visual.X.ShouldBe(dragged);
    }

    [Fact]
    public void RefreshStyles_DialogHiddenByCodeThenShownAndDismissed_StaysHidden()
    {
        DialogBox dialog = Control<DialogBox>("DialogBox");
        dialog.IsVisible = false;
        dialog.LettersPerSecond = 0;
        dialog.Show("Hello there");
        Driver.Step(2);
        dialog.Dismiss();
        Driver.Step(2);

        Gum.GumService.Default.RefreshStyles();

        dialog.IsVisible.ShouldBeFalse();
    }

    // Two menus and a ComboBox open at once, with a tooltip, all in the popup root.
    private ComboBox OpenSeveralPopups()
    {
        Menu menu = FillMenu();
        Driver.Click(menu.MenuItems[0].Visual);
        Driver.Step(2);
        Driver.Click(((MenuItem)menu.MenuItems[0].Items![1]!).Visual);
        Driver.Step(2);
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(1);
        return combo;
    }

    [Fact]
    public void RefreshStyles_SeveralPopupsOpen_KeepsTheirOrder()
    {
        ComboBox combo = OpenSeveralPopups();
        GraphicalUiElement popupRoot = Gum.GumService.Default.PopupRoot;
        // The drop-down below the menus, as when the menus opened last.
        popupRoot.Children.Move(popupRoot.Children.IndexOf(combo.ListBox.Visual), 0);
        List<GraphicalUiElement> order = popupRoot.Children.ToList();
        order.Count.ShouldBeGreaterThan(1);

        Gum.GumService.Default.RefreshStyles();

        popupRoot.Children.ShouldBe(order);
    }

    private static List<string> RecordEvents(params FrameworkElement[] controls)
    {
        List<string> raised = new List<string>();
        foreach (FrameworkElement control in controls)
        {
            foreach (EventInfo info in control.GetType().GetEvents(BindingFlags.Instance | BindingFlags.Public))
            {
                ParameterInfo[] parameters = info.EventHandlerType!.GetMethod("Invoke")!.GetParameters();
                if (info.Name is "BeforeRefreshStyles" or "AfterRefreshStyles" or "SelectionVisualsUpdated" || info.GetAddMethod() == null) { continue; }
                System.Linq.Expressions.ParameterExpression[] arguments =
                    parameters.Select(item => System.Linq.Expressions.Expression.Parameter(item.ParameterType)).ToArray();
                Action record = () => raised.Add(control.GetType().Name + "." + info.Name);
                info.AddEventHandler(control, System.Linq.Expressions.Expression.Lambda(info.EventHandlerType,
                    System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(record)), arguments).Compile());
            }
        }
        return raised;
    }

    [Theory]
    [InlineData(5)]
    [InlineData(60)]
    public void RefreshStyles_OpenDropDown_RaisesNoEvents(int rows)
    {
        ComboBox combo = FillCombo(rows);
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        if (rows == 60) { combo.ListBox.VerticalScrollBarValue = 200; }
        Driver.Step(2);
        combo.ListBox.IsFocused.ShouldBeTrue();
        FrameworkElement bar = (FrameworkElement)((InteractiveGue)Part(combo.ListBox, "VerticalScrollBarInstance")).FormsControlAsObject!;
        List<string> raised = RecordEvents(combo, combo.ListBox, bar, combo.ListBox.ListBoxItems[0]);

        Gum.GumService.Default.RefreshStyles();

        raised.ShouldBeEmpty();
        combo.ListBox.IsFocused.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefreshStyles_RefreshedAgainFromAHandler_LeavesOpenDropDownAndDraggedWindow(bool before)
    {
        States()["Window moved"]();
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        Button button = Control<Button>("Button");
        Driver.Step(2);
        bool isNested = false;
        EventHandler refreshAgain = (_, _) =>
        {
            if (isNested) { return; }
            isNested = true;
            Gum.GumService.Default.RefreshStyles();
            combo.IsDropDownOpen.ShouldBeTrue();
        };
        if (before) { button.BeforeRefreshStyles += refreshAgain; }
        else { button.AfterRefreshStyles += refreshAgain; }

        List<string> changes = ChangesOfRefresh();

        // The nested refresh uses up the text the ComboBox saved for the outer one.
        changes.Where(change => !before || !change.Contains("TextInstance")).ShouldBeEmpty();
        isNested.ShouldBeTrue();
        combo.IsDropDownOpen.ShouldBeTrue();
        combo.ListBox.IsFocused.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefreshStyles_NestedRefreshThrew_LaterRefreshStillKeepsTheParts(bool before)
    {
        States()["Window moved"]();
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        Button button = Control<Button>("Button");
        Driver.Step(2);
        int calls = 0;
        EventHandler refreshAndThrow = (_, _) =>
        {
            calls++;
            if (calls == 1) { Gum.GumService.Default.RefreshStyles(); }
            if (calls == 2) { throw new InvalidOperationException("From the handler"); }
        };
        if (before) { button.BeforeRefreshStyles += refreshAndThrow; }
        else { button.AfterRefreshStyles += refreshAndThrow; }
        Dictionary<string, object?> parts = ReadParts();

        Should.Throw<InvalidOperationException>(() => Gum.GumService.Default.RefreshStyles());
        Gum.GumService.Default.RefreshStyles();

        calls.ShouldBe(3);
        Dictionary<string, object?> after = ReadParts();
        parts.Where(pair => !Equals(pair.Value, after.GetValueOrDefault(pair.Key))).Select(pair => pair.Key).ShouldBeEmpty();
    }

    // Runs the action while the refresh writes the project's values: the panel is shown again then.
    private void DuringTheRefresh(Action action)
    {
        Panel panel = Control<Panel>("Panel", ("bool", "Visible", true));
        panel.IsVisible = false;
        bool ran = false;
        panel.Visual.VisibleChanged += (_, _) =>
        {
            if (!ran) { ran = true; action(); }
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshStyles_HandlerTakesADialogOffTheScreen_ItsVisibilityStillReports(bool throws)
    {
        DialogBox? dialog = null;
        DuringTheRefresh(() =>
        {
            dialog!.Visual.Parent = null;
            if (throws) { throw new InvalidOperationException("From the handler"); }
        });
        dialog = Control<DialogBox>("DialogBox");
        GraphicalUiElement parent = dialog.Visual.Parent!;

        if (throws) { Should.Throw<InvalidOperationException>(() => Gum.GumService.Default.RefreshStyles()); }
        else { Gum.GumService.Default.RefreshStyles(); }

        dialog.Visual.Parent.ShouldBeNull();
        parent.Children.Add(dialog.Visual);
        dialog.IsFocused = true;
        int changes = 0;
        dialog.Visual.VisibleChanged += (_, _) => changes++;
        dialog.IsVisible = false;
        changes.ShouldBe(1);
        dialog.IsFocused.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefreshStyles_HandlerTakesAnOpenComboBoxOffTheScreen_ClosesItsDropDown(bool beforeItsValues)
    {
        ComboBox? combo = null;
        Action takeOff = () => combo!.Visual.Parent = null;
        if (beforeItsValues) { DuringTheRefresh(takeOff); }
        combo = FillCombo();
        if (!beforeItsValues) { DuringTheRefresh(takeOff); }
        GraphicalUiElement parent = combo.Visual.Parent!;
        combo.IsDropDownOpen = true;
        Driver.Step(2);

        Gum.GumService.Default.RefreshStyles();
        Driver.Step(2);

        combo.IsDropDownOpen.ShouldBeFalse();
        Gum.GumService.Default.PopupRoot.Children.ShouldBeEmpty();
        parent.Children.Add(combo.Visual);
        combo.IsDropDownOpen = true;
        Driver.Step(2);
        int changes = 0;
        combo.ListBox.Visual.VisibleChanged += (_, _) => changes++;
        combo.IsDropDownOpen = false;
        changes.ShouldBe(1);
    }

    [Fact]
    public void RefreshStyles_HandlerClosesAnOpenSubmenu_StaysClosed()
    {
        Menu menu = FillMenu();
        DuringTheRefresh(() => menu.MenuItems[0].HidePopupRecursively());
        Driver.Click(menu.MenuItems[0].Visual);
        Driver.Step(2);
        menu.MenuItems[0].IsPopupVisible.ShouldBeTrue();

        Gum.GumService.Default.RefreshStyles();

        menu.MenuItems[0].IsPopupVisible.ShouldBeFalse();
        Gum.GumService.Default.PopupRoot.Children.ShouldBeEmpty();
    }

    [Fact]
    public void RefreshStyles_OpenComboBoxHiddenInProject_ClosesItsDropDown()
    {
        ComboBox combo = FillCombo();
        combo.IsDropDownOpen = true;
        Driver.Step(2);

        RefreshWith("ComboBox", "Visible", false, () =>
        {
            combo.IsDropDownOpen.ShouldBeFalse();
            Gum.GumService.Default.PopupRoot.Children.ShouldBeEmpty();
        });
    }

    [Theory]
    [InlineData("ListBox", "ListBoxCategory")]
    [InlineData("ItemsControl", "ItemsControlCategory")]
    public void CursorOverList_CategoryWithoutHighlighted_ShowsWhetherItHasFocus(string component, string category)
    {
        FrameworkElement list = component == "ListBox" ? FillList() : Control<ItemsControl>(component);
        Driver.MoveTo(list.Visual);
        Driver.Step(2);
        list.IsFocused = true;
        list.UpdateState();
        list.Visual.GetAppliedState(category).ShouldBe("Focused");

        Gum.GumService.Default.RefreshStyles();
        list.Visual.GetAppliedState(category).ShouldBe("Focused");

        list.IsFocused = false;
        list.UpdateState();
        list.Visual.GetAppliedState(category).ShouldBe("Enabled");
    }

    [Fact]
    public void CursorOverList_StateTheGameAdded_Stays()
    {
        ListBox list = FillList();
        Driver.MoveTo(list.Visual);
        Driver.Step(2);
        StateSaveCategory category = LoadTheme("").Components.Single(item => item.Name == "Controls/ListBox").Categories
            .Single(item => item.Name == "ListBoxCategory");
        StateSave added = new StateSave { Name = "Glowing", ParentContainer = category.States[0].ParentContainer };
        category.States.Add(added);
        try
        {
            list.Visual.ApplyState("ListBoxCategory", "Glowing");
            list.UpdateState();
            list.Visual.GetAppliedState("ListBoxCategory").ShouldBe("Glowing");
        }
        finally
        {
            category.States.Remove(added);
        }
    }

    [Fact]
    public void CursorOverList_CategoryWithHighlighted_ShowsIt()
    {
        ListBox list = FillList();
        StateSaveCategory category = LoadTheme("").Components.Single(item => item.Name == "Controls/ListBox").Categories
            .Single(item => item.Name == "ListBoxCategory");
        StateSave added = new StateSave { Name = "Highlighted", ParentContainer = category.States[0].ParentContainer };
        category.States.Add(added);
        try
        {
            Driver.MoveTo(list.Visual);
            Driver.Step(2);
            list.IsFocused = true;
            list.UpdateState();
            list.Visual.GetAppliedState("ListBoxCategory").ShouldBe("Highlighted");
        }
        finally
        {
            category.States.Remove(added);
        }
    }

    [Fact]
    public void DragSplitter_NeighborsRemovedLater_AreNotKeptAlive()
    {
        StackPanel host = Control<StackPanel>("StackPanel");
        host.Orientation = Orientation.Horizontal;
        Splitter splitter = new Splitter { Width = 12, Height = 100 };
        host.AddChild(splitter);
        List<WeakReference> removed = Enumerable.Range(0, 5).Select(_ => DragBesideNeighbor(host, splitter)).ToList();
        Driver.MoveTo(700, 500);
        Driver.Step(3);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        removed.Count(item => item.IsAlive).ShouldBe(0);
        GC.KeepAlive(splitter);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference DragBesideNeighbor(StackPanel host, Splitter splitter)
    {
        Panel neighbor = new Panel { Width = 100, Height = 100 };
        host.Visual.Children.Insert(0, neighbor.Visual);
        Driver.Step(2);
        (int x, int y) = Driver.CenterOf(splitter.Visual);
        Driver.Drag(splitter.Visual, x + 30, y);
        neighbor.Visual.Width.ShouldNotBe(100);
        Gum.GumService.Default.RefreshStyles();
        neighbor.Visual.Parent = null;
        Driver.Step();
        return new WeakReference(neighbor.Visual);
    }

    [Fact]
    public void RefreshStyles_PartMovedOutOfAScreenThatIsNotShown_IsStillRefreshed()
    {
        GraphicalUiElement box = Control<Button>("Button").Visual;
        box.Parent = null;
        Gum.GumService.Default.Root.Children.Clear();
        Gum.GumService.Default.Root.Children.Add(box);
        box.X = 50;

        Gum.GumService.Default.RefreshStyles();

        box.X.ShouldBe(0);
    }
}
