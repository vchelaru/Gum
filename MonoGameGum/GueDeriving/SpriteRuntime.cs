using Gum.Graphics.Animation;
using Gum.RenderingLibrary;
using Gum.Wireframe;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if RAYLIB
using Gum.Renderables;
using RenderingLibrary.Graphics;
using RaylibGum.Helpers;
using Color = Raylib_cs.Color;
using Rectangle = Raylib_cs.Rectangle;
using Texture2D = Raylib_cs.Texture2D;
using ContainedSpriteType = Gum.Renderables.Sprite;
#elif SKIA
using SkiaGum.Renderables;
using SkiaGum.Helpers;
using RenderingLibrary.Graphics;
using Color = SkiaSharp.SKColor;
using Rectangle = SkiaSharp.SKRectI;
using Texture2D = SkiaSharp.SKBitmap;
using ContainedSpriteType = SkiaGum.Renderables.Sprite;
#else
using RenderingLibrary.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Texture2D = Microsoft.Xna.Framework.Graphics.Texture2D;
using ContainedSpriteType = global::RenderingLibrary.Graphics.Sprite;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// A GraphicalUiElement that specifically wraps a Sprite renderable.
/// Provides a unified API for common Sprite properties across different rendering platforms.
/// </summary>
public class SpriteRuntime : GraphicalUiElement
#if XNALIKE || RAYLIB || SKIA
    , IRenderTargetTextureReferencer
