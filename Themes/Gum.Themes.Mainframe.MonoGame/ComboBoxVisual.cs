using Gum.Converters;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;
using BaseComboBoxVisual = Gum.Forms.DefaultVisuals.V3.ComboBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled ComboBox visual: an outlined field with a stepped arrow. The dropdown is a ListBox, which the theme
/// styles itself.
/// </summary>
public class ComboBoxVisual : BaseComboBoxVisual
{
    private const float ArrowRightMargin = 10f;
    // Lines the text up with the dropdown's items.
    private const float TextLeftPadding = 6f;
    private const float TextToArrowGap = 8f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;
    private readonly PixelIcon _arrow;

    public ComboBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        DropdownIndicator.Parent = null;
        TextInstance.Parent = null;

        _focusRing = MainframeShapes.FocusRing(colors.Accent);
        AddChild(_focusRing);
        _fill = MainframeShapes.Fill(colors.Surface1);
        AddChild(_fill);
        _border = MainframeShapes.Border(colors.Border);
        AddChild(_border);

        _arrow = PixelIcon.ArrowDown("DropdownArrow", colors.Muted);
        _arrow.X = -ArrowRightMargin;
        _arrow.XUnits = GeneralUnitType.PixelsFromLarge;
        _arrow.XOrigin = HorizontalAlignment.Right;
        _arrow.YUnits = GeneralUnitType.PixelsFromMiddle;
        _arrow.YOrigin = VerticalAlignment.Center;
        AddChild(_arrow);

        AddChild(TextInstance);
        // The stock visual uses the bold style, which the dropdown's items do not.
        TextInstance.ApplyState(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Text.Normal);
        TextInstance.X = TextLeftPadding;
        TextInstance.XUnits = GeneralUnitType.PixelsFromSmall;
        TextInstance.XOrigin = HorizontalAlignment.Left;
        TextInstance.Width = -(TextLeftPadding + ArrowRightMargin + _arrow.Width + TextToArrowGap);

        WireStates();
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, arrow: colors.Muted, ring: false);
        States.Highlighted.Apply = () => Apply(colors.Surface1, colors.BorderHover, colors.Text, arrow: colors.Text, ring: false);
        States.Focused.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, arrow: colors.Text, ring: true);
        States.HighlightedFocused.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, arrow: colors.Text, ring: true);
        States.Pushed.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, arrow: colors.Text, ring: false);
        States.Disabled.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, arrow: colors.DisabledText, ring: false);
        States.DisabledFocused.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, arrow: colors.DisabledText, ring: true);
    }

    private void Apply(Color fill, Color border, Color text, Color arrow, bool ring)
    {
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        TextInstance.Color = text;
        _arrow.Color = arrow;
        _focusRing.Visible = ring;
    }
}
