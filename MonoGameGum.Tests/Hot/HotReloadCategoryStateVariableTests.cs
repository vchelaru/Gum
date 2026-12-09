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
/// A variable a category state used to set and no longer does, such as a Button's Enabled state
/// losing <c>Background.Width</c> to an undo in the Gum tool. The visual is in that state, so the
/// reload re-applies it, but re-applying a state only sets what it still has: the removed variable
/// has to go back to the default-state value, as it would on a restart.
/// </summary>
public class HotReloadCategoryStateVariableTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    /// <summary>
    /// A ButtonComp component with a Background Container and a ButtonCategory (Enabled, Pressed),
    /// and a screen holding one instance of it. Each call is one version of the saved project.
    /// </summary>
    private static (GumProjectSave project, ScreenSave screen) BuildProject(
        Action<StateSave>? configureDefault = null,
        Action<StateSave>? configureEnabled = null,
        Action<StateSave>? configurePressed = null,
        bool includeEnabled = true)
    {
        GumProjectSave project = new GumProjectSave();

        StandardElementSave container = new StandardElementSave { Name = "Container" };
        StateSave containerDefault = new StateSave { Name = "Default", ParentContainer = container };
        SetVariable(containerDefault, "Width", 100f, "float");
        container.States.Add(containerDefault);
        project.StandardElements.Add(container);

        ComponentSave button = new ComponentSave { Name = "ButtonComp", BaseType = "Container" };
        StateSave buttonDefault = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(buttonDefault);
        button.Instances.Add(new InstanceSave { Name = "Background", BaseType = "Container", ParentContainer = button });
        configureDefault?.Invoke(buttonDefault);

        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        if (includeEnabled)
        {
            StateSave enabled = new StateSave { Name = "Enabled", ParentContainer = button };
            configureEnabled?.Invoke(enabled);
            category.States.Add(enabled);
        }
        StateSave pressed = new StateSave { Name = "Pressed", ParentContainer = button };
        configurePressed?.Invoke(pressed);
        category.States.Add(pressed);
        button.Categories.Add(category);
        project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Button1", BaseType = "ButtonComp", ParentContainer = screen });
        project.Screens.Add(screen);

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

    /// <summary>Builds the screen from <paramref name="project"/> and puts Button1 in <paramref name="stateName"/>, as a Forms Button does.</summary>
    private static (GraphicalUiElement screenGue, GraphicalUiElement background) Show(
        GumProjectSave project, ScreenSave screen, string stateName)
    {
        ObjectFinder.Self.GumProjectSave = project;
        GraphicalUiElement screenGue = screen.ToGraphicalUiElement();
        GraphicalUiElement button1 = Find(screenGue, "Button1");
        button1.SetProperty("ButtonCategoryState", stateName);
        return (screenGue, Find(button1, "Background"));
    }

    private static void Reload(GraphicalUiElement root, GumProjectSave newProject)
    {
        ObjectFinder.Self.GumProjectSave = newProject;
        GumHotReloadManager.ApplyDiff(new[] { root }, newProject, SystemManagers.Default);
    }

    [Fact]
    public void VariableRemovedFromTheAppliedCategoryState_ResetsToTheDefaultStateValue()
    {
        (GumProjectSave before, ScreenSave beforeScreen) =
            BuildProject(configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: the Enabled state sets the width");

        (GumProjectSave after, _) = BuildProject();
        Reload(screenGue, after);

        background.Width.ShouldBe(100f, "Enabled no longer sets Width, so the Container default applies, as on a restart");
    }

    [Fact]
    public void VariableRemovedFromTheAppliedCategoryState_ResetsToTheComponentsOwnDefault()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureDefault: state => SetVariable(state, "Background.Width", 50f, "float"),
            configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: the Enabled state wins over the default state");

        (GumProjectSave after, _) = BuildProject(configureDefault: state => SetVariable(state, "Background.Width", 50f, "float"));
        Reload(screenGue, after);

        background.Width.ShouldBe(50f);
    }

    [Fact]
    public void VariableRemovedFromTheDefaultState_ResetsToTheStandardDefault()
    {
        // The default-state path, which already worked: the control case for the category-state tests.
        (GumProjectSave before, ScreenSave beforeScreen) =
            BuildProject(configureDefault: state => SetVariable(state, "Background.Width", 321f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: the default state sets the width");

        (GumProjectSave after, _) = BuildProject();
        Reload(screenGue, after);

        background.Width.ShouldBe(100f);
    }

    [Fact]
    public void VariableAddedBackToTheAppliedCategoryState_AppliesAgain()
    {
        // Redo after the undo: the state gets the variable back.
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject();
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(100f, "sanity: nothing sets the width yet");

        (GumProjectSave after, _) =
            BuildProject(configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"));
        Reload(screenGue, after);

        background.Width.ShouldBe(321f);
    }

    [Fact]
    public void VariableRemovedFromAStateTheVisualIsNotIn_LeavesTheAppliedStatesValue()
    {
        (GumProjectSave before, ScreenSave beforeScreen) = BuildProject(
            configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"),
            configurePressed: state => SetVariable(state, "Background.Width", 77f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Pressed");
        background.Width.ShouldBe(77f, "sanity: Pressed is applied");

        (GumProjectSave after, _) =
            BuildProject(configurePressed: state => SetVariable(state, "Background.Width", 77f, "float"));
        Reload(screenGue, after);

        background.Width.ShouldBe(77f);
    }

    [Fact]
    public void VariableRemovedFromAnEarlierState_ResetsWhenSwitchingBack()
    {
        // Enabled set the width, then the visual moved to Pressed, which does not set it, so the value stays.
        (GumProjectSave before, ScreenSave beforeScreen) =
            BuildProject(configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        GraphicalUiElement button1 = Find(screenGue, "Button1");
        button1.SetProperty("ButtonCategoryState", "Pressed");
        background.Width.ShouldBe(321f, "sanity: Pressed does not set the width, so Enabled's value stays");

        (GumProjectSave after, _) = BuildProject();
        Reload(screenGue, after);
        button1.SetProperty("ButtonCategoryState", "Enabled");

        background.Width.ShouldBe(100f, "no state sets Width any more, so the Container default applies, as on a restart");
    }

    [Fact]
    public void AppliedCategoryStateDeleted_ResetsWhatItSet()
    {
        (GumProjectSave before, ScreenSave beforeScreen) =
            BuildProject(configureEnabled: state => SetVariable(state, "Background.Width", 321f, "float"));
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: the Enabled state sets the width");

        (GumProjectSave after, _) = BuildProject(includeEnabled: false);
        Reload(screenGue, after);

        background.Width.ShouldBe(100f, "a restart cannot apply a state that no longer exists");
    }

    [Fact]
    public void VariableRemovedFromABaseTypesCategoryState_ResetsOnTheDerivedVisual()
    {
        // The category lives on ButtonComp, the screen holds a DerivedButton.
        static (GumProjectSave, ScreenSave) BuildDerived(bool enabledSetsWidth)
        {
            (GumProjectSave project, ScreenSave screen) = BuildProject(
                configureEnabled: enabledSetsWidth ? state => SetVariable(state, "Background.Width", 321f, "float") : null);
            ComponentSave derived = new ComponentSave { Name = "DerivedButton", BaseType = "ButtonComp" };
            derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
            derived.Instances.Add(new InstanceSave { Name = "Background", BaseType = "Container", ParentContainer = derived, DefinedByBase = true });
            project.Components.Add(derived);
            screen.Instances[0].BaseType = "DerivedButton";
            return (project, screen);
        }

        (GumProjectSave before, ScreenSave beforeScreen) = BuildDerived(enabledSetsWidth: true);
        (GraphicalUiElement screenGue, GraphicalUiElement background) = Show(before, beforeScreen, "Enabled");
        background.Width.ShouldBe(321f, "sanity: the base type's Enabled state sets the width");

        (GumProjectSave after, _) = BuildDerived(enabledSetsWidth: false);
        ObjectFinder.Self.GumProjectSave = after;
        GumHotReloadManager.ApplyDiff(new[] { screenGue }, after, SystemManagers.Default, before);

        background.Width.ShouldBe(100f);
    }
}
