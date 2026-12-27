using Gum.Converters;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;
using BaseMenuItemVisual = Gum.Forms.DefaultVisuals.V3.MenuItemVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled MenuItem visual: an item whose submenu is open is a solid amber block with dark text.
/// </summary>
public class MenuItemVisual : BaseMenuItemVisual
{
    private const float HorizontalPadding = 12f;
    private const float VerticalPadding = 4f;

    private readonly RectangleRuntime _fill;
    private readonly PixelIcon _submenuArrow;

    public MenuItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        ContainerInstance.Parent = null;

        _fill = MainframeShapes.Fill(colors.Surface2, "MenuItemFill");
        _fill.Visible = false;
        AddChild(_fill);
        AddChild(ContainerInstance);

        // The MenuItem shows and hides the container around the arrow.
        SubmenuIndicatorIcon.Parent = null;
        _submenuArrow = PixelIcon.ArrowRight("SubmenuArrow", colors.Text);
        _submenuArrow.XUnits = GeneralUnitType.PixelsFromMiddle;
        _submenuArrow.XOrigin = HorizontalAlignment.Center;
        _submenuArrow.YUnits = GeneralUnitType.PixelsFromMiddle;
        _submenuArrow.YOrigin = VerticalAlignment.Center;
        SubmenuIndicatorInstance.AddChild(_submenuArrow);

        ContainerInstance.X = HorizontalPadding;
        ContainerInstance.Y = VerticalPadding;
        Width = HorizontalPadding * 2f;
        WidthUnits = DimensionUnitType.RelativeToChildren;
        Height = VerticalPadding * 2f;
        HeightUnits = DimensionUnitType.RelativeToChildren;

        WireStates();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new MenuItem(this);
        }
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(fill: null, colors.Text);
        States.Highlighted.Apply = () => Apply(colors.Surface2, colors.Text);
        States.Selected.Apply = () => Apply(colors.Accent, colors.InverseText);
        States.Focused.Apply = () => Apply(colors.Surface2, colors.Text);
        States.Disabled.Apply = () => Apply(fill: null, colors.DisabledText);
    }

    // A null fill lets the menu's own surface show.
    private void Apply(Color? fill, Color text)
    {
        _fill.Visible = fill.HasValue;
        if (fill.HasValue)
        {
            _fill.FillColor = fill.Value;
        }
        TextInstance.Color = text;
        _submenuArrow.Color = text;
    }
}
