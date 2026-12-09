using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseToggleButtonVisual = Gum.Forms.DefaultVisuals.V3.ToggleButtonVisual;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard-styled ToggleButton visual, matching the tool content's Hazard/ToggleButton: the same
/// borderless hazard-yellow slab as <see cref="ButtonVisual"/> when off, and the deep amber
/// <see cref="HazardColors.AccentDark"/> when on, so a toggled-on button reads as held down.
/// The tool content has no focus states; here a focused toggle shows its unfocused look plus the
/// standard focus ring.
/// </summary>
public class ToggleButtonVisual : BaseToggleButtonVisual
{
    private const float CornerRadius = 0f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;

    public ToggleButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.Parent = null;

        Width = 128;
        Height = 8;
        WidthUnits = DimensionUnitType.Absolute;
        // Sized by its label, like ButtonVisual: 8 of chrome padding plus the label's lines.
        HeightUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Height = 0;

        _focusRing = HazardShapes.FocusRing(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius);
        AddChild(_focusRing);

        _fill = HazardShapes.Fill(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius);
        AddChild(_fill);

        AddChild(TextInstance);
        TextInstance.ApplyState(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Text.Strong);

        WireStates();
    }

    private void WireStates()
    {
        HazardColors colors = HazardStyling.ActiveStyle.Colors;

        States.EnabledOff.Apply = () => ApplyPalette(colors.Accent, colors.Background, showFocusRing: false);
        States.HighlightedOff.Apply = () => ApplyPalette(colors.AccentHover, colors.Background, showFocusRing: false);
        States.PushedOff.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: false);
        States.FocusedOff.Apply = () => ApplyPalette(colors.Accent, colors.Background, showFocusRing: true);
        States.HighlightedFocusedOff.Apply = () => ApplyPalette(colors.AccentHover, colors.Background, showFocusRing: true);
        States.DisabledOff.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: false);
        States.DisabledFocusedOff.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: true);

        States.EnabledOn.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: false);
        States.HighlightedOn.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: false);
        States.PushedOn.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: false);
        States.FocusedOn.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: true);
        States.HighlightedFocusedOn.Apply = () => ApplyPalette(colors.AccentDark, colors.Background, showFocusRing: true);
        States.DisabledOn.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: false);
        States.DisabledFocusedOn.Apply = () => ApplyPalette(colors.Raised, colors.Border, showFocusRing: true);
    }

    private void ApplyPalette(Color fill, Color text, bool showFocusRing)
    {
        _fill.FillColor = fill;
        TextInstance.Color = text;
        _focusRing.Visible = showFocusRing;
    }
}
