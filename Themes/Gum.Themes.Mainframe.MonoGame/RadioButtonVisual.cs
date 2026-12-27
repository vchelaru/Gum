using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseRadioButtonVisual = Gum.Forms.DefaultVisuals.V3.RadioButtonVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled RadioButton visual: an outlined circle with a solid dot when selected. Round so it can be told
/// apart from a CheckBox.
/// </summary>
public class RadioButtonVisual : BaseRadioButtonVisual
{
    private const float OuterSize = 16f;
    private const float InnerSize = 8f;
    private const float CircleToLabelGap = 8f;
    private const float FocusRingInset = 3f;

    private readonly CircleRuntime _focusRing;
    private readonly CircleRuntime _outer;
    private readonly CircleRuntime _dot;

    public RadioButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        RadioBackground.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.X = OuterSize + CircleToLabelGap;
        TextInstance.Width = -(OuterSize + CircleToLabelGap);

        _focusRing = CreateCircle("RadioFocusRing", -FocusRingInset, OuterSize + FocusRingInset * 2f);
        _focusRing.IsFilled = false;
        _focusRing.StrokeColor = colors.Accent;
        AddChild(_focusRing);

        // One circle draws both the fill and the outline. Two circles on top of each other leave a seam.
        _outer = CreateCircle("RadioOuter", 0, OuterSize);
        _outer.IsFilled = true;
        AddChild(_outer);

        _dot = CreateCircle("RadioDot", (OuterSize - InnerSize) / 2f, InnerSize);
        _dot.IsFilled = true;
        _dot.StrokeWidth = 0;
        AddChild(_dot);

        WireStates();
    }

    private static CircleRuntime CreateCircle(string name, float x, float size)
    {
        CircleRuntime circle = new CircleRuntime { Name = name };
        MainframeShapes.PlaceAtLeft(circle, x, size);
        circle.StrokeWidth = 1f;
        circle.StrokeWidthUnits = DimensionUnitType.Absolute;
        return circle;
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.EnabledOff.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, isSelected: false, ring: false);
        States.HighlightedOff.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, isSelected: false, ring: false);
        States.FocusedOff.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, isSelected: false, ring: true);
        States.HighlightedFocusedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, isSelected: false, ring: true);
        States.PushedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, isSelected: false, ring: false);
        States.DisabledOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, isSelected: false, ring: false);
        States.DisabledFocusedOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, isSelected: false, ring: true);

        States.EnabledOn.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, isSelected: true, ring: false);
        States.HighlightedOn.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, isSelected: true, ring: false);
        States.FocusedOn.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, isSelected: true, ring: true);
        States.HighlightedFocusedOn.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, isSelected: true, ring: true);
        States.PushedOn.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, isSelected: true, ring: false);
        States.DisabledOn.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, isSelected: true, ring: false);
        States.DisabledFocusedOn.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, isSelected: true, ring: true);
    }

    private void Apply(Color fill, Color border, Color text, bool isSelected, bool ring)
    {
        _outer.FillColor = fill;
        _outer.StrokeColor = border;
        TextInstance.Color = text;
        _dot.FillColor = text;
        _dot.Visible = isSelected;
        _focusRing.Visible = ring;
    }
}
