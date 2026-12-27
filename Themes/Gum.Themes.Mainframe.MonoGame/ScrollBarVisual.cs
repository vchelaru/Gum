using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using BaseScrollBarVisual = Gum.Forms.DefaultVisuals.V3.ScrollBarVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled ScrollBar visual: a solid block on no track, without arrow buttons. The block keeps its own distance
/// from the bar's edges, so a list or scroll viewer can place the bar flush against its outline.
/// </summary>
public class ScrollBarVisual : BaseScrollBarVisual
{
    private const float ThumbInset = 3f;
    private const float FrameThickness = 1f;
    private const float BarThickness = 14f;
    private const float BarLength = 128f;

    private readonly ScrollBarThumbVisual _thumb;
    private readonly RectangleRuntime _frameFill;
    private readonly RectangleRuntime _frameBorder;
    private bool _isHorizontal;

    public ScrollBarVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        // The ScrollBar looks up its thumb when it is created, so it is created below, after the thumb is replaced.
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        TrackInstance.Parent = null;
        if (UpButtonInstance != null)
        {
            UpButtonInstance.Parent = null;
        }
        if (DownButtonInstance != null)
        {
            DownButtonInstance.Parent = null;
        }
        ThumbInstance.Parent = null;

        _thumb = new ScrollBarThumbVisual();
        _thumb.Name = "ThumbInstance";
        _thumb.XUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.XOrigin = HorizontalAlignment.Center;
        _thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.YOrigin = VerticalAlignment.Center;
        ThumbContainer.AddChild(_thumb);

        ThumbContainer.Parent = null;
        _frameFill = MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Surface1, "ScrollBarFrameFill");
        _frameFill.Visible = false;
        AddChild(_frameFill);
        _frameBorder = MainframeShapes.Border(MainframeStyling.ActiveStyle.Colors.Border, "ScrollBarFrameBorder");
        _frameBorder.Visible = false;
        AddChild(_frameBorder);
        AddChild(ThumbContainer);

        // The base callbacks reserve room for the arrow buttons and place the stock thumb.
        States.OrientationStates.Vertical.Apply = () => ApplyOrientation(isHorizontal: false);
        States.OrientationStates.Horizontal.Apply = () => ApplyOrientation(isHorizontal: true);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.ScrollBar(this);
        }
    }

    /// <summary>
    /// Whether an outlined panel is drawn behind the bar, for a scroll bar used on its own. A ListBox or ScrollViewer
    /// already has one. Defaults to false.
    /// </summary>
    public bool ShowFrame
    {
        get => _frameFill.Visible;
        set
        {
            _frameFill.Visible = value;
            _frameBorder.Visible = value;
            // Applying the orientation again would undo a size the game set.
            ApplyInsets();
        }
    }

    private void ApplyOrientation(bool isHorizontal)
    {
        _isHorizontal = isHorizontal;
        Width = isHorizontal ? BarLength : BarThickness;
        Height = isHorizontal ? BarThickness : BarLength;
        WidthUnits = DimensionUnitType.Absolute;
        HeightUnits = DimensionUnitType.Absolute;

        ThumbContainer.Width = 0;
        ThumbContainer.Height = 0;
        ThumbContainer.WidthUnits = DimensionUnitType.RelativeToParent;
        ThumbContainer.HeightUnits = DimensionUnitType.RelativeToParent;

        _thumb.X = 0;
        _thumb.Y = 0;
        _thumb.XUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.XOrigin = HorizontalAlignment.Center;
        _thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.YOrigin = VerticalAlignment.Center;
        _thumb.Width = 0;
        _thumb.Height = 0;
        _thumb.WidthUnits = DimensionUnitType.RelativeToParent;
        _thumb.HeightUnits = DimensionUnitType.RelativeToParent;

        ApplyInsets();
    }

    // Along the bar the inset is on the container, because the ScrollBar sizes and moves the thumb inside it.
    private void ApplyInsets()
    {
        float inset = ThumbInset + (ShowFrame ? FrameThickness : 0f);
        if (_isHorizontal)
        {
            ThumbContainer.Width = -inset * 2f;
            _thumb.Height = -inset * 2f;
        }
        else
        {
            ThumbContainer.Height = -inset * 2f;
            _thumb.Width = -inset * 2f;
        }
    }
}
