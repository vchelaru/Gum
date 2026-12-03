using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Drawing;

#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#else
#endif

#if !FRB

namespace Gum.Forms.Controls;
#endif

/// <summary>
/// The edge an <see cref="Image"/> fills from as its <see cref="Image.FillAmount"/> grows.
/// </summary>
public enum ImageFillMode
{
    /// <summary>The drawn part starts at the left edge and grows to the right.</summary>
    LeftToRight,
    /// <summary>The drawn part starts at the right edge and grows to the left.</summary>
    RightToLeft,
    /// <summary>The drawn part starts at the top edge and grows down.</summary>
    TopToBottom,
    /// <summary>The drawn part starts at the bottom edge and grows up.</summary>
    BottomToTop,
    /// <summary>
    /// The drawn part is a wedge that sweeps clockwise from the top around the image's center, like a
    /// clock hand. A fill of 0.125 reaches the top-right corner whatever the image's aspect ratio.
    /// Needs the Gum.Shapes package on MonoGame and KNI (with <c>UseShapes</c> called); SkiaGum draws
    /// it on its own. raylib and FNA do not support it yet: there, and without Gum.Shapes, the image
    /// draws whole at any <see cref="Image.FillAmount"/> above 0 and one warning is written.
    /// </summary>
    Radial,
}

public class Image : Gum.Forms.Controls.FrameworkElement
{
    public string Source
    {
        set
        {
            Visual.SetProperty("SourceFile", value);
        }
    }

    /// <summary>
    /// How much of the image is drawn, from 0 (nothing) to 1 (the whole image, the default). Values
    /// outside that range are clamped. The image keeps its full size for layout and hit testing; only
    /// the drawn part shrinks, starting from the edge that <see cref="FillMode"/> names.
    /// </summary>
    public float FillAmount
    {
        get => FillVisual?.FillAmount ?? 1;
        set
        {
            if (FillVisual != null)
            {
                FillVisual.FillAmount = Math.Clamp(value, 0, 1);
            }
        }
    }

    /// <summary>
    /// The edge the drawn part of the image starts from when <see cref="FillAmount"/> is below 1.
    /// </summary>
    public ImageFillMode FillMode
    {
        get => FillVisual?.FillMode ?? ImageFillMode.LeftToRight;
        set
        {
            if (FillVisual != null)
            {
                FillVisual.FillMode = value;
            }
        }
    }

    private ImageFillGue? FillVisual => Visual as ImageFillGue;

    public Image() :
        // SpriteRuntime is not an InteractiveGue, so don't use that:
        //base(new SpriteRuntime(fullInstantiation:true, tryCreateFormsObject:false))
        base(new ImageFillGue(CreateSpriteRenderable()))
    {
        Visual.Width = 100;
        Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        Visual.Height = 100;
        Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;

        IsVisible = true;
    }

    // Resolved through IGumService so Image stays platform-agnostic — each runtime's
    // GumService returns its own Sprite type. GumService.Initialize must have run before
    // an Image is constructed; the InvalidOperationException replaces an obscure null-ref
    // that used to surface from the InteractiveGue ctor.
    private static IRenderable CreateSpriteRenderable() =>
        global::RenderingLibrary.IGumService.Default?.CreateSpriteRenderable()
        ?? throw new InvalidOperationException(
            "GumService must be initialized before constructing an Image. " +
            "Call GumService.Default.Initialize(...) first.");

    /// <summary>
    /// The visual an <see cref="Image"/> builds for itself. It draws the fill by cropping its sprite
    /// only for the length of its own draw call, so layout, hit testing and the sprite's own values
    /// always see the full image.
    /// </summary>
    internal class ImageFillGue : InteractiveGue
    {
        public float FillAmount { get; set; } = 1;
        public ImageFillMode FillMode { get; set; }

        public ImageFillGue(IRenderable renderable) : base(renderable)
        {
        }

        internal const string RadialFillUnsupportedWarning =
            "[Gum] Image.FillMode is Radial, but this runtime has no radial fill renderer, so the image draws whole at any FillAmount above 0. " +
            "On MonoGame and KNI, reference Gum.Shapes.MonoGame or Gum.Shapes.KNI and call GumUI.UseShapes(). " +
            "raylib and FNA do not support radial fill.";

        private static bool _hasWarnedRadialFillUnsupported;

        /// <summary>
        /// Where the one-time radial-fill warning goes. Gum has no runtime warning channel, so it is
        /// written to the console and <see cref="System.Diagnostics.Trace"/>; tests replace it.
        /// </summary>
        internal static Action<string> ReportWarning { get; set; } = WriteToConsoleAndTrace;

        private static void WriteToConsoleAndTrace(string message)
        {
            Console.WriteLine(message);
            System.Diagnostics.Trace.WriteLine(message);
        }

        /// <summary>Forgets that the radial-fill warning was written.</summary>
        internal static void ResetWarnings() => _hasWarnedRadialFillUnsupported = false;

        // A sprite that can clip itself (Skia) draws its own radial fill; otherwise an add-on (Gum.Shapes)
        // may have registered a renderer. Null on a runtime with neither.
        private IRadialImageFillRenderer? GetRadialRenderer() =>
            RenderableComponent as IRadialImageFillRenderer
            ?? Gum.GueDeriving.RenderableRegistry.Create<IRadialImageFillRenderer>();

