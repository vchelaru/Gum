using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;
using System;
using System.IO;
using Xunit;

namespace SkiaGum.Tests.Forms;

/// <summary>
/// A Sprite or NineSlice component with a Forms behavior builds as a DefaultFromFile*Runtime (not the
/// standard's own Runtime) holding the standard's renderable. The standard's values still reach that
/// renderable on Skia, in the default state or a category state.
/// </summary>
public class SpriteRootedFormsComponentValuesSkiaTests : BaseTestClass
{
    public static TheoryData<string, string, string, object, object> StandardValues => new()
    {
        { "Sprite", "Red", "int", 40, 40 },
        { "Sprite", "Green", "int", 50, 50 },
        { "Sprite", "Blue", "int", 30, 30 },
        { "Sprite", "Alpha", "int", 60, 60 },
        { "Sprite", "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30), new SKColor(10, 20, 30, 70) },
        { "Sprite", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive, Gum.RenderingLibrary.Blend.Additive },
        { "Sprite", "Animate", "bool", true, true },
        { "Sprite", "TextureAddress", "TextureAddress", TextureAddress.Custom, TextureAddress.Custom },
        { "Sprite", "TextureLeft", "int", 5, 5 },

        { "NineSlice", "Red", "int", 40, 40 },
        { "NineSlice", "Green", "int", 50, 50 },
        { "NineSlice", "Blue", "int", 30, 30 },
        { "NineSlice", "Alpha", "int", 60, 60 },
        { "NineSlice", "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30), new SKColor(10, 20, 30, 70) },
        { "NineSlice", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive, Gum.RenderingLibrary.Blend.Additive },
        { "NineSlice", "Animate", "bool", true, true },
        { "NineSlice", "BorderScale", "float", 2f, 2f },
        { "NineSlice", "CustomBorderScaleLeft", "float?", 3f, 3f },
        { "NineSlice", "CustomFrameTextureCoordinateWidth", "float?", 8f, 8f },
        { "NineSlice", "CustomFrameTextureCoordinateLeft", "float?", 4f, 4f },
        { "NineSlice", "IsTilingMiddleSections", "bool", true, true },
        { "NineSlice", "TextureAddress", "TextureAddress", TextureAddress.Custom, TextureAddress.Custom },
    };

    [Theory]
    [MemberData(nameof(StandardValues))]
    public void ByName_FormsBehaviorRoot_DefaultStateValue_ReachesRenderable(string standard, string variable, string type, object value, object expected)
    {
        GraphicalUiElement visual = Build(standard, defaultValues: [Authored(variable, type, value)], categoryValues: []);

        visual.ShouldBeAssignableTo<InteractiveGue>()!.FormsControlAsObject.ShouldBeOfType<Gum.Forms.Controls.Button>();
        ReadBack(visual, variable).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(StandardValues))]
    public void ByName_FormsBehaviorRoot_CategoryStateValue_ReachesRenderable(string standard, string variable, string type, object value, object expected)
    {
        GraphicalUiElement visual = Build(standard, defaultValues: [], categoryValues: [Authored(variable, type, value)]);

        visual.ApplyState("Look", "Tinted");

        ReadBack(visual, variable).ShouldBe(expected);
    }

    // Texture address and coordinates belong to the GraphicalUiElement; Animate to the renderable's
    // AnimationLogic; everything else is a property on the renderable.
    private static object? ReadBack(GraphicalUiElement visual, string variable)
    {
        object renderable = visual.RenderableComponent.ShouldNotBeNull();
        return variable switch
        {
            "TextureAddress" => visual.TextureAddress,
            "TextureLeft" => visual.TextureLeft,
            "Animate" => renderable switch
            {
                Sprite sprite => sprite.AnimationLogic.Animate,
                NineSlice nineSlice => nineSlice.AnimationLogic.Animate,
                _ => throw new InvalidOperationException(renderable.GetType().Name),
            },
            _ => renderable.GetType().GetProperty(variable).ShouldNotBeNull().GetValue(renderable),
        };
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static GraphicalUiElement Build(string standard, VariableSave[] defaultValues, VariableSave[] categoryValues)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = standard + "Button", BaseType = standard };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(defaultValues);
        component.States.Add(defaultState);
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave tinted = new StateSave { Name = "Tinted", ParentContainer = component };
        tinted.Variables.AddRange(categoryValues);
        category.States.Add(tinted);
        component.Categories.Add(category);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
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
