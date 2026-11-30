using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;

#if RAYLIB
using Gum.Renderables;
using Color = Raylib_cs.Color;
using ContainedRectangleType = Gum.Renderables.SolidRectangle;
#elif SOKOL
using Gum.Renderables;
using Color = SokolGum.Color;
using ContainedRectangleType = Gum.Renderables.SolidRectangle;
#elif SKIA
using SkiaGum.Renderables;
using Color = SkiaSharp.SKColor;
using ContainedRectangleType = SkiaGum.Renderables.RoundedRectangle;
#else
using Gum.RenderingLibrary;
using Color = Microsoft.Xna.Framework.Color;
using ContainedRectangleType = global::RenderingLibrary.Graphics.SolidRectangle;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif


[Obsolete("Use RectangleRuntime with FillColor instead. ColoredRectangleRuntime will be removed in a future release. See docs/gum-tool/upgrading/migrating-to-2026-may.md for the full migration guide.")]
public class ColoredRectangleRuntime : GraphicalUiElement
{
    public static float DefaultWidth = 50;
    public static float DefaultHeight = 50;

#if !FRB
    // #8615 stddelta spike: the constructor reads these, so a cached standard-default delta must see them change.
    static ColoredRectangleRuntime()
    {
        GumRuntime.StandardDefaultDelta.RegisterConstructorInputs(typeof(ColoredRectangleRuntime),
            () => new object?[] { DefaultWidth, DefaultHeight },
            captured => (float)captured[0]! == DefaultWidth && (float)captured[1]! == DefaultHeight);
    }
#endif

    ContainedRectangleType? _containedColoredRectangle;
    ContainedRectangleType ContainedColoredRectangle
    {
        get
        {
            if (_containedColoredRectangle == null)
            {
                _containedColoredRectangle = this.RenderableComponent as ContainedRectangleType
                    ?? throw new InvalidOperationException(
                        $"This {GetType().Name} has no {typeof(ContainedRectangleType).Name} renderable. It may have been created with fullInstantiation: false.");
            }
            return _containedColoredRectangle;
        }
    }

    public int Alpha
    {
#if RAYLIB
        get => ContainedColoredRectangle.Color.A;
        set
        {
            var color = ContainedColoredRectangle.Color;
            color.A = (byte)value;
            ContainedColoredRectangle.Color = color;
            NotifyPropertyChanged();
        }
#else
        get => ContainedColoredRectangle.Alpha;
        set
        {
            ContainedColoredRectangle.Alpha = value;
            NotifyPropertyChanged();
        }
#endif
    }

#if XNALIKE
    public Microsoft.Xna.Framework.Graphics.BlendState? BlendState
    {
        get => ContainedColoredRectangle.BlendState.ToXNA();
        set
        {
            ContainedColoredRectangle.BlendState = value.ToGum();
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(Blend));
        }
    }

    public Gum.RenderingLibrary.Blend? Blend
    {
        get
        {
            return Gum.RenderingLibrary.BlendExtensions.ToBlend(ContainedColoredRectangle.BlendState);
        }
        set
        {
            if (value.HasValue)
            {
                BlendState = value.Value.ToBlendState().ToXNA();
            }
            // NotifyPropertyChanged handled by BlendState:
        }
    }
#endif

    public int Red
    {
        get => ContainedColoredRectangle.Red;
        set
        {
            ContainedColoredRectangle.Red = value;
            NotifyPropertyChanged();
        }
    }

    public int Green
    {
        get => ContainedColoredRectangle.Green;
        set
        {
            ContainedColoredRectangle.Green = value;
            NotifyPropertyChanged();
        }
    }

    public int Blue
    {
        get => ContainedColoredRectangle.Blue;
        set
        {
            ContainedColoredRectangle.Blue = value;
            NotifyPropertyChanged();
        }
    }

    public Color Color
    {
#if XNALIKE
        get => global::RenderingLibrary.Graphics.XNAExtensions.ToXNA(ContainedColoredRectangle.Color);
        set
        {
            ContainedColoredRectangle.Color = global::RenderingLibrary.Graphics.XNAExtensions.ToSystemDrawing(value);
            NotifyPropertyChanged();
        }
#else
        get => ContainedColoredRectangle.Color;
        set
        {
            ContainedColoredRectangle.Color = value;
            NotifyPropertyChanged();
        }
#endif
    }

#if !SOKOL
    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    [Obsolete("Use the AddToRoot extension method instead (e.g. myColoredRectangle.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);
#endif

    public ColoredRectangleRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
            var rectangle = new ContainedRectangleType();
            SetContainedObject(rectangle);
            _containedColoredRectangle = rectangle;

#if SKIA
            rectangle.CornerRadius = 0;
            // MonoGame and raylib draw a ColoredRectangle with hard pixel edges. Anti-aliased, a rectangle
            // at a fractional edge leaves a partly covered row that shows as a seam against a sprite
            // ending at the same edge.
            rectangle.IsAntialiased = false;
            rectangle.Color = SkiaSharp.SKColors.White;
#elif RAYLIB
            rectangle.Color = Raylib_cs.Color.White;
#elif SOKOL
            rectangle.Color = SokolGum.Color.White;
#else
            rectangle.Color = System.Drawing.Color.White;
#endif
            Width = DefaultWidth;
            Height = DefaultHeight;
        }
    }

    public override GraphicalUiElement Clone()
    {
        var toReturn = (ColoredRectangleRuntime)base.Clone();

        toReturn._containedColoredRectangle = null;

        return toReturn;
    }
}
