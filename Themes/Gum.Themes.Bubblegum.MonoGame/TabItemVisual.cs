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

namespace Gum.Themes.Bubblegum;

/// <summary>
/// Bubblegum styled TabItem visual: a 2px-bordered rounded rectangle (CornerRadius=8) that is HoverRow when unselected and the AccentLight selected-row pink with AccentDark text when selected.
/// </summary>
public class TabItemVisual : BaseTabItemVisual
{
    internal const float CornerRadius = 8f;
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

        _focusRing = BubblegumShapes.FocusRing(BubblegumStyling.ActiveStyle.Colors.FocusRing, CornerRadius, inset: 2f, thickness: 3f, name: "BubblegumTabFocusRing");
        AddChild(_focusRing);

        _fill = CreateFill("BubblegumTabFill", BubblegumStyling.ActiveStyle.Colors.HoverRow);
        AddChild(_fill);
        AddChild(CreateBorder("BubblegumTabBorder"));
        AddChild(TextInstance);

        // The base visual's states derive every look (hover, pressed, disabled) from these colors.
        SelectedBackgroundColor = BubblegumStyling.ActiveStyle.Colors.SelectedRow;
        SelectedForegroundColor = BubblegumStyling.ActiveStyle.Colors.SelectedRowText;
        UnselectedBackgroundColor = BubblegumStyling.ActiveStyle.Colors.HoverRow;
        ForegroundColor = BubblegumStyling.ActiveStyle.Colors.Text;
        // Disabled matches this theme's disabled RadioButton rather than a grayed copy.
        DisabledBackgroundColor = BubblegumStyling.ActiveStyle.Colors.DisabledFill;
        DisabledForegroundColor = BubblegumStyling.ActiveStyle.Colors.Disabled;
        // The selected pink is too pale to blend from, so a disabled selected tab uses the deeper Divider pink.
        DisabledSelectedBackgroundColor = BubblegumStyling.ActiveStyle.Colors.Divider;
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
    }

    // Shared with TabControlVisual so the strip and the content panel use one set of shapes.
    internal static RectangleRuntime CreateFill(string name, Color color) =>
        BubblegumShapes.Fill(color, CornerRadius, name);

    internal static RectangleRuntime CreateBorder(string name) =>
        BubblegumShapes.Border(BubblegumStyling.ActiveStyle.Colors.Border, CornerRadius, BorderThickness, name);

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
