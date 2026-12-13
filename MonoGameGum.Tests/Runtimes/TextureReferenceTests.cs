using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// On a Sprite or NineSlice, <c>Texture</c> on the right side of a variable reference is the loaded texture:
/// <c>@Texture.Width</c>, <c>@Texture.Height</c> and <c>@Texture.Name</c> read it, while <c>TextureWidth</c> stays the
/// source rectangle.
/// </summary>
public class TextureReferenceTests : BaseTestClass
{
    private const string PixelArtRow =
        "Width = (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width) * Floor(@Parent.Width / (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width))";

    private readonly IContentLoader? _originalLoader;
    private readonly List<string> _errors = new();

    public TextureReferenceTests()
    {
        _originalLoader = LoaderManager.Self.ContentLoader;
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(It.IsAny<string>()))
            .Returns((string name) => name.EndsWith("b.png") ? MakeTexture(25, 10, name) : MakeTexture(30, 20, name));
        LoaderManager.Self.ContentLoader = loader.Object;
        // BaseTestClass.Dispose clears the cache, embedded fonts included, so register Lbl's Arial 18 again.
        string arialName = System.IO.Path.GetFileName(BmfcSave.GetFontCacheFileNameFor(18, "Arial", 0, true));
        LoaderManager.Self.AddDisposable($"EmbeddedResource.MonoGameGum.Content.{arialName}", Text.DefaultBitmapFont!,
            LoaderManager.ExistingContentBehavior.Replace);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    private void Record(string message) => _errors.Add(message);

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= Record;
        LoaderManager.Self.ContentLoader = _originalLoader;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static Texture2D MakeTexture(int width, int height, string name)
    {
        System.Type type = typeof(Texture2D);
        var texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        texture.Name = name;
        return texture;
    }

    // Comp holds Holder (Width 100) and, inside it, Spr (a Sprite showing a.png, 30x20), plus Lbl (a Text).
    private static ComponentSave Build(string owner, string row, string spriteType = "Sprite")
    {
        GumExpressionService.Initialize();

        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Text", "Sprite", "NineSlice" })
        {
            StandardElementSave element = new StandardElementSave { Name = name };
            element.States.Add(StandardElementsManager.Self.GetDefaultStateFor(name)!);
            element.DefaultState!.ParentContainer = element;
            project.StandardElements.Add(element);
        }
        StandardRuntimeRegistrations.Register();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave component = new ComponentSave { Name = "Comp", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Spr", BaseType = spriteType, ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Lbl", BaseType = "Text", ParentContainer = component });
        Add(state, "Holder.Width", "float", 100f);
        Add(state, "Holder.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(state, "Spr.Parent", "string", "Holder");
        Add(state, "Spr.SourceFile", "string", "a.png");
        Add(state, "Spr.Width", "float", 1f);
        Add(state, "Spr.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(state, "Lbl.Text", "string", "orig");
        // Lbl's font must resolve, or the first test to build it records a font error in _errors and later ones
        // don't (the unresolvable-font cache is static), so a result depends on test order (#9201).
        Add(state, "Lbl.Font", "string", "Arial");

        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = owner + ".VariableReferences" };
        list.Value.Add(row);
        state.VariableLists.Add(list);
        project.Components.Add(component);
        return component;
    }

