using Gum.Wireframe;
using RenderingLibrary;
using System;

#if RAYLIB
using Gum.Graphics.Animation;
using Gum.Renderables;
using RaylibGum.Helpers;
using Color = Raylib_cs.Color;
using Texture2D = Raylib_cs.Texture2D;
using ContainedNineSliceType = Gum.Renderables.NineSlice;
#elif SOKOL
using Gum.Graphics.Animation;
using Gum.Renderables;
using SokolGum.Helpers;
using Color = SokolGum.Color;
using Texture2D = SokolGum.Texture2D;
using ContainedNineSliceType = Gum.Renderables.NineSlice;
#elif SKIA
using Gum.Graphics.Animation;
using SkiaGum.Renderables;
using SkiaGum.Helpers;
using Color = SkiaSharp.SKColor;
using Texture2D = SkiaSharp.SKBitmap;
using ContainedNineSliceType = SkiaGum.Renderables.NineSlice;
#else
using Gum.Graphics.Animation;
using Gum.Managers;
using Gum.RenderingLibrary;
using RenderingLibrary.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Texture2D = Microsoft.Xna.Framework.Graphics.Texture2D;
using ContainedNineSliceType = global::RenderingLibrary.Graphics.NineSlice;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

// NineSliceRuntime intentionally inherits InteractiveGue (not GraphicalUiElement),
// even though a nine-slice is conceptually decorative. In practice users commonly
// build forms by stacking controls inside a NineSliceRuntime that acts as the
// container/window chrome. We slightly discourage that pattern, but it is common
// enough that demoting the base class would break existing projects — so we will
// not demote it. Click-through is not broken in practice because HasEvents
// defaults to false; events are only absorbed when the user opts in.
public class NineSliceRuntime : InteractiveGue
{
#if XNALIKE
    // Bucket 1 (#2908) decision: these per-instance defaults are an XNA-only legacy
    // surface with no backend-neutral equivalent (texture-coordinate model). They stay
    // a permanent #if XNALIKE gate rather than being unified or dropped — dropping the
    // public statics would be an API break for existing MonoGame consumers.
    #region Static Defaults

    [Obsolete("This is not currently functional")]
    public static string? DefaultSourceFile { get; set; }
    public static int DefaultTextureLeft;
    public static int DefaultTextureTop;
    public static int DefaultTextureWidth;
    public static int DefaultTextureHeight;
    public static TextureAddress DefaultTextureAddress;

#if !FRB
    // The constructor reads these, so a cached cut of the standard default state must see them change (#8615).
    static NineSliceRuntime()
    {
        GumRuntime.StandardDefaultDelta.RegisterConstructorInputs(typeof(NineSliceRuntime),
            () => new object?[] { DefaultTextureLeft, DefaultTextureTop, DefaultTextureWidth, DefaultTextureHeight, DefaultTextureAddress },
            captured => (int)captured[0]! == DefaultTextureLeft && (int)captured[1]! == DefaultTextureTop &&
                (int)captured[2]! == DefaultTextureWidth && (int)captured[3]! == DefaultTextureHeight &&
                (TextureAddress)captured[4]! == DefaultTextureAddress);
    }
#endif

    #endregion
#endif

    #region Contained Nineslice

    ContainedNineSliceType? _containedNineSlice;

    ContainedNineSliceType ContainedNineSlice
    {
        get
        {
            if (_containedNineSlice == null)
            {
                _containedNineSlice = this.RenderableComponent as ContainedNineSliceType
                    ?? throw new InvalidOperationException(
                        $"This {GetType().Name} has no {typeof(ContainedNineSliceType).Name} renderable. It may have been created with fullInstantiation: false.");
            }
            return _containedNineSlice;
        }
    }

    #endregion

    #region Color/Blend

    public int Alpha
    {
        get => ContainedNineSlice.Alpha;
        set
        {
            ContainedNineSlice.Alpha = value;
            NotifyPropertyChanged();
        }
    }

#if XNALIKE
    // Bucket 1 (#2908) decision: the XNA-typed BlendState surface stays a permanent
    // #if XNALIKE gate. The backend-neutral Blend? property below is the unified API;
    // exposing the Microsoft.Xna.Framework BlendState type cannot be done on Raylib/Skia.
    // Mirrors SpriteRuntime, which made the same call.
    public Microsoft.Xna.Framework.Graphics.BlendState? BlendState
    {
        get => ContainedNineSlice.BlendState.ToXNA();
        set
        {
            ContainedNineSlice.BlendState = value.ToGum();
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(Blend));
        }
    }