#endif
{
    #region Contained Sprite
    ContainedSpriteType? _containedSprite;
    ContainedSpriteType ContainedSprite
    {
        get
        {
            if (_containedSprite == null)
            {
                _containedSprite = this.RenderableComponent as ContainedSpriteType
                    ?? throw new InvalidOperationException(
                        $"This {GetType().Name} has no {typeof(ContainedSpriteType).Name} renderable. It may have been created with fullInstantiation: false.");
            }
            return _containedSprite;
        }
    }

    #endregion

    #region Color/Blend

    /// <summary>
    /// The alpha (transparency) of the sprite, from 0 (invisible) to 255 (opaque).
    /// </summary>
    public int Alpha
    {
        get => ContainedSprite.Alpha;
        set
        {
            ContainedSprite.Alpha = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The red component of the sprite's color, from 0 to 255.
    /// </summary>
    public int Red
    {
        get => ContainedSprite.Red;
        set
        {
            ContainedSprite.Red = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The green component of the sprite's color, from 0 to 255.
    /// </summary>
    public int Green
    {
        get => ContainedSprite.Green;
        set
        {
            ContainedSprite.Green = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The blue component of the sprite's color, from 0 to 255.
    /// </summary>
    public int Blue
    {
        get => ContainedSprite.Blue;
        set
        {
            ContainedSprite.Blue = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The color of the sprite, mapping to the platform-specific color type.
    /// </summary>
    public Color Color
    {
        get => ContainedSprite.Color.ToUserColor();
        set
        {
            ContainedSprite.Color = value.ToContainerColor();
            NotifyPropertyChanged();
        }
    }

#if XNALIKE
    /// <summary>
    /// The XNA/MonoGame BlendState used for rendering the sprite.
    /// </summary>
    public Microsoft.Xna.Framework.Graphics.BlendState? BlendState
    {
        get => ContainedSprite.BlendState.ToXNA();
        set
        {
            ContainedSprite.BlendState = value.ToGum();
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(Blend));
        }
    }
#endif

    /// <summary>
    /// The Gum-specific Blend mode for the sprite. Null means "use the renderer's current
    /// blend mode" (typically alpha blending).
    /// </summary>
    public Gum.RenderingLibrary.Blend? Blend
    {
        get
        {
#if XNALIKE
            return Gum.RenderingLibrary.BlendExtensions.ToBlend(ContainedSprite.BlendState);
#else
            return ContainedSprite.Blend;
#endif
        }
        set
        {
#if XNALIKE
            if (value.HasValue)
            {
                BlendState = value.Value.ToBlendState().ToXNA();
            }
#else
            ContainedSprite.Blend = value;
            NotifyPropertyChanged();
#endif
        }
    }

    /// <summary>
    /// The color operation (e.g. Modulate) used when rendering the sprite. Available on every
    /// backend (#4821) - was previously gated to MonoGame only (#4792 Gap 1).
    /// </summary>
    public global::RenderingLibrary.Graphics.ColorOperation ColorOperation
    {
        get => ContainedSprite.ColorOperation;
        set
        {
            ContainedSprite.ColorOperation = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    /// <summary>
    /// Whether the sprite should be flipped vertically during rendering.
    /// </summary>
    public bool FlipVertical
    {
        get => ContainedSprite.FlipVertical;
        set
        {
            ContainedSprite.FlipVertical = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The source rectangle in the texture to render, using the platform's rectangle type (SKRectI on Skia).
    /// Setting this also updates TextureLeft, TextureTop, TextureWidth, and TextureHeight.
    /// TextureAddress must be set to Custom for these values to affect rendering.
    /// </summary>
    public Rectangle SourceRectangle
    {
#if SKIA
        get => Rectangle.Create(TextureLeft, TextureTop, TextureWidth, TextureHeight);
#else
        get => new Rectangle(TextureLeft, TextureTop, TextureWidth, TextureHeight);
#endif
        set
        {
#if SKIA
            TextureLeft = value.Left;
            TextureTop = value.Top;
#else
            TextureLeft = (int)value.X;
            TextureTop = (int)value.Y;
#endif
            TextureWidth = (int)value.Width;
            TextureHeight = (int)value.Height;
        }
    }

    #region AnimationChain

    /// <summary>
    /// Whether the sprite should actively advance its animation chain.
    /// </summary>
    public bool Animate
    {
        get => ContainedSprite.AnimationLogic.Animate;
        set
        {
            ContainedSprite.AnimationLogic.Animate = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The name of the currently active animation chain.
    /// </summary>
    public string? CurrentChainName
    {
        get => ContainedSprite.AnimationLogic.CurrentChainName;
        set
        {
            ChangeAnimationFrame((logic: ContainedSprite.AnimationLogic, value), static state =>
            {
                state.logic.CurrentChainName = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The list of animation chains available to this sprite.
    /// </summary>
    public AnimationChainList? AnimationChains
    {
        get => ContainedSprite.AnimationLogic.AnimationChains;
        set
        {
            ChangeAnimationFrame((logic: ContainedSprite.AnimationLogic, value), static state =>
            {
                state.logic.AnimationChains = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
        }
    }

    /// <summary>
    /// The index of the current frame in the active animation chain. Clamped to the chain's
    /// frames when a chain is set: past the end selects the last frame, negative the first.
    /// </summary>
    public int AnimationChainFrameIndex
    {
        get => ContainedSprite.AnimationLogic.CurrentFrameIndex;
        set
        {
            ChangeAnimationFrame((logic: ContainedSprite.AnimationLogic, value), static state =>
            {
                state.logic.CurrentFrameIndex = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
        }
    }

    /// <summary>
    /// The current playback time (in seconds) within the active animation chain. A negative
    /// value is clamped to 0 when a chain is set.
    /// </summary>
    public double AnimationChainTime
    {
        get => ContainedSprite.AnimationLogic.TimeIntoAnimation;
        set
        {
            ChangeAnimationFrame((logic: ContainedSprite.AnimationLogic, value), static state =>
            {
                state.logic.TimeIntoAnimation = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
        }
    }

    /// <summary>
    /// The speed multiplier for animation playback (1.0 is normal speed).
    /// </summary>
    public float AnimationChainSpeed
    {
        get => ContainedSprite.AnimationLogic.AnimationSpeed;
        set => ContainedSprite.AnimationLogic.AnimationSpeed = value;
    }

    /// <summary>
    /// Whether the current animation chain should restart after finishing.
    /// </summary>
    public bool IsAnimationChainLooping
    {
        get => ContainedSprite.AnimationLogic.IsAnimationChainLooping;
        set => ContainedSprite.AnimationLogic.IsAnimationChainLooping = value;
    }

    /// <summary>
    /// Raised when a looping animation chain wraps around. A non-looping chain raises
    /// <see cref="AnimationChainFinished"/> instead.
    /// </summary>
    public event Action AnimationChainCycled
    {
        add => ContainedSprite.AnimationLogic.AnimationChainCycled += value;
        remove => ContainedSprite.AnimationLogic.AnimationChainCycled -= value;
    }

    /// <summary>
    /// Raised once when a non-looping animation chain reaches its end and Animate becomes false.
    /// </summary>
    public event Action AnimationChainFinished
    {
        add => ContainedSprite.AnimationLogic.AnimationChainFinished += value;
        remove => ContainedSprite.AnimationLogic.AnimationChainFinished -= value;
    }

    #endregion

    #region Source File/Texture

    // The #if gate on this obsolete Texture2D shim reflects its historical footprint and is
    // intentionally not widened. Obsolete APIs are deprecated paths; spreading them to backends
    // that never had them just plants a dead surface in new code. (Skia keeps a separate string
    // SourceFile below, obsolete in favor of SourceFileName like MonoGame's.) See NineSliceRuntime.
#if !SKIA
    /// <summary>
    /// Obsolete. Use Texture instead.
    /// </summary>
    [Obsolete("Use Texture")]
    public Texture2D? SourceFile
    {
        get => this.Texture;
        set => this.Texture = value;
    }
#else
    /// <summary>
    /// Obsolete. Use <see cref="SourceFileName"/> instead. Returns the path last assigned through
    /// this property or <see cref="SourceFileName"/>.
    /// </summary>
    // Obsoleted 2026-10-22. Warning now; error:true no earlier than May 2027; remove no earlier than November 2027.
    [Obsolete("Use SourceFileName. SourceFile becomes an error no earlier than May 2027 and is removed no earlier than November 2027.")]
    public string? SourceFile
    {
        get => _sourceFileName;
        // The Skia dispatcher owns the texture-vs-animation-chain branch.
        set => SourceFileName = value!;
    }

    // The path last assigned through SourceFileName, read back by the obsolete SourceFile getter.
    string? _sourceFileName;
#endif

    /// <summary>
    /// The underlying texture used by the sprite.
    /// </summary>
    public Texture2D? Texture
    {
        get => ContainedSprite.Texture;
        set
        {
            ChangeRenderableAndUpdateLayout((sprite: ContainedSprite, value), static state => state.sprite.Texture = state.value);

#if RAYLIB || SKIA
            NotifyPropertyChanged();
#endif
        }
    }

#if SKIA
    /// <summary>
    /// The underlying SKImage used by the sprite.
    /// </summary>
    public SkiaSharp.SKImage? Image
    {
        get => ContainedSprite.Image;
        set => ChangeRenderableAndUpdateLayout((sprite: ContainedSprite, value), static state => state.sprite.Image = state.value);
    }
#endif

    /// <summary>
    /// Sets the texture via file name and updates animation frames if necessary.
    /// </summary>
    public string SourceFileName
    {
        set
        {
#if SKIA
            _sourceFileName = value;
#endif
            base.SetProperty("SourceFile", value);
            if (ContainedSprite.AnimationLogic.UpdateToCurrentAnimationFrame())
            {
                UpdateTextureValuesFrom(ContainedSprite);
            }
        }
    }

#if XNALIKE || RAYLIB || SKIA
    /// <summary>
    /// The source render-target container whose baked texture this sprite displays, in place of
    /// a directly-assigned <see cref="Texture"/>.
    /// </summary>
    public IRenderableIpso? RenderTargetTextureSource
    {
        get => ContainedSprite.RenderTargetTextureSource;
        set
        {
            if (ContainedSprite.RenderTargetTextureSource != value)
            {
                ContainedSprite.RenderTargetTextureSource = value;
                UpdateLayout();
            }
        }
    }
#endif


    #endregion

    /// <summary>
    /// Creates a new SpriteRuntime instance.
    /// </summary>
    /// <param name="fullInstantiation">Whether to create the underlying renderable.</param>
    /// <param name="tryCreateFormsObject">Whether to attempt creating a corresponding Forms object.</param>
    public SpriteRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if (fullInstantiation)
        {
#if RAYLIB || SKIA
            _containedSprite = new ContainedSpriteType();
#else
            _containedSprite = new global::RenderingLibrary.Graphics.Sprite(null);
#endif
            SetContainedObject(_containedSprite);
            Width = 100;
            Height = 100;
            WidthUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
            HeightUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        }
    }

    /// <inheritdoc/>
    public override GraphicalUiElement Clone()
    {
        var toReturn = (SpriteRuntime)base.Clone();
        toReturn._containedSprite = null;
        return toReturn;
    }

    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    [Obsolete("Use the AddToRoot extension method instead (e.g. mySprite.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);

}
