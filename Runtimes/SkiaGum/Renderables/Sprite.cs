using Gum.Content.AnimationChain;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Animation;
using RenderingLibrary.Math;
using SkiaSharp;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;
using System;

namespace SkiaGum.Renderables;

public class Sprite : RenderableShapeBase, IAspectRatio, ITextureCoordinate, IAnimatable, IAnimationChainRenderable, IRenderTargetTextureReferencer, IDrawnFlip, Gum.Forms.IRadialImageFillRenderer, global::RenderingLibrary.Graphics.ITrimmedFrameSource
{
    /// <summary>
    /// The bitmap this sprite draws. Setting it builds a new <see cref="Image"/> that the sprite owns
    /// and disposes when it is replaced. The bitmap itself is never disposed here, since it usually
    /// comes from the shared content cache. A bitmap that was already disposed (content unload) is
    /// treated as no texture, since Skia aborts the process when it builds an image from one.
    /// <para>
    /// The pixels are copied into an <see cref="SKImage"/> on purpose; the sprite never draws the SKBitmap
    /// directly. Measured 2026-11-11 (256x256 bitmap drawn 200 times per frame on a 1280x720 surface,
    /// NotifyPixelsChanged once per frame, 60 frames after warmup): on a GPU surface (NVIDIA RTX 5060 Laptop)
    /// DrawBitmap took 37.8 ms per frame against 0.46 ms for DrawImage (about 80x slower); on a CPU raster
    /// surface 6.7 ms against 4.3 ms (about 1.5x). Pixels written to the bitmap after assignment therefore do
    /// not show until the Texture is assigned again, which is the explicit refresh path for edits.
    /// Hot reload rewriting a cached bitmap is the exception: the next draw makes a new image (BitmapPixelVersion).
    /// </para>
    /// </summary>
    public SKBitmap? Texture
    {
        get => _texture;
        set
        {
            SKImage? image = CreateImage(value);
            _texture = image != null ? value : null;
            SetImage(image, ownsImage: true);
        }
    }

    /// <summary>
    /// Copies the pixels of <see cref="Texture"/> into the image again, so pixels written to the bitmap since it was
    /// assigned show. Does nothing when the bitmap is null or disposed, when an <see cref="Image"/> was assigned over
    /// it, or when <paramref name="onlyBitmap"/> is given and is not the texture.
    /// </summary>
    internal void RefreshTexture(SKBitmap? onlyBitmap = null)
    {
        if (!_ownsImage || !IsUsable(_texture) || (onlyBitmap != null && !ReferenceEquals(onlyBitmap, _texture)))
        {
            return;
        }
        SetImage(CreateImage(_texture), ownsImage: true);
    }

    private bool HasOwnedImageFor(SKBitmap? bitmap) =>
        bitmap != null && ReferenceEquals(bitmap, _texture) && _ownsImage && _image?.Handle != IntPtr.Zero && IsUsable(bitmap);

    internal static bool IsUsable(SKBitmap? bitmap) => bitmap != null && bitmap.Handle != IntPtr.Zero;

    // Skia aborts the whole process on SKImage.FromBitmap of a disposed bitmap, so it never sees one.
    internal static SKImage? CreateImage(SKBitmap? bitmap) => IsUsable(bitmap) ? SKImage.FromBitmap(bitmap!) : null;

    /// <summary>
    /// Builds an image a clone can own: from <paramref name="bitmap"/> when it is still alive, otherwise (the
    /// content cache disposed it) from a copy of the pixels of <paramref name="image"/>, which outlives its bitmap.
    /// </summary>
    internal static SKImage? CreateOwnedCopy(SKBitmap? bitmap, SKImage? image)
    {
        if (IsUsable(bitmap))
        {
            return SKImage.FromBitmap(bitmap!);
        }
        if (image == null || image.Handle == IntPtr.Zero)
        {
            return null;
        }
        using SKBitmap? copy = SKBitmap.FromImage(image);
        if (copy == null)
        {
            return null;
        }
        // Immutable, so the image shares the copy's pixels, which stay alive after the copy is disposed.
        copy.SetImmutable();
        return SKImage.FromBitmap(copy);
    }

