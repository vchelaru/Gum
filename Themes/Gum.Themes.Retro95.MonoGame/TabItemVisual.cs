using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseTabItemVisual = Gum.Forms.DefaultVisuals.V3.TabItemVisual;

namespace Gum.Themes.Retro95;

/// <summary>
/// Retro95 styled TabItem visual: a raised bevel in the Surface gray that turns the navy Selection color
/// (with white text) when selected.
/// </summary>
public class TabItemVisual : BaseTabItemVisual
{
    private readonly Retro95Bevel _bevel;
    private readonly Retro95DottedFocusRect _focusRect;

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        Background.Parent = null;
        TextInstance.Parent = null;
        FocusedIndicator.Parent = null;

        _bevel = Retro95Bevel.AddTo(this, BevelMode.Raised);
        // The dotted rectangle inside the bevel, as on this theme's Button.
        _focusRect = new Retro95DottedFocusRect(this, inset: 3f);
        _focusRect.Hide();
        AddChild(TextInstance);

        // The base visual's states derive every look (hover, pressed, disabled) from these colors.
        SelectedBackgroundColor = Retro95Styling.ActiveStyle.Colors.Selection;
        SelectedForegroundColor = Retro95Styling.ActiveStyle.Colors.SelectionText;
        UnselectedBackgroundColor = Retro95Styling.ActiveStyle.Colors.Surface;
        ForegroundColor = Retro95Styling.ActiveStyle.Colors.Text;
        // Disabled matches this theme's disabled RadioButton rather than a grayed copy.
        DisabledBackgroundColor = Retro95Styling.ActiveStyle.Colors.Surface;
        DisabledForegroundColor = Retro95Styling.ActiveStyle.Colors.DisabledText;
        ApplyColors(UnselectedBackgroundColor, ForegroundColor);
    }

    /// <inheritdoc/>
    protected override void ApplyColors(Color background, Color foreground)
    {
        // The base constructor applies a state before this constructor has made the bevel.
        if (_bevel == null)
        {
            return;
        }
        _bevel.SetFill(background);
        TextInstance.Color = foreground;
        // The dotted rectangle follows the text so it shows on the navy selected tab too.
        _focusRect?.SetColor(foreground);
    }

    /// <inheritdoc/>
    protected override void ApplyFocus(bool isFocused)
    {
        // The base constructor applies a state before this constructor has made the rectangle.
        if (_focusRect == null)
        {
            return;
        }
        if (isFocused) _focusRect.Show(); else _focusRect.Hide();
    }
}
