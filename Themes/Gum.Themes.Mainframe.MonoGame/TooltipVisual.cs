using BaseTooltipVisual = Gum.Forms.DefaultVisuals.V3.TooltipVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled Tooltip visual: an outlined panel.</summary>
public class TooltipVisual : BaseTooltipVisual
{
    public TooltipVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;
        TextInstance.Parent = null;

        AddChild(MainframeShapes.Fill(colors.Surface1));
        AddChild(MainframeShapes.Border(colors.BorderHover));
        AddChild(TextInstance);
        TextInstance.Color = colors.Text;
    }
}
