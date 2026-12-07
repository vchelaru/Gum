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

    [Fact]
    public void TextureRead_OnInstanceWithoutTexture_IsReported()
    {
        HeadlessErrorChecker.FindUnresolvableReference(_component, "Lbl", "Width = @Texture.Width").ShouldNotBeNull();
    }
}
