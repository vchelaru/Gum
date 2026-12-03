using System.Collections.ObjectModel;
using System.Drawing;
using Gum.Forms.Controls;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class ImageFillTests : BaseTestClass
{
    [Fact]
    public void FillAmount_Default_ShouldBeOneAndDrawUncropped()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillAmount.ShouldBe(1);
        image.FillMode.ShouldBe(ImageFillMode.LeftToRight);
        image.Visual.Render(null!);

        sprite.RenderedWidth.ShouldBe(200);
        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 100, 20));
    }

    [Fact]
    public void FillAmount_OutOfRange_ShouldClamp()
    {
        Image image = new();

        image.FillAmount = 2;
        image.FillAmount.ShouldBe(1);
        image.FillAmount = -1;
        image.FillAmount.ShouldBe(0);
    }

    [Fact]
    public void Render_FillAmountZero_ShouldNotDraw()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillAmount = 0;
        image.Visual.Render(null!);

        sprite.RenderCount.ShouldBe(0);
    }

    [Fact]
    public void Render_LeftToRight_ShouldCropRightSide()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedX.ShouldBe(10);
        sprite.RenderedY.ShouldBe(30);
        sprite.RenderedWidth.ShouldBe(50);
        sprite.RenderedHeight.ShouldBe(40);
        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 25, 20));
    }

    [Fact]
    public void Render_RightToLeft_ShouldCropLeftSideAndShift()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillMode = ImageFillMode.RightToLeft;
        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedX.ShouldBe(160);
        sprite.RenderedWidth.ShouldBe(50);
        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(75, 0, 25, 20));
    }

    [Fact]
    public void Render_TopToBottom_ShouldCropBottom()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillMode = ImageFillMode.TopToBottom;
        image.FillAmount = .5f;
        image.Visual.Render(null!);

        sprite.RenderedY.ShouldBe(30);
        sprite.RenderedWidth.ShouldBe(200);
        sprite.RenderedHeight.ShouldBe(20);
        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 100, 10));
    }

    [Fact]
    public void Render_BottomToTop_ShouldCropTopAndShift()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillMode = ImageFillMode.BottomToTop;
        image.FillAmount = .5f;
        image.Visual.Render(null!);

        sprite.RenderedY.ShouldBe(50);
        sprite.RenderedHeight.ShouldBe(20);
        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 10, 100, 10));
    }

    [Fact]
    public void Render_RightToLeftRotated90_ShouldShiftAlongRotatedAxis()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.Rotation = 90;

        image.FillMode = ImageFillMode.RightToLeft;
        image.FillAmount = .25f;
        image.Visual.Render(null!);

        // Rotated 90 degrees counterclockwise, the sprite's local right points up the screen.
        sprite.RenderedX.ShouldBe(10, tolerance: .001f);
        sprite.RenderedY.ShouldBe(30 - 150, tolerance: .001f);
    }

    [Fact]
    public void Render_FlippedHorizontally_ShouldCropMirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.FlipHorizontal = true;

        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(75, 0, 25, 20));
    }

    [Fact]
    public void Render_RightToLeftFlippedHorizontally_ShouldCropMirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.FlipHorizontal = true;

        image.FillMode = ImageFillMode.RightToLeft;
        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 25, 20));
    }

    [Fact]
    public void Render_ParentFlippedHorizontally_ShouldCropMirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.Parent = new RecordingSprite { FlipHorizontal = true };

        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(75, 0, 25, 20));
    }

    [Fact]
    public void Render_SpriteAndParentFlippedHorizontally_ShouldCropUnmirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.FlipHorizontal = true;
        sprite.Parent = new RecordingSprite { FlipHorizontal = true };

        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 25, 20));
    }

    [Fact]
    public void Render_TopToBottomFlippedVertically_ShouldCropMirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.FlipVertical = true;

        image.FillMode = ImageFillMode.TopToBottom;
        image.FillAmount = .5f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 10, 100, 10));
    }

    [Fact]
    public void Render_BottomToTopFlippedVertically_ShouldCropMirroredSource()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.FlipVertical = true;

        image.FillMode = ImageFillMode.BottomToTop;
        image.FillAmount = .5f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 100, 10));
    }

    [Fact]
    public void Sprite_ShouldExposeFlipVerticalToTheCrop()
    {
        Image image = new();

        image.Visual.RenderableComponent.ShouldBeAssignableTo<IFlipVertical>();
    }

    [Fact]
    public void Render_NoSourceRectangle_ShouldCropFromTextureSize()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);
        sprite.SourceRectangle = null;
        sprite.TextureWidth = 64;
        sprite.TextureHeight = 32;

        image.FillAmount = .5f;
        image.Visual.Render(null!);

        sprite.RenderedSourceRectangle.ShouldBe(new Rectangle(0, 0, 32, 32));
    }

    [Fact]
    public void Render_ShouldRestoreLayoutValuesAfterDrawing()
    {
        Image image = new();
        RecordingSprite sprite = UseRecordingSprite(image);

        image.FillMode = ImageFillMode.RightToLeft;
        image.FillAmount = .25f;
        image.Visual.Render(null!);

        sprite.X.ShouldBe(10);
        sprite.Y.ShouldBe(30);
        sprite.Width.ShouldBe(200);
        sprite.Height.ShouldBe(40);
        sprite.SourceRectangle.ShouldBe(new Rectangle(0, 0, 100, 20));
    }

    private static RecordingSprite UseRecordingSprite(Image image)
    {
        RecordingSprite sprite = new();
        image.Visual.SetContainedObject(sprite);

        // Set after SetContainedObject, whose layout pass would overwrite them. These stand in for
        // what layout writes to a real sprite.
        sprite.X = 10;
        sprite.Y = 30;
        sprite.Width = 200;
        sprite.Height = 40;
        sprite.SourceRectangle = new Rectangle(0, 0, 100, 20);
        return sprite;
    }

    private sealed class RecordingSprite : IRenderableIpso, ITextureCoordinate, IFlipVertical
    {
        public bool FlipVertical { get; set; }
        public int RenderCount { get; private set; }
        public float RenderedX { get; private set; }
        public float RenderedY { get; private set; }
        public float RenderedWidth { get; private set; }
        public float RenderedHeight { get; private set; }
        public Rectangle? RenderedSourceRectangle { get; private set; }

        public void Render(ISystemManagers managers)
        {
            RenderCount++;
            RenderedX = X;
            RenderedY = Y;
            RenderedWidth = Width;
            RenderedHeight = Height;
            RenderedSourceRectangle = SourceRectangle;
        }

        public Rectangle? SourceRectangle { get; set; }
        public bool Wrap { get; set; }
        public float? TextureWidth { get; set; }
        public float? TextureHeight { get; set; }
        public bool FlipHorizontal { get; set; }

        public string? Name { get; set; }
        public bool Visible { get; set; } = true;
        public bool ClipsChildren { get; set; }
        public bool IsRenderTarget { get; set; }
        public ObservableCollection<IRenderableIpso> Children { get; } = new();
        public IRenderableIpso? Parent { get; set; }
        IVisible? IVisible.Parent => Parent;
        public bool AbsoluteVisible => Visible;
        public void SetParentDirect(IRenderableIpso? newParent) => Parent = newParent;
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Rotation { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        public object? Tag { get; set; }
        public int Alpha => 255;
        public ColorOperation ColorOperation => ColorOperation.Modulate;
        public Gum.BlendState BlendState => Gum.BlendState.NonPremultiplied;
        public string BatchKey => string.Empty;
        public object? BatchSortKey => null;
        public void PreRender() { }
        public void StartBatch(ISystemManagers managers) { }
        public void EndBatch(ISystemManagers managers) { }
    }
}
