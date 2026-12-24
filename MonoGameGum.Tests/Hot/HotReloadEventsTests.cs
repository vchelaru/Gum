using Gum.DataTypes;
using Gum.DataTypes.Variables;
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

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A reload that leaves a control's text, selection, checked state, value and caret as they were raises none of the
/// control's events (#9761).
/// </summary>
public class HotReloadEventsTests : BaseTestClass
{
    // Every control of the Forms template in one screen. A changed project has another authored value everywhere.
    internal static GumProjectSave Project(bool isChanged)
    {
        DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "GumFull.sln")))
        {
            directory = directory.Parent!;
        }
        GumProjectSave project = GumProjectSave.Load(Path.Combine(
            directory.FullName, "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx"), out _)!;
        ScreenSave screen = new ScreenSave { Name = "EventsScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        foreach (ComponentSave component in project.Components.Where(component => component.Behaviors.Count > 0))
        {
            PreviewAccuracyWorld.AddInstance(screen, component.Name.Replace("/", ""), component.Name);
            if (isChanged)
            {
                foreach (VariableSave variable in component.DefaultState!.Variables)
                {
                    if (variable.Value is string && variable.GetRootName() == "Text")
                    {
                        variable.Value = "changed";
                    }
                }
                PreviewAccuracyWorld.Set(component, "X", "float", 3f);
            }
        }
        project.Screens.Add(screen);
        project.Initialize();
        return project;
    }

    internal static GraphicalUiElement Load(GumProjectSave project)
    {
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new TextRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("NineSlice", () => new NineSliceRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () => new SpriteRuntime());
        return project.Screens.Single(element => element.Name == "EventsScreen")
            .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    }

    internal static List<FrameworkElement> Controls(GraphicalUiElement screen) => screen.ContainedElements
        .Select(element => (element as InteractiveGue)?.FormsControlAsObject).OfType<FrameworkElement>().ToList();

    internal static void SetInCode(FrameworkElement control)
    {
        switch (control)
        {
            case TextBox textBox:
                textBox.Text = "from code";
                textBox.CaretIndex = 4;
                break;
            case PasswordBox passwordBox:
                passwordBox.Password = "secret";
                break;
            case ToggleButton toggle:
                toggle.IsChecked = true;
                break;
            case ListBox listBox:
                listBox.Items.Add("a");
                listBox.Items.Add("b");
                listBox.SelectedIndex = 1;
                break;
            case ComboBox comboBox:
                comboBox.Items.Add("a");
                comboBox.Items.Add("b");
                comboBox.SelectedIndex = 1;
                break;
            case TabControl tabs:
                tabs.Items.Add("a");
                tabs.Items.Add("b");
                tabs.SelectedIndex = 1;
                break;
            case Gum.Forms.Controls.Primitives.RangeBase range:
                range.Value = (range.Minimum + range.Maximum) / 2;
                break;
            case ColorPicker colorPicker:
                colorPicker.SelectedColor = System.Drawing.Color.FromArgb(40, 90, 160);
                break;
        }
    }

    // Subscribes to every public event of the control, whatever its delegate type.
    private static void Record(FrameworkElement control, List<string> raised)
    {
        foreach (EventInfo info in control.GetType().GetEvents(BindingFlags.Instance | BindingFlags.Public))
        {
            // These announce the refresh itself, or are a diagnostic hook.
            if (info.Name is "BeforeRefreshStyles" or "AfterRefreshStyles" or "SelectionVisualsUpdated")
            {
                continue;
            }

            string name = control.Visual.Name + "." + info.Name;
            Action record = () => raised.Add(name);
            ParameterExpression[] parameters = info.EventHandlerType!.GetMethod("Invoke")!.GetParameters()
                .Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
            info.AddEventHandler(control, Expression.Lambda(
                info.EventHandlerType, Expression.Invoke(Expression.Constant(record)), parameters).Compile());
        }
    }

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValuesSetInCode_AreKeptWithoutAnEvent(bool isChanged)
    {
        GumProjectSave project = Project(isChanged: false);
        GraphicalUiElement screen = Load(project);
        List<FrameworkElement> controls = Controls(screen);
        controls.Count.ShouldBeGreaterThan(20);
        List<string> raised = new List<string>();
        foreach (FrameworkElement control in controls)
        {
            SetInCode(control);
            Record(control, raised);
        }

        HotReloadFormsProjects.Reload(screen, Project(isChanged));

        raised.ShouldBeEmpty();
        controls.OfType<TextBox>().ShouldAllBe(textBox => textBox.Text == "from code" && textBox.CaretIndex == 4);
    }

    [Fact]
    public void TextSetInCode_IsKeptByRefreshStylesWithoutAnEvent()
    {
        GraphicalUiElement screen = Load(Project(isChanged: false));
        List<TextBoxBase> controls = Controls(screen).OfType<TextBoxBase>().ToList();
        controls.Count.ShouldBe(2);
        List<string> raised = new List<string>();
        foreach (TextBoxBase control in controls)
        {
            SetInCode(control);
            Record(control, raised);
        }

        screen.RefreshStyles();

        raised.ShouldBeEmpty();
        controls.OfType<TextBox>().Single().Text.ShouldBe("from code");
    }

    [Fact]
    public void TextBox_TextChangedByTheReload_RaisesTextChangedOnce()
    {
        GumProjectSave First(string text)
        {
            GumProjectSave project = Project(isChanged: false);
            PreviewAccuracyWorld.Set(project.Components.Single(c => c.Name == "Controls/TextBox"), "TextInstance.Text", "string", text);
            return project;
        }
        GumProjectSave loaded = First("one");
        GraphicalUiElement screen = Load(loaded);
        TextBox textBox = Controls(screen).OfType<TextBox>().First(control => control.Visual.Name == "ControlsTextBox");
        List<string?> seen = new List<string?>();
        textBox.TextChanged += (_, _) => seen.Add(textBox.Text);

        HotReloadFormsProjects.Reload(screen, First("two"));
        seen.ShouldBe(new[] { "two" });

        textBox.Text = "typed";
        seen.ShouldBe(new[] { "two", "typed" });
    }
}
