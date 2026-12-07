using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A value written straight to a renderable, past the GraphicalUiElement setters, lays out no element. The
/// next layout that reaches the element (here, one started by a sibling row) picks it up.
/// </summary>
public class DirectRenderableWriteLayoutTests : BaseTestClass
{
    class TexturedRenderable : InvisibleRenderable, ITextureCoordinate
    {
        public System.Drawing.Rectangle? SourceRectangle { get; set; }
        bool ITextureCoordinate.Wrap { get; set; }
        public float? TextureWidth { get; set; }
        public float? TextureHeight { get; set; }
    }

    static void AddText(GraphicalUiElement parent, string name, string text)
    {
        TextRuntime textRuntime = new() { Name = name };
        textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Width = 0;
        textRuntime.Height = 0;
        textRuntime.Text = text;
        parent.AddChild(textRuntime);
    }

    [Fact]
    public void RawTextWrittenOnRenderable_ShouldResizeText_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows => AddText(rows.Subject, "Label", "Short"),
            rows => ((IText)rows.Get("Label").RenderableComponent).RawText = "A much longer label");
    }

    [Fact]
    public void RawTextWrittenOnRenderable_ShouldResizeNestedText_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                ContainerRuntime middle = new() { Name = "Middle" };
                middle.WidthUnits = DimensionUnitType.RelativeToChildren;
                middle.HeightUnits = DimensionUnitType.RelativeToChildren;
                middle.Width = 0;
                middle.Height = 0;
                middle.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                rows.Subject.AddChild(middle);
                AddText(middle, "Label", "Short");
                AddText(middle, "After", "After");
            },
            rows => ((IText)rows.Get("Label").RenderableComponent).RawText = "A much longer label");
    }

    [Fact]
    public void FontScaleWrittenOnRenderable_ShouldResizeText_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows => AddText(rows.Subject, "Label", "Label"),
            rows => ((Text)rows.Get("Label").RenderableComponent).FontScale = 2);
    }

    [Fact]
    public void TextureSizeChangedOnCustomRenderable_ShouldResizeElement_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                GraphicalUiElement image = new(new TexturedRenderable { TextureWidth = 20, TextureHeight = 10 }) { Name = "Image" };
                image.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
                image.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
                image.Width = 100;
                image.Height = 100;
                rows.Subject.AddChild(image);
            },
            rows =>
            {
                // A renderable that loads its texture asynchronously reports the real size later.
                TexturedRenderable renderable = (TexturedRenderable)rows.Get("Image").RenderableComponent;
                renderable.TextureWidth = 64;
                renderable.TextureHeight = 48;
            });
    }
}