    /// <summary>
    /// Identifies the pixels this sprite draws. An image built from the Texture has the same pixels as any other
    /// built from it, so the bitmap identifies it; an image assigned over the Texture is its own pixels.
    /// </summary>
    private object? BatchKey => _ownsImage ? _texture : _image;

    /// <summary>
    /// The image this sprite draws. An image assigned here stays owned by the caller: the sprite never
    /// disposes it.
    /// </summary>
    public SKImage? Image
    {
        get
        {
            RefreshIfPixelsRewritten();
            return _image;
        }
        set => SetImage(value, ownsImage: false);
    }

    private SKImage? _image;
    private bool _ownsImage;
    // The BitmapPixelVersion of the Texture when the owned image was made from it, and the global change count then.
    private int _imageVersion;
    private int _seenChanges;

    private void SetImage(SKImage? image, bool ownsImage)
    {
        if (ReferenceEquals(image, _image))
        {
            return;
        }
        if (_ownsImage)
        {
            _image?.Dispose();
        }
        _image = image;
        _ownsImage = ownsImage && image != null;
        _seenChanges = global::SkiaGum.Content.BitmapPixelVersion.Changes;
        _imageVersion = global::SkiaGum.Content.BitmapPixelVersion.Of(_texture);
    }

    // Gum rewrote the Texture's pixels in place (hot reload); the image is a copy of the old ones.
    private void RefreshIfPixelsRewritten()
    {
        int changes = global::SkiaGum.Content.BitmapPixelVersion.Changes;
        if (changes == _seenChanges)
        {
            return;
        }
        _seenChanges = changes;
        if (_ownsImage && IsUsable(_texture) && global::SkiaGum.Content.BitmapPixelVersion.Of(_texture) != _imageVersion)
        {
            SetImage(CreateImage(_texture), ownsImage: true);
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        SetImage(null, ownsImage: false);
        base.Dispose();
    }

    /// <summary>
    /// The render-target container whose baked offscreen texture this sprite displays, in place of a
    /// directly-assigned <see cref="Texture"/>/<see cref="Image"/> (#3988). When set, the sprite pulls
    /// the baked <see cref="SKImage"/> from the renderer at draw time; a null bake draws nothing.
    /// </summary>
    public IRenderableIpso? RenderTargetTextureSource { get; set; }

    // Image draws in preference to Texture (see DrawBound), so its size wins.
    public float? TextureWidth => RenderTargetTextureSource?.Width ?? _image?.Width ?? _texture?.Width;
    public float? TextureHeight => RenderTargetTextureSource?.Height ?? _image?.Height ?? _texture?.Height;

    public Rectangle? SourceRectangle;
    private SKBitmap? _texture;

    /// <summary>
    /// Whether the sprite is drawn reflected across its main diagonal (a transpose: the top-left and
    /// bottom-right corners stay put while the top-right and bottom-left swap). Applied after
    /// <see cref="SourceRectangle"/> flips, so a horizontally flipped source is flipped first and then
    /// transposed. The sprite keeps its own footprint, so a non-square sprite stretches the transposed
    /// image to fit.
    /// </summary>
    public bool FlipDiagonal { get; set; }

    public Rectangle? EffectiveRectangle => SourceRectangle;

    Rectangle? ITextureCoordinate.SourceRectangle
    {
        get => SourceRectangle;
        set => SourceRectangle = value;
    }

    /// <summary>
    /// Whether a <see cref="SourceRectangle"/> that reaches past the texture repeats the texture, as on
    /// MonoGame, instead of drawing only the part inside it. Used by scrolling and tiled backgrounds.
    /// </summary>
    public bool Wrap { get; set; }

    bool ITextureCoordinate.Wrap
    {
        get => Wrap;
        set => Wrap = value;
    }

    public float AspectRatio
    {
        get
        {
            if (RenderTargetTextureSource != null && RenderTargetTextureSource.Height != 0)
            {
                return RenderTargetTextureSource.Width / RenderTargetTextureSource.Height;
            }
            if (_image != null)
            {
                return _image.Width / (float)_image.Height;
            }
            return _texture != null ? (_texture.Width / (float)_texture.Height) : 1.0f;
        }
    }

    public AnimationChainLogic AnimationLogic { get; private set; } = new AnimationChainLogic();

    /// <inheritdoc/>
    public override object Clone()
    {
        Sprite clone = (Sprite)base.Clone();
        clone.AnimationLogic = AnimationLogic.Clone(clone.ApplyAnimationFrame, clone.ApplyKeyframeColor);
        // An owned image would be disposed by whichever side changes texture first, so the clone
        // builds its own. A caller-assigned image is shared, since neither side disposes it.
        if (_ownsImage)
        {
            clone._image = CreateOwnedCopy(_texture, _image);
            clone._ownsImage = clone._image != null;
        }
        return clone;
    }

    // Render combines the horizontal flip with every parent's; the vertical flip is the sprite's own.
    bool IDrawnFlip.IsDrawnFlippedHorizontally => global::RenderingLibrary.IPositionedSizedObjectExtensionMethods.GetAbsoluteFlipHorizontal(this);
    bool IDrawnFlip.IsDrawnFlippedVertically => FlipVertical;

    // A Forms Image's radial fill (#7060): Skia clips to the swept wedge and draws the sprite as usual.
    string Gum.Forms.IRadialImageFillRenderer.BatchKey => string.Empty;
    void Gum.Forms.IRadialImageFillRenderer.StartBatch(ISystemManagers systemManagers) => StartBatch(systemManagers);
    void Gum.Forms.IRadialImageFillRenderer.EndBatch(ISystemManagers systemManagers) => EndBatch(systemManagers);

    void Gum.Forms.IRadialImageFillRenderer.RenderRadialFill(IRenderableIpso sprite, float fillAmount, ISystemManagers managers)
    {
        var systemManagers = (SystemManagers)managers;
        SKCanvas canvas = systemManagers.Canvas;

        float width = Width;
        float height = Height;
        float left = this.GetAbsoluteX();
        float top = this.GetAbsoluteY();
        // Gum turns counterclockwise, so the sprite's local axes point along these in the y-down world.
        double radians = this.GetAbsoluteRotation() * Math.PI / 180;
        float cos = (float)Math.Cos(radians);
        float sin = (float)Math.Sin(radians);

        Span<System.Numerics.Vector2> points = stackalloc System.Numerics.Vector2[7];
        int count = Gum.Forms.RadialFillGeometry.GetPolygon(fillAmount, points);
        using SKPathBuilder builder = new SKPathBuilder();
        for (int i = 0; i < count; i++)
        {
            float x = points[i].X * width;
            float y = points[i].Y * height;
            SKPoint world = new SKPoint(left + (x * cos) + (y * sin), top - (x * sin) + (y * cos));
            if (i == 0)
            {
                builder.MoveTo(world);
            }
            else
            {
                builder.LineTo(world);
            }
        }
        builder.Close();
        using SKPath wedge = builder.Detach();

        // Sprites queued before the clip must draw without it, and this one must draw inside it.
        systemManagers.ActiveSpriteBatch?.Flush();
        systemManagers.ActiveNineSliceBatch?.Flush();
        int saveCount = canvas.Save();
        canvas.ClipPath(wedge, antialias: true);
        try
        {
            Render(managers);
            systemManagers.ActiveSpriteBatch?.Flush();
            systemManagers.ActiveNineSliceBatch?.Flush();
        }
        finally
        {
            canvas.RestoreToCount(saveCount);
        }
    }

    public Sprite()
    {
        // RenderableShapeBase defaults Color to red, which would tint every drawn sprite red once
        // GetPaint routes Color through a Modulate filter (mirrors SkiaGum.Renderables.NineSlice's
        // constructor). White is the no-tint identity for SKBlendMode.Modulate.
        Color = SKColors.White;

        AnimationLogic.ApplyFrame = ApplyAnimationFrame;
        AnimationLogic.ApplyKeyframeColor = ApplyKeyframeColor;
    }

    void ApplyAnimationFrame(Gum.Graphics.Animation.AnimationFrame frame)
    {
        // Frames cut from one spritesheet share a bitmap, so assigning it would rebuild an identical image on every
        // frame change (#7943). Texture itself still rebuilds on a repeat assignment, which is how edits are refreshed.
        if (!HasOwnedImageFor(frame.Texture))
        {
            Texture = frame.Texture;
        }
        // The flips stay off the source rectangle so layout always reads a positive source size (#8905).
        FlipHorizontal = frame.FlipHorizontal;
        FlipVertical = frame.FlipVertical;
        FlipDiagonal = frame.FlipDiagonal;

        if (IsUsable(frame.Texture))
        {
            var tex = frame.Texture;
            var left = MathFunctions.RoundToInt(frame.LeftCoordinate * tex.Width);
            var right = MathFunctions.RoundToInt(frame.RightCoordinate * tex.Width);
            var top = MathFunctions.RoundToInt(frame.TopCoordinate * tex.Height);
            var bottom = MathFunctions.RoundToInt(frame.BottomCoordinate * tex.Height);

            SourceRectangle = new Rectangle(left, top, right - left, bottom - top);
        }
        else
        {
            SourceRectangle = null;
        }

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
        return AnimationLogic.AnimateSelf(secondDifference);
    }

    protected override SKPaint GetPaint(SKRect boundingRect, float absoluteRotation)
    {
        // Matches MonoGame's default sampler behaviour (no edge antialias on
        // sprites) and prevents seams when multiple Sprites abut at fractional
        // pixel boundaries. See NineSlice.GetPaint for the longer rationale.
        // Could be made opt-in via a property on Sprite if a consumer needs the
        // softer rotated-edge look back.
        SKPaint paint = base.GetPaint(boundingRect, absoluteRotation);
        paint.IsAntialias = false;

        // Modulate/ColorTextureAlpha (#4821, matching MonoGame/raylib's SpriteRuntime.ColorOperation):
        // Modulate multiplies the image's texels by Color; ColorTextureAlpha instead uses the image
        // only as an alpha mask and fills with Color (SrcIn: result = tint * dst.Alpha). White (the
        // default Color, see the constructor) is the Modulate identity, so this is a no-op for
        // sprites that never touch Red/Green/Blue. Add draws the texture untinted and adds Color as a
        // single-pass color-matrix offset, rather than a second draw pass like
        // RenderingLibrary.Graphics.Renderer.DrawAdditiveColorOverlay.
        if (_defersTint)
        {
            _isTintPending = true;
        }
        else
        {
            ApplyTint(paint);
        }

        return paint;
    }

    private void ApplyTint(SKPaint paint) => ApplyTextureTint(paint,
        ColorOperation == ColorOperation.ColorTextureAlpha ? SKBlendMode.SrcIn : SKBlendMode.Modulate, skipOpaqueWhite: true);

    // Set while the draw path rebuilds the cached paint. A sprite that joins a DrawAtlas batch passes its tint
    // as a per-sprite color, so the paint is built without the tint filter and an animated Color builds no
    // filter (#7826).
    bool _defersTint;

    // True when the cached paint was built without its tint filter; the next draw that does not batch adds it.
    bool _isTintPending;

    public override void DrawBound(SKRect boundingRect, SKCanvas canvas, float absoluteRotation)
    {
        // A trimmed frame draws its packed pixels in the part of the box they came from. The canvas is
        // already rotated with the sprite, so the sub-rectangle needs no rotation, and the flips and the
        // diagonal transpose below then apply within it.
        if (TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim))
        {
            Rectangle source = SourceRectangle!.Value;
            var drawn = trim.GetDrawRectangle(source.Width, source.Height, boundingRect.Width, boundingRect.Height,
                global::RenderingLibrary.IPositionedSizedObjectExtensionMethods.GetAbsoluteFlipHorizontal(this), FlipVertical, FlipDiagonal);
            boundingRect = SKRect.Create(boundingRect.Left + drawn.X, boundingRect.Top + drawn.Y, drawn.Width, drawn.Height);
        }

        // The canvas is already rotated with the sprite when it has a rotation, so the offset is
        // applied in the sprite's own axes with no rotation here. Translating the canvas, rather
        // than moving boundingRect, keeps the cached paint valid while an offset glides.
        (float X, float Y) offset = AnimationLogic.GetRenderOffset(0);
        bool hasOffset = offset.X != 0 || offset.Y != 0;
        bool canFlipDiagonal = FlipDiagonal && boundingRect.Width > 0 && boundingRect.Height > 0;
        if (!hasOffset && !canFlipDiagonal)
        {
            DrawBoundAtOrigin(boundingRect, canvas, absoluteRotation);
            return;
        }

        using (new SKAutoCanvasRestore(canvas, true))
        {
            if (hasOffset)
            {
                canvas.Translate(offset.X, offset.Y);
            }

            if (canFlipDiagonal)
            {
                canvas.Concat(GetDiagonalFlipMatrix(boundingRect));
            }

            DrawBoundAtOrigin(boundingRect, canvas, absoluteRotation);
        }
    }

