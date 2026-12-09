using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;
using BaseRadioButtonVisual = Gum.Forms.DefaultVisuals.V3.RadioButtonVisual;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard-styled RadioButton visual. Replaces the V3 RadioButtonVisual's
/// NineSlice circular background, sprite-based inner dot, and underline focus
/// indicator with an Apos.Shapes CircleRuntime stack: filled outer
/// circle, 2px stroked outer ring, filled inner dot (visible when selected),
/// and a translucent focus ring just outside the outer ring.
/// <para>
/// The circles are fixed-size sub-boxes anchored to the left of a full-width
/// control, so they're built inline rather than via <see cref="HazardShapes"/>
/// (which centers and sizes shapes to the parent).
/// </para>
/// </summary>
public class RadioButtonVisual : BaseRadioButtonVisual
{
    private const float OuterSize = 20f;
    private const float InnerSize = 8f;
    private const float BorderThickness = HazardShapes.BorderThickness;
    private const float FocusRingInset = HazardShapes.FocusRingInset;
    private const float BoxToLabelGap = 8f;

    private readonly CircleRuntime _focusRing;
    private readonly CircleRuntime _outerFill;
    private readonly CircleRuntime _innerDot;

    public RadioButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Drop the base NineSlice ring (its inner sprite dot is parented to it
        // and goes with it) and the underline focus indicator.
        RadioBackground.Parent = null;
        FocusedIndicator.Parent = null;

        // 20-px circle + 8-px gap before the label, as in the tool content.
        TextInstance.X = OuterSize + BoxToLabelGap;
        TextInstance.Width = -(OuterSize + BoxToLabelGap);

        _focusRing = CreateFocusRing();
        AddChild(_focusRing);

        _outerFill = CreateOuterFill();
        AddChild(_outerFill);

        _innerDot = CreateInnerDot();
        AddChild(_innerDot);

        WireStates();
    }

    private static CircleRuntime CreateOuterFill()
    {
        // Fill + border merged onto one CircleRuntime (not two stacked circles): the
        // runtime insets the fill's AA halo under the stroke's opaque band when both are
        // set on the same instance, avoiding the seam two independently-antialiased
        // circles at identical bounds would produce.
        CircleRuntime circle = new CircleRuntime();
        circle.Name = "HazardRadioOuterFill";
        circle.X = 0;
        circle.Y = 0;
        circle.XUnits = GeneralUnitType.PixelsFromSmall;
        circle.YUnits = GeneralUnitType.PixelsFromMiddle;
        circle.XOrigin = HorizontalAlignment.Left;
        circle.YOrigin = VerticalAlignment.Center;
        circle.Width = OuterSize;
        circle.Height = OuterSize;
        circle.WidthUnits = DimensionUnitType.Absolute;
        circle.HeightUnits = DimensionUnitType.Absolute;
        circle.IsFilled = true;
        circle.FillColor = HazardStyling.ActiveStyle.Colors.Raised;
        circle.StrokeWidth = BorderThickness;
        circle.StrokeWidthUnits = DimensionUnitType.Absolute;
        circle.StrokeColor = HazardStyling.ActiveStyle.Colors.Border;
        return circle;
    }

    private static CircleRuntime CreateFocusRing()
    {
        // FocusRingInset px outside the outer circle on every side.
        // The outer rings sit on parent.Left; offset the focus ring by the inset so
        // it's centered horizontally on the outer ring.
        CircleRuntime ring = new CircleRuntime();
        ring.Name = "HazardRadioFocusRing";
        ring.X = -FocusRingInset;
        ring.Y = 0;
        ring.XUnits = GeneralUnitType.PixelsFromSmall;
        ring.YUnits = GeneralUnitType.PixelsFromMiddle;
        ring.XOrigin = HorizontalAlignment.Left;
        ring.YOrigin = VerticalAlignment.Center;
        ring.Width = OuterSize + (FocusRingInset * 2f);
        ring.Height = OuterSize + (FocusRingInset * 2f);
        ring.WidthUnits = DimensionUnitType.Absolute;
        ring.HeightUnits = DimensionUnitType.Absolute;
        ring.IsFilled = false;
        ring.StrokeWidth = HazardShapes.FocusRingThickness;
        ring.StrokeWidthUnits = DimensionUnitType.Absolute;
        ring.StrokeColor = HazardShapes.WithAlpha(HazardStyling.ActiveStyle.Colors.Accent, HazardShapes.FocusRingAlpha);
        ring.Visible = false;
        return ring;
    }