#endif

    /// <summary>
    /// The Gum-specific Blend mode for the nine-slice. Null means "use the renderer's current
    /// blend mode" (typically alpha blending).
    /// </summary>
    public Gum.RenderingLibrary.Blend? Blend
    {
        get
        {
#if XNALIKE
            return Gum.RenderingLibrary.BlendExtensions.ToBlend(ContainedNineSlice.BlendState);
#else
            return ContainedNineSlice.Blend;
#endif
        }
        set
        {
#if XNALIKE
            if (value.HasValue)
            {
                BlendState = value.Value.ToBlendState().ToXNA();
            }
            // NotifyPropertyChanged handled by BlendState:
#else
            ContainedNineSlice.Blend = value;
            NotifyPropertyChanged();
#endif
        }
    }

    public int Blue
    {
        get => ContainedNineSlice.Blue;
        set
        {
            ContainedNineSlice.Blue = value;
            NotifyPropertyChanged();
        }
    }

    public int Green
    {
        get => ContainedNineSlice.Green;
        set
        {
            ContainedNineSlice.Green = value;
            NotifyPropertyChanged();
        }
    }

    public int Red
    {
        get => ContainedNineSlice.Red;
        set
        {
            ContainedNineSlice.Red = value;
            NotifyPropertyChanged();
        }
    }

    public Color Color
    {
        get => ContainedNineSlice.Color.ToUserColor();
        set
        {
            ContainedNineSlice.Color = value.ToContainerColor();
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// How <see cref="Color"/> combines with the texture. Modulate multiplies, Add adds it on top
    /// of an untinted draw, and ColorTextureAlpha fills with it using the texture as an alpha mask.
    /// </summary>
    public global::RenderingLibrary.Graphics.ColorOperation ColorOperation
    {
        get => ContainedNineSlice.ColorOperation;
        set
        {
            ContainedNineSlice.ColorOperation = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Animation

    /// <summary>
    /// Whether the nine-slice should actively advance its animation chain.
    /// </summary>
    public bool Animate
    {
        get => ContainedNineSlice.AnimationLogic.Animate;
        set
        {
            ContainedNineSlice.AnimationLogic.Animate = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The name of the currently active animation chain.
    /// </summary>
    public string? CurrentChainName
    {
        get => ContainedNineSlice.AnimationLogic.CurrentChainName;
        set
        {
            ChangeAnimationFrame((logic: ContainedNineSlice.AnimationLogic, value), static state =>
            {
                state.logic.CurrentChainName = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The list of animation chains available to this nine-slice.
    /// </summary>
    public AnimationChainList? AnimationChains
    {
        get => ContainedNineSlice.AnimationLogic.AnimationChains;
        set
        {
            ChangeAnimationFrame((logic: ContainedNineSlice.AnimationLogic, value), static state =>
            {
                state.logic.AnimationChains = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The index of the current frame in the active animation chain. Clamped to the chain's
    /// frames when a chain is set: past the end selects the last frame, negative the first.
    /// </summary>
    public int AnimationChainFrameIndex
    {
        get => ContainedNineSlice.AnimationLogic.CurrentFrameIndex;
        set
        {
            ChangeAnimationFrame((logic: ContainedNineSlice.AnimationLogic, value), static state =>
            {
                state.logic.CurrentFrameIndex = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The current playback time (in seconds) within the active animation chain. A negative
    /// value is clamped to 0 when a chain is set.
    /// </summary>
    public double AnimationChainTime
    {
        get => ContainedNineSlice.AnimationLogic.TimeIntoAnimation;
        set
        {
            ChangeAnimationFrame((logic: ContainedNineSlice.AnimationLogic, value), static state =>
            {
                state.logic.TimeIntoAnimation = state.value;
                return state.logic.UpdateToCurrentAnimationFrame();
            });
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The speed multiplier for animation playback (1.0 is normal speed).
    /// </summary>
    public float AnimationSpeed
    {
        get => ContainedNineSlice.AnimationLogic.AnimationSpeed;
        set
        {
            ContainedNineSlice.AnimationLogic.AnimationSpeed = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Source File / Texture

    // Bucket 1 (#2908) decision: this obsolete shim stays XNALIKE-only and is intentionally
    // NOT widened to Raylib/Skia. Obsolete APIs are deprecated paths we want consumers off of;
    // adding them to backends that never had them spreads a dead surface to new code. Replace
    // usage with Texture / SourceFileName instead.
#if XNALIKE
    [Obsolete("Use Texture to set Texture2D, or use SourceFileName to set the file")]
    public Texture2D? SourceFile
    {
        get => Texture;
        set => Texture = value;
    }
#endif

    // Bucket 4 (#2908) decision: the XNA NineSlice renderable keeps nine separate Sprites,
    // each able to hold its OWN texture (the old "nine separate image files" model — the
    // _tl/_t/_tr/... suffixed files loaded via SetTexturesUsingPattern). That per-slice
    // texture model is a legacy approach we no longer support and was never carried to the
    // single-texture Raylib/Skia/Sokol renderables. We are NOT teaching those backends about
    // per-slice textures, nor adding a single-texture facade to the XNA renderable, so this
    // stays a permanent #if XNALIKE gate: on XNA we read the shared texture back through
    // TopLeftTexture and broadcast writes to all nine slices via SetSingleTexture, while every
    // other backend has a single Texture property. The branch is the model mismatch, not drift.
    public Texture2D? Texture
    {
        get
        {
#if XNALIKE
            return ContainedNineSlice.TopLeftTexture;
#else
            return ContainedNineSlice.Texture;
#endif
        }
        set
        {
#if XNALIKE
            ChangeRenderableAndUpdateLayout((nineSlice: ContainedNineSlice, value), static state => state.nineSlice.SetSingleTexture(state.value));
#else
            ChangeRenderableAndUpdateLayout((nineSlice: ContainedNineSlice, value), static state => state.nineSlice.Texture = state.value);
#endif
        }
    }

    public string SourceFileName
    {
        set
        {
            base.SetProperty("SourceFile", value);
            if (ContainedNineSlice.AnimationLogic.UpdateToCurrentAnimationFrame())
            {
                UpdateTextureValuesFrom(ContainedNineSlice);
            }
        }
    }

    #endregion

    /// <summary>
    /// Sets the width or height of the nine slice edges in pixels. If null,
    /// the NineSlice uses 1/3 of the texture size. If set, this overrides the
    /// 1/3 width and uses the specified value.
    /// </summary>
    public float? CustomFrameTextureCoordinateWidth
    {
        get => ContainedNineSlice.CustomFrameTextureCoordinateWidth;
        set
        {
            ContainedNineSlice.CustomFrameTextureCoordinateWidth = value;
            NotifyPropertyChanged();
        }
    }

#if XNALIKE || SKIA || RAYLIB
    /// <summary>
    /// Texels the left border takes from the texture. When <c>null</c> the left border uses
    /// <see cref="CustomFrameTextureCoordinateWidth"/> (or 1/3 of the texture width if that is null too).
    /// Only the cut changes; <see cref="CustomBorderScaleLeft"/> still sets how thick it draws.
    /// </summary>
    public float? CustomFrameTextureCoordinateLeft
    {
        get => ContainedNineSlice.CustomFrameTextureCoordinateLeft;
        set
        {
            ContainedNineSlice.CustomFrameTextureCoordinateLeft = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Texels the top border takes from the texture. When <c>null</c> the top border uses
    /// <see cref="CustomFrameTextureCoordinateWidth"/> (or 1/3 of the texture height if that is null too).
    /// </summary>
    public float? CustomFrameTextureCoordinateTop
    {
        get => ContainedNineSlice.CustomFrameTextureCoordinateTop;
        set
        {
            ContainedNineSlice.CustomFrameTextureCoordinateTop = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Texels the right border takes from the texture. When <c>null</c> the right border uses
    /// <see cref="CustomFrameTextureCoordinateWidth"/> (or 1/3 of the texture width if that is null too).
    /// </summary>
    public float? CustomFrameTextureCoordinateRight
    {
        get => ContainedNineSlice.CustomFrameTextureCoordinateRight;
        set
        {
            ContainedNineSlice.CustomFrameTextureCoordinateRight = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Texels the bottom border takes from the texture. When <c>null</c> the bottom border uses
    /// <see cref="CustomFrameTextureCoordinateWidth"/> (or 1/3 of the texture height if that is null too).
    /// </summary>
    public float? CustomFrameTextureCoordinateBottom
    {
        get => ContainedNineSlice.CustomFrameTextureCoordinateBottom;
        set
        {
            ContainedNineSlice.CustomFrameTextureCoordinateBottom = value;
            NotifyPropertyChanged();
        }
    }
#endif

#if XNALIKE || SKIA || RAYLIB
    /// <summary>
    /// Whether to tile (repeat) the middle sections instead of stretching them.
    /// When true, the Top, Bottom, Left, Right, and Center sections are rendered
    /// as repeating tiles at their natural texture size scaled by BorderScale.
    /// </summary>
    public bool IsTilingMiddleSections
    {
        get => ContainedNineSlice.IsTilingMiddleSections;
        set
        {
            ContainedNineSlice.IsTilingMiddleSections = value;
            NotifyPropertyChanged();
        }
    }

    public float BorderScale
    {
        get => ContainedNineSlice.BorderScale;
        set
        {
            ContainedNineSlice.BorderScale = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Left border scale override. When <c>null</c> the left border uses <see cref="BorderScale"/>;
    /// 0 draws no left border.
    /// </summary>
    public float? CustomBorderScaleLeft
    {
        get => ContainedNineSlice.CustomBorderScaleLeft;
        set
        {
            ContainedNineSlice.CustomBorderScaleLeft = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Top border scale override. When <c>null</c> the top border uses <see cref="BorderScale"/>;
    /// 0 draws no top border.
    /// </summary>
    public float? CustomBorderScaleTop
    {
        get => ContainedNineSlice.CustomBorderScaleTop;
        set
        {
            ContainedNineSlice.CustomBorderScaleTop = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Right border scale override. When <c>null</c> the right border uses <see cref="BorderScale"/>;
    /// 0 draws no right border.
    /// </summary>
    public float? CustomBorderScaleRight
    {
        get => ContainedNineSlice.CustomBorderScaleRight;
        set
        {
            ContainedNineSlice.CustomBorderScaleRight = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Bottom border scale override. When <c>null</c> the bottom border uses <see cref="BorderScale"/>;
    /// 0 draws no bottom border.
    /// </summary>
    public float? CustomBorderScaleBottom
    {
        get => ContainedNineSlice.CustomBorderScaleBottom;
        set
        {
            ContainedNineSlice.CustomBorderScaleBottom = value;
            NotifyPropertyChanged();
        }
    }
#endif

    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    [Obsolete("Use the AddToRoot extension method instead (e.g. myNineSlice.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);

    public override GraphicalUiElement Clone()
    {
        NineSliceRuntime toReturn = (NineSliceRuntime)base.Clone();
        toReturn._containedNineSlice = null;
        return toReturn;
    }

    public NineSliceRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
            _containedNineSlice = new ContainedNineSliceType();
            SetContainedObject(_containedNineSlice);

            // All backends default to 100x100 (#2908). Previously only the non-XNALIKE
            // branch set this, leaving XNALIKE NineSlices at the GraphicalUiElement
            // base default (32x32) and diverging from Raylib/Skia.
            Width = 100;
            Height = 100;

#if XNALIKE
            // Per-instance texture-coordinate defaults are an XNA-only legacy feature
            // (see the Static Defaults region) with no backend-neutral equivalent.
            this.TextureLeft = DefaultTextureLeft;
            this.TextureTop = DefaultTextureTop;
            this.TextureWidth = DefaultTextureWidth;
            this.TextureHeight = DefaultTextureHeight;

            this.TextureAddress = DefaultTextureAddress;
#endif
        }
    }
}
