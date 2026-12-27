using Gum.DataTypes;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using BaseProgressBarVisual = Gum.Forms.DefaultVisuals.V3.ProgressBarVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled ProgressBar visual: a row of cells that light up one at a time. An unlit cell is a 1px outline.
/// </summary>
public class ProgressBarVisual : BaseProgressBarVisual
{
    private readonly RectangleRuntime _track;
    private readonly SegmentRow _cells;
    private readonly SegmentRow _indicator;

    public ProgressBarVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        TrackBackground.Parent = null;
        IndicatorInstance.Parent = null;

        _track = MainframeShapes.Fill(colors.Background, "ProgressBarTrack");
        TrackInstance.AddChild(_track);

        _cells = SegmentRow.UnlitCells("ProgressBarCells", colors.Border);
        TrackInstance.AddChild(_cells);

        // The ProgressBar finds its indicator by name and sizes it.
        _indicator = SegmentRow.LitCells("IndicatorInstance", colors.Accent);
        _indicator.Dock(Gum.Wireframe.Dock.Left);
        _indicator.Width = 0;
        _indicator.WidthUnits = DimensionUnitType.PercentageOfParent;
        TrackInstance.AddChild(_indicator);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.ProgressBar(this);
        }
    }

    /// <summary>The color behind and between the cells.</summary>
    public override Color TrackColor
    {
        get => _track.FillColor;
        set => _track.FillColor = value;
    }

    /// <summary>The color of the lit cells.</summary>
    public override Color IndicatorColor
    {
        get => _indicator.Color;
        set => _indicator.Color = value;
    }

    /// <summary>The outline color of the unlit cells.</summary>
    public Color BorderColor
    {
        get => _cells.Color;
        set => _cells.Color = value;
    }
}