    // The trim applies to a frame's own source rectangle drawn once into the box; a tiled (Wrap) or
    // render-target sprite draws untrimmed and lays out from its source rectangle as before.
    private bool TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim)
    {
        if (Wrap || RenderTargetTextureSource != null || SourceRectangle == null)
        {
            trim = default;
            return false;
        }
        return AnimationLogic.TryGetCurrentFrameTrim(out trim);
    }

    bool global::RenderingLibrary.Graphics.ITrimmedFrameSource.TryGetFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim) =>
        TryGetFrameTrim(out trim);

    /// <summary>
    /// A matrix mapping <paramref name="boundingRect"/> onto itself with its x and y axes swapped, so
    /// whatever is drawn into the rectangle comes out transposed across its main diagonal.
    /// </summary>
    internal static SKMatrix GetDiagonalFlipMatrix(SKRect boundingRect)
    {
        float widthOverHeight = boundingRect.Width / boundingRect.Height;
        float heightOverWidth = boundingRect.Height / boundingRect.Width;

        // x' = Left + (y - Top) * width / height, y' = Top + (x - Left) * height / width
        return new SKMatrix(
            scaleX: 0, skewX: widthOverHeight, transX: boundingRect.Left - boundingRect.Top * widthOverHeight,
            skewY: heightOverWidth, scaleY: 0, transY: boundingRect.Top - boundingRect.Left * heightOverWidth,
            persp0: 0, persp1: 0, persp2: 1);
    }

    private bool ExtendsPastTexture(SKRect source)
    {
        float? textureWidth = Image?.Width ?? Texture?.Width;
        float? textureHeight = Image?.Height ?? Texture?.Height;
        return source.Left < 0 || source.Top < 0 ||
            source.Right > textureWidth || source.Bottom > textureHeight;
    }

    // Fills the destination with the texture repeated, positioned so that the source rectangle's top left
    // lands on the destination's top left and one source unit covers one destination-sized share of it.
    private void DrawTiled(SKCanvas canvas, SKRect source, SKRect destination, SKPaint paint)
    {
        if (source.Width <= 0 || source.Height <= 0)
        {
            return;
        }

        SKImage? image = Image;
        SKImage? temporaryImage = null;
        if (image == null)
        {
            temporaryImage = SKImage.FromBitmap(Texture);
            image = temporaryImage;
        }

        try
        {
            float scaleX = destination.Width / source.Width;
            float scaleY = destination.Height / source.Height;
            SKMatrix imageToDestination = new SKMatrix(
                scaleX, 0, destination.Left - source.Left * scaleX,
                0, scaleY, destination.Top - source.Top * scaleY,
                0, 0, 1);

            // Repeat only on an axis the source actually runs past: repeating the other one would let
            // linear filtering blend the texture's opposite edge into this one.
            SKShaderTileMode tileX = source.Left < 0 || source.Right > image.Width
                ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp;
            SKShaderTileMode tileY = source.Top < 0 || source.Bottom > image.Height
                ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp;
            using SKShader shader = image.ToShader(tileX, tileY, Renderer.TextureSampling, imageToDestination);
            using SKPaint tiledPaint = paint.Clone();
            tiledPaint.Shader = shader;
            canvas.DrawRect(destination, tiledPaint);
        }
        finally
        {
            temporaryImage?.Dispose();
        }
    }

    // The most a Point-sampled source rectangle is pulled in on each side, in texels.
    private const float MaxPointSamplingInset = 1f / 64f;

    /// <summary>
    /// Draws <paramref name="sourceRectangle"/> of the Image or Texture into <paramref name="boundingRect"/>.
    /// With Point (nearest) filtering the source rectangle is pulled in a fraction of a texel on every side so a
    /// sample landing exactly on a texel boundary resolves to a texel inside the rectangle. At a half screen pixel the
    /// first pixel center of every sprite lands exactly on the left (or top) edge of its source rectangle, and a
    /// GPU surface (Ganesh, so Unity and the other SkiaGameRendering hosts) picked the texel just outside it,
    /// leaving a one pixel seam between sprites drawn end to end (#7030). SkiaSharp's DrawImage and DrawBitmap
    /// do not expose Skia's strict source-rectangle constraint, which would clamp this. Pulling in both sides keeps
    /// the rectangle inside the image, and needs no direction for a flipped axis, which is drawn mirrored.
    /// The inset is at most a quarter of a device pixel, so a heavily magnified texel never reaches past its
    /// neighbor.
    /// </summary>
    private void DrawSourceRectangle(SKCanvas canvas, SKRect sourceRectangle, SKRect boundingRect, SKPaint paint)
    {
        sourceRectangle = GetSampledSource(canvas, sourceRectangle, boundingRect);

        if (Image != null)
        {
            canvas.DrawImage(Image, sourceRectangle, boundingRect, Renderer.TextureSampling, paint);
        }
        else
        {
            canvas.DrawBitmap(Texture, sourceRectangle, boundingRect, Renderer.TextureSampling, paint);
        }
    }

    private static SKRect GetSampledSource(SKCanvas canvas, SKRect sourceRectangle, SKRect boundingRect)
    {
        if (Renderer.TextureFilter == SKFilterMode.Nearest)
        {
            float insetX = GetPointSamplingInset(canvas, sourceRectangle.Width, boundingRect.Width, 1, 0);
            float insetY = GetPointSamplingInset(canvas, sourceRectangle.Height, boundingRect.Height, 0, 1);
            sourceRectangle.Inflate(-insetX, -insetY);
        }
        return sourceRectangle;
    }

    // Every draw path below records its own draw call; a batched sprite is counted when its batch flushes.
    private protected override bool RecordsOwnDrawCalls => true;

    // Adds the sprite to the renderer's DrawAtlas batch when its paint carries nothing a batch cannot: a Modulate
    // tint (passed per sprite) and an alpha are fine; a blend, shader, filter or another color operation is not.
    // Returns false when the sprite must draw on its own.
    private bool TryAddToBatch(SKCanvas canvas, SKRect boundingRect, SKPaint paint, SKRect sourceRectangle)
    {
        SpriteAtlasBatch? batch = AtlasBatch;
        SKImage? image = Image;
        if (batch == null || image == null ||
            ColorOperation != ColorOperation.Modulate ||
            paint.Shader != null || paint.ImageFilter != null || paint.MaskFilter != null ||
            paint.Blender != null || paint.BlendMode != SKBlendMode.SrcOver || paint.PathEffect != null ||
            // Measured: a translucent sprite under linear sampling differs from DrawImage by up to 4 at its
            // edge when drawn through DrawAtlas, so it draws alone to keep the output identical.
            (paint.Color.Alpha != 255 && Renderer.TextureFilter != SKFilterMode.Nearest))
        {
            return false;
        }

        SKRect source;
        if (EffectiveRectangle != null)
        {
            if (Wrap && ExtendsPastTexture(sourceRectangle))
            {
                return false;
            }
            source = GetSampledSource(canvas, sourceRectangle, boundingRect);
        }
        else
        {
            source = new SKRect(0, 0, image.Width, image.Height);
        }

        return batch.TryAdd(canvas, BatchKey ?? image, image, source, boundingRect,
            Color.WithAlpha(255), paint.Color.Alpha, Renderer.TextureSampling);
    }

    private static float GetPointSamplingInset(SKCanvas canvas, float sourceLength, float destinationLength, float axisX, float axisY)
    {
        if (sourceLength <= 0 || destinationLength <= 0)
        {
            return 0;
        }

        // Device pixels per texel along this axis, including the camera zoom and any other canvas scale.
        SKPoint onScreen = canvas.TotalMatrix.MapVector(axisX * destinationLength / sourceLength, axisY * destinationLength / sourceLength);
        float pixelsPerTexel = MathF.Sqrt(onScreen.X * onScreen.X + onScreen.Y * onScreen.Y);
        if (pixelsPerTexel <= 0 || float.IsNaN(pixelsPerTexel))
        {
            return 0;
        }

        // Never more than half a texel in total, whatever the scale.
        return MathF.Min(MaxPointSamplingInset, MathF.Min(0.25f / pixelsPerTexel, sourceLength / 4f));
    }

    // The source rectangle is null to draw the whole image. It is not pulled in for Point sampling: the SVG crops exactly.
    private void DrawToSvg(SvgRecorder svg, SKImage image, SKRect? sourceRectangle, bool isTiled, SKRect boundingRect, byte alpha)
    {
        SKRect source = sourceRectangle ?? SKRect.Create(image.Width, image.Height);
        svg.AddPiece(image, source, boundingRect, repeats: isTiled && sourceRectangle != null && ExtendsPastTexture(source));
        svg.DrawPieces(boundingRect, GetSvgTint(), alpha, Renderer.TextureSampling);
    }

    private void DrawBoundAtOrigin(SKRect boundingRect, SKCanvas canvas, float absoluteRotation)
    {
        // Render-target pull (#3988): display the baked texture of the referenced container instead of
        // an assigned Texture/Image. A null bake (degenerate size, or off-screen) draws nothing rather
        // than stale content, matching the raylib/MonoGame pull model.
        SKImage? bakedImage = null;
        if (RenderTargetTextureSource != null)
        {
            bakedImage = Renderer.Self.TryGetBakedRenderTargetFor(RenderTargetTextureSource);
            if (bakedImage == null)
            {
                return;
            }
        }
        ////////////Early Out/////////////
        else if (Texture == null && Image == null)
        {
            return;
        }
        /////////End Early Out///////////////

        // RenderableShapeBase.Render has already saved the canvas, translated to
        // boundingRect.Left/Top, rotated by -absoluteRotation, and zeroed out the
        // boundingRect origin before calling DrawBound. Re-applying the rotation
        // here would double it (a 25 deg Sprite would render at 50 deg) — see the
        // matching fix in NineSlice.DrawBound.

        _defersTint = true;
        SKPaint paint;
        try
        {
            paint = base.GetCachedPaint(boundingRect, absoluteRotation);
        }
        finally
        {
            _defersTint = false;
        }

        // A flip comes from FlipHorizontal/FlipVertical, as on MonoGame, or from a source rectangle
        // whose edges are swapped (a negative TextureWidth or TextureHeight). Either one mirrors.
        bool isSourceSwappedHorizontal = false;
        bool isSourceSwappedVertical = false;
        SKRect sourceRectangle = default;
        if (bakedImage == null && EffectiveRectangle != null)
        {
            var effective = EffectiveRectangle.Value;
            isSourceSwappedHorizontal = effective.Left > effective.Right;
            isSourceSwappedVertical = effective.Top > effective.Bottom;
            sourceRectangle = new SKRect(
                Math.Min(effective.Left, effective.Right),
                Math.Min(effective.Top, effective.Bottom),
                Math.Max(effective.Left, effective.Right),
                Math.Max(effective.Top, effective.Bottom));
        }

        // Horizontal flips also combine with every parent's, as on MonoGame; vertical ones do not.
        bool isFlippedHorizontal = global::RenderingLibrary.IPositionedSizedObjectExtensionMethods.GetAbsoluteFlipHorizontal(this) != isSourceSwappedHorizontal;
        bool isFlippedVertical = FlipVertical != isSourceSwappedVertical;

        // Saved and restored by hand: an SKAutoCanvasRestore would allocate on every unflipped draw.
        bool isFlipped = isFlippedHorizontal || isFlippedVertical;

        // A flip needs its own canvas matrix, which an RSXform cannot hold, so a flipped sprite draws alone.
        if (!isFlipped && bakedImage == null && TryAddToBatch(canvas, boundingRect, paint, sourceRectangle))
        {
            return;
        }
        AtlasBatch?.Flush();
        if (_isTintPending)
        {
            ApplyTint(paint);
            _isTintPending = false;
        }
        int saveCount = isFlipped ? canvas.Save() : 0;
        if (isFlipped)
        {
            // Mirror about the center of the rectangle being drawn into, so the flipped
            // sprite stays inside its own bounds.
            canvas.Scale(
                isFlippedHorizontal ? -1 : 1,
                isFlippedVertical ? -1 : 1,
                boundingRect.MidX,
                boundingRect.MidY);
        }

        if (SvgRecorder != null)
        {
            DrawToSvg(SvgRecorder, bakedImage ?? Image!, bakedImage == null && EffectiveRectangle != null ? sourceRectangle : null,
                isTiled: Wrap && !isSourceSwappedHorizontal && !isSourceSwappedVertical, boundingRect, paint.Color.Alpha);
        }
        else if (bakedImage != null)
        {
            canvas.DrawImage(bakedImage, boundingRect, Renderer.TextureSampling, paint);
        }
        else if (EffectiveRectangle != null)
        {
            if (Wrap && !isSourceSwappedHorizontal && !isSourceSwappedVertical && ExtendsPastTexture(sourceRectangle))
            {
                DrawTiled(canvas, sourceRectangle, boundingRect, paint);
            }
            else
            {
                DrawSourceRectangle(canvas, sourceRectangle, boundingRect, paint);
            }
        }
        else if (Image != null)
        {
            canvas.DrawImage(Image, boundingRect, Renderer.TextureSampling, paint);
        }
        else
        {
            canvas.DrawBitmap(Texture, boundingRect, Renderer.TextureSampling, paint);
        }
        DrawStatistics?.RecordDrawCall();

        if (isFlipped)
        {
            canvas.RestoreToCount(saveCount);
        }
    }


}
