using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A standard-rooted component with a Forms behavior builds as a DefaultFromFile*Runtime (an InteractiveGue)
/// holding the standard's renderable, not as the standard's own Runtime. The standard's values set on the
/// component, in the default state or a category state, still reach that renderable.
/// </summary>
public class SpriteRootedFormsComponentValuesTests : BaseTestClass
{
    public static TheoryData<string, string, string, object> StandardValues => new()
    {
        { "Sprite", "Red", "int", 40 },
        { "Sprite", "Green", "int", 50 },
        { "Sprite", "Blue", "int", 30 },
        { "Sprite", "Alpha", "int", 60 },
        { "Sprite", "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30) },
        { "Sprite", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive },
        { "Sprite", "Animate", "bool", true },
        { "Sprite", "TextureAddress", "TextureAddress", TextureAddress.Custom },
        { "Sprite", "TextureLeft", "int", 5 },

        { "NineSlice", "Red", "int", 40 },
        { "NineSlice", "Green", "int", 50 },
        { "NineSlice", "Blue", "int", 30 },
        { "NineSlice", "Alpha", "int", 60 },
        { "NineSlice", "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30) },
        { "NineSlice", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive },
        { "NineSlice", "BorderScale", "float", 2f },
        { "NineSlice", "CustomBorderScaleLeft", "float?", 3f },
        { "NineSlice", "CustomFrameTextureCoordinateWidth", "float?", 8f },
        { "NineSlice", "CustomFrameTextureCoordinateLeft", "float?", 4f },
        { "NineSlice", "IsTilingMiddleSections", "bool", true },
        { "NineSlice", "TextureAddress", "TextureAddress", TextureAddress.Custom },

        // Color and blend only: a Text root's font values live on TextRuntime, which this root is not.
        { "Text", "Red", "int", 40 },
        { "Text", "Green", "int", 50 },
        { "Text", "Blue", "int", 30 },
        { "Text", "Alpha", "int", 60 },
        { "Text", "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30) },
        { "Text", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive },
    };

    [Theory]
    [MemberData(nameof(StandardValues))]
    public void ByName_FormsBehaviorRoot_DefaultStateValue_ReachesRenderable(string standard, string variable, string type, object value)
    {
        InteractiveGue visual = Build(standard, defaultValues: [Authored(variable, type, value)], categoryValues: []);

        visual.FormsControlAsObject.ShouldBeOfType<Gum.Forms.Controls.Button>();
        ReadBack(visual, variable).ShouldBe(Expected(variable, value));
    }

    [Theory]
    [MemberData(nameof(StandardValues))]
    public void ByName_FormsBehaviorRoot_CategoryStateValue_ReachesRenderable(string standard, string variable, string type, object value)
    {
        InteractiveGue visual = Build(standard, defaultValues: [], categoryValues: [Authored(variable, type, value)]);

        visual.ApplyState("Look", "Tinted");

        ReadBack(visual, variable).ShouldBe(Expected(variable, value));
    }

    // Texture address and coordinates belong to the GraphicalUiElement on every standard; everything
    // else is read from the renderable.
    private static object? ReadBack(InteractiveGue visual, string variable)
    {
        object renderable = visual.RenderableComponent.ShouldNotBeNull();
        return variable switch
        {
            "TextureAddress" => visual.TextureAddress,
            "TextureLeft" => visual.TextureLeft,
            "Blend" => ReadMember(renderable, "BlendState"),
            _ => ReadMember(renderable, variable),
        };
    }

    // Sprite.Color is a field on the XNA-family renderable; everything else is a property.
    private static object? ReadMember(object renderable, string name)
    {
        Type type = renderable.GetType();
        System.Reflection.PropertyInfo? property = type.GetProperty(name);
        if (property != null)
        {
            return property.GetValue(renderable);
        }
        System.Reflection.FieldInfo? field = type.GetField(name);
        field.ShouldNotBeNull($"{type.Name} has no member {name}");
        return field.GetValue(renderable);
    }

    private static object Expected(string variable, object value) => variable switch
    {
        "Blend" => Gum.RenderingLibrary.BlendExtensions.ToBlendState((Gum.RenderingLibrary.Blend)value),
        _ => value,
    };

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static InteractiveGue Build(string standard, VariableSave[] defaultValues, VariableSave[] categoryValues)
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
