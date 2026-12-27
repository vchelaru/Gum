using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseCheckBoxVisual = Gum.Forms.DefaultVisuals.V3.CheckBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled CheckBox visual: an outlined square with a stepped check mark, or a dash while indeterminate.
/// </summary>
public class CheckBoxVisual : BaseCheckBoxVisual
{
    private const float BoxSize = 16f;
    private const float BoxToLabelGap = 8f;
    private const float FocusRingInset = 3f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _boxFill;
    private readonly RectangleRuntime _boxBorder;
    private readonly PixelIcon _check;
    private readonly RectangleRuntime _dash;

    public CheckBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        CheckBoxBackground.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.Width = -(BoxSize + BoxToLabelGap);

        _focusRing = MainframeShapes.FocusRing(colors.Accent, name: "BoxFocusRing");
        MainframeShapes.PlaceAtLeft(_focusRing, -FocusRingInset, BoxSize + FocusRingInset * 2f);
        AddChild(_focusRing);

        _boxFill = MainframeShapes.Fill(colors.Surface1, "BoxFill");
        MainframeShapes.PlaceAtLeft(_boxFill, 0, BoxSize);
        AddChild(_boxFill);

        _boxBorder = MainframeShapes.Border(colors.Border, "BoxBorder");
        MainframeShapes.PlaceAtLeft(_boxBorder, 0, BoxSize);
        AddChild(_boxBorder);

        _check = PixelIcon.Check("CheckMark", colors.Accent);
        MainframeShapes.PlaceAtLeft(_check, (BoxSize - _check.Width) / 2f, _check.Width);
        AddChild(_check);

        _dash = MainframeShapes.Fill(colors.Accent, "DashIndicator");
        MainframeShapes.PlaceAtLeft(_dash, 4, BoxSize - 8);
        _dash.Height = 2;
        AddChild(_dash);

        WireStates();
    }

    private enum Mark { None, Check, Dash }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.EnabledOff.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, Mark.None, ring: false);
        States.HighlightedOff.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, Mark.None, ring: false);
        States.FocusedOff.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, Mark.None, ring: true);
        States.HighlightedFocusedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.None, ring: true);
        States.PushedOff.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.None, ring: false);
        States.DisabledOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.None, ring: false);
        States.DisabledFocusedOff.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.None, ring: true);

        States.EnabledOn.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, Mark.Check, ring: false);
        States.HighlightedOn.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, Mark.Check, ring: false);
        States.FocusedOn.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, Mark.Check, ring: true);
        States.HighlightedFocusedOn.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.Check, ring: true);
        States.PushedOn.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.Check, ring: false);
        States.DisabledOn.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.Check, ring: false);
        States.DisabledFocusedOn.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.Check, ring: true);

        States.EnabledIndeterminate.Apply = () => Apply(colors.Surface1, colors.Border, colors.Text, Mark.Dash, ring: false);
        States.HighlightedIndeterminate.Apply = () => Apply(colors.Surface2, colors.BorderHover, colors.Text, Mark.Dash, ring: false);
        States.FocusedIndeterminate.Apply = () => Apply(colors.Surface1, colors.Accent, colors.Text, Mark.Dash, ring: true);
        States.HighlightedFocusedIndeterminate.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.Dash, ring: true);
        States.PushedIndeterminate.Apply = () => Apply(colors.Surface2, colors.Accent, colors.Text, Mark.Dash, ring: false);
        States.DisabledIndeterminate.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.Dash, ring: false);
        States.DisabledFocusedIndeterminate.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledText, Mark.Dash, ring: true);
    }

    // The mark is drawn in the label's color, so both dim together when disabled.
    private void Apply(Color fill, Color border, Color text, Mark mark, bool ring)
    {
        _boxFill.FillColor = fill;
        _boxBorder.StrokeColor = border;
        TextInstance.Color = text;
        _check.Color = text;
        _check.Visible = mark == Mark.Check;
        _dash.FillColor = text;
        _dash.Visible = mark == Mark.Dash;
        _focusRing.Visible = ring;
    }
}
