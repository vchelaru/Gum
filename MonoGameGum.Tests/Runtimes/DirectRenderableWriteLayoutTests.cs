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
            rows => ((IText)rows.Get("Label").RenderableComponent!).RawText = "A much longer label");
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
            rows => ((IText)rows.Get("Label").RenderableComponent!).RawText = "A much longer label");
    }

    [Theory]
    [InlineData(nameof(Text.FontScale))]
    [InlineData(nameof(Text.LineHeightMultiplier))]
    [InlineData(nameof(Text.LetterSpacing))]
    [InlineData(nameof(Text.MaxNumberOfLines))]
    public void MeasurementPropertyWrittenOnRenderable_ShouldResizeText_WhenSiblingLaysOutStack(string property)
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows => AddText(rows.Subject, "Label", "Label\nSecond line"),
            rows =>
            {
                Text text = (Text)rows.Get("Label").RenderableComponent!;
                switch (property)
                {
                    case nameof(Text.FontScale): text.FontScale = 2; break;
                    case nameof(Text.LineHeightMultiplier): text.LineHeightMultiplier = 2; break;
                    case nameof(Text.LetterSpacing): text.LetterSpacing = 10; break;
                    case nameof(Text.MaxNumberOfLines): text.MaxNumberOfLines = 1; break;
                }
            });
    }

    [Fact]
    public void TextOverflowVerticalModeWrittenOnRenderable_ShouldResizeText_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                AddText(rows.Subject, "Label", "A\nA much longer second line");
                GraphicalUiElement label = rows.Get("Label");
                label.HeightUnits = DimensionUnitType.Absolute;
                label.Height = 21;
            },
            rows => ((Text)rows.Get("Label").RenderableComponent!).TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine);
    }

    [Fact]
    public void RawTextWrittenOnSourceRenderable_ShouldResizeSource_AfterSourceIsCloned()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                AddText(rows.Subject, "Label", "Short");
                rows.Get("Label").Clone();
            },
            rows => ((IText)rows.Get("Label").RenderableComponent!).RawText = "A much longer label");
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
                // A renderable that loads its texture asynchronously reports the real size later. Gum cannot see
                // a custom renderable's size change, so the code that changes it lays the element out, as the
                // custom renderables docs page says.
                GraphicalUiElement image = rows.Get("Image");
                TexturedRenderable renderable = (TexturedRenderable)image.RenderableComponent!;
                renderable.TextureWidth = 64;
                renderable.TextureHeight = 48;
                image.UpdateLayout();
            });
    }

    [Fact]
    public void TextureWrittenOnSprite_ShouldResizeSprite_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                SpriteRuntime sprite = new() { Name = "Image" };
                ((Sprite)sprite.RenderableComponent!).Texture = MakeTexture(20, 10);
                sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
                sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
                sprite.Width = 100;
                sprite.Height = 100;
                rows.Subject.AddChild(sprite);
            },
            rows => ((Sprite)rows.Get("Image").RenderableComponent!).Texture = MakeTexture(64, 48));
    }

    [Fact]
    public void TextureWrittenOnNineSlice_ShouldResizeNineSlice_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                NineSliceRuntime nineSlice = new() { Name = "Image" };
                ((NineSlice)nineSlice.RenderableComponent!).SetSingleTexture(MakeTexture(20, 10));
                nineSlice.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
                nineSlice.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
                nineSlice.Width = 100;
                nineSlice.Height = 100;
                rows.Subject.AddChild(nineSlice);
            },
            rows => ((NineSlice)rows.Get("Image").RenderableComponent!).SetSingleTexture(MakeTexture(64, 48)));
    }

    [Fact]
    public void RawTextWrittenOnClonedRenderable_ShouldResizeClone_WhenSiblingLaysOutStack()
    {
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
            rows =>
            {
                ContainerRuntime holder = new();
                AddText(holder, "Source", "Short");
                GraphicalUiElement clone = holder.Children[0].Clone();
                clone.Name = "Label";
                rows.Subject.AddChild(clone);
            },
            rows => ((IText)rows.Get("Label").RenderableComponent!).RawText = "A much longer label");
    }

    // Fabricates a Texture2D (its constructor needs a GraphicsDevice) and sets the size fields Width/Height read.
    static Microsoft.Xna.Framework.Graphics.Texture2D MakeTexture(int width, int height)
    {
        System.Type type = typeof(Microsoft.Xna.Framework.Graphics.Texture2D);
        var texture = (Microsoft.Xna.Framework.Graphics.Texture2D)System.Runtime.CompilerServices
            .RuntimeHelpers.GetUninitializedObject(type);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        return texture;
    }
}
