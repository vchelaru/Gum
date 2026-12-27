using Gum.Converters;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using BaseTabControlVisual = Gum.Forms.DefaultVisuals.V3.TabControlVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled TabControl visual: the pages sit in an outlined panel below the tab strip.</summary>
public class TabControlVisual : BaseTabControlVisual
{
    public TabControlVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        ContentBackground.Parent = null;
        ContentPanelInstance.Parent = null;

        AddBelowStrip(MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Surface1, "TabControlFill"));
        AddBelowStrip(MainframeShapes.Border(MainframeStyling.ActiveStyle.Colors.Border, "TabControlBorder"));
        AddChild(ContentPanelInstance);
    }

    private void AddBelowStrip(RectangleRuntime shape)
    {
        shape.YUnits = GeneralUnitType.PixelsFromSmall;
        shape.YOrigin = VerticalAlignment.Top;
        shape.Y = StripHeight;
        shape.Height = -StripHeight;
        AddChild(shape);
    }
}
