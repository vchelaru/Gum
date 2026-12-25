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
using System.Linq;
using System.Reflection;
using Xunit;
using static MonoGameGum.Tests.Forms.RefreshStylesValueTests;

namespace MonoGameGum.Tests.Forms;

/// <summary>RefreshStyles keeps code values with custom components, several screens, exposed variables and hot reloads in between.</summary>
public class RefreshStylesNestedValueTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static StateSave ScreenState(GumProjectSave project) => project.Screens.Single(s => s.Name == "TestScreen").DefaultState!;


    private static GraphicalUiElement Build(GumProjectSave project) => project.Screens.Single(s => s.Name == "TestScreen")
        .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);

    private static T Control<T>(GraphicalUiElement screen, string name = "Control1") where T : class =>
        (T)((InteractiveGue)screen.GetGraphicalUiElementByName(name)!).FormsControlAsObject!;

    // What codegen makes of a component with its own variable, plus the setter a game writes.
    public class Mascot : FrameworkElement
    {
        private string? _mood;
        public Mascot(InteractiveGue visual) : base(visual) { }
        public string? Mood
        {
            get => _mood;
            set
            {
                _mood = value;
                Visual.GetGraphicalUiElementByName("Face")!.X = value == "happy" ? 50 : value == "sad" ? 70 : 0;
            }
        }
    }

    public class MascotRuntime : ContainerRuntime
    {
        private string? _mood;
        public string? Mood
        {
            get => _mood;
            set
            {
                _mood = value;
                if (GetGraphicalUiElementByName("Face") is { } face)
                {
                    face.X = value == "happy" ? 50 : value == "sad" ? 70 : 0;
                }
            }
        }
    }

    private static (GumProjectSave, GraphicalUiElement) MascotScreen(bool isOnFormsClass)
    {
        GumProjectSave project = Project("CheckBox", (component, owner) => Author(component.DefaultState!, "IsChecked", false));
        ComponentSave mascot = new ComponentSave { Name = "Mascot", BaseType = "Container" };
        mascot.States.Add(new StateSave { Name = "Default", ParentContainer = mascot });
        mascot.Instances.Add(new InstanceSave { Name = "Face", BaseType = "Container", ParentContainer = mascot });
        Author(mascot.DefaultState!, "Face.X", 5f);
        Author(mascot.DefaultState!, "Mood", "happy");
        project.Components.Add(mascot);
        ScreenSave owner = project.Screens.Single(s => s.Name == "TestScreen");
        owner.Instances.Add(new InstanceSave { Name = "Mascot1", BaseType = "Mascot", ParentContainer = owner });
        Author(owner.DefaultState!, "Mascot1.Mood", "happy");
        project.Initialize();
        Show<CheckBox>(project);
        if (isOnFormsClass)
        {
            ElementSaveExtensions.RegisterGueInstantiation("Mascot", () => new MascotForms());
        }
        else
        {
            ElementSaveExtensions.RegisterGueInstantiation("Mascot", () => new MascotRuntime());
        }
        return (project, Build(project));
    }

    private class MascotForms : ContainerRuntime
    {
        public override void AfterFullCreation()
        {
            base.AfterFullCreation();
            FormsControlAsObject = new Mascot(this);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void CustomComponentElsewhere_KeepsItsLook(bool isOnFormsClass, bool codeSetsMood)
    {
        (GumProjectSave project, GraphicalUiElement screen) = MascotScreen(isOnFormsClass);
        GraphicalUiElement mascot = screen.GetGraphicalUiElementByName("Mascot1")!;
        GraphicalUiElement face = mascot.GetGraphicalUiElementByName("Face")!;
        face.X.ShouldBe(50, "before");
        object holder = isOnFormsClass ? ((InteractiveGue)mascot).FormsControlAsObject! : mascot;
        PropertyInfo mood = holder.GetType().GetProperty("Mood")!;
        Control<CheckBox>(screen).IsChecked = true;
        if (codeSetsMood)
        {
            mood.SetValue(holder, "sad");
        }

        screen.RefreshStyles();

        // The property and the look agree, whichever value wins.
        (mood.GetValue(holder), face.X).ShouldBe(((string?)mood.GetValue(holder), (string?)mood.GetValue(holder) == "happy" ? 50 : 70));
        Control<CheckBox>(screen).IsChecked.ShouldBe(true);
    }

    [Fact]
    public void TwoOpenScreens_EachGetsTheChangeWhenItIsRefreshed()
    {
        GumProjectSave project = Project("Slider", (_, owner) => Author(owner.DefaultState!, "Control1.Value", 10.0));
        (GraphicalUiElement first, Slider firstSlider) = Show<Slider>(project);
        GraphicalUiElement second = Build(project);
        Slider secondSlider = Control<Slider>(second);
        secondSlider.Value = 60;

        Author(ScreenState(project), "Control1.Value", 20.0);
        first.RefreshStyles();
        first.RefreshStyles();
        (firstSlider.Value, secondSlider.Value).ShouldBe((20, 60));
        second.RefreshStyles();
        secondSlider.Value.ShouldBe(20);
        secondSlider.Value = 70;
        second.RefreshStyles();
        secondSlider.Value.ShouldBe(70);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HotReloadBetweenRefreshes(bool hotReloadChangesTheValue)
    {
        GumProjectSave project = Project("Slider", (_, owner) => Author(owner.DefaultState!, "Control1.Value", 10.0));
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        Author(ScreenState(project), "Control1.Value", 20.0);
        screen.RefreshStyles();
        slider.Value = 60;

        GumProjectSave edited = Project("Slider", (_, owner) =>
        {
            Author(owner.DefaultState!, "Control1.Value", hotReloadChangesTheValue ? 30.0 : 20.0);
            Author(owner.DefaultState!, "Control1.X", 25f);
        });
        ObjectFinder.Self.GumProjectSave = edited;
        Gum.GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default, project);
        slider.Value.ShouldBe(hotReloadChangesTheValue ? 30 : 60, "reload");
        slider.Value = 65;
        screen.RefreshStyles();
        slider.Value.ShouldBe(65, "refresh after reload");
        Author(ScreenState(edited), "Control1.Value", 40.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(40, "change after reload");
    }

    // A panel component holds the slider and exposes its Value; the screen gives the exposed variable a value.
    [Fact]
    public void ExposedVariableOfAnOuterComponent_ChangeArrives()
    {
        GumProjectSave project = Project("Slider", (_, owner) => { });
        ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
        panel.States.Add(new StateSave { Name = "Default", ParentContainer = panel });
        panel.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Controls/Slider", ParentContainer = panel });
        Author(panel.DefaultState!, "Inner.Value", 10.0);
        panel.DefaultState!.Variables.Single(v => v.Name == "Inner.Value").ExposedAsName = "Volume";
        project.Components.Add(panel);
        ScreenSave owner = project.Screens.Single(s => s.Name == "TestScreen");
        owner.Instances.Add(new InstanceSave { Name = "Panel1", BaseType = "Panel", ParentContainer = owner });
        Author(owner.DefaultState!, "Panel1.Volume", 20.0);
        project.Initialize();
        GraphicalUiElement screen = Show<Slider>(project).Screen;
        Slider slider = Control<Slider>(screen.GetGraphicalUiElementByName("Panel1")!, "Inner");
        slider.Value.ShouldBe(20, "built");

        slider.Value = 60;
        screen.RefreshStyles();
        slider.Value.ShouldBe(60, "kept");
        Author(owner.DefaultState!, "Panel1.Volume", 30.0);
        screen.RefreshStyles();
        slider.Value.ShouldBe(30, "changed");
    }

    [Theory]
    [InlineData("exposed")]
    [InlineData("category")]
    public void HotReloadAlone_ChangeReplacesACodeValue(string kind)
    {
        GumProjectSave Version(double value) => Project("Slider", (component, owner) =>
        {
            StateSave loud = new StateSave { Name = "Loud", ParentContainer = component };
            Author(loud, "Value", value);
            StateSaveCategory category = new StateSaveCategory { Name = "Volume" };
            category.States.Add(loud);
            component.Categories.Add(category);
            if (kind == "category")
            {
                owner.DefaultState!.SetValue("Control1.VolumeState", "Loud", "Volume");
            }
        });
        GumProjectSave WithPanel(GumProjectSave project, double value)
        {
            if (kind == "exposed")
            {
                ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
                panel.States.Add(new StateSave { Name = "Default", ParentContainer = panel });
                panel.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Controls/Slider", ParentContainer = panel });
                Author(panel.DefaultState!, "Inner.Value", 10.0);
                panel.DefaultState!.Variables.Single(v => v.Name == "Inner.Value").ExposedAsName = "Volume";
                project.Components.Add(panel);
                ScreenSave owner = project.Screens.Single(s => s.Name == "TestScreen");
                owner.Instances.Add(new InstanceSave { Name = "Panel1", BaseType = "Panel", ParentContainer = owner });
                Author(owner.DefaultState!, "Panel1.Volume", value);
                project.Initialize();
            }
            return project;
        }
        GumProjectSave before = WithPanel(Version(20), 20);
        GraphicalUiElement screen = Show<Slider>(before).Screen;
        Slider slider = kind == "exposed"
            ? Control<Slider>(screen.GetGraphicalUiElementByName("Panel1")!, "Inner")
            : Control<Slider>(screen);
        slider.Value.ShouldBe(20, "built");
        slider.Value = 60;

        GumProjectSave edited = WithPanel(Version(30), 30);
        ObjectFinder.Self.GumProjectSave = edited;
        Gum.GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default, before);

        slider.Value.ShouldBe(30);
    }

    // The game changes the style and calls only RefreshStyles, without ApplyAllVariableReferences.
    [Fact]
    public void ReferenceWithoutApplyAll_ChangeArrives()
    {
        GumExpressionService.Initialize();
        ComponentSave styles = new ComponentSave { Name = "TestStyles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        Author(styles.DefaultState!, "Width", 10f);
        GumProjectSave project = Project("Slider", (_, owner) =>
        {
            VariableListSave<string> rows = new VariableListSave<string> { Name = "Control1.VariableReferences", Type = "string" };
            rows.Value.Add("Value = Components/TestStyles.Width");
            owner.DefaultState!.VariableLists.Add(rows);
        });
        project.Components.Add(styles);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        (GraphicalUiElement screen, Slider slider) = Show<Slider>(project);
        slider.Value.ShouldBe(10, "built");

        Author(styles.DefaultState!, "Width", 20f);
        screen.RefreshStyles();
        slider.Value.ShouldBe(20);
    }
}
