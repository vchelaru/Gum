using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
#if RAYLIB
using Raylib_cs;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;
using BaseSliderVisual = Gum.Forms.DefaultVisuals.V3.SliderVisual;

namespace Gum.Themes.Template.Variants;

/// <summary>
/// "Rich" variant of the Template Slider. Identical to the flat
/// <see cref="Gum.Themes.Template.SliderVisual"/> except it instantiates the
/// Variants <see cref="SliderThumbVisual"/> (a circle thumb with a soft drop
/// shadow) instead of the flat thumb. Track/fill colors, states, the
/// <c>"ThumbInstance"</c> name, and the ButtonCategory wiring are identical to the
/// flat source.
/// <para>
/// Part of the opt-in Variants gallery - NOT registered by default. See
/// <see cref="TemplateTheme.RegisterVisuals"/>.
/// </para>
/// </summary>
public class SliderVisual : BaseSliderVisual
{
    private const float ThumbSize = 16f;
    private const float TrackHeight = 5f;
    private const float TrackCornerRadius = 3f;
    private const float BorderThickness = 1f;

    private readonly RectangleRuntime _track;
    private readonly RectangleRuntime _trackBorder;
    private readonly RectangleRuntime _fill;
    private readonly SliderThumbVisual _thumb;

    public SliderVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        // Defer Forms-object construction so ThumbRangeBase doesn't wire itself to the V3
        // base's auto-created Button thumb before we swap in our circle thumb.
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        // Shrink the track-vs-thumb margin to the smaller (16px) thumb so the thumb
        // can travel the full visual span.
        TrackInstance.Width = -ThumbSize;
        FocusedIndicator.Parent = null;

        // Replace the V3 NineSlice track background. Track and border are full-width
        // shapes with a fixed height, so they come from TemplateShapes with Height
        // overridden; the fill bar is left-anchored percentage geometry, built inline.
        TrackBackground.Parent = null;

        _track = TemplateShapes.Fill(TemplateStyling.ActiveStyle.Colors.Surface2, TrackCornerRadius, "SliderTrack");
        _track.Height = TrackHeight;
        _track.HeightUnits = DimensionUnitType.Absolute;
        TrackInstance.AddChild(_track);

        _fill = CreateFillBar();
        TrackInstance.AddChild(_fill);

        _trackBorder = TemplateShapes.Border(TemplateStyling.ActiveStyle.Colors.Border, TrackCornerRadius, BorderThickness, "SliderTrackBorder");
        _trackBorder.Height = TrackHeight;
        _trackBorder.HeightUnits = DimensionUnitType.Absolute;
        TrackInstance.AddChild(_trackBorder);

        // Drop the V3-created Button thumb and replace with our circle thumb (named
        // "ThumbInstance" so ThumbRangeBase can find it).
        ThumbInstance!.Parent = null;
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

        WireStates();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.Slider(this);
        }
    }

    // The Slider places the thumb as a percentage of the track, for a new value and for a new range.
    private void HandleThumbMoved(object? sender, System.EventArgs e) => _fill.Width = _thumb.X;

    private static RectangleRuntime CreateFillBar()
    {
        // Left-anchored, fixed-height, percentage-width: doesn't fit the centered
        // full-parent shape TemplateShapes builds, so it's constructed directly. Width
        // is set by HandleThumbMoved.
        RectangleRuntime fill = new RectangleRuntime { Name = "SliderFill" };
        fill.X = 0;
        fill.Y = 0;
        fill.XUnits = GeneralUnitType.PixelsFromSmall;
        fill.YUnits = GeneralUnitType.PixelsFromMiddle;
        fill.XOrigin = HorizontalAlignment.Left;
        fill.YOrigin = VerticalAlignment.Center;
        fill.Width = 0;
        fill.Height = TrackHeight;
        fill.WidthUnits = DimensionUnitType.PercentageOfParent;
        fill.HeightUnits = DimensionUnitType.Absolute;
        fill.CornerRadius = TrackCornerRadius;
        fill.IsFilled = true;
        fill.FillColor = TemplateStyling.ActiveStyle.Colors.Accent;
        fill.StrokeWidth = 0;
        return fill;
    }

    private void WireStates()
    {
        States.Enabled.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.Surface2, TemplateStyling.ActiveStyle.Colors.Border, TemplateStyling.ActiveStyle.Colors.Accent);
        States.Highlighted.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.Surface2, TemplateStyling.ActiveStyle.Colors.Border, TemplateStyling.ActiveStyle.Colors.Accent);
        States.HighlightedFocused.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.Surface2, TemplateStyling.ActiveStyle.Colors.Border, TemplateStyling.ActiveStyle.Colors.Accent);
        States.Focused.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.Surface2, TemplateStyling.ActiveStyle.Colors.Border, TemplateStyling.ActiveStyle.Colors.Accent);
        States.Pushed.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.Surface2, TemplateStyling.ActiveStyle.Colors.Border, TemplateStyling.ActiveStyle.Colors.Accent);
        States.Disabled.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.DisabledFill, TemplateStyling.ActiveStyle.Colors.DisabledBorder, TemplateStyling.ActiveStyle.Colors.DisabledAccent);
        States.DisabledFocused.Apply = () => ApplyTrack(TemplateStyling.ActiveStyle.Colors.DisabledFill, TemplateStyling.ActiveStyle.Colors.DisabledBorder, TemplateStyling.ActiveStyle.Colors.DisabledAccent);
    }

    private void ApplyTrack(Color trackFill, Color border, Color fillBar)
    {
        _track.FillColor = trackFill;
        _trackBorder.StrokeColor = border;
        _fill.FillColor = fillBar;
    }
}
