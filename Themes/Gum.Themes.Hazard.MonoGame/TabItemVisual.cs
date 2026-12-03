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
/// Hazard styled TabItem visual: a square-cornered rectangle with a 2px Border outline that is Surface2 when unselected and Accent (with Ink text) when selected.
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

        _focusRing = HazardShapes.FocusRing(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius, inset: 1f, thickness: 1f, name: "HazardTabFocusRing");
        AddChild(_focusRing);

        _fill = CreateFill("HazardTabFill", HazardStyling.ActiveStyle.Colors.Surface2);
        AddChild(_fill);
        AddChild(CreateBorder("HazardTabBorder"));
        AddChild(TextInstance);

        // The base visual's states derive every look (hover, pressed, disabled) from these colors.
        SelectedBackgroundColor = HazardStyling.ActiveStyle.Colors.Accent;
        SelectedForegroundColor = HazardStyling.ActiveStyle.Colors.Ink;
        UnselectedBackgroundColor = HazardStyling.ActiveStyle.Colors.Surface2;
        ForegroundColor = HazardStyling.ActiveStyle.Colors.Text;
        // Disabled matches this theme's disabled RadioButton rather than a grayed copy.
        DisabledBackgroundColor = HazardStyling.ActiveStyle.Colors.DisabledFill;
        DisabledForegroundColor = HazardStyling.ActiveStyle.Colors.DisabledText;
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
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
