using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;
using BaseSliderVisual = Gum.Forms.DefaultVisuals.V3.SliderVisual;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard-styled Slider visual, matching the tool content's Hazard/Slider: replaces the V3
/// NineSlice track with a solid hazard-yellow bar (built via <see cref="HazardShapes"/>) that
/// dims to Raised when disabled, and swaps the auto-created Button thumb for a circular
/// <see cref="SliderThumbVisual"/>.
/// </summary>
public class SliderVisual : BaseSliderVisual
{
    private const float ThumbSize = 16f;
    private const float TrackHeight = 5f;
    private const float TrackCornerRadius = 0f;

    private readonly RectangleRuntime _track;
    private readonly SliderThumbVisual _thumb;

    public SliderVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        // Defer Forms-object construction so ThumbRangeBase doesn't wire itself to the V3
        // base's auto-created Button thumb before we swap in our circle thumb.
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        // Size the track-vs-thumb margin to the thumb so the thumb can travel the full
        // visual span.
        TrackInstance.Width = -ThumbSize;
        FocusedIndicator.Parent = null;

        // Replace the V3 NineSlice track background with a full-width bar of fixed height.
        TrackBackground.Parent = null;

        _track = HazardShapes.Fill(HazardStyling.ActiveStyle.Colors.Accent, TrackCornerRadius, "SliderTrack");
        _track.Height = TrackHeight;
        _track.HeightUnits = DimensionUnitType.Absolute;
        TrackInstance.AddChild(_track);

        // Drop the V3-created Button thumb and replace with our circle thumb (named
        // "ThumbInstance" so ThumbRangeBase can find it).
        ThumbInstance!.Parent = null;
        _thumb = new SliderThumbVisual();
        _thumb.Name = "ThumbInstance";
        _thumb.XUnits = GeneralUnitType.Percentage;
        _thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        _thumb.XOrigin = HorizontalAlignment.Center;
        _thumb.YOrigin = VerticalAlignment.Center;
        TrackInstance.AddChild(_thumb);

        WireStates();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.Slider(this);
        }
    }

    private void WireStates()
    {
        HazardColors c = HazardStyling.ActiveStyle.Colors;

        States.Enabled.Apply = () => _track.FillColor = c.Accent;
        States.Highlighted.Apply = () => _track.FillColor = c.Accent;
        States.HighlightedFocused.Apply = () => _track.FillColor = c.Accent;
        States.Focused.Apply = () => _track.FillColor = c.Accent;
        States.Pushed.Apply = () => _track.FillColor = c.Accent;
        States.Disabled.Apply = () => _track.FillColor = c.Raised;
        States.DisabledFocused.Apply = () => _track.FillColor = c.Raised;
    }
}
