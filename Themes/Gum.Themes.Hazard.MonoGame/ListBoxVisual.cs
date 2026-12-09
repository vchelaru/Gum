using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseListBoxVisual = Gum.Forms.DefaultVisuals.V3.ListBoxVisual;

namespace Gum.Themes.Hazard;

//// <summary>
/// Hazard-styled ListBox visual. Replaces the V3 ListBox's NineSlice background and
/// underline focus indicator with the standard Hazard shell (built via
/// <see cref="HazardShapes"/>): a 2px-bordered square rectangle plus an outer focus ring
/// that lights up while the list has focus, matching the tool content's Hazard/ListBox.
/// </summary>
public class ListBoxVisual : BaseListBoxVisual
{
    private const float CornerRadius = 0f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;

    public ListBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Detach the base NineSlice background and underline focus indicator.
        // ClipAndScrollContainer is detached so the new shape stack inserts
        // cleanly behind it, then reattached last (it hosts the scrollbar and
        // the inner panel).
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        ClipAndScrollContainer.Parent = null;

        _focusRing = HazardShapes.FocusRing(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius);
        AddChild(_focusRing);

        _fill = HazardShapes.Fill(HazardStyling.ActiveStyle.Colors.Raised, CornerRadius);
        AddChild(_fill);

        _border = HazardShapes.Border(HazardStyling.ActiveStyle.Colors.Border, CornerRadius);
        AddChild(_border);

        // Reattach the scroll/clip container last so list items render above the
        // new background shapes.
        AddChild(ClipAndScrollContainer);

        // The scroll bar's own thumb insets (baked into Hazard's ScrollBarVisual)
        // handle most of the visual breathing room from the border; the bar itself
        // only needs a nudge off the consumer's outer edge by the border's width.
        if (VerticalScrollBarInstance != null)
        {
            VerticalScrollBarInstance.X = -HazardShapes.BorderThickness;
        }

        WireStates();
    }

    private void WireStates()
    {
        HazardColors c = HazardStyling.ActiveStyle.Colors;

        // Matches the tool content's Hazard/ListBox: hover and focus turn the border Accent,
        // pressing deepens it to AccentDark, and disabled drops the fill to Background.
        States.Enabled.Apply = () => ApplyPalette(c.Raised, c.Border, showFocusRing: false);
        States.Highlighted.Apply = () => ApplyPalette(c.Raised, c.Accent, showFocusRing: false);
        States.Focused.Apply = () => ApplyPalette(c.Raised, c.Accent, showFocusRing: true);
        States.HighlightedFocused.Apply = () => ApplyPalette(c.Raised, c.Accent, showFocusRing: true);
        States.Pushed.Apply = () => ApplyPalette(c.Raised, c.AccentDark, showFocusRing: false);
        States.Disabled.Apply = () => ApplyPalette(c.Background, c.Raised, showFocusRing: false);
        States.DisabledFocused.Apply = () => ApplyPalette(c.Background, c.Raised, showFocusRing: true);
    }

    private void ApplyPalette(Color fill, Color border, bool showFocusRing)
    {
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        _focusRing.Visible = showFocusRing;
    }
}
