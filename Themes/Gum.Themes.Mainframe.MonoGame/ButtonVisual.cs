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

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled Button visual: a solid amber block with dark text.</summary>
public class ButtonVisual : BaseButtonVisual
{
    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;

    public ButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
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
        States.Enabled.Apply = () => ApplySolid(colors.Accent, ring: false);
        States.Highlighted.Apply = () => ApplySolid(colors.AccentHover, ring: false);
        States.Focused.Apply = () => ApplySolid(colors.Accent, ring: true);
        States.HighlightedFocused.Apply = () => ApplySolid(colors.AccentHover, ring: true);
        States.Pushed.Apply = () => ApplySolid(colors.AccentPressed, ring: false);
        States.Disabled.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, ring: false);
        States.DisabledFocused.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, ring: true);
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
