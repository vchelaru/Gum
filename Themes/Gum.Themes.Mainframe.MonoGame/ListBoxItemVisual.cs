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
using BaseListBoxItemVisual = Gum.Forms.DefaultVisuals.V3.ListBoxItemVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled ListBoxItem visual: the selected row is a solid amber block with dark text, brighter while the row
/// has keyboard focus.
/// </summary>
public class ListBoxItemVisual : BaseListBoxItemVisual
{
    private const float TextPadding = 6f;

    private readonly RectangleRuntime _fill;

    public ListBoxItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        Background.Parent = null;
        FocusedIndicator.Parent = null;
        TextInstance.Parent = null;

        _fill = MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Surface2, "ListItemFill");
        _fill.Visible = false;
        AddChild(_fill);

        AddChild(TextInstance);
        TextInstance.X = TextPadding;
        TextInstance.XUnits = GeneralUnitType.PixelsFromSmall;
        TextInstance.XOrigin = HorizontalAlignment.Left;
        TextInstance.Width = -TextPadding * 2f;

        WireStates();
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(fill: null, colors.Text);
        States.Highlighted.Apply = () => Apply(colors.Surface2, colors.Text);
        States.Selected.Apply = () => Apply(colors.Accent, colors.InverseText);
        States.Focused.Apply = () => Apply(colors.AccentHover, colors.InverseText);
        States.Disabled.Apply = () => Apply(fill: null, colors.DisabledText);
    }

    // A null fill lets the list's own surface show.
    private void Apply(Color? fill, Color text)
    {
        _fill.Visible = fill.HasValue;
        if (fill.HasValue)
        {
            _fill.FillColor = fill.Value;
        }
        TextInstance.Color = text;
    }
}
