using BaseSplitterVisual = Gum.Forms.DefaultVisuals.V3.SplitterVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled Splitter visual: a solid bar in the outline color.</summary>
public class SplitterVisual : BaseSplitterVisual
{
    public SplitterVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        Background.Parent = null;
        AddChild(MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Border, "SplitterFill"));
    }
}
