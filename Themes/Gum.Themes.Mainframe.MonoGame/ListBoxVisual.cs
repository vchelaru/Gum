using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseListBoxVisual = Gum.Forms.DefaultVisuals.V3.ListBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled ListBox visual: an outlined panel.</summary>
public class ListBoxVisual : BaseListBoxVisual
{
    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;

    public ListBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        ClipAndScrollContainer.Parent = null;

        _focusRing = MainframeShapes.FocusRing(colors.Accent);
        AddChild(_focusRing);
        _fill = MainframeShapes.Fill(colors.Surface1);
        AddChild(_fill);
        _border = MainframeShapes.Border(colors.Border);
        AddChild(_border);
        AddChild(ClipAndScrollContainer);

        // Keeps the scroll bar off the outline.
        if (VerticalScrollBarInstance != null)
        {
            VerticalScrollBarInstance.X = -1f;
        }

        WireStates();
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(colors.Surface1, colors.Border, ring: false);
        States.Highlighted.Apply = () => Apply(colors.Surface1, colors.BorderHover, ring: false);
        States.Focused.Apply = () => Apply(colors.Surface1, colors.Accent, ring: true);
        States.HighlightedFocused.Apply = () => Apply(colors.Surface1, colors.Accent, ring: true);
        States.Pushed.Apply = () => Apply(colors.Surface1, colors.Accent, ring: false);
        States.Disabled.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, ring: false);
        States.DisabledFocused.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, ring: true);
    }

    private void Apply(Color fill, Color border, bool ring)
    {
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        _focusRing.Visible = ring;
    }
}
