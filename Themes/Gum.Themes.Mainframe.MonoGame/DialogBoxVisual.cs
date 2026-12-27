using Gum.Converters;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using BaseDialogBoxVisual = Gum.Forms.DefaultVisuals.V3.DialogBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled DialogBox visual: an outlined panel with a solid block in the corner, like a waiting cursor, once
/// the page has finished typing.
/// </summary>
public class DialogBoxVisual : BaseDialogBoxVisual
{
    private const float IndicatorMargin = 10f;

    public DialogBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        TextInstance.Parent = null;
        ContinueIndicatorInstance.Parent = null;

        AddChild(MainframeShapes.Fill(colors.Surface1, "DialogBoxFill"));
        AddChild(MainframeShapes.Border(colors.Accent, "DialogBoxBorder"));
        AddChild(TextInstance);
        TextInstance.Color = colors.Text;

        // The DialogBox finds the indicator by name and shows or hides it.
        RectangleRuntime indicator = MainframeShapes.Block(colors.Accent, -IndicatorMargin, -IndicatorMargin, 10, 16, "ContinueIndicatorInstance");
        indicator.XUnits = GeneralUnitType.PixelsFromLarge;
        indicator.YUnits = GeneralUnitType.PixelsFromLarge;
        indicator.XOrigin = HorizontalAlignment.Right;
        indicator.YOrigin = VerticalAlignment.Bottom;
        indicator.Visible = false;
        AddChild(indicator);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new DialogBox(this);
        }
    }
}
