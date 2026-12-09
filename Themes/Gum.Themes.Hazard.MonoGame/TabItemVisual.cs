using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseTabItemVisual = Gum.Forms.DefaultVisuals.V3.TabItemVisual;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard styled TabItem visual: a square-cornered rectangle with a 2px Border outline that is Border when unselected and Accent (with Background text) when selected.
/// </summary>
public class TabItemVisual : BaseTabItemVisual
{
    internal const float CornerRadius = 0f;
    internal const float BorderThickness = 2f;

    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _focusRing;

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        // Replace the base NineSlice with the theme's fill and border; the text is reparented last so it draws on top.
        Background.Parent = null;
        TextInstance.Parent = null;
        FocusedIndicator.Parent = null;

        _focusRing = HazardShapes.FocusRing(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius, name: "HazardTabFocusRing");
        AddChild(_focusRing);

        _fill = CreateFill("HazardTabFill", HazardStyling.ActiveStyle.Colors.Border);
        AddChild(_fill);
        AddChild(CreateBorder("HazardTabBorder"));
        AddChild(TextInstance);

        SelectedBackgroundColor = HazardStyling.ActiveStyle.Colors.Accent;
        SelectedForegroundColor = HazardStyling.ActiveStyle.Colors.Background;
        UnselectedBackgroundColor = HazardStyling.ActiveStyle.Colors.Border;
        ForegroundColor = HazardStyling.ActiveStyle.Colors.Text;
        DisabledBackgroundColor = HazardStyling.ActiveStyle.Colors.Background;
        DisabledForegroundColor = HazardStyling.ActiveStyle.Colors.Border;
        WireStates();
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
    }

    private void WireStates()
    {
        HazardColors c = HazardStyling.ActiveStyle.Colors;

        // The tool content's Hazard/TabItem picks each state's swatches directly instead of
        // deriving hover and pressed tints the way the base visual does. A selected tab is
        // Accent (AccentHover on hover, AccentDark while pressed, Border when disabled) with
        // Background text; an unselected tab is Border with Text, Background while pressed, and
        // Background with Border text when disabled.
        Set(States.Selected, c.Accent, c.Background, focused: false);
        Set(States.EnabledOn, c.Accent, c.Background, focused: false);
        Set(States.HighlightedOn, c.AccentHover, c.Background, focused: false);
        Set(States.PushedOn, c.AccentDark, c.Background, focused: false);
        Set(States.DisabledOn, c.Border, c.Background, focused: false);
        Set(States.FocusedOn, c.Accent, c.Background, focused: true);
        Set(States.HighlightedFocusedOn, c.AccentHover, c.Background, focused: true);
        Set(States.DisabledFocusedOn, c.Border, c.Background, focused: true);

        Set(States.Unselected, c.Border, c.Text, focused: false);
        Set(States.EnabledOff, c.Border, c.Text, focused: false);
        Set(States.HighlightedOff, c.Border, c.Text, focused: false);
        Set(States.PushedOff, c.Background, c.Text, focused: false);
        Set(States.DisabledOff, c.Background, c.Border, focused: false);
        Set(States.FocusedOff, c.Border, c.Text, focused: true);
        Set(States.HighlightedFocusedOff, c.Border, c.Text, focused: true);
        Set(States.DisabledFocusedOff, c.Background, c.Border, focused: true);
    }

    private void Set(Gum.DataTypes.Variables.StateSave state, Color background, Color foreground, bool focused)
    {
        state.Apply = () =>
        {
            ApplyColors(background, foreground);
            ApplyFocus(focused);
        };
    }

    // Shared with TabControlVisual so the strip and the content panel use one set of shapes.
    internal static RectangleRuntime CreateFill(string name, Color color) =>
        HazardShapes.Fill(color, CornerRadius, name);

    internal static RectangleRuntime CreateBorder(string name) =>
        HazardShapes.Border(HazardStyling.ActiveStyle.Colors.Border, CornerRadius, BorderThickness, name);

    /// <inheritdoc/>
    protected override void ApplyColors(Color background, Color foreground)
    {
        // The base constructor applies a state before this constructor has made the fill.
        if (_fill == null)
        {
            return;
        }
        _fill.FillColor = background;
        TextInstance.Color = foreground;
    }

    /// <inheritdoc/>
    protected override void ApplyFocus(bool isFocused)
    {
        // The base constructor applies a state before this constructor has made the ring.
        if (_focusRing == null)
        {
            return;
        }
        _focusRing.Visible = isFocused;
    }
}
