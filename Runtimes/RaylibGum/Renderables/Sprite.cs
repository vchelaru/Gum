using Gum.Content.AnimationChain;
using Gum.Graphics.Animation;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Animation;
using RenderingLibrary.Math;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using ToolsUtilitiesStandard.Helpers;
using static Raylib_cs.Raylib;

namespace Gum.Renderables;
public class Sprite : InvisibleRenderable, IAspectRatio, ITextureCoordinate, IAnimatable, IAnimationChainRenderable, IRenderableIpso, IRenderTargetTextureReferencer, IDrawnFlip, global::RenderingLibrary.Graphics.ITrimmedFrameSource
{
    public Texture2D? Texture { get; set; }

    /// <summary>
    /// The render-target container whose baked offscreen texture this sprite displays instead of
    /// <see cref="Texture"/>. Resolved each <see cref="Render"/> via
    /// <see cref="global::RenderingLibrary.Graphics.Renderer.TryGetBakedRenderTargetFor"/>, so it
    /// always reflects the source's latest bake (including after a resize).
    /// </summary>
    public IRenderableIpso? RenderTargetTextureSource { get; set; }
    public Raylib_cs.Rectangle? SourceRectangle
    { 
        get; 
        set; 
    }
    System.Drawing.Rectangle? ITextureCoordinate.SourceRectangle 
    { 
        get
        {
            if(SourceRectangle == null)
            {
                return null;
            }
            else
            {
                var rRect = SourceRectangle.Value;
                return new System.Drawing.Rectangle(
                    (int)rRect.X,
                    (int)rRect.Y,
                    (int)rRect.Width,
                    (int)rRect.Height
                    );
            }
        }
        set
        {
            if(value == null)
            {
                SourceRectangle = null;
            }
            else
            {
                SourceRectangle = new Rectangle(
                    value.Value.X,
                    value.Value.Y,
                    value.Value.Width,
                    value.Value.Height);
            }
        }
    }

    public bool FlipVertical { get; set; }

    // A parent's horizontal flip mirrors its children, as on MonoGame, KNI, FNA and Skia. Every
    // draw path reads this, so the Image fill crop (IDrawnFlip) matches what is drawn.
    private bool IsDrawnFlippedHorizontally => this.GetAbsoluteFlipHorizontal();
    bool IDrawnFlip.IsDrawnFlippedHorizontally => IsDrawnFlippedHorizontally;
    bool IDrawnFlip.IsDrawnFlippedVertically => FlipVertical;

    /// <summary>
    /// Whether the sprite is drawn reflected across its main diagonal (a transpose: the top-left and
    /// bottom-right corners stay put while the top-right and bottom-left swap). Applied after
    /// <c>FlipHorizontal</c> and <see cref="FlipVertical"/>, so a horizontally flipped source
    /// is flipped first and then transposed. The sprite keeps its own footprint, so a non-square
    /// sprite stretches the transposed image to fit. Honored on every draw path: the source
    /// rectangle drawn directly, a <see cref="ITextureCoordinate.Wrap"/>ping sprite, and one
    /// whose source rectangle extends past the texture, where the whole tiled or clamped image is
    /// transposed.
    /// </summary>
    public bool FlipDiagonal { get; set; }

    public override int Alpha
    {
        get
        {
            return Color.A;
        }
        set
        {
            if (value != Color.A)
            {
                Color = new Color(Color.R, Color.G, Color.B, (byte)value);
            }
        }
    }

    public int Red
    {
        get
        {
            return Color.R;
        }
        set
        {
            if (value != Color.R)
            {
                Color = new Color((byte)value, Color.G, Color.B, Color.A);
            }
        }
    }

    public int Green
    {
        get
        {
            return Color.G;
        }
        set
        {
            if (value != Color.G)
            {
                Color = new Color(Color.R, (byte)value, Color.B, Color.A);
            }
        }
    }

    public int Blue
    {
        get
        {
            return Color.B;
        }
        set
        {
            if (value != Color.B)
            {
                Color = new Color(Color.R, Color.G, (byte)value, Color.A);
            }
        }
    }

    public Color Color
    {
        get; set;
    } = Color.White;

    public global::Gum.RenderingLibrary.Blend? Blend { get; set; } = global::Gum.RenderingLibrary.Blend.Normal;

