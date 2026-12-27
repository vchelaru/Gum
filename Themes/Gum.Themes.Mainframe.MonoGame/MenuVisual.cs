using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using BaseMenuVisual = Gum.Forms.DefaultVisuals.V3.MenuVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled Menu visual: a bar with a 1px line along its bottom edge.</summary>
public class MenuVisual : BaseMenuVisual
{
    private const float SeparatorHeight = 1f;

    public MenuVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        InnerPanelInstance.Parent = null;

        AddChild(MainframeShapes.Fill(colors.Surface1, "MenuFill"));

        RectangleRuntime separator = MainframeShapes.Fill(colors.Border, "MenuBottomSeparator");
        separator.YUnits = GeneralUnitType.PixelsFromLarge;
        separator.YOrigin = VerticalAlignment.Bottom;
        separator.Height = SeparatorHeight;
        separator.HeightUnits = DimensionUnitType.Absolute;
        AddChild(separator);

        // The items sit above the line, so a highlighted item leaves it visible.
        InnerPanelInstance.Y = 0;
        InnerPanelInstance.YUnits = GeneralUnitType.PixelsFromSmall;
        InnerPanelInstance.YOrigin = VerticalAlignment.Top;
        Height = SeparatorHeight;
        AddChild(InnerPanelInstance);
    }
}
