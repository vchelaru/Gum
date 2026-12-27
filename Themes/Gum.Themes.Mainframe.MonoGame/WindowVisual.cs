using Gum.Converters;
using Gum.DataTypes;
using RenderingLibrary.Graphics;
using BaseWindowVisual = Gum.Forms.DefaultVisuals.V3.WindowVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled Window visual: an outlined panel whose title bar is raised and ends in a dashed line.
/// </summary>
public class WindowVisual : BaseWindowVisual
{
    private const float DashPitch = 10f;
    private const float DashGap = 4f;

    public WindowVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        Background.Parent = null;

        // Inserted behind the base children, whose order decides which one takes a drag.
        Children.Insert(0, MainframeShapes.Fill(colors.Surface1, "WindowFill"));
        Children.Insert(1, MainframeShapes.Border(colors.Accent, "WindowBorder"));

        // Inset so the window's outline shows around the title bar.
        Gum.GueDeriving.RectangleRuntime titleBarFill = MainframeShapes.Fill(colors.Surface2, "WindowTitleBarFill");
        titleBarFill.Width = -2f;
        titleBarFill.Height = -2f;
        TitleBarInstance.Visual.AddChild(titleBarFill);

        SegmentRow separator = SegmentRow.Dashes("WindowTitleBarSeparator", DashPitch, DashGap, colors.BorderHover);
        separator.Height = 1;
        separator.HeightUnits = DimensionUnitType.Absolute;
        separator.YUnits = GeneralUnitType.PixelsFromLarge;
        separator.YOrigin = VerticalAlignment.Bottom;
        TitleBarInstance.Visual.AddChild(separator);
    }
}