    private static void Add(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static GraphicalUiElement Child(GraphicalUiElement root, string name) => root.GetGraphicalUiElementByName(name)!;

    [Fact]
    public void AtTextureWidth_WithoutGumExpressions_ReadsLoadedTextureWidthIntoAnInt()
    {
        ComponentSave component = Build("Spr", "TextureWidth = @Texture.Width");
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;

        GraphicalUiElement root = component.ToGraphicalUiElement();

        ((Gum.GueDeriving.SpriteRuntime)Child(root, "Spr")).TextureWidth.ShouldBe(30);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void AtTextureWidth_WithoutGumExpressions_IntoAFloat_IsReported()
    {
        ComponentSave component = Build("Spr", "Width = @Texture.Width");
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;

        GraphicalUiElement root = component.ToGraphicalUiElement();

        // Like any int read into a float without Gum.Expressions (Width = @TextureWidth).
        Child(root, "Spr").Width.ShouldBe(1f);
        _errors.ShouldContain(error => error.Contains("Gum.Expressions"));
    }

    [Fact]
    public void EnumTypeName_ShadowedByAnInstance_IsNotReadAsTheEnum()
    {
        ComponentSave component = Build("Spr", "Width = @TextureAddress == TextureAddress.EntireTexture ? 5 : 6");
        component.Instances.Add(new InstanceSave { Name = "TextureAddress", BaseType = "Container", ParentContainer = component });

        GraphicalUiElement root = component.ToGraphicalUiElement();

        // TextureAddress.EntireTexture reads the instance, which has no such variable, so the row has no value.
        Child(root, "Spr").Width.ShouldBe(1f);
    }

    [Fact]
    public void AtTextureWidth_Sprite_ReadsLoadedTextureWidth()
    {
        ComponentSave component = Build("Spr", "Width = @Texture.Width");

        GraphicalUiElement root = component.ToGraphicalUiElement();

        Child(root, "Spr").Width.ShouldBe(30f);
    }

    [Fact]
    public void AtTextureHeight_NineSlice_ReadsLoadedTextureHeight()
    {
        ComponentSave component = Build("Spr", "Width = @Texture.Height", "NineSlice");

        GraphicalUiElement root = component.ToGraphicalUiElement();

        Child(root, "Spr").Width.ShouldBe(20f);
    }

    [Fact]
    public void TextureName_ReadFromAnotherInstance_GivesTheTextureName()
    {
        ComponentSave component = Build("Lbl", "Text = Spr.Texture.Name");

        GraphicalUiElement root = component.ToGraphicalUiElement();

        ((Gum.GueDeriving.TextRuntime)Child(root, "Lbl")).Text!.ShouldEndWith("a.png");
    }

    [Theory]
    [InlineData("Width = @TextureAddress == TextureAddress.EntireTexture ? 5 : 6", 5f)]
    [InlineData("Width = @TextureAddress == TextureAddress.Custom ? 5 : 6", 6f)]
    [InlineData("Width = @TextureAddress != TextureAddress.Custom ? 5 : 6", 5f)]
    [InlineData("Width = @TextureAddress == \"EntireTexture\" ? 5 : 6", 5f)]
    public void EnumComparison_EnumMemberOrName_Compares(string row, float expected)
    {
        ComponentSave component = Build("Spr", row);
        GraphicalUiElement root = component.ToGraphicalUiElement();
        Child(root, "Spr").Width.ShouldBe(expected, string.Join("|", _errors));
    }

    [Fact]
    public void PixelArtRow_EntireTexture_LargestMultipleOfTextureWidth()
    {
        ComponentSave component = Build("Spr", PixelArtRow);

        GraphicalUiElement root = component.ToGraphicalUiElement();

        // 30 * Floor(100 / 30)
        Child(root, "Spr").Width.ShouldBe(90f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void PixelArtRow_CustomAddress_LargestMultipleOfSourceWidth()
    {
        ComponentSave component = Build("Spr", PixelArtRow);
        Add(component.DefaultState!, "Spr.TextureAddress", "TextureAddress", TextureAddress.Custom);
        Add(component.DefaultState!, "Spr.TextureWidth", "int", 40);

        GraphicalUiElement root = component.ToGraphicalUiElement();

        // 40 * Floor(100 / 40)
        Child(root, "Spr").Width.ShouldBe(80f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void PixelArtRow_SourceFileChangedLive_Reevaluates()
    {
        ComponentSave component = Build("Spr", PixelArtRow);
        GraphicalUiElement root = component.ToGraphicalUiElement();

        Child(root, "Spr").SetProperty("SourceFile", "b.png");

        // 25 * Floor(100 / 25)
        Child(root, "Spr").Width.ShouldBe(100f);
    }

    [Fact]
    public void PixelArtRow_TypedSourceFileNameChanged_Reevaluates()
    {
        ComponentSave component = Build("Spr", PixelArtRow);
        GraphicalUiElement root = component.ToGraphicalUiElement();

        ((Gum.GueDeriving.SpriteRuntime)Child(root, "Spr")).SourceFileName = "b.png";

        Child(root, "Spr").Width.ShouldBe(100f);
    }

    [Fact]
    public void ToolPath_WithLiveRoot_WritesTextureWidth()
    {
        ComponentSave component = Build("Spr", "Width = @Texture.Width");
        GraphicalUiElement root = component.ToGraphicalUiElement();

        component.DefaultState!.SetValue("Spr.Width", 1f, "float");
        component.ApplyVariableReferences(component.DefaultState!, root);

        component.DefaultState!.GetValue("Spr.Width").ShouldBe(30f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextureName_NoLiveTree_HasNoValue(bool useExpressions)
    {
        ComponentSave component = Build("Lbl", "Text = Spr.Texture.Name");
        if (!useExpressions)
        {
            ElementSaveExtensions.CustomEvaluateExpression = null;
            ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        }

        component.ApplyVariableReferences(component.DefaultState!);

        component.DefaultState!.GetValue("Lbl.Text").ShouldBe("orig");
    }

    [Fact]
    public void ComponentCustomVariableNamedTexture_IsReadAsTheVariable()
    {
        ComponentSave component = Build("Lbl", "Text = Texture");
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Texture", Type = "string", Value = "custom", SetsValue = true, IsCustomVariable = true });

        GraphicalUiElement root = component.ToGraphicalUiElement();

        ((Gum.GueDeriving.TextRuntime)Child(root, "Lbl")).Text.ShouldBe("custom");
    }
}
