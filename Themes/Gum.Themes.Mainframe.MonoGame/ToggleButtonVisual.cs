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

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled ToggleButton visual: outlined while off, a solid amber block with dark text while on.</summary>
public class ToggleButtonVisual : BaseToggleButtonVisual
{
    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;

    public ToggleButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.Parent = null;

        Width = 96;
        WidthUnits = DimensionUnitType.Absolute;
        // Padding around the label, so a label that wraps makes the button taller.
        Height = 14;
        HeightUnits = DimensionUnitType.RelativeToChildren;
        TextInstance.Height = 0;

        _focusRing = MainframeShapes.FocusRing(colors.Accent);
        AddChild(_focusRing);
        _fill = MainframeShapes.Fill(colors.Surface1);
        AddChild(_fill);
        _border = MainframeShapes.Border(colors.Border);
        AddChild(_border);
        AddChild(TextInstance);
        TextInstance.ApplyState(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Text.Normal);

        WireStates();
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.EnabledOff.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, ring: false);
        States.HighlightedOff.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, ring: false);
        States.PushedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, ring: false);
        States.FocusedOff.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, ring: true);
        States.HighlightedFocusedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, ring: true);
        States.DisabledOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, ring: false);
        States.DisabledFocusedOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, ring: true);

        States.EnabledOn.Apply = () => ApplySolid(colors.Accent, ring: false);
        States.HighlightedOn.Apply = () => ApplySolid(colors.AccentHover, ring: false);
        States.PushedOn.Apply = () => ApplySolid(colors.AccentPressed, ring: false);
        States.FocusedOn.Apply = () => ApplySolid(colors.Accent, ring: true);
        States.HighlightedFocusedOn.Apply = () => ApplySolid(colors.AccentHover, ring: true);
        States.DisabledOn.Apply = () => ApplySolid(colors.Border, ring: false);
        States.DisabledFocusedOn.Apply = () => ApplySolid(colors.Border, ring: true);
    }

    private void ApplySolid(Color fill, bool ring) =>
        Apply(fill, border: fill, text: MainframeStyling.ActiveStyle.Colors.InverseText, ring);

    private void Apply(Color fill, Color border, Color text, bool ring)
    {
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        TextInstance.Color = text;
        _focusRing.Visible = ring;
    }
}
