using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseButtonVisual = Gum.Forms.DefaultVisuals.V3.ButtonVisual;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard-styled Button visual: a borderless hazard-yellow slab with bold dark ink, matching the
/// tool content's Hazard/Button. Replaces the V3 ButtonVisual's NineSlice background and underline
/// focus indicator with a filled body and a translucent focus ring that sits just outside the
/// control, built by <see cref="HazardShapes"/>. The text label is re-parented last so it renders
/// on top.
/// </summary>
public class ButtonVisual : BaseButtonVisual
{
    private const float CornerRadius = 0f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;

    public ButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Detach the base visuals we're replacing. The text label stays but is
        // re-parented last so the new shape layers render behind it.
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.Parent = null;

        Width = 128;
        Height = 8;
        WidthUnits = DimensionUnitType.Absolute;
        // The button is as tall as its label: 8 of chrome padding plus the 24 px line of the
        // theme font is the old fixed height for one line, and wrapped lines grow it.
        HeightUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Height = 0;

        _focusRing = HazardShapes.FocusRing(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius);
        AddChild(_focusRing);

        _fill = HazardShapes.Fill(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius);
        AddChild(_fill);

        // Re-attach the base TextInstance on top of the new shape stack.
        AddChild(TextInstance);
        TextInstance.ApplyState(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Text.Strong);

        WireStates();
    }

    private void WireStates()
    {
        HazardColors colors = HazardStyling.ActiveStyle.Colors;

        // Replace (=, not +=) the base callbacks: the base's SetValuesForState targets
        // the now-detached NineSlice background and underline indicator, neither of
        // which is in this visual's render tree any more.
        States.Enabled.Apply = () => ApplyPalette(colors.Accent, colors.Background, showFocusRing: false);
        States.Highlighted.Apply = () => ApplyPalette(colors.AccentHover, colors.Background, showFocusRing: false);
        States.Pushed.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: false);
        States.Focused.Apply = () => ApplyPalette(colors.Accent, colors.Background, showFocusRing: true);
        States.HighlightedFocused.Apply = () => ApplyPalette(colors.AccentHover, colors.Background, showFocusRing: true);
        States.Disabled.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: false);
        States.DisabledFocused.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: true);
    }

    private void ApplyPalette(Color fill, Color text, bool showFocusRing)
    {
        _fill.FillColor = fill;
        TextInstance.Color = text;
        _focusRing.Visible = showFocusRing;
    }
}
