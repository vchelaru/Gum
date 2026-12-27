using System;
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
        _valueFill.WidthUnits = DimensionUnitType.PercentageOfParent;
        AddToTrack(_valueFill);

        _trackBorder = MainframeShapes.Border(colors.Border, "SliderTrackBorder");
        AddToTrack(_trackBorder);

        SliderThumbVisual thumb = new SliderThumbVisual();
        thumb.Name = "ThumbInstance";
        thumb.XUnits = GeneralUnitType.Percentage;
        thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        thumb.XOrigin = HorizontalAlignment.Center;
        thumb.YOrigin = VerticalAlignment.Center;
        TrackInstance.AddChild(thumb);

        // Keyboard focus belongs to the Slider, so the Slider's states show the ring around the thumb.
        _focusRing = MainframeShapes.FocusRing(colors.Accent, name: "SliderFocusRing");
        thumb.AddChild(_focusRing);

        WireStates();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Slider(this);
        }
    }

    private void AddToTrack(RectangleRuntime shape)
    {
        shape.Height = TrackHeight;
        shape.HeightUnits = DimensionUnitType.Absolute;
        TrackInstance.AddChild(shape);
    }

    /// <summary>The Slider this visual belongs to. The amber fill follows its value.</summary>
    public override object? FormsControlAsObject
    {
        get => base.FormsControlAsObject;
        set
        {
            if (base.FormsControlAsObject is Slider previous)
            {
                previous.ValueChanged -= HandleValueChanged;
            }
            base.FormsControlAsObject = value;
            if (value is Slider current)
            {
                current.ValueChanged += HandleValueChanged;
                UpdateFillWidth(current);
            }
        }
    }

    private void HandleValueChanged(object? sender, EventArgs e)
    {
        if (sender is Slider slider)
        {
            UpdateFillWidth(slider);
        }
    }

    private void UpdateFillWidth(Slider slider)
    {
        double range = slider.Maximum - slider.Minimum;
        double ratio = range <= 0 ? 0 : Math.Clamp((slider.Value - slider.Minimum) / range, 0, 1);
        _valueFill.Width = (float)(ratio * 100);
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