    /// <summary>
    /// How the sprite's tint <see cref="Color"/> combines with its texture, matching MonoGame's
    /// <see cref="ColorOperation"/> (issue #3486). <see cref="ColorOperation.Modulate"/> (the default)
    /// multiplies texture RGBA by the tint; <see cref="ColorOperation.ColorTextureAlpha"/> uses the
    /// texture only as an alpha mask and fills with the tint color; <see cref="ColorOperation.Add"/>
    /// adds the tint's RGB to the texture's. Both fade with the tint alpha like Modulate.
    /// </summary>
    public ColorOperation ColorOperation { get; set; } = ColorOperation.Modulate;

    // Re-implement the interface getter so it reports this sprite's real ColorOperation. The base
    // RenderableBase explicitly implements IRenderableIpso.ColorOperation as a hardcoded Modulate
    // (correct for Text/NineSlice/shapes, which never vary it); a Sprite is the one renderable that does.
    ColorOperation IRenderableIpso.ColorOperation => ColorOperation;

    public float? TextureWidth => RenderTargetTextureSource?.Width ?? Texture?.Width;

    public float? TextureHeight => RenderTargetTextureSource?.Height ?? Texture?.Height;

    public float AspectRatio => TextureHeight > 0 && TextureWidth != null ?
        (float)TextureWidth.Value / TextureHeight.Value : 1;

    bool ITextureCoordinate.Wrap { get; set; }

    public override void Render(ISystemManagers managers)
    {
        if (!Visible) return;

        Texture2D textureToDraw;
        Rectangle defaultSrcRect;

        if (RenderTargetTextureSource != null)
        {
            RenderTexture2D? renderTexture =
                global::RenderingLibrary.Graphics.Renderer.Self.TryGetBakedRenderTargetFor(RenderTargetTextureSource);
            // Source container isn't a baked render target (never became one, or its bake was
            // skipped this frame) — draw nothing rather than guess at stale content.
            if (renderTexture == null) return;

            textureToDraw = renderTexture.Value.Texture;
            // An RT is stored bottom-up in GL; a negative source height flips it upright, matching
            // the container-to-screen composite in Renderer.CompositeRenderTarget.
            defaultSrcRect = new Rectangle(0, 0, textureToDraw.Width, -textureToDraw.Height);
        }
        else if (Texture != null)
        {
            textureToDraw = Texture.Value;
            defaultSrcRect = new Rectangle(0, 0, textureToDraw.Width, textureToDraw.Height);
        }
        else
        {
            return;
        }

        float x = this.GetAbsoluteLeft();
        float y = this.GetAbsoluteTop();

        var absoluteRotation = this.GetAbsoluteRotation();

        // Evaluated every render so an offset glide moves the sprite between frame changes.
        (float X, float Y) animationOffset = AnimationLogic.GetRenderOffset(absoluteRotation);
        var destinationRectangle = new Rectangle(
            x + animationOffset.X, y + animationOffset.Y, this.Width, this.Height);

        // if we don't have a source rectangle, the source is the entire texture
        var srcRect = SourceRectangle ?? defaultSrcRect;

        // A trimmed frame draws its packed pixels in the part of the box they came from.
        if (TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim))
        {
            var drawn = trim.GetDrawRectangle(srcRect.Width, srcRect.Height, this.Width, this.Height,
                IsDrawnFlippedHorizontally, FlipVertical, FlipDiagonal);
            var shift = global::RenderingLibrary.Graphics.FrameTrim.RotateLocalOffset(drawn.X, drawn.Y, absoluteRotation);
            destinationRectangle = new Rectangle(destinationRectangle.X + shift.X, destinationRectangle.Y + shift.Y,
                drawn.Width, drawn.Height);
        }

        // ColorTextureAlpha (issue #3486) and Add (issue #7845) bind their shader around every draw
        // path below. The shaders' non-premultiplied output composites like a normal Modulate draw,
        // on screen and inside a render-target bake. Modulate (the default) draws unshaded.
        var renderer = global::RenderingLibrary.Graphics.Renderer.Self;
        Gum.Renderables.ColorOperationShader? colorOperationShader = renderer.GetColorOperationShader(ColorOperation);
        if (colorOperationShader != null)
        {
            renderer.BatchDrawCallCounter.BeginShaderMode(colorOperationShader.Shader);
        }

        renderer.BatchDrawCallCounter.BeginBlendMode(Blend ?? global::Gum.RenderingLibrary.Blend.Normal);

        // RenderTargetTextureSource is excluded: its source rect already encodes the bottom-up GL
        // flip via a negative height, which the tiling/clamping loops' positive-range math does
        // not expect.
        bool canSoftwareAddress = RenderTargetTextureSource == null
            && srcRect.Width > 0 && srcRect.Height > 0;