    private static CircleRuntime CreateInnerDot()
    {
        // 8-px filled circle centered on the outer circle. Outer is at
        // parent.Left (Left origin), so the inner is offset by (Outer-Inner)/2
        // from the left.
        const float inset = (OuterSize - InnerSize) / 2f;
        CircleRuntime dot = new CircleRuntime();
        dot.Name = "HazardRadioInnerDot";
        dot.X = inset;
        dot.Y = 0;
        dot.XUnits = GeneralUnitType.PixelsFromSmall;
        dot.YUnits = GeneralUnitType.PixelsFromMiddle;
        dot.XOrigin = HorizontalAlignment.Left;
        dot.YOrigin = VerticalAlignment.Center;
        dot.Width = InnerSize;
        dot.Height = InnerSize;
        dot.WidthUnits = DimensionUnitType.Absolute;
        dot.HeightUnits = DimensionUnitType.Absolute;
        dot.IsFilled = true;
        dot.FillColor = HazardStyling.ActiveStyle.Colors.Accent;
        dot.StrokeWidth = 0;
        dot.Visible = false;
        return dot;
    }

    private void WireStates()
    {
        HazardColors c = HazardStyling.ActiveStyle.Colors;

        // Matches the tool content's Hazard/RadioButton. The circle stays Raised; hover and
        // focus turn its ring Accent and pressing deepens it to AccentDark. The selected dot is
        // Accent (AccentDark while pressed) and stays Accent when disabled. Disabled circles
        // drop to Background with a Raised ring and Muted label text.

        // -------- Unselected (Off) --------
        States.EnabledOff.Apply = () => Apply(c.Raised, c.Border, c.Text, innerVisible: false, ring: false);
        States.HighlightedOff.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: false, ring: false);
        States.FocusedOff.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: false, ring: true);
        States.HighlightedFocusedOff.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: false, ring: true);
        States.PushedOff.Apply = () => Apply(c.Raised, c.AccentDark, c.Text, innerVisible: false, ring: false);
        States.DisabledOff.Apply = () => Apply(c.Background, c.Raised, c.Muted, innerVisible: false, ring: false);
        States.DisabledFocusedOff.Apply = () => Apply(c.Background, c.Raised, c.Muted, innerVisible: false, ring: true);

        // -------- Selected (On) --------
        States.EnabledOn.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: true, ring: false);
        States.HighlightedOn.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: true, ring: false);
        States.FocusedOn.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: true, ring: true);
        States.HighlightedFocusedOn.Apply = () => Apply(c.Raised, c.Accent, c.Text, innerVisible: true, ring: true);
        States.PushedOn.Apply = () => Apply(c.Raised, c.AccentDark, c.Text, innerVisible: true, ring: false, innerColor: c.AccentDark);
        States.DisabledOn.Apply = () => Apply(c.Background, c.Raised, c.Muted, innerVisible: true, ring: false);
        States.DisabledFocusedOn.Apply = () => Apply(c.Background, c.Raised, c.Muted, innerVisible: true, ring: true);
    }

    private void Apply(Color fill, Color border, Color text, bool innerVisible, bool ring,
        Color? innerColor = null)
    {
        _outerFill.FillColor = fill;
        _outerFill.StrokeColor = border;
        TextInstance.Color = text;
        _innerDot.Visible = innerVisible;
        _innerDot.FillColor = innerColor ?? HazardStyling.ActiveStyle.Colors.Accent;
        _focusRing.Visible = ring;
    }
}
