using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A component variable that a reload resets (removed from the component's default or category state)
/// while an element containing an instance of the component (a screen, or another component) sets that
/// same variable. A fresh build applies the container's value last, so the reload must too (#9069).
/// </summary>
public class HotReloadContainerOverrideResetTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    /// <summary>
    /// A ButtonComp component (Background Container, ButtonCategory with Enabled) and a screen holding
    /// Button1. With <paramref name="nested"/>, the screen holds Panel1, a PanelComp that holds Button1,
    /// and <paramref name="configureOuter"/> sets PanelComp's default state instead of the screen's.
    /// </summary>
    private static (GumProjectSave project, ScreenSave screen) BuildProject(
        Action<StateSave>? configureButtonDefault = null,
        Action<StateSave>? configureEnabled = null,
        Action<StateSave>? configureOuter = null,
        bool nested = false,
        Action<StateSave>? configureScreen = null)
    {
        GumProjectSave project = new GumProjectSave();

        StandardElementSave container = new StandardElementSave { Name = "Container" };
        StateSave containerDefault = new StateSave { Name = "Default", ParentContainer = container };
        SetVariable(containerDefault, "Width", 100f, "float");
        SetVariable(containerDefault, "Height", 100f, "float");
        container.States.Add(containerDefault);
        project.StandardElements.Add(container);

        ComponentSave button = new ComponentSave { Name = "ButtonComp", BaseType = "Container" };
        StateSave buttonDefault = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(buttonDefault);
        button.Instances.Add(new InstanceSave { Name = "Background", BaseType = "Container", ParentContainer = button });
        configureButtonDefault?.Invoke(buttonDefault);
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        StateSave enabled = new StateSave { Name = "Enabled", ParentContainer = button };
        configureEnabled?.Invoke(enabled);
        category.States.Add(enabled);
        button.Categories.Add(category);
        project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave screenDefault = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenDefault);
        project.Screens.Add(screen);

        if (nested)
        {
            ComponentSave panel = new ComponentSave { Name = "PanelComp", BaseType = "Container" };
            StateSave panelDefault = new StateSave { Name = "Default", ParentContainer = panel };
            panel.States.Add(panelDefault);
            panel.Instances.Add(new InstanceSave { Name = "Button1", BaseType = "ButtonComp", ParentContainer = panel });
            configureOuter?.Invoke(panelDefault);
            project.Components.Add(panel);
            screen.Instances.Add(new InstanceSave { Name = "Panel1", BaseType = "PanelComp", ParentContainer = screen });
        }
        else
        {
            screen.Instances.Add(new InstanceSave { Name = "Button1", BaseType = "ButtonComp", ParentContainer = screen });
            configureOuter?.Invoke(screenDefault);
        }
        configureScreen?.Invoke(screenDefault);

        return (project, screen);
    }

    private static void SetVariable(StateSave state, string name, object? value, string type)
    {
        state.Variables.Add(new VariableSave { Name = name, Value = value, Type = type, SetsValue = true });
    }

    private static GraphicalUiElement Find(GraphicalUiElement parent, string name)
    {
        return parent.ContainedElements.Concat(parent.Children).First(c => c.Name == name);
    }

    private static GraphicalUiElement FindButton(GraphicalUiElement screenGue, bool nested)
    {
        return nested ? Find(Find(screenGue, "Panel1"), "Button1") : Find(screenGue, "Button1");
    }

    /// <summary>Builds the screen and, when given, puts Button1 in <paramref name="stateName"/>, as a Forms Button does.</summary>
    private static (GraphicalUiElement screenGue, GraphicalUiElement background) Show(
        GumProjectSave project, ScreenSave screen, string? stateName, bool nested = false)
    {
        ObjectFinder.Self.GumProjectSave = project;
        GraphicalUiElement screenGue = screen.ToGraphicalUiElement();
        GraphicalUiElement button1 = FindButton(screenGue, nested);
        if (stateName != null)
        {
            button1.SetProperty("ButtonCategoryState", stateName);
        }
        return (screenGue, Find(button1, "Background"));
    }

    private static void Reload(GraphicalUiElement root, GumProjectSave newProject, GumProjectSave oldProject)
    {
        ObjectFinder.Self.GumProjectSave = newProject;
        GumHotReloadManager.ApplyDiff(new[] { root }, newProject, SystemManagers.Default, oldProject);
    }

    [Fact]
    public void VariableRemovedFromComponentDefault_KeepsTheScreensOverride()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureButtonDefault: state => SetVariable(state, "Background.Width", 321f, "float"),
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, stateName: null);
        background.Width.ShouldBe(200f, "sanity: the screen's value wins over the component's");

        (GumProjectSave after, ScreenSave afterScreen) = BuildProject(
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"));
        Reload(screenGue, after, before);

        (_, GraphicalUiElement fresh) = Show(after, afterScreen, stateName: null);
        fresh.Width.ShouldBe(200f, "sanity: a fresh build applies the screen's value");
        background.Width.ShouldBe(fresh.Width);
    }

    [Fact]
    public void VariableRemovedFromComponentCategoryState_KeepsTheScreensOverride()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"),
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: Enabled is set after the build, so it wins");

        (GumProjectSave after, ScreenSave afterScreen) = BuildProject(
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"));
        Reload(screenGue, after, before);

        (_, GraphicalUiElement fresh) = Show(after, afterScreen, "Enabled");
        fresh.Width.ShouldBe(200f, "sanity: Enabled no longer sets Width, so the screen's value shows");
        background.Width.ShouldBe(fresh.Width);
    }

    [Fact]
    public void VariableRemovedFromComponentCategoryState_KeepsANestedComponentsOverride()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"),
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"),
            nested: true);
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled", nested: true);
        background.Width.ShouldBe(321f, "sanity: Enabled is set after the build, so it wins");

        (GumProjectSave after, ScreenSave afterScreen) = BuildProject(
            configureOuter: state => SetVariable(state, "Button1.Background.Width", 200f, "float"),
            nested: true);
        Reload(screenGue, after, before);

        (_, GraphicalUiElement fresh) = Show(after, afterScreen, "Enabled", nested: true);
        fresh.Width.ShouldBe(200f, "sanity: Enabled no longer sets Width, so PanelComp's value shows");
        background.Width.ShouldBe(fresh.Width);
    }

    [Fact]
    public void VariableRemovedFromComponentCategoryState_KeepsTheScreensOverrideThroughANestedComponent()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"),
            nested: true,
            configureScreen: state => SetVariable(state, "Panel1.Button1.Background.Width", 200f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled", nested: true);
        background.Width.ShouldBe(321f, "sanity: Enabled is set after the build, so it wins");

        (GumProjectSave after, ScreenSave afterScreen) = BuildProject(
            nested: true,
            configureScreen: state => SetVariable(state, "Panel1.Button1.Background.Width", 200f, "float"));
        Reload(screenGue, after, before);

        (_, GraphicalUiElement fresh) = Show(after, afterScreen, "Enabled", nested: true);
        fresh.Width.ShouldBe(200f, "sanity: Enabled no longer sets Width, so the screen's value shows");
        background.Width.ShouldBe(fresh.Width);
    }

    [Fact]
    public void ResetOfOneVariable_DoesNotReapplyTheScreensOtherUnchangedOverride()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureButtonDefault: state => SetVariable(state, "Background.Width", 321f, "float"),
            configureOuter: state => SetVariable(state, "Button1.Background.Height", 200f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, stateName: null);
        background.Height = 77f;

        (GumProjectSave after, _) = BuildProject(
            configureOuter: state => SetVariable(state, "Button1.Background.Height", 200f, "float"));
        Reload(screenGue, after, before);

        background.Height.ShouldBe(77f, "the file did not change Height, so the value set in code stays (#6980)");
    }

    [Fact]
    public void ResetOfChildWidth_DoesNotReapplyTheScreensUnchangedInstanceWidth()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureButtonDefault: state => SetVariable(state, "Background.Width", 321f, "float"),
            configureOuter: state => SetVariable(state, "Button1.Width", 200f, "float"));
        (GraphicalUiElement screenGue, _) = Show(before, beforeScreen, stateName: null);
        GraphicalUiElement button1 = FindButton(screenGue, nested: false);
        button1.Width = 77f;

        (GumProjectSave after, _) = BuildProject(
            configureOuter: state => SetVariable(state, "Button1.Width", 200f, "float"));
        Reload(screenGue, after, before);

        button1.Width.ShouldBe(77f, "only Background.Width was reset, so Button1's own Width set in code stays");
    }
}