        // The radial renderer draws with its own batch, so it owns the batch members while it draws.
        private IRadialImageFillRenderer? ActiveRadialRenderer =>
            FillMode == ImageFillMode.Radial && FillAmount > 0 && FillAmount < 1 ? GetRadialRenderer() : null;

        public override string BatchKey => ActiveRadialRenderer?.BatchKey ?? base.BatchKey;

        public override void StartBatch(ISystemManagers systemManagers)
        {
            IRadialImageFillRenderer? radial = ActiveRadialRenderer;
            if (radial != null)
            {
                radial.StartBatch(systemManagers);
            }
            else
            {
                base.StartBatch(systemManagers);
            }
        }

        public override void EndBatch(ISystemManagers systemManagers)
        {
            IRadialImageFillRenderer? radial = ActiveRadialRenderer;
            if (radial != null)
            {
                radial.EndBatch(systemManagers);
            }
            else
            {
                base.EndBatch(systemManagers);
            }
        }

        public override void Render(ISystemManagers managers)
        {
            if (FillMode == ImageFillMode.Radial && FillAmount > 0 && FillAmount < 1)
            {
                RenderRadial(managers);
                return;
            }

            if (FillAmount >= 1 ||
                RenderableComponent is not IRenderableIpso sprite ||
                sprite is not ITextureCoordinate textureCoordinate)
            {
                base.Render(managers);
                return;
            }

            if (FillAmount <= 0)
            {
                return;
            }

            Rectangle? layoutSource = textureCoordinate.SourceRectangle;
            Rectangle fullSource;
            if (layoutSource != null)
            {
                fullSource = layoutSource.Value;
            }
            else if (textureCoordinate.TextureWidth != null && textureCoordinate.TextureHeight != null)
            {
                fullSource = new Rectangle(0, 0, (int)textureCoordinate.TextureWidth.Value, (int)textureCoordinate.TextureHeight.Value);
            }
            else
            {
                // No texture, so nothing to crop.
                base.Render(managers);
                return;
            }

            float layoutX = sprite.X;
            float layoutY = sprite.Y;
            float layoutWidth = sprite.Width;
            float layoutHeight = sprite.Height;

            bool isHorizontal = FillMode == ImageFillMode.LeftToRight || FillMode == ImageFillMode.RightToLeft;
            // The source is cropped in whole texture pixels, so the drawn size follows the rounded
            // source rather than FillAmount itself, keeping the texture from stretching.
            int fullSourceLength = isHorizontal ? fullSource.Width : fullSource.Height;
            int sourceLength = (int)Math.Round(fullSourceLength * FillAmount);
            float drawnRatio = fullSourceLength == 0 ? FillAmount : sourceLength / (float)fullSourceLength;

            // Fills that start at the right or bottom keep that edge in place, so the drawn part
            // moves by the part that is not drawn.
            float offsetX = 0;
            float offsetY = 0;
            Rectangle source = fullSource;
            // The crop follows the flips this runtime's sprite really draws with.
            IDrawnFlip? drawnFlip = sprite as IDrawnFlip;
            if (isHorizontal)
            {
                bool startsAtRight = FillMode == ImageFillMode.RightToLeft;
                sprite.Width = layoutWidth * drawnRatio;
                if (startsAtRight)
                {
                    offsetX = layoutWidth - sprite.Width;
                }
                // A flipped sprite draws its source mirrored, so its left side shows the source's right.
                bool cropsSourceRight = startsAtRight != (drawnFlip?.IsDrawnFlippedHorizontally == true);
                source.Width = sourceLength;
                if (cropsSourceRight)
                {
                    source.X = fullSource.Right - sourceLength;
                }
            }
            else
            {
                bool startsAtBottom = FillMode == ImageFillMode.BottomToTop;
                sprite.Height = layoutHeight * drawnRatio;
                if (startsAtBottom)
                {
                    offsetY = layoutHeight - sprite.Height;
                }
                bool cropsSourceBottom = startsAtBottom != (drawnFlip?.IsDrawnFlippedVertically == true);
                source.Height = sourceLength;
                if (cropsSourceBottom)
                {
                    source.Y = fullSource.Bottom - sourceLength;
                }
            }

            if (offsetX != 0 || offsetY != 0)
            {
                // The offset is along the sprite's own axes, which rotation turns counterclockwise.
                double radians = sprite.Rotation * Math.PI / 180;
                float cos = (float)Math.Cos(radians);
                float sin = (float)Math.Sin(radians);
                sprite.X = layoutX + offsetX * cos + offsetY * sin;
                sprite.Y = layoutY - offsetX * sin + offsetY * cos;
            }
            textureCoordinate.SourceRectangle = source;

            try
            {
                base.Render(managers);
            }
            finally
            {
                sprite.X = layoutX;
                sprite.Y = layoutY;
                sprite.Width = layoutWidth;
                sprite.Height = layoutHeight;
                textureCoordinate.SourceRectangle = layoutSource;
            }
        }

        private void RenderRadial(ISystemManagers managers)
        {
            IRadialImageFillRenderer? radial = GetRadialRenderer();
            if (radial == null || RenderableComponent is not IRenderableIpso sprite)
            {
                if (!_hasWarnedRadialFillUnsupported)
                {
                    _hasWarnedRadialFillUnsupported = true;
                    ReportWarning(RadialFillUnsupportedWarning);
                }
                base.Render(managers);
                return;
            }

            radial.RenderRadialFill(sprite, FillAmount, managers);
        }
    }
}
