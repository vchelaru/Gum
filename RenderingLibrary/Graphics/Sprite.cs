
using System;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Content;
using System.Collections.ObjectModel;
using ToolsUtilitiesStandard.Helpers;
using BlendState = Gum.BlendState;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Gum.Content.AnimationChain;
using Gum.Graphics.Animation;
using RenderingLibrary.Graphics.Animation;
using RenderingLibrary.Math;

namespace RenderingLibrary.Graphics;


public class Sprite : SpriteBatchRenderableBase, ILayoutInputRenderable,
    IRenderableIpso, 
    IVisible, 
    IAspectRatio, 
    ITextureCoordinate, 
    IAnimatable, 
    IAnimationChainRenderable,
    IAnimatingRenderable,
    ICloneable,
    IRenderTargetTextureReferencer,
    IDrawnFlip,
    ITrimmedFrameSource
{
    #region Fields / Properties


    static Texture2D? mInvalidTexture;
    public static Texture2D? InvalidTexture
    {
        get { return mInvalidTexture; }
        set {  mInvalidTexture = value; }
    }

    // Created on first use, since the nine sections of a NineSlice never animate.
    AnimationChainLogic? _animationLogic;
    public AnimationChainLogic AnimationLogic => _animationLogic ??= new AnimationChainLogic
    {
        ApplyFrame = ApplyAnimationFrame,
        ApplyKeyframeColor = ApplyKeyframeColor,
    };

#if NET8_0_OR_GREATER
    /// <summary>
    /// The renderable this sprite is drawn on behalf of (a <see cref="NineSlice"/> draws its pieces
    /// as sprites), so the piece follows the owner's <see cref="IRenderable.SkipColorPremultiply"/>.
    /// </summary>
    internal IRenderable? ColorPremultiplyOwner { get; set; }

    bool IRenderable.SkipColorPremultiply => ColorPremultiplyOwner?.SkipColorPremultiply ?? false;
#endif

    public int CurrentFrameIndex
    {
        get => AnimationLogic.CurrentFrameIndex;
        set => AnimationLogic.CurrentFrameIndex = value;
    }

    public float AnimationSpeed
    {
        get => AnimationLogic.AnimationSpeed;
        set => AnimationLogic.AnimationSpeed = value;
    }

    public double TimeIntoAnimation
    {
        get => AnimationLogic.TimeIntoAnimation;
        set => AnimationLogic.TimeIntoAnimation = value;
    }

    public AnimationChainList? AnimationChains
    {
        get => AnimationLogic.AnimationChains;
        set => AnimationLogic.AnimationChains = value;
    }

    public AnimationChain? CurrentChain => AnimationLogic.CurrentChain;

    public string? CurrentChainName
    {
        get => AnimationLogic.CurrentChainName;
        set => AnimationLogic.CurrentChainName = value;
    }

    Vector2 Position;

    public Color Color = Color.White;

    public int Alpha
    {
        get
        {
            return Color.A;
        }
        set
        {
            Color = Color.WithAlpha((byte)value);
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
            Color = Color.WithRed((byte)value);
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
            Color = Color.WithGreen((byte)value);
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
            Color = Color.WithBlue((byte)value);
        }
    }

    public Rectangle? SourceRectangle;
    Rectangle? ITextureCoordinate.SourceRectangle
    {
        get
        {
            return SourceRectangle;
        }
        set
        {
            SourceRectangle = value;
        }
    }

    Texture2D? mTexture;



    // todo:  Anim sizing

    public string? Name
    {
        get;
        set;
    }

    public float X
    {
        get { return Position.X; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            Position.X = value;
        }
    }

    public float Y
    {
        get { return Position.Y; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            Position.Y = value;
        }
    }

    public float Z
    {
        get;
        set;
    }

    float _width;
    public float Width
    {
        get => _width;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            _width = value;
        }
    }

    float _height;
    public float Height
    {
        get => _height;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            _height = value;
        }
    }

    bool IRenderableIpso.ClipsChildren
    {
        get
        {
            return false;
        }
    }

    IRenderableIpso? mParent;
    public IRenderableIpso? Parent
    {
        get { return mParent; }
        set
        {
            if (mParent != value)
            {
                if (mParent != null)
                {
                    mParent.Children.Remove(this);
                }
                mParent = value;
                if (mParent != null)
                {
                    mParent.Children.Add(this);
                }
            }
        }
    }

    bool IRenderableIpso.IsRenderTarget => false;
    internal Action? LayoutInputChanged;
    Action? ILayoutInputRenderable.LayoutInputChanged { get => LayoutInputChanged; set => LayoutInputChanged = value; }

    public Texture2D? Texture
    {
        get { return mTexture; }
        set
        {
            if (mTexture != value)
            {
                mTexture = value;
                LayoutInputChanged?.Invoke();
            }
        }
    }

    // Null when RenderTargetTextureSource is set: the real draw resolves its texture dynamically
    // via Renderer.TryGetBakedRenderTargetFor at Render time (see Render below), which Texture
    // doesn't reflect. Reporting Texture here anyway would risk grouping this sprite by a texture
    // it isn't actually drawing with - null just opts it out of the finer grouping tier instead
    // (BatchKeyGroupedOrderer still groups it by the coarser BatchKey).
    public override object? BatchSortKey => RenderTargetTextureSource != null ? null : Texture;

    public IRenderableIpso? RenderTargetTextureSource { get; set; }

    public float? TextureWidth => RenderTargetTextureSource?.Width ?? Texture?.Width;
    public float? TextureHeight => RenderTargetTextureSource?.Height ?? Texture?.Height;

    /// <summary>
    /// A legacy hand-assigned animation, advanced by <c>SpriteManager</c>; animation chains use
    /// <see cref="AnimationLogic"/> instead. Cloning copies it only when it implements
    /// <see cref="ICloneable"/>; otherwise the clone shares this instance.
    /// </summary>
    public IAnimation? Animation
    {
        get;
        set;
    }

    float _rotationValue;
    public float Rotation
    {
        get { return _rotationValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Rotation");
            _rotationValue = value;
        }
    }

    public bool Animate
    {
        get => AnimationLogic.Animate;
        set => AnimationLogic.Animate = value;
    }

    bool IAnimatingRenderable.IsAnimating => Animate && CurrentChain?.Count > 1;

    bool IAnimationChainRenderable.IsChainAnimationEnabled => AnimationLogic.Animate;

    object? IAnimationChainRenderable.AnimationChainList => AnimationLogic.AnimationChains;

    bool IAnimationChainRenderable.IsNamedChainMissing => AnimationLogic.IsNamedChainMissing;

    void IAnimationChainRenderable.ClearAnimationChains() => AnimationLogic.AnimationChains = null;

    void IAnimationChainRenderable.SetChainAnimationEnabledCallback(Action? callback) => AnimationLogic.AnimateEnabled = callback;

    public bool IsAnimationChainLooping
    {
        get => AnimationLogic.IsAnimationChainLooping;
        set => AnimationLogic.IsAnimationChainLooping = value;
    }

    public event Action AnimationChainCycled
    {
        add => AnimationLogic.AnimationChainCycled += value;
        remove => AnimationLogic.AnimationChainCycled -= value;
    }

    /// <summary>
    /// Raised once when a non-looping animation chain reaches its end and Animate becomes false.
    /// </summary>
    public event Action AnimationChainFinished
    {
        add => AnimationLogic.AnimationChainFinished += value;
        remove => AnimationLogic.AnimationChainFinished -= value;
    }

    // Created on first use, since the nine sections of a NineSlice never have children.
    ObservableCollectionNoReset<IRenderableIpso>? mChildren;
    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren ??= new (); }
    }

    public object? Tag { get; set; }

    public new BlendState? BlendState
    {
        get;
        set;
    }

    public ColorOperation ColorOperation { get; set; } = ColorOperation.Modulate;

    
    
    public bool FlipHorizontal
    {
        get;
        set;
    }

    public bool FlipVertical
    {
        get;
        set;
    }

    // Render combines the horizontal flip with every parent's; the vertical flip is the sprite's own.
    bool IDrawnFlip.IsDrawnFlippedHorizontally => this.GetAbsoluteFlipHorizontal();
    bool IDrawnFlip.IsDrawnFlippedVertically => FlipVertical;

    /// <summary>
    /// Whether the texture should be flipped diagonally (reflected across its main diagonal).
    /// Only produces an undistorted result when <see cref="SourceRectangle"/> is square.
    /// </summary>
    public bool FlipDiagonal
    {
        get;
        set;
    }

    bool IRenderable.Wrap
    {
        get
        {
            return this.Wrap && mTexture != null &&
                Math.MathFunctions.IsPowerOfTwo(mTexture.Width) &&
                Math.MathFunctions.IsPowerOfTwo(mTexture.Height);

        }

    }

    public bool Wrap
    {
        get;
        set;
    }


    public Rectangle? EffectiveRectangle => SourceRectangle;

    float IAspectRatio.AspectRatio
    {
        get
        {
            if(RenderTargetTextureSource != null)
            {
                return (RenderTargetTextureSource.Width / (float)RenderTargetTextureSource.Height);
            }
            else if (Texture != null)
            {
                return (Texture.Width / (float)Texture.Height);
            }
            else
            {
                return 1;
            }
        }
    }

    #endregion

    /// <summary>
    /// Constructs a <see cref="Sprite"/> for the current (MonoGame/KNI/FNA) platform, with no
    /// initial texture assigned. Mirrors the Raylib platform's <c>Sprite.CreateForCurrentPlatform()</c>.
    /// </summary>
    internal static Sprite CreateForCurrentPlatform() => new Sprite(texture: null);

    public Sprite(Texture2D? texture)
    {
        this.Visible = true;
        // why do we set this? It should be null so that
        // the sprite will render using the default blendop, which may differ
        // depending on whether the game uses premult or standard
        //BlendState = BlendState.NonPremultiplied;

        Texture = texture;
    }

    void ApplyAnimationFrame(AnimationFrame frame)
    {
        Texture = frame.Texture;

        if (frame.Texture != null)
        {
            var left = MathFunctions.RoundToInt(frame.LeftCoordinate * frame.Texture.Width);
            var width = MathFunctions.RoundToInt(frame.RightCoordinate * frame.Texture.Width) - left;
            var top = MathFunctions.RoundToInt(frame.TopCoordinate * frame.Texture.Height);
            var height = MathFunctions.RoundToInt(frame.BottomCoordinate * frame.Texture.Height) - top;
            SourceRectangle = new Rectangle(left, top, width, height);
        }

        FlipHorizontal = frame.FlipHorizontal;
        FlipVertical = frame.FlipVertical;
        FlipDiagonal = frame.FlipDiagonal;

        // Modulate/ColorTextureAlpha render-technique selector (#4822) - distinct from
        // AnimationFrameColorOperation below (FlatRedBall's Multiply/Add per-frame tint).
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

    void ApplyKeyframeColor(KeyframeColor color) =>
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
            // A frame that authors no color operation must not inherit the previous frame's Add.
            ColorOperation = ColorOperation.Modulate;
        }
    }

    public override void Render(ISystemManagers managers)
    {
        // See NineSlice for explanation of this Visible check
        if (Width > 0 && Height > 0)
        {
            var systemManagers = (SystemManagers)managers;
            var renderer = systemManagers.Renderer;
            bool shouldTileByMultipleCalls = this.Wrap && (this as IRenderable).Wrap == false;
            if (shouldTileByMultipleCalls && this.Texture != null && RenderTargetTextureSource == null)
            {
                RenderTiledSprite(renderer.SpriteRenderer, systemManagers);
            }
            else
            {
                Rectangle? sourceRectangle = EffectiveRectangle;
                Texture2D? texture = Texture;

                if (RenderTargetTextureSource != null)
                {
                    // Pull the baked render target at draw time (converged onto raylib's model, #3986).
                    // A null result means nothing baked (off-camera / degenerate / removed source);
                    // draw nothing rather than stale content.
                    var baked = renderer.TryGetBakedRenderTargetFor(RenderTargetTextureSource);
                    if (baked == null)
                    {
                        return;
                    }
                    texture = baked;
                }

                var oldX = this.X;
                var oldY = this.Y;

                var absoluteRotationDegrees = this.GetAbsoluteRotation();

                var oldWidth = _width;
                var oldHeight = _height;

                if (this.CurrentFrameIndex < CurrentChain?.Count)
                {

                    // Evaluated every render so an offset glide moves the sprite between frame changes.
                    var renderOffset = AnimationLogic.GetRenderOffset(absoluteRotationDegrees);

                    this.X += renderOffset.X;
                    this.Y += renderOffset.Y;

                    // A trimmed frame draws its packed pixels in the part of the box they came from.
                    if (sourceRectangle.HasValue && TryGetFrameTrim(out FrameTrim trim))
                    {
                        var drawn = trim.GetDrawRectangle(sourceRectangle.Value.Width, sourceRectangle.Value.Height,
                            _width, _height, this.GetAbsoluteFlipHorizontal(), FlipVertical, FlipDiagonal);
                        var shift = FrameTrim.RotateLocalOffset(drawn.X, drawn.Y, absoluteRotationDegrees);
                        this.X += shift.X;
                        this.Y += shift.Y;
                        _width = drawn.Width;
                        _height = drawn.Height;
                    }
                }

                // Add draws the texture untinted and then adds Color in a second pass, so Color
                // contributes only once. Modulate/ColorTextureAlpha tint the single main pass.
                bool isAdd = ColorOperation == ColorOperation.Add;
                Color mainPassColor = isAdd ? Color.FromArgb(Color.A, 255, 255, 255) : Color;

                Render(systemManagers, renderer.SpriteRenderer, this, texture, mainPassColor, sourceRectangle, FlipVertical, absoluteRotationDegrees, flipDiagonal: FlipDiagonal);

                if (isAdd)
                {
                    renderer.DrawAdditiveColorOverlay(systemManagers, this, texture, Color,
                        sourceRectangle, FlipVertical, absoluteRotationDegrees, flipDiagonal: FlipDiagonal);
                }

                this.X = oldX;
                this.Y = oldY;
                _width = oldWidth;
                _height = oldHeight;
            }
        }
    }

    // The trim applies to a frame's own source rectangle drawn once into the box; a tiled (Wrap) or
    // render-target sprite draws untrimmed and lays out from its source rectangle as before.
    bool TryGetFrameTrim(out FrameTrim trim)
    {
        if (Wrap || RenderTargetTextureSource != null || SourceRectangle == null)
        {
            trim = default;
            return false;
        }
        return AnimationLogic.TryGetCurrentFrameTrim(out trim);
    }

    bool ITrimmedFrameSource.TryGetFrameTrim(out FrameTrim trim) => TryGetFrameTrim(out trim);

    /// <summary>
    /// The layout box (texture regions, tiling and flips all land inside it), moved by the current
    /// animation frame's offset when one is playing.
    /// </summary>
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        this.GetLocalLayoutBounds(out left, out top, out right, out bottom);
        if (this.CurrentFrameIndex < CurrentChain?.Count)
        {
            (float offsetX, float offsetY) = AnimationLogic.CurrentOffset;
            left += System.Math.Min(0, offsetX);
            right += System.Math.Max(0, offsetX);
            // GetRenderOffset negates Y: a positive offset moves the frame up.
            top += System.Math.Min(0, -offsetY);
            bottom += System.Math.Max(0, -offsetY);
        }
        return true;
    }

    private void RenderTiledSprite(SpriteRenderer spriteRenderer, SystemManagers managers)
    {
        if(SourceRectangle == null || SourceRectangle.Value.Width <= 0 || SourceRectangle.Value.Height <= 0 || Texture == null)
        {
            return;
        }

        // We're going to change the width, height, X, and Y of "this" to make rendering code work
        // by simply passing in the object. At the end of the drawing, we'll revert the values back
        // to what they were before rendering started.
        float oldWidth = this.Width;
        float oldHeight = this.Height;

        float textureWidthScale = this.Width / SourceRectangle.Value.Width;
        float textureHeightScale = this.Height / SourceRectangle.Value.Height;

        float oldX = this.X;
        float oldY = this.Y;

        var oldSource = this.SourceRectangle.Value;

        var matrix = this.GetRotationMatrix();


        int startX = oldSource.X;
        int startY = oldSource.Y;
        int endX = oldSource.Right;
        int endY = oldSource.Bottom;

        float offsetXFromTopLeft = 0;
        float offsetYFromTopLeft = 0;

        for(int y = startY; y < endY; )
        {
            int texTop = ((y % Texture.Height) + Texture.Height) % Texture.Height;
            int texHeight = System.Math.Min(Texture.Height - texTop, endY - y);

            for(int x = startX; x < endX; )
            {
                int texLeft = ((x % Texture.Width) + Texture.Width) % Texture.Width;
                int texWidth = System.Math.Min(Texture.Width - texLeft, endX - x);

                System.Numerics.Vector3 position;
                position.X = oldX;
                position.Y = oldY;
                position.Z = 0;
                position += matrix.Right() * offsetXFromTopLeft;
                position += matrix.Up() * offsetYFromTopLeft;

                this.X = position.X;
                this.Y = position.Y;

                this.SourceRectangle = new Rectangle(texLeft, texTop, texWidth, texHeight);

                this.Width = texWidth * textureWidthScale;
                this.Height = texHeight * textureHeightScale;

                Render(managers, spriteRenderer, this, Texture, Color, SourceRectangle, FlipVertical, rotationInDegrees: Rotation);

                offsetXFromTopLeft += texWidth * textureWidthScale;
                x += texWidth;
            }

            offsetYFromTopLeft += texHeight * textureHeightScale;
            y += texHeight;
            offsetXFromTopLeft = 0;
        }

        this.Width = oldWidth;
        this.Height = oldHeight;

        this.X = oldX;
        this.Y = oldY;

        this.SourceRectangle = oldSource;

        return;

        //float texelsWide = 0;
        //float texelsTall = 0;

        //int fullTexelsWide = 0;
        //int fullTexelsTall = 0;

        //fullTexelsWide = this.Texture.Width;
        //fullTexelsTall = this.Texture.Height;

        //texelsWide = fullTexelsWide;
        //if (SourceRectangle.HasValue)
        //{
        //    texelsWide = SourceRectangle.Value.Width;
        //}
        //texelsTall = fullTexelsTall;
        //if (SourceRectangle.HasValue)
        //{
        //    texelsTall = SourceRectangle.Value.Height;
        //}


        //float xRepetitions = texelsWide / (float)fullTexelsWide;
        //float yRepetitions = texelsTall / (float)fullTexelsTall;


        //if (xRepetitions > 0 && yRepetitions > 0)
        //{
        //    float eachWidth = this.Width / xRepetitions;
        //    float eachHeight = this.Height / yRepetitions;



        //    float texelsPerWorldUnitX = (float)fullTexelsWide / eachWidth;
        //    float texelsPerWorldUnitY = (float)fullTexelsTall / eachHeight;

        //    int oldSourceY = oldSource.Y;

        //    if (oldSourceY < 0)
        //    {
        //        int amountToAdd = 1 - (oldSourceY / fullTexelsTall);

        //        oldSourceY += amountToAdd * Texture.Height;
        //    }

        //    if (oldSourceY > 0)
        //    {
        //        int amountToAdd = System.Math.Abs(oldSourceY) / fullTexelsTall;
        //        oldSourceY -= amountToAdd * Texture.Height;
        //    }
        //    float currentY = -oldSourceY * (1 / texelsPerWorldUnitY);

        //    var matrix = this.GetRotationMatrix();

        //    for (int y = 0; y < yRepetitions; y++)
        //    {
        //        float worldUnitsChoppedOffTop = System.Math.Max(0, oldSourceY * (1 / texelsPerWorldUnitY));
        //        //float worldUnitsChoppedOffBottom = System.Math.Max(0, currentY + eachHeight - (int)oldEffectiveHeight);

        //        float worldUnitsChoppedOffBottom = 0;

        //        float extraY = yRepetitions - y;
        //        if (extraY < 1)
        //        {
        //            worldUnitsChoppedOffBottom = System.Math.Max(0, (1 - extraY) * eachHeight);
        //        }



        //        int texelsChoppedOffTop = 0;
        //        if (worldUnitsChoppedOffTop > 0)
        //        {
        //            texelsChoppedOffTop = oldSourceY;
        //        }

        //        int texelsChoppedOffBottom =
        //            RenderingLibrary.Math.MathFunctions.RoundToInt(worldUnitsChoppedOffBottom * texelsPerWorldUnitY);

        //        int sourceHeight = (int)(fullTexelsTall - texelsChoppedOffTop - texelsChoppedOffBottom);

        //        if (sourceHeight == 0)
        //        {
        //            break;
        //        }

        //        this.Height = sourceHeight * 1 / texelsPerWorldUnitY;

        //        int oldSourceX = oldSource.X;

        //        if (oldSourceX < 0)
        //        {
        //            int amountToAdd = 1 - (oldSourceX / Texture.Width);

        //            oldSourceX += amountToAdd * fullTexelsWide;
        //        }

        //        if (oldSourceX > 0)
        //        {
        //            int amountToAdd = System.Math.Abs(oldSourceX) / Texture.Width;

        //            oldSourceX -= amountToAdd * fullTexelsWide;
        //        }

        //        float currentX = -oldSourceX * (1 / texelsPerWorldUnitX) + y * eachHeight * matrix.Up().X;
        //        currentY = y * eachHeight * matrix.Up().Y;

        //        for (int x = 0; x < xRepetitions; x++)
        //        {
        //            float worldUnitsChoppedOffLeft = System.Math.Max(0, oldSourceX * (1 / texelsPerWorldUnitX));
        //            float worldUnitsChoppedOffRight = 0;

        //            float extra = xRepetitions - x;
        //            if (extra < 1)
        //            {
        //                worldUnitsChoppedOffRight = System.Math.Max(0, (1 - extra) * eachWidth);
        //            }

        //            int texelsChoppedOffLeft = 0;
        //            if (worldUnitsChoppedOffLeft > 0)
        //            {
        //                // Let's use the hard number to not have any floating point issues:
        //                //texelsChoppedOffLeft = worldUnitsChoppedOffLeft * texelsPerWorldUnit;
        //                texelsChoppedOffLeft = oldSourceX;
        //            }
        //            int texelsChoppedOffRight =
        //                RenderingLibrary.Math.MathFunctions.RoundToInt(worldUnitsChoppedOffRight * texelsPerWorldUnitX);

        //            this.X = oldX + currentX + worldUnitsChoppedOffLeft;
        //            this.Y = oldY + currentY + worldUnitsChoppedOffTop;

        //            int sourceWidth = (int)(fullTexelsWide - texelsChoppedOffLeft - texelsChoppedOffRight);

        //            if (sourceWidth == 0)
        //            {
        //                break;
        //            }

        //            this.Width = sourceWidth * 1 / texelsPerWorldUnitX;

        //            this.SourceRectangle = new Rectangle(
        //                texelsChoppedOffLeft,
        //                texelsChoppedOffTop,
        //                sourceWidth,
        //                sourceHeight);

        //            Render(managers, spriteRenderer, this, Texture, Color, SourceRectangle, FlipVertical, rotationInDegrees: Rotation);

        //            currentX = System.Math.Max(0, currentX);
        //            currentX += this.Width * matrix.Right().X;
        //            currentY += this.Width * matrix.Right().Y;

        //        }
        //    }

        //    this.Width = oldWidth;
        //    this.Height = oldHeight;

        //    this.X = oldX;
        //    this.Y = oldY;

        //    this.SourceRectangle = oldSource;
        //}
    }



    public static void Render(SystemManagers managers, SpriteRenderer spriteRenderer, IRenderableIpso ipso, Texture2D? texture)
    {
        Color color = Color.White;

        Render(managers, spriteRenderer, ipso, texture, color);
    }


    internal readonly struct DiagonalFlipComposite
    {
        public DiagonalFlipComposite(Vector2 positionOffset, Vector2 origin, float rotationRadians, Vector2 scale)
        {
            PositionOffset = positionOffset;
            Origin = origin;
            RotationRadians = rotationRadians;
            Scale = scale;
        }

        public Vector2 PositionOffset { get; }
        public Vector2 Origin { get; }
        public float RotationRadians { get; }
        public Vector2 Scale { get; }
    }

    /// <summary>
    /// Computes the draw-call adjustments needed to synthesize a diagonal (transpose) flip out of
    /// MonoGame's rotation + <see cref="SpriteEffects.FlipHorizontally"/> primitives, since
    /// SpriteEffects has no diagonal option. Re-pivots the draw around the sprite's own center
    /// (rather than its top-left origin), adds an extra 90 degree rotation, and swaps the scale
    /// axes so the turned source rectangle lands back on the sprite's own footprint. Together
    /// these fix the top-left/bottom-right corners and swap the top-right/bottom-left ones,
    /// matching FlatRedBall's FlipDiagonal semantics, and stretch the transposed source to the
    /// footprint the way Skia and raylib do for a source rectangle of any shape.
    /// <paramref name="scale"/> is the ordinary draw scale (footprint over source size) and
    /// <paramref name="baseRotationRadians"/> must already include the caller's own
    /// rotation-sign conventions (the same values that would otherwise be passed directly to
    /// SpriteRenderer.Draw); the result's <see cref="DiagonalFlipComposite.Scale"/> replaces
    /// <paramref name="scale"/>. Callers are still responsible for XOR-ing their own
    /// FlipHorizontal flag against this composite's implicit horizontal flip, and for passing
    /// their FlipVertical flag through unchanged (the turn leaves it flipping the source's rows
    /// before the transpose, which is the order Skia and raylib use).
    /// </summary>
    internal static DiagonalFlipComposite GetDiagonalFlipComposite(float sourceWidth, float sourceHeight, Vector2 scale, float baseRotationRadians)
    {
        var center = new Vector2(sourceWidth / 2f, sourceHeight / 2f) * scale;
        var cosBase = (float)System.Math.Cos(baseRotationRadians);
        var sinBase = (float)System.Math.Sin(baseRotationRadians);

        var positionOffset = new Vector2(
            center.X * cosBase - center.Y * sinBase,
            center.X * sinBase + center.Y * cosBase);
        var origin = new Vector2(sourceWidth / 2f, sourceHeight / 2f);
        var rotationRadians = baseRotationRadians - (float)(System.Math.PI / 2);

        // Turned a quarter, the source's width runs along the footprint's height and its height
        // along the footprint's width.
        var diagonalScale = new Vector2(
            scale.Y * sourceHeight / sourceWidth,
            scale.X * sourceWidth / sourceHeight);

        return new DiagonalFlipComposite(positionOffset, origin, rotationRadians, diagonalScale);
    }

    public static void Render(SystemManagers managers, SpriteRenderer spriteRenderer,
        IRenderableIpso ipso, Texture2D? texture, Color color,
        Rectangle? sourceRectangle = null,
        bool flipVertical = false,
        float rotationInDegrees = 0,
        bool treat0AsFullDimensions = false,
        // In the case of Text objects, we send in a line rectangle, but we want the Text object to be the owner of any resulting render states
        object? objectCausingRendering = null,
        bool flipDiagonal = false
        )
    {
        if (objectCausingRendering == null)
        {
            objectCausingRendering = ipso;
        }

        Renderer renderer = managers.Renderer ?? Renderer.Self;

        Texture2D? textureToUse = texture ?? InvalidTexture;

        if (textureToUse == null)
        {
            return;
        }

        SpriteEffects effects = SpriteEffects.None;

        var flipHorizontal = ipso.GetAbsoluteFlipHorizontal();
        var effectiveParentFlipHorizontal = ipso.Parent?.GetAbsoluteFlipHorizontal() ?? false;

        // FlipDiagonal (a reflection across the sprite's main diagonal) has no SpriteEffects
        // primitive - MonoGame only supports horizontal/vertical reflection. It's synthesized as
        // an extra 90 degree rotation about the sprite's own center combined with a horizontal
        // flip (transpose = rotate90 + flipHorizontal, the same identity used by EXIF's
        // "Transpose" orientation). Composing with the existing flipHorizontal via XOR keeps the
        // two flags independent (a diagonal flip on an already horizontally-flipped sprite should
        // cancel the horizontal component, not double it up).
        // The turn swaps the scale axes (GetDiagonalFlipComposite) so a source rectangle of any
        // shape lands back on the sprite's footprint, transposed and stretched to it. Skia and
        // raylib do the same. FlipVertical passes straight through as SpriteEffects.FlipVertically:
        // under the turn it flips the source's rows before the transpose, the order the other
        // runtimes use, and FlipHorizontal flips the columns first.
        var sourceWidth = sourceRectangle?.Width ?? textureToUse.Width;
        var sourceHeight = sourceRectangle?.Height ?? textureToUse.Height;
        var applyDiagonalComposite = flipDiagonal && sourceWidth > 0 && sourceHeight > 0;

        if (applyDiagonalComposite)
        {
            flipHorizontal = !flipHorizontal;
        }

        if (flipHorizontal)
        {
            effects |= SpriteEffects.FlipHorizontally;
        }

        var rotationInRadians = MathHelper.ToRadians(rotationInDegrees);


        float leftAbsolute = ipso.GetAbsoluteX();
        float topAbsolute = ipso.GetAbsoluteY();

        Vector2 origin = Vector2.Zero;

        //if(flipHorizontal)
        //{
        //    var offsetX = (float)System.Math.Cos(rotationInRadians);
        //    var offsetY = (float)System.Math.Sin(rotationInRadians);
        //    origin.X = 1;

            

        //}

        if (flipVertical)
        {
            effects |= SpriteEffects.FlipVertically;
        }

        // A Container ancestor's alpha fades this draw (see ContainerAlpha).
        color = ContainerAlpha.ApplyTo(color);

        var modifiedColor = color;

        // Custom effect already does premultiply alpha on the shader so we skip that in this case, and
        // so does ColorTextureAlpha's fog pass (#7837).
        if (Renderer.ShouldPremultiplyColor(objectCausingRendering) && !spriteRenderer.IsColorTextureAlphaFogActive)
        {
            // we are using premult textures, so we need to premult the color:
            var alphaRatio = color.A / 255.0f;

            modifiedColor = Color.FromArgb(modifiedColor.A,
                (byte)(color.R * alphaRatio),
                (byte)(color.G * alphaRatio),
                (byte)(color.B * alphaRatio));
        }

        if ((ipso.Width > 0 && ipso.Height > 0) || treat0AsFullDimensions == false)
        {
            Vector2 scale = Vector2.One;

            if (textureToUse == null)
            {
                scale = new Vector2(ipso.Width, ipso.Height);
            }
            else
            {
                float ratioWidth = 1;
                float ratioHeight = 1;
                if (sourceRectangle.HasValue)
                {
                    ratioWidth = sourceRectangle.Value.Width / (float)textureToUse.Width;
                    ratioHeight = sourceRectangle.Value.Height / (float)textureToUse.Height;
                }

                scale = new Vector2(ipso.Width / (ratioWidth * textureToUse.Width),
                    ipso.Height / (ratioHeight * textureToUse.Height));

                if(ratioWidth == 0)
                {
                    scale.X = 0;
                }
                if(ratioHeight == 0)
                {
                    scale.Y = 0;
                }
            }

#if FULL_DIAGNOSTICS
            if (textureToUse != null && textureToUse.IsDisposed)
            {
                throw new ObjectDisposedException($"Texture is disposed.  Texture name: {textureToUse.Name}, sprite scale: {scale}, Sprite name: {ipso.Name}");
            }
#endif

            if (textureToUse != null)
            {
                Vector2 drawPosition = new Vector2(leftAbsolute, topAbsolute);
                Vector2 drawOrigin = origin;
                Vector2 drawScale = scale;
                float drawRotation = -rotationInRadians;

                if (applyDiagonalComposite)
                {
                    var diagonal = GetDiagonalFlipComposite(sourceWidth, sourceHeight, scale, drawRotation);
                    drawPosition += diagonal.PositionOffset;
                    drawOrigin = diagonal.Origin;
                    drawRotation = diagonal.RotationRadians;
                    drawScale = diagonal.Scale;
                }

                spriteRenderer.Draw(textureToUse,
                    drawPosition,
                    sourceRectangle,
                    modifiedColor,
                    drawRotation,
                    drawOrigin,
                    drawScale,
                    effects,
                    0,
                    objectCausingRendering, renderer);
            }
        }
        else
        {
            int width = textureToUse.Width;
            int height = textureToUse.Height;

            if (sourceRectangle != null && sourceRectangle.HasValue)
            {
                width = sourceRectangle.Value.Width;
                height = sourceRectangle.Value.Height;
            }

            Rectangle destinationRectangle = new Rectangle(
                (int)(leftAbsolute),
                (int)(topAbsolute),
                width,
                height);


            spriteRenderer.Draw(textureToUse,
                destinationRectangle,
                sourceRectangle,
                modifiedColor,
                rotationInRadians,
                origin,
                effects,
                0,
                objectCausingRendering
                );
        }
    }



    public override string ToString()
    {
        return Name + " (Sprite)";
    }

    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent)
    {
        mParent = parent;
    }

    void IRenderable.PreRender() { }


    public void AnimationActivity(double currentTime)
    {
        // SpriteManager.Activity only calls this when Animation is set.
        if (Animate && Animation != null)
        {
            Animation.AnimationActivity(currentTime);

            SourceRectangle = Animation.SourceRectangle;
            Texture = Animation.CurrentTexture;
            FlipHorizontal = Animation.FlipHorizontal;
            FlipVertical = Animation.FlipVertical;

            // Right now we'll just default this to resize the Sprite, but eventually we may want more control over it
            if (SourceRectangle.HasValue)
            {
                this.Width = SourceRectangle.Value.Width;
                this.Height = SourceRectangle.Value.Height;
            }
        }
    }

    public bool AnimateSelf(double secondDifference)
    {
        if (Visible == false) return false;
        return AnimationLogic.AnimateSelf(secondDifference);
    }

    public bool UpdateToCurrentAnimationFrame() => AnimationLogic.UpdateToCurrentAnimationFrame();

    public void RefreshCurrentChainToDesiredName() => AnimationLogic.RefreshCurrentChainToDesiredName();

    #region IVisible Implementation


    /// <inheritdoc/>
    public bool Visible
    {
        get;
        set;
    }

    /// <inheritdoc/>
    public bool AbsoluteVisible => ((IVisible)this).GetAbsoluteVisible();

    /// <inheritdoc/>
    IVisible? IVisible.Parent => ((IRenderableIpso)this).Parent as IVisible;

    #endregion


    public Sprite Clone()
    {
        var newInstance = (Sprite)this.MemberwiseClone();
        newInstance.mParent = null;
        newInstance.mChildren = null;
        newInstance.LayoutInputChanged = null;
        newInstance._animationLogic = _animationLogic?.Clone(newInstance.ApplyAnimationFrame, newInstance.ApplyKeyframeColor);
        // IAnimation has no clone contract: copy an implementation that opts in through
        // ICloneable, and share any other one, since it may hold state that cannot be copied safely.
        if (Animation is ICloneable cloneableAnimation)
        {
            newInstance.Animation = (IAnimation)cloneableAnimation.Clone();
        }

        return newInstance;
    }

    object ICloneable.Clone()
    {
        return Clone();
    }
}
