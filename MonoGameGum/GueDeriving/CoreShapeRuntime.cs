#if XNALIKE
using Gum.Converters;
using Gum.DataTypes;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using System.ComponentModel;

namespace Gum.GueDeriving;

// A game compiled when ArcRuntime derived from Gum.Shapes' AposShapeRuntime calls these members through
// AposShapeRuntime. That works because both classes inherit them from here, so don't move a member down into
// only one of them.
/// <summary>
/// The color, stroke, gradient and dropshadow properties of <see cref="ArcRuntime"/> and Gum.Shapes' shapes.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class CoreShapeRuntime : GraphicalUiElement, IShapeGradientProperties
{
    internal CoreShapeRuntime()
    {
    }

    /// <summary>
    /// Where the properties are stored: the renderable itself when it can draw all of them.
    /// </summary>
    internal abstract IShapeValues ShapeValues { get; }

    /// <summary>
    /// Whether anti-aliasing draws outside the stroke width the renderable is given, so
    /// <see cref="PreRender"/> has to take it off.
    /// </summary>
    internal virtual bool IsFringeOutsideStroke => false;

    #region Solid colors

    /// <summary>
    /// Gets or sets the alpha (opacity) value for the contained renderable object. 
    /// The value range is 0-255. This value
    /// is ignored if a gradient is being used.
    /// </summary>
    public int Alpha
    {
        get => ShapeValues.Alpha;
        set
        {
            ShapeValues.Alpha = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the blue component of the color. 
    /// The value range is 0-255. This value is ignored if a gradient is being used.
    /// </summary>
    public int Blue
    {
        get => ShapeValues.Blue;
        set
        {
            ShapeValues.Blue = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the green component value of the color.
    /// The value range is 0-255. This value is ignored if a gradient is being used.
    /// </summary>
    public int Green
    {
        get => ShapeValues.Green;
        set
        {
            ShapeValues.Green = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the red component value of the color.
    /// The value range is 0-255. This value is ignored if a gradient is being used.
    /// </summary>
    public int Red
    {
        get => ShapeValues.Red;
        set
        {
            ShapeValues.Red = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the color used to render the contained object.
    /// This value is ignored if a gradient is being used.
    /// </summary>
    public Color Color
    {
        get => ShapeValues.Color;
        set
        {
            ShapeValues.Color = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Gradient Colors

    /// <summary>
    /// Gets or sets the blue component value for the first gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Blue1
    {
        get => ShapeValues.Blue1;
        set
        {
            ShapeValues.Blue1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the green component value for the first gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Green1
    {
        get => ShapeValues.Green1;
        set
        {
            ShapeValues.Green1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the red component value for the first gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Red1
    {
        get => ShapeValues.Red1;
        set
        {
            ShapeValues.Red1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the alpha value used for rendering transparency for the first gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Alpha1
    {
        get => ShapeValues.Alpha1;
        set
        {
            ShapeValues.Alpha1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the first gradient color. This value is only used if a gradient is being used.
    /// </summary>
    public Color Color1
    {
        get => new Color(Red1, Green1, Blue1, Alpha1);
        set
        {
            Red1 = value.R;
            Green1 = value.G;
            Blue1 = value.B;
            Alpha1 = value.A;
        }
    }

    /// <summary>
    /// Gets or sets the blue color component for the second gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Blue2
    {
        get => ShapeValues.Blue2;
        set
        {
            ShapeValues.Blue2 = value;
            NotifyPropertyChanged();
        }
    }


    /// <summary>
    /// Gets or sets the green component value for the second gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Green2
    {
        get => ShapeValues.Green2;
        set
        {
            ShapeValues.Green2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the red component value for the second gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Red2
    {
        get => ShapeValues.Red2;
        set
        {
            ShapeValues.Red2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the alpha (opacity) value for the second gradient color.
    /// The value range is 0-255. This value is only used if a gradient is being used.
    /// </summary>
    public int Alpha2
    {
        get => ShapeValues.Alpha2;
        set
        {
            ShapeValues.Alpha2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the second gradient color. This value is only used if a gradient is being used.
    /// </summary>
    public Color Color2
    {
        get => new Color(Red2, Green2, Blue2, Alpha2);
        set
        {
            Red2 = value.R;
            Green2 = value.G;
            Blue2 = value.B;
            Alpha2 = value.A;
        }
    }

    /// <summary>
    /// The X coordinate of the start of the gradient. The interpretation of this value depends on the setting of GradientX1Units.
    /// </summary>
    public float GradientX1
    {
        get => ShapeValues.GradientX1;
        set
        {
            ShapeValues.GradientX1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the unit type used to interpret the X1 coordinate of the gradient.
    /// </summary>
    public GeneralUnitType GradientX1Units
    {
        get => ShapeValues.GradientX1Units;
        set
        {
            ShapeValues.GradientX1Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The Y coordinate of the start of the gradient. The interpretation of this value depends on the setting of GradientY1Units.
    /// </summary>
    public float GradientY1
    {
        get => ShapeValues.GradientY1;
        set
        {
            ShapeValues.GradientY1 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the unit type used to interpret the Y1 coordinate of the gradient.
    /// </summary>
    public GeneralUnitType GradientY1Units
    {
        get => ShapeValues.GradientY1Units;
        set
        {
            ShapeValues.GradientY1Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The X coordinate of the end of the gradient. The interpretation of this value depends on the setting of GradientX2Units. This is only used for Linear gradients.
    /// </summary>
    public float GradientX2
    {
        get => ShapeValues.GradientX2;
        set
        {
            ShapeValues.GradientX2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the coordinate system used to interpret the X2 value of the gradient vector. This is only used for Linear gradients.
    /// </summary>
    public GeneralUnitType GradientX2Units
    {
        get => ShapeValues.GradientX2Units;
        set
        {
            ShapeValues.GradientX2Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The Y coordinate of the end of the gradient. The interpretation of this value depends on the setting of GradientY2Units. This is only used for Linear gradients.
    /// </summary>
    public float GradientY2
    {
        get => ShapeValues.GradientY2;
        set
        {
            ShapeValues.GradientY2 = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the coordinate system used to interpret the Y2 value of the gradient vector. This is only used for Linear gradients.
    /// </summary>
    public GeneralUnitType GradientY2Units
    {
        get => ShapeValues.GradientY2Units;
        set
        {
            ShapeValues.GradientY2Units = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether a gradient fill is applied when rendering the contained object.
    /// If false, the solid color properties (Red, Green, Blue, Alpha) are used instead.
    /// If true, the gradient color properties (Color1, Color2, etc.) are used.
    /// </summary>
    public bool UseGradient
    {
        get => ShapeValues.UseGradient;
        set
        {
            ShapeValues.UseGradient = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the type of gradient used for rendering. Default is Linear.
    /// </summary>
    public GradientType GradientType
    {
        get => ShapeValues.GradientType;
        set
        {
            ShapeValues.GradientType = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The inner radius before the gradient starts to interpolate colors when using a Radial gradient.
    /// Inside this radius the shape is filled with Color1; the gradient interpolates from Color1 to Color2
    /// between this value and GradientOuterRadius.
    /// </summary>
    public float GradientInnerRadius
    {
        get => ShapeValues.GradientInnerRadius;
        set
        {
            ShapeValues.GradientInnerRadius = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the unit type used to interpret the inner radius when using a Radial gradient.
    /// Supported values are Absolute (pixels), PercentageOfParent (percentage of the shape's Width, so
    /// 100 = Width), and RelativeToParent (pixels offset from the shape's Width, so 0 = Width and
    /// -10 = Width - 10). Note that the shape's natural inscribed radius is Width / 2, so a value of
    /// 50 (PercentageOfParent) or -Width/2 (RelativeToParent) corresponds to that.
    /// </summary>
    public DimensionUnitType GradientInnerRadiusUnits
    {
        get => ShapeValues.GradientInnerRadiusUnits;
        set
        {
            ShapeValues.GradientInnerRadiusUnits = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the outer radius at which the gradient has fully blended to Color2. This is only applicable when using a Radial gradient.
    /// </summary>
    public float GradientOuterRadius
    {
        get => ShapeValues.GradientOuterRadius;
        set
        {
            ShapeValues.GradientOuterRadius = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the unit type used to interpret the outer radius of the gradient. This is only applicable when using a Radial gradient.
    /// Supported values are Absolute (pixels), PercentageOfParent (percentage of the shape's Width, so
    /// 100 = Width), and RelativeToParent (pixels offset from the shape's Width, so 0 = Width and
    /// -10 = Width - 10). Note that the shape's natural inscribed radius is Width / 2, so a value of
    /// 50 (PercentageOfParent) or -Width/2 (RelativeToParent) corresponds to that.
    /// </summary>
    public DimensionUnitType GradientOuterRadiusUnits
    {
        get => ShapeValues.GradientOuterRadiusUnits;
        set
        {
            ShapeValues.GradientOuterRadiusUnits = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Dropshadow

    /// <summary>
    /// Gets or sets the alpha (opacity) value of the drop shadow effect.
    /// The value range is 0-255.
    /// </summary>
    public int DropshadowAlpha
    {
        get => ShapeValues.DropshadowAlpha;
        set
        {
            ShapeValues.DropshadowAlpha = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the blue component of the drop shadow color.
    /// The value range is 0-255.
    /// </summary>
    public int DropshadowBlue
    {
        get => ShapeValues.DropshadowBlue;
        set
        {
            ShapeValues.DropshadowBlue = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the green component of the drop shadow color.
    /// The value range is 0-255.
    /// </summary>
    public int DropshadowGreen
    {
        get => ShapeValues.DropshadowGreen;
        set
        {
            ShapeValues.DropshadowGreen = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the red component of the drop shadow color.
    /// The value range is 0-255.
    /// </summary>
    public int DropshadowRed
    {
        get => ShapeValues.DropshadowRed;
        set
        {
            ShapeValues.DropshadowRed = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the color used for the drop shadow effect.
    /// </summary>
    public Color DropshadowColor
    {
        get => new Color(DropshadowRed, DropshadowGreen, DropshadowBlue, DropshadowAlpha);
        set
        {
            DropshadowRed = value.R;
            DropshadowGreen = value.G;
            DropshadowBlue = value.B;
            DropshadowAlpha = value.A;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether a drop shadow is visibile.
    /// </summary>
    public bool HasDropshadow
    {
        get => ShapeValues.HasDropshadow;
        set
        {
            ShapeValues.HasDropshadow = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the horizontal offset, in pixels, of the drop shadow.
    /// </summary>
    public float DropshadowOffsetX
    {
        get => ShapeValues.DropshadowOffsetX;
        set
        {
            ShapeValues.DropshadowOffsetX = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the vertical offset, in pixels, of the drop shadow.
    /// </summary>
    public float DropshadowOffsetY
    {
        get => ShapeValues.DropshadowOffsetY;
        set
        {
            ShapeValues.DropshadowOffsetY = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Horizontal blur radius of the dropshadow, in pixels: how far the shadow visibly extends,
    /// not the Gaussian sigma. 0 is a hard edge.
    /// </summary>
    public float DropshadowBlurX
    {
        get => ShapeValues.DropshadowBlurX;
        set
        {
            ShapeValues.DropshadowBlurX = value;
            NotifyPropertyChanged();
        }
    }

    /// <inheritdoc cref="DropshadowBlurX"/>
    public float DropshadowBlurY
    {
        get => ShapeValues.DropshadowBlurY;
        set
        {
            ShapeValues.DropshadowBlurY = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    #region Filled/Stroke

    /// <summary>
    /// Whether the shape is filled (true) or just an outline (false).
    /// </summary>
    public bool IsFilled
    {
        get => ShapeValues.IsFilled;
        set
        {
            ShapeValues.IsFilled = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the width of the stroke used to draw shapes or lines.
    /// This is only applicable when IsFilled is false.
    /// </summary>
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            _strokeWidth = value;
            PushPreRenderValues();
            NotifyPropertyChanged();
        }
    }

    float _strokeWidth;

    /// <summary>
    /// Gets or sets the unit of measurement used for the stroke width. Supported values are
    /// Absolute (StrokeWidth is interpreted as world-space pixels) and ScreenPixel (StrokeWidth
    /// is divided by the camera's zoom each frame so the stroke appears the same size on screen
    /// regardless of camera zoom). When ScreenPixel is selected the same factor is also applied
    /// to <see cref="StrokeDashLength"/> and <see cref="StrokeGapLength"/> so dash patterns scale
    /// with the stroke instead of going out of proportion at non-1.0 zoom.
    /// </summary>
    public DimensionUnitType StrokeWidthUnits
    {
        get => _strokeWidthUnits;
        set
        {
            _strokeWidthUnits = value;
            PushPreRenderValues();
            NotifyPropertyChanged();
        }
    }

    DimensionUnitType _strokeWidthUnits;

    /// <summary>
    /// Length of each dash segment in pixels when stroking a dashed outline. A value of 0 (the
    /// default) produces a solid stroke. Has no effect when <see cref="IsFilled"/> is true.
    /// Like <see cref="StrokeWidth"/> this value is held on the runtime and pushed to the
    /// renderable when set and each frame in <see cref="PreRender()"/> so ScreenPixel scaling stays in sync.
    /// </summary>
    public float StrokeDashLength
    {
        get => _strokeDashLength;
        set
        {
            _strokeDashLength = value;
            PushPreRenderValues();
            NotifyPropertyChanged();
        }
    }

    float _strokeDashLength;

    /// <summary>
    /// Length of the gap between dashes in pixels when stroking a dashed outline. Ignored when
    /// <see cref="StrokeDashLength"/> is 0 or when <see cref="IsFilled"/> is true.
    /// </summary>
    public float StrokeGapLength
    {
        get => _strokeGapLength;
        set
        {
            _strokeGapLength = value;
            PushPreRenderValues();
            NotifyPropertyChanged();
        }
    }

    float _strokeGapLength;

    /// <summary>
    /// When <c>true</c> (the default) the shape's edges are rendered with 1 px of anti-aliasing,
    /// producing the smooth-edged look Apos.Shapes is normally used for. When <c>false</c> the
    /// AA radius is dropped to 0 and edges rasterize crisply — useful for retro / pixel-art /
    /// 1 px dotted patterns (Win95 focus rectangle, marching ants, hairline borders) where the
    /// AA "bloom" makes a nominal 1 px stroke read as 2-3 px and erodes a 1 px dash/gap pattern.
    /// <para>
    /// This only affects the main shape body's edge. Drop-shadow rendering on the shape (via
    /// <see cref="HasDropshadow"/>) continues to use the larger AA radius derived from
    /// <see cref="DropshadowBlurX"/> — disabling AA on the main edge doesn't kill your shadow.
    /// </para>
    /// </summary>
    public bool IsAntialiased
    {
        get => _isAntialiased;
        set
        {
            _isAntialiased = value;
            PushPreRenderValues();
            NotifyPropertyChanged();
        }
    }

    bool _isAntialiased = true;

    /// <summary>
    /// Blend mode of the shape (#7522). Non-nullable with <see cref="Gum.RenderingLibrary.Blend.Normal"/>
    /// as the default, matching <c>CircleRuntime.Blend</c> and the Skia shape runtimes, so the
    /// alpha-mask blends (MinAlpha, ReplaceAlpha) are available from code on every Apos shape.
    /// </summary>
    public Gum.RenderingLibrary.Blend Blend
    {
        get => ShapeValues.Blend;
        set
        {
            ShapeValues.Blend = value;
            NotifyPropertyChanged();
        }
    }

    #endregion

    /// <summary>
    /// Gives the renderable its stroke width, dash and gap for the current camera zoom. The values stay on the
    /// runtime with their units because the zoom can change between frames.
    /// </summary>
    /// <remarks>
    /// The renderer visits the renderable, not this runtime, so the renderable's own PreRender calls this. Don't
    /// call base.PreRender, which calls the renderable's PreRender again and never ends.
    /// </remarks>
    public override void PreRender() => PushPreRenderValues();

    // The setters of the values read here call this too: IsRedrawNeeded compares what the renderable holds before
    // PreRender runs. Not virtual, so a PreRender override still runs once per frame.
    void PushPreRenderValues()
    {
        if (RenderableComponent == null)
        {
            // Created with fullInstantiation: false.
            return;
        }

        PushPreRenderValues(ShapeValues);
    }

    /// <summary>
    /// Gives <paramref name="values"/> what <see cref="PreRender"/> pushes. For a constructor, where a game's shape
    /// may not return its renderable yet.
    /// </summary>
    internal void PushPreRenderValues(IShapeValues values)
    {
        // With no camera (unit tests, before the runtime is added to the system) the zoom is 1.
        float cameraZoom = GetPreRenderCamera()?.Zoom ?? 1f;

        ShapeStrokePreRenderMath.Result strokeMath = ShapeStrokePreRenderMath.Compute(
            StrokeWidth, StrokeDashLength, StrokeGapLength,
            StrokeWidthUnits, IsAntialiased, IsFringeOutsideStroke,
            cameraZoom);

        values.StrokeWidth = strokeMath.StrokeWidth;
        values.StrokeDashLength = strokeMath.DashLength;
        values.StrokeGapLength = strokeMath.GapLength;
        values.IsAntialiased = IsAntialiased;
        values.StrokeAlphaScale = strokeMath.StrokeAlphaScale;
    }
}
#endif
