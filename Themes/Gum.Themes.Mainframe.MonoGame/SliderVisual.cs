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
using BaseSliderVisual = Gum.Forms.DefaultVisuals.V3.SliderVisual;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Mainframe styled Slider visual: an outlined track that fills with amber up to a solid block thumb.
/// </summary>
public class SliderVisual : BaseSliderVisual
{
    private const float TrackHeight = 6f;

    private readonly RectangleRuntime _track;
    private readonly RectangleRuntime _trackBorder;
    private readonly RectangleRuntime _valueFill;
    private readonly RectangleRuntime _focusRing;
    private readonly SliderThumbVisual _thumb;

    public SliderVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        // The Slider looks up its thumb when it is created, so it is created below, after the thumb is replaced.
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        FocusedIndicator.Parent = null;
        TrackBackground.Parent = null;
        ThumbInstance!.Parent = null;
        // Leaves half a thumb of room at each end of the travel.
        TrackInstance.Width = -SliderThumbVisual.ThumbWidth;

        _track = MainframeShapes.Fill(colors.Surface1, "SliderTrack");
        AddToTrack(_track);

        _valueFill = MainframeShapes.Fill(colors.Accent, "SliderFill");
        _valueFill.XUnits = GeneralUnitType.PixelsFromSmall;
        _valueFill.XOrigin = HorizontalAlignment.Left;
        _valueFill.Width = 0;
        _valueFill.WidthUnits = DimensionUnitType.PercentageOfParent;
        AddToTrack(_valueFill);

        _trackBorder = MainframeShapes.Border(colors.Border, "SliderTrackBorder");
        AddToTrack(_trackBorder);

        _thumb = new SliderThumbVisual();
        _thumb.Name = "ThumbInstance";
        _thumb.XUnits = GeneralUnitType.Percentage;
        _thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.XOrigin = HorizontalAlignment.Center;
        _thumb.YOrigin = VerticalAlignment.Center;
        // PositionChanged compares pixels, so a resize that leaves the thumb on the same pixel needs SizeChanged.
        _thumb.PositionChanged += HandleThumbMoved;
        TrackInstance.SizeChanged += HandleThumbMoved;
        TrackInstance.AddChild(_thumb);

        // Keyboard focus belongs to the Slider, so the Slider's states show the ring around the thumb.
        _focusRing = MainframeShapes.FocusRing(colors.Accent, name: "SliderFocusRing");
        _thumb.AddChild(_focusRing);

        WireStates();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Slider(this);
        }
    }

    // The Slider places the thumb as a percentage of the track, for a new value and for a new range.
    private void HandleThumbMoved(object? sender, System.EventArgs e) => _valueFill.Width = _thumb.X;

    private void AddToTrack(RectangleRuntime shape)
    {
        shape.Height = TrackHeight;
        shape.HeightUnits = DimensionUnitType.Absolute;
        TrackInstance.AddChild(shape);
    }

    private void WireStates()
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        States.Enabled.Apply = () => Apply(colors.Surface1, colors.Border, colors.Accent, ring: false);
        States.Highlighted.Apply = () => Apply(colors.Surface1, colors.BorderHover, colors.Accent, ring: false);
        States.Pushed.Apply = () => Apply(colors.Surface1, colors.BorderHover, colors.Accent, ring: false);
        States.Focused.Apply = () => Apply(colors.Surface1, colors.BorderHover, colors.Accent, ring: true);
        States.HighlightedFocused.Apply = () => Apply(colors.Surface1, colors.BorderHover, colors.Accent, ring: true);
        States.Disabled.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledBorder, ring: false);
        States.DisabledFocused.Apply = () => Apply(colors.DisabledFill, colors.DisabledBorder, colors.DisabledBorder, ring: true);
    }

    private void Apply(Color track, Color border, Color valueFill, bool ring)
    {
        _track.FillColor = track;
        _trackBorder.StrokeColor = border;
        _valueFill.FillColor = valueFill;
        _focusRing.Visible = ring;
    }
}