        if (canSoftwareAddress && ((ITextureCoordinate)this).Wrap)
        {
            RenderTiled(textureToDraw, srcRect, destinationRectangle, absoluteRotation);
        }
        else if (canSoftwareAddress && IsOutOfTextureBounds(srcRect, textureToDraw))
        {
            RenderClamped(textureToDraw, srcRect, destinationRectangle, absoluteRotation);
        }
        else
        {
            ApplyFlip(ref srcRect);

            var drawDestination = destinationRectangle;
            var drawRotation = -absoluteRotation;
            if (FlipDiagonal)
            {
                (drawDestination, drawRotation, srcRect) =
                    GetDiagonalFlipDraw(destinationRectangle, drawRotation, srcRect);
            }

            DrawTexturePro(textureToDraw, srcRect, drawDestination, Vector2.Zero, drawRotation, Color.WithContainerAlpha());
        }

        renderer.BatchDrawCallCounter.EndBlendMode();

        if (colorOperationShader != null)
        {
            renderer.BatchDrawCallCounter.EndShaderMode();
        }
    }

    // The trim applies to a frame's own source rectangle drawn once into the box; a tiled (Wrap) or
    // render-target sprite draws untrimmed and lays out from its source rectangle as before.
    private bool TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim)
    {
        if (((ITextureCoordinate)this).Wrap || RenderTargetTextureSource != null || SourceRectangle == null)
        {
            trim = default;
            return false;
        }
        return AnimationLogic.TryGetCurrentFrameTrim(out trim);
    }

    bool global::RenderingLibrary.Graphics.ITrimmedFrameSource.TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim) =>
        TryGetFrameTrim(out trim);

    // A negative source dimension is raylib's flip flag: DrawTexturePro mirrors the texcoords over
    // the source rect's own [X, X+|Width|] / [Y, Y+|Height|] range and rebases the offset itself, so
    // only the sign changes here. Also shifting X/Y by the dimension (issue #4854) moved the sample
    // window one cell over, which for an atlas sub-rect meant drawing the neighbouring cell.
    private void ApplyFlip(ref Rectangle sourceRect)
    {
        if (IsDrawnFlippedHorizontally) sourceRect.Width = -sourceRect.Width;
        if (FlipVertical) sourceRect.Height = -sourceRect.Height;
    }

    // Turns a DrawTexturePro call into its diagonal (transpose) reflection. The source is drawn as
    // a rectangle of swapped size, rotated 90 degrees clockwise on top of the sprite's own rotation
    // and with its V axis mirrored: that sends source U down the sprite and source V across it,
    // which is the transpose, and the result covers destination exactly. rotationDegrees is the
    // sprite's rotation as DrawTexturePro takes it (about destination's top-left corner); source
    // carries any horizontal/vertical flip as negative dimensions, which are kept and applied
    // first.
    internal static (Rectangle Destination, float RotationDegrees, Rectangle Source) GetDiagonalFlipDraw(
        Rectangle destination, float rotationDegrees, Rectangle source)
    {
        float radians = rotationDegrees * (MathF.PI / 180f);

        // The turned rectangle hangs down and to the left of its anchor, so the anchor is the
        // destination's top-right corner, carried through the sprite's rotation.
        var turnedDestination = new Rectangle(
            destination.X + destination.Width * MathF.Cos(radians),
            destination.Y + destination.Width * MathF.Sin(radians),
            destination.Height,
            destination.Width);

        var mirroredSource = new Rectangle(source.X, source.Y, source.Width, -source.Height);

        return (turnedDestination, rotationDegrees + 90f, mirroredSource);
    }

    // Repeats sourceRectangle's texture area across destinationRectangle instead of stretching it,
    // one DrawTexturePro call per texture-bounded tile. Mirrors RenderTiledSprite in the MonoGame
    // Sprite renderable (RenderingLibrary/Graphics/Sprite.cs) but always tiles by software draw
    // calls — raylib has no XNA-style hardware address-mode sampler to fall back to.
    private void RenderTiled(Texture2D texture, Rectangle sourceRectangle, Rectangle destinationRectangle,
        float absoluteRotationDegrees)
    {
        int textureWidth = texture.Width;
        int textureHeight = texture.Height;
        if (textureWidth <= 0 || textureHeight <= 0) return;

        float textureWidthScale = destinationRectangle.Width / sourceRectangle.Width;
        float textureHeightScale = destinationRectangle.Height / sourceRectangle.Height;

        var matrix = this.GetRotationMatrix();

        int startX = (int)sourceRectangle.X;
        int startY = (int)sourceRectangle.Y;
        int endX = startX + (int)sourceRectangle.Width;
        int endY = startY + (int)sourceRectangle.Height;

        float offsetYFromTopLeft = 0;
        for (int y = startY; y < endY;)
        {
            int texTop = ((y % textureHeight) + textureHeight) % textureHeight;
            int texHeight = System.Math.Min(textureHeight - texTop, endY - y);
            float destHeight = texHeight * textureHeightScale;

            float offsetXFromTopLeft = 0;
            for (int x = startX; x < endX;)
            {
                int texLeft = ((x % textureWidth) + textureWidth) % textureWidth;
                int texWidth = System.Math.Min(textureWidth - texLeft, endX - x);
                float destWidth = texWidth * textureWidthScale;

                var tileSourceRect = new Rectangle(texLeft, texTop, texWidth, texHeight);

                ApplyFlip(ref tileSourceRect);

                DrawTile(texture, tileSourceRect, destinationRectangle, matrix, absoluteRotationDegrees,
                    offsetXFromTopLeft, offsetYFromTopLeft, destWidth, destHeight);

                offsetXFromTopLeft += destWidth;
                x += texWidth;
            }

            offsetYFromTopLeft += destHeight;
            y += texHeight;
        }
    }

    // Draws one tile of a tiled or clamped sprite. offsetX/offsetY/width/height place the tile
    // inside the sprite in the sprite's own (unrotated) axes. With FlipDiagonal the sprite is the
    // transpose of the image those tiles lay out, so each tile moves to its mirrored place across
    // the sprite's diagonal - the layout is stretched to the sprite's footprint exactly as a
    // single transposed draw is - and its own content is transposed to match.
    private void DrawTile(Texture2D texture, Rectangle tileSourceRect, Rectangle spriteDestination,
        Matrix4x4 matrix, float absoluteRotationDegrees,
        float offsetX, float offsetY, float width, float height)
    {
        if (FlipDiagonal)
        {
            if (spriteDestination.Width <= 0 || spriteDestination.Height <= 0) return;

            float turnedOffsetX = offsetY * spriteDestination.Width / spriteDestination.Height;
            float turnedOffsetY = offsetX * spriteDestination.Height / spriteDestination.Width;
            float turnedWidth = height * spriteDestination.Width / spriteDestination.Height;
            float turnedHeight = width * spriteDestination.Height / spriteDestination.Width;
            (offsetX, offsetY, width, height) = (turnedOffsetX, turnedOffsetY, turnedWidth, turnedHeight);
        }

        Vector3 tileOffset = matrix.Right() * offsetX + matrix.Up() * offsetY;
        var tileDestinationRect = new Rectangle(
            spriteDestination.X + tileOffset.X,
            spriteDestination.Y + tileOffset.Y,
            width,
            height);

        float drawRotation = -absoluteRotationDegrees;
        if (FlipDiagonal)
        {
            (tileDestinationRect, drawRotation, tileSourceRect) =
                GetDiagonalFlipDraw(tileDestinationRect, drawRotation, tileSourceRect);
        }

        DrawTexturePro(texture, tileSourceRect, tileDestinationRect, Vector2.Zero, drawRotation, Color.WithContainerAlpha());
    }

    private static bool IsOutOfTextureBounds(Rectangle sourceRectangle, Texture2D texture)
    {
        return sourceRectangle.X < 0 || sourceRectangle.Y < 0
            || sourceRectangle.X + sourceRectangle.Width > texture.Width
            || sourceRectangle.Y + sourceRectangle.Height > texture.Height;
    }

    // Stretches the nearest edge row/column/corner texel of an oversized source rectangle across
    // its out-of-bounds portion instead of letting raylib's GL default TextureWrap.Repeat sample
    // repeat it (#3459). Splits source and destination into up to a 3x3 grid at the texture's
    // 0/width and 0/height bounds - in-bounds cells draw straight through, out-of-bounds cells draw
    // a single clamped edge/corner texel stretched to fill, the same edge-stretching idea as
    // nine-slice. Never calls SetTextureWrap: that mutates the shared texture's sampler state, so
    // it would leak into every other sprite drawing the same texture (including Wrap = true ones).
    //
    // Unlike RenderTiled, cells are reordered (not just content-flipped) when flipping, because a
    // clamped edge and its in-bounds neighbor are not interchangeable the way repeating tiles are -
    // flipping must swap which side carries the stretched edge, not just mirror each cell in place.
    private void RenderClamped(Texture2D texture, Rectangle sourceRectangle, Rectangle destinationRectangle,
        float absoluteRotationDegrees)
    {
        int textureWidth = texture.Width;
        int textureHeight = texture.Height;
        if (textureWidth <= 0 || textureHeight <= 0) return;

        float textureWidthScale = destinationRectangle.Width / sourceRectangle.Width;
        float textureHeightScale = destinationRectangle.Height / sourceRectangle.Height;

        var matrix = this.GetRotationMatrix();

        var xSegments = GetClampSegments(sourceRectangle.X, sourceRectangle.Width, textureWidth);
        var ySegments = GetClampSegments(sourceRectangle.Y, sourceRectangle.Height, textureHeight);

        if (IsDrawnFlippedHorizontally) xSegments.Reverse();
        if (FlipVertical) ySegments.Reverse();

        float offsetYFromTopLeft = 0;
        foreach (var ySegment in ySegments)
        {
            float destHeight = ySegment.Length * textureHeightScale;

            float offsetXFromTopLeft = 0;
            foreach (var xSegment in xSegments)
            {
                float destWidth = xSegment.Length * textureWidthScale;

                var tileSourceRect = new Rectangle(xSegment.TexCoordinate, ySegment.TexCoordinate,
                    xSegment.TexLength, ySegment.TexLength);

                ApplyFlip(ref tileSourceRect);

                DrawTile(texture, tileSourceRect, destinationRectangle, matrix, absoluteRotationDegrees,
                    offsetXFromTopLeft, offsetYFromTopLeft, destWidth, destHeight);

                offsetXFromTopLeft += destWidth;
            }

            offsetYFromTopLeft += destHeight;
        }
    }

    private readonly struct ClampSegment
    {
        public ClampSegment(float length, int texCoordinate, int texLength)
        {
            Length = length;
            TexCoordinate = texCoordinate;
            TexLength = texLength;
        }

        // Destination-space (pre-scale) length of this segment, in source units.
        public float Length { get; }
        // Texture column/row this segment samples: the real in-bounds coordinate for an in-bounds
        // segment, or the nearest edge texel's coordinate for an out-of-bounds segment.
        public int TexCoordinate { get; }
        // 1 for an out-of-bounds (clamped) segment; the real span for an in-bounds segment.
        public int TexLength { get; }
    }

    // Splits [start, start + length) into up to 3 segments at the texture's 0 and textureExtent
    // bounds, so each segment is either fully in-bounds (samples real texels 1:1) or fully
    // out-of-bounds (samples the single nearest edge texel, to be stretched across the segment).
    private static List<ClampSegment> GetClampSegments(float start, float length, int textureExtent)
    {
        float end = start + length;

        var breaks = new List<float> { start, end };
        if (start < 0 && end > 0) breaks.Add(0);
        if (start < textureExtent && end > textureExtent) breaks.Add(textureExtent);
        breaks.Sort();

        var segments = new List<ClampSegment>();
        for (int i = 0; i < breaks.Count - 1; i++)
        {
            float segmentStart = breaks[i];
            float segmentEnd = breaks[i + 1];
            float segmentLength = segmentEnd - segmentStart;
            if (segmentLength <= 0) continue;

            if (segmentEnd <= 0)
            {
                segments.Add(new ClampSegment(segmentLength, 0, 1));
            }
            else if (segmentStart >= textureExtent)
            {
                segments.Add(new ClampSegment(segmentLength, textureExtent - 1, 1));
            }
            else
            {
                segments.Add(new ClampSegment(segmentLength, (int)segmentStart, (int)segmentLength));
            }
        }

        return segments;
    }

    public AnimationChainLogic AnimationLogic { get; private set; } = new AnimationChainLogic();

    /// <inheritdoc/>
    public override InvisibleRenderable Clone()
    {
        Sprite clone = (Sprite)base.Clone();
        clone.AnimationLogic = AnimationLogic.Clone(clone.ApplyAnimationFrame, clone.ApplyKeyframeColor);
        return clone;
    }

    // Convenience pass-throughs to AnimationLogic, mirroring the MonoGame Sprite renderable
    // (RenderingLibrary/Graphics/Sprite.cs) so shared code such as
    // CustomSetPropertyOnRenderable.AssignSourceFileOnSprite compiles identically on both.
    public AnimationChainList? AnimationChains
    {
        get => AnimationLogic.AnimationChains;
        set => AnimationLogic.AnimationChains = value;
    }

    public bool Animate
    {
        get => AnimationLogic.Animate;
        set => AnimationLogic.Animate = value;
    }

    public string? CurrentChainName
    {
        get => AnimationLogic.CurrentChainName;
        set => AnimationLogic.CurrentChainName = value;
    }

    public bool UpdateToCurrentAnimationFrame() => AnimationLogic.UpdateToCurrentAnimationFrame();

    public void RefreshCurrentChainToDesiredName() => AnimationLogic.RefreshCurrentChainToDesiredName();

    /// <summary>
    /// Constructs a <see cref="Sprite"/> for the current (Raylib) platform, with no initial
    /// texture assigned. Mirrors the MonoGame/KNI/FNA platforms' <c>Sprite.CreateForCurrentPlatform()</c>.
    /// </summary>
    internal static Sprite CreateForCurrentPlatform() => new Sprite();

    public Sprite(Texture2D? texture = null)
    {
        this.Texture = texture;
        AnimationLogic.ApplyFrame = ApplyAnimationFrame;
        AnimationLogic.ApplyKeyframeColor = ApplyKeyframeColor;
    }

    void ApplyAnimationFrame(Gum.Graphics.Animation.AnimationFrame frame)
    {
        Texture = frame.Texture;

        if (frame.Texture.HasValue)
        {
            var tex = frame.Texture.Value;
            var left = MathFunctions.RoundToInt(frame.LeftCoordinate * tex.Width);
            var width = MathFunctions.RoundToInt(frame.RightCoordinate * tex.Width) - left;
            var top = MathFunctions.RoundToInt(frame.TopCoordinate * tex.Height);
            var height = MathFunctions.RoundToInt(frame.BottomCoordinate * tex.Height) - top;
            SourceRectangle = new Rectangle(left, top, width, height);
        }
        else
        {
            SourceRectangle = null;
        }

        FlipHorizontal = frame.FlipHorizontal;
        FlipVertical = frame.FlipVertical;
        FlipDiagonal = frame.FlipDiagonal;

        // Modulate/ColorTextureAlpha render-technique selector - distinct from
        // AnimationFrameColorOperation below, which wins when both are authored.
        if (frame.RenderColorOperation.HasValue)
        {
            ColorOperation = frame.RenderColorOperation.Value;
        }

        // A chain with color keyframes gets its color from ApplyKeyframeColor instead, which also
        // ignores a skipped frame's own channels.
        if (!AnimationLogic.IsColorDrivenByKeyframes)
        {
            ApplyColor(frame.Alpha, frame.Red, frame.Green, frame.Blue, frame.ColorOperation);
        }
    }

    void ApplyKeyframeColor(Gum.Graphics.Animation.KeyframeColor color) =>
        ApplyColor(color.Alpha, color.Red, color.Green, color.Blue, color.Operation);

    void ApplyColor(int? alpha, int? red, int? green, int? blue, AnimationFrameColorOperation? colorOperation)
    {
        if (alpha.HasValue)
        {
            Alpha = alpha.Value;
        }

        if (colorOperation == AnimationFrameColorOperation.Multiply)
        {
            Red = red ?? 255;
            Green = green ?? 255;
            Blue = blue ?? 255;
            ColorOperation = ColorOperation.Modulate;
        }
        else if (colorOperation == AnimationFrameColorOperation.Add)
        {
            // Black (0) is Add's identity, so an unset channel contributes nothing - unlike
            // Multiply's 255 identity above.
            Red = red ?? 0;
            Green = green ?? 0;
            Blue = blue ?? 0;
            ColorOperation = ColorOperation.Add;
        }
        else if (ColorOperation == ColorOperation.Add)
        {
            ColorOperation = ColorOperation.Modulate;
        }
    }

    bool IAnimationChainRenderable.IsChainAnimationEnabled => AnimationLogic.Animate;

    object? IAnimationChainRenderable.AnimationChainList => AnimationLogic.AnimationChains;

    bool IAnimationChainRenderable.IsNamedChainMissing => AnimationLogic.IsNamedChainMissing;

    void IAnimationChainRenderable.ClearAnimationChains() => AnimationLogic.AnimationChains = null;

    void IAnimationChainRenderable.SetChainAnimationEnabledCallback(Action? callback) => AnimationLogic.AnimateEnabled = callback;

    public bool AnimateSelf(double secondDifference)
    {
        if (!Visible) return false;
        return AnimationLogic.AnimateSelf(secondDifference);
    }
}
