using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Sprite or NineSlice component with a Forms behavior builds as a DefaultFromFile*Runtime holding the standard's
/// renderable. The standard's values set on the component reach that renderable.
/// </summary>
public class SpriteRootedFormsComponentValuesTests : BaseTestClass
{
    [Fact]
    public void ByName_SpriteRootWithButtonBehavior_AppliesSpriteValuesToRenderable()
    {
        InteractiveGue visual = Build("Sprite",
            Authored("Red", "int", 40),
            Authored("Blue", "int", 30),
            Authored("Blend", "Blend", Gum.RenderingLibrary.Blend.Additive),
            Authored("Animate", "bool", true));

        visual.FormsControlAsObject.ShouldBeOfType<Gum.Forms.Controls.Button>();
        Sprite sprite = visual.RenderableComponent.ShouldBeOfType<Sprite>();
        sprite.Red.ShouldBe(40);
        sprite.Blue.ShouldBe(30);
        sprite.Animate.ShouldBeTrue();
        sprite.BlendState.ShouldBe(Gum.RenderingLibrary.BlendExtensions.ToBlendState(Gum.RenderingLibrary.Blend.Additive));
    }

    [Fact]
    public void ByName_NineSliceRootWithButtonBehavior_AppliesNineSliceValuesToRenderable()
    {
        InteractiveGue visual = Build("NineSlice",
            Authored("Red", "int", 40),
            Authored("Blend", "Blend", Gum.RenderingLibrary.Blend.Additive));

        NineSlice nineSlice = visual.RenderableComponent.ShouldBeOfType<NineSlice>();
        nineSlice.Red.ShouldBe(40);
        nineSlice.BlendState.ShouldBe(Gum.RenderingLibrary.BlendExtensions.ToBlendState(Gum.RenderingLibrary.Blend.Additive));
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static InteractiveGue Build(string standard, params VariableSave[] values)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = standard + "Button", BaseType = standard };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(values);
        component.States.Add(defaultState);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return component.ToGraphicalUiElement().ShouldBeAssignableTo<InteractiveGue>()!;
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
