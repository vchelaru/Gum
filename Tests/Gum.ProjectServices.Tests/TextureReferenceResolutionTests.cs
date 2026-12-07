using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// GUM0009 accepts what a reference reads through a Sprite's or NineSlice's Texture and an enum value such as
/// TextureAddress.Custom, and still flags Texture on an instance that has none.
/// </summary>
public class TextureReferenceResolutionTests : BaseTestClass
{
    private const string PixelArtRow =
        "Width = (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width) * Floor(@Parent.Width / (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width))";

    private readonly ComponentSave _component;

    public TextureReferenceResolutionTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        List<VariableSave> spriteVariables = Project.StandardElements.Single(item => item.Name == "Sprite").DefaultState!.Variables;
        spriteVariables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        spriteVariables.Add(new VariableSave { Name = "TextureWidth", Type = "int", Value = 0, SetsValue = true });
        spriteVariables.Add(new VariableSave { Name = "TextureAddress", Type = "TextureAddress", Value = TextureAddress.EntireTexture, SetsValue = true });
        Project.StandardElements.Single(item => item.Name == "Container").DefaultState!.Variables
            .Add(new VariableSave { Name = "Width", Type = "float", Value = 100f, SetsValue = true });
        _component = new ComponentSave { Name = "Comp", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = _component };
        _component.States.Add(state);
        _component.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = _component });
        _component.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = _component });
        _component.Instances.Add(new InstanceSave { Name = "Nine", BaseType = "NineSlice", ParentContainer = _component });
        _component.Instances.Add(new InstanceSave { Name = "Lbl", BaseType = "Text", ParentContainer = _component });
        state.Variables.Add(new VariableSave { Name = "Spr.Parent", Type = "string", Value = "Holder", SetsValue = true });
        Project.Components.Add(_component);
    }

    [Theory]
    [InlineData("Spr", PixelArtRow)]
    [InlineData("Spr", "Width = @Texture.Height")]
    [InlineData("Nine", "Width = @Texture.Width")]
    [InlineData("Lbl", "Text = Spr.Texture.Name")]
    public void TextureAndEnumReads_AreResolvable(string owner, string line)
    {
        HeadlessErrorChecker.FindUnresolvableReference(_component, owner, line).ShouldBeNull();
    }

    [Theory]
    [InlineData("Width = @Texture.Width")]
    [InlineData("Width = @Parent.Width")]
    [InlineData("Width = Floor(@Parent.Width / @Texture.Width)")]
    [InlineData("Width = @TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width")]
    [InlineData(PixelArtRow)]
    public void Validator_TextureRowWithNothingDisplayed_IsNotAFailure(string line)
    {
        InstanceSave sprite = _component.GetInstance("Spr")!;

        var failures = new Gum.ProjectServices.Editing.VariableReferenceValidator()
            .GetFailures(_component, sprite, new[] { line }, liveRoot: null);

        failures.Select(failure => failure.Response.Message).ShouldBeEmpty();
    }

    [Fact]
    public void Validator_TextureNameIntoFloatWithNothingDisplayed_IsAFailure()
    {
        InstanceSave sprite = _component.GetInstance("Spr")!;

        var failures = new Gum.ProjectServices.Editing.VariableReferenceValidator()
            .GetFailures(_component, sprite, new[] { "Width = @Texture.Name" }, liveRoot: null);

        failures.ShouldHaveSingleItem();
    }

    [Fact]
    public void EnumTypeName_ShadowedByAnInstance_IsReadAsTheInstance()
    {
        _component.Instances.Add(new InstanceSave { Name = "TextureAddress", BaseType = "Container", ParentContainer = _component });

        HeadlessErrorChecker.FindUnresolvableReference(_component, "Spr", "Width = TextureAddress.Custom").ShouldNotBeNull();
    }

    [Fact]
    public void TextureRead_OnInstanceWithoutTexture_IsReported()
    {
        HeadlessErrorChecker.FindUnresolvableReference(_component, "Lbl", "Width = @Texture.Width").ShouldNotBeNull();
    }
}
