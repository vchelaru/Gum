#if XNALIKE
using Gum.Converters;
using Gum.DataTypes;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;

namespace Gum.GueDeriving;

/// <summary>
/// The values behind <see cref="CoreShapeRuntime"/>'s properties. Gum.Shapes' renderables hold and draw all of
/// them; <see cref="ArcValues"/> holds them for an arc that does not.
/// </summary>
internal interface IShapeValues
{
    bool IsFilled { get; set; }
    Color Color { get; set; }
    int Alpha { get; set; }
    int Red { get; set; }
    int Green { get; set; }
    int Blue { get; set; }
    Gum.RenderingLibrary.Blend Blend { get; set; }
    bool IsAntialiased { get; set; }
    float StrokeWidth { get; set; }
    float StrokeAlphaScale { get; set; }
    float StrokeDashLength { get; set; }
    float StrokeGapLength { get; set; }
    bool UseGradient { get; set; }
    GradientType GradientType { get; set; }
    int Alpha1 { get; set; }
    int Red1 { get; set; }
    int Green1 { get; set; }
    int Blue1 { get; set; }
    int Alpha2 { get; set; }
    int Red2 { get; set; }
    int Green2 { get; set; }
    int Blue2 { get; set; }
    float GradientX1 { get; set; }
    GeneralUnitType GradientX1Units { get; set; }
    float GradientY1 { get; set; }
    GeneralUnitType GradientY1Units { get; set; }
    float GradientX2 { get; set; }
    GeneralUnitType GradientX2Units { get; set; }
    float GradientY2 { get; set; }
    GeneralUnitType GradientY2Units { get; set; }
    float GradientInnerRadius { get; set; }
    DimensionUnitType GradientInnerRadiusUnits { get; set; }
    float GradientOuterRadius { get; set; }
    DimensionUnitType GradientOuterRadiusUnits { get; set; }
    bool HasDropshadow { get; set; }
    int DropshadowAlpha { get; set; }
    int DropshadowRed { get; set; }
    int DropshadowGreen { get; set; }
    int DropshadowBlue { get; set; }
    float DropshadowOffsetX { get; set; }
    float DropshadowOffsetY { get; set; }
    float DropshadowBlurX { get; set; }
    float DropshadowBlurY { get; set; }
}

/// <summary>
/// Keeps the values an <see cref="IArcRenderable"/> cannot draw, and passes on the color and stroke width.
/// </summary>
internal sealed class ArcValues : IShapeValues
{
    private IArcRenderable _arc;

    public ArcValues(IArcRenderable arc)
    {
        _arc = arc;
    }

    /// <summary>
    /// A copy of these values for <paramref name="arc"/>, which already has the color and stroke width.
    /// </summary>
    public ArcValues CloneFor(IArcRenderable arc)
    {
        ArcValues clone = (ArcValues)MemberwiseClone();
        clone._arc = arc;
        return clone;
    }

    public Color Color
    {
        get => _arc.Color;
        set => _arc.Color = value;
    }

    public int Alpha
    {
        get => Color.A;
        set => Color = new Color(Color.R, Color.G, Color.B, (byte)value);
    }

    public int Red
    {
        get => Color.R;
        set => Color = new Color((byte)value, Color.G, Color.B, Color.A);
    }

    public int Green
    {
        get => Color.G;
        set => Color = new Color(Color.R, (byte)value, Color.B, Color.A);
    }

    public int Blue
    {
        get => Color.B;
        set => Color = new Color(Color.R, Color.G, (byte)value, Color.A);
    }

    public float StrokeWidth
    {
        get => _arc.StrokeWidth;
        set => _arc.StrokeWidth = value;
    }

    public bool IsFilled { get; set; }
    public Gum.RenderingLibrary.Blend Blend { get; set; }
    public bool IsAntialiased { get; set; } = true;
    public float StrokeAlphaScale { get; set; } = 1;
    public float StrokeDashLength { get; set; }
    public float StrokeGapLength { get; set; }
    public bool UseGradient { get; set; }
    public GradientType GradientType { get; set; }
    public int Alpha1 { get; set; } = 255;
    public int Red1 { get; set; }
    public int Green1 { get; set; }
    public int Blue1 { get; set; }
    public int Alpha2 { get; set; } = 255;
    public int Red2 { get; set; }
    public int Green2 { get; set; }
    public int Blue2 { get; set; }
    public float GradientX1 { get; set; }
    public GeneralUnitType GradientX1Units { get; set; }
    public float GradientY1 { get; set; }
    public GeneralUnitType GradientY1Units { get; set; }
    public float GradientX2 { get; set; }
    public GeneralUnitType GradientX2Units { get; set; }
    public float GradientY2 { get; set; }
    public GeneralUnitType GradientY2Units { get; set; }
    public float GradientInnerRadius { get; set; }
    public DimensionUnitType GradientInnerRadiusUnits { get; set; }
    public float GradientOuterRadius { get; set; }
    public DimensionUnitType GradientOuterRadiusUnits { get; set; }
    public bool HasDropshadow { get; set; }
    public int DropshadowAlpha { get; set; }
    public int DropshadowRed { get; set; }
    public int DropshadowGreen { get; set; }
    public int DropshadowBlue { get; set; }
    public float DropshadowOffsetX { get; set; }
    public float DropshadowOffsetY { get; set; }
    public float DropshadowBlurX { get; set; }
    public float DropshadowBlurY { get; set; }
}
#endif
