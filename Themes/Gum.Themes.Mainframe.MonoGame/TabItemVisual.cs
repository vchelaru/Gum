using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseTabItemVisual = Gum.Forms.DefaultVisuals.V3.TabItemVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled TabItem visual: an outlined tab that becomes a solid amber block when selected.</summary>
public class TabItemVisual : BaseTabItemVisual
{
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _focusRing;

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        TextInstance.Parent = null;
        FocusedIndicator.Parent = null;

        _fill = MainframeShapes.Fill(colors.Surface1, "TabFill");
        AddChild(_fill);
        AddChild(MainframeShapes.Border(colors.Border, "TabBorder"));
        // Inside the tab, since the strip leaves no room around it. Drawn in the text color to show on either fill.
        _focusRing = MainframeShapes.FocusRing(colors.Accent, inset: -3f, "TabFocusRing");
        AddChild(_focusRing);
        AddChild(TextInstance);

        // The base visual derives every state's look from these colors.
        SelectedBackgroundColor = colors.Accent;
        SelectedForegroundColor = colors.InverseText;
        UnselectedBackgroundColor = colors.Surface1;
        ForegroundColor = colors.Text;
        DisabledBackgroundColor = colors.DisabledFill;
        DisabledForegroundColor = colors.DisabledText;
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
    }

    /// <inheritdoc/>
    protected override void ApplyColors(Color background, Color foreground)
    {
        // The base constructor applies a state before this constructor has made the shapes.
        if (_fill == null || _focusRing == null)
        {
            return;
        }
        _fill.FillColor = background;
        _focusRing.StrokeColor = foreground;
        TextInstance.Color = foreground;
    }

    /// <inheritdoc/>
    protected override void ApplyFocus(bool isFocused)
    {
        // See ApplyColors.
        if (_focusRing == null)
        {
            return;
        }
        _focusRing.Visible = isFocused;
    }
}
