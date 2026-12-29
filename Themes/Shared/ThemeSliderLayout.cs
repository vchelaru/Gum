using System;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using V3SliderVisual = Gum.Forms.DefaultVisuals.V3.SliderVisual;

namespace Gum.Themes;

/// <summary>
/// Lays out the parts a theme puts in place of the V3 Slider's: it turns the bars and the thumb when the slider's
/// orientation changes, and keeps the fill reaching from the track's minimum end to the center of the thumb.
/// </summary>
internal sealed class ThemeSliderLayout
{
    private readonly V3SliderVisual _visual;
    private readonly GraphicalUiElement _thumb;
    private readonly GraphicalUiElement? _fill;
    private readonly GraphicalUiElement[] _bars;
    private bool _isVertical;

    private ThemeSliderLayout(V3SliderVisual visual, GraphicalUiElement thumb, GraphicalUiElement? fill, GraphicalUiElement[] bars)
    {
        _visual = visual;
        _thumb = thumb;
        _fill = fill;
        _bars = bars;
    }

    /// <summary>
    /// Replaces the V3 thumb of <paramref name="visual"/> with <paramref name="thumb"/>, on top of the track's other
    /// parts, and wires the layout. Call it before creating the Forms Slider, which finds the thumb by name.
    /// </summary>
    /// <param name="visual">The theme's slider, with its parts laid out for a horizontal slider.</param>
    /// <param name="thumb">The theme's thumb.</param>
    /// <param name="fill">The part between the minimum and the thumb, or null for a theme without one.</param>
    /// <param name="bars">The parts as long as the track, centered on it.</param>
    public static void Apply(V3SliderVisual visual, GraphicalUiElement thumb, GraphicalUiElement? fill, params GraphicalUiElement[] bars)
    {
        visual.ThumbInstance!.Parent = null;
        thumb.Name = "ThumbInstance";
        thumb.XUnits = GeneralUnitType.Percentage;
        thumb.YUnits = GeneralUnitType.PixelsFromMiddle;
        thumb.XOrigin = HorizontalAlignment.Center;
        thumb.YOrigin = VerticalAlignment.Center;

        ThemeSliderLayout layout = new ThemeSliderLayout(visual, thumb, fill, bars);
        if (fill != null)
        {
            // PositionChanged compares pixels, so a resize that leaves the thumb on the same pixel needs SizeChanged.
            thumb.PositionChanged += layout.HandleThumbMoved;
            visual.TrackInstance.SizeChanged += layout.HandleThumbMoved;
        }
        visual.TrackInstance.AddChild(thumb);

        visual.States.OrientationStates.Horizontal.Apply += () => layout.SetOrientation(isVertical: false);
        visual.States.OrientationStates.Vertical.Apply += () => layout.SetOrientation(isVertical: true);
    }

    // The Slider places the thumb as a percentage of the track, for a new value and for a new range.
    private void HandleThumbMoved(object? sender, EventArgs e) => SetFillPercent(_isVertical ? 100 - _thumb.Y : _thumb.X);

    private void SetFillPercent(float percent)
    {
        if (_isVertical)
        {
            _fill!.Height = percent;
        }
        else
        {
            _fill!.Width = percent;
        }
    }

    private void SetOrientation(bool isVertical)
    {
        if (isVertical != _isVertical)
        {
            _isVertical = isVertical;
            SwapWidthAndHeight(_thumb);
            foreach (GraphicalUiElement bar in _bars)
            {
                SwapWidthAndHeight(bar);
            }
            if (_fill != null)
            {
                SwapWidthAndHeight(_fill);
                _fill.XUnits = isVertical ? GeneralUnitType.PixelsFromMiddle : GeneralUnitType.PixelsFromSmall;
                _fill.XOrigin = isVertical ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                _fill.YUnits = isVertical ? GeneralUnitType.PixelsFromLarge : GeneralUnitType.PixelsFromMiddle;
                _fill.YOrigin = isVertical ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            }
        }

        if (_fill != null)
        {
            // The Slider places the thumb after this, and may put it on the pixel it is on already, which raises no event.
            SetFillPercent(_visual.FormsControlAsObject is Slider slider && slider.Maximum > slider.Minimum
                ? (float)((slider.Value - slider.Minimum) / (slider.Maximum - slider.Minimum) * 100)
                : 0);
        }
    }

    private static void SwapWidthAndHeight(GraphicalUiElement element)
    {
        (float width, DimensionUnitType widthUnits) = (element.Width, element.WidthUnits);
        element.Width = element.Height;
        element.WidthUnits = element.HeightUnits;
        element.Height = width;
        element.HeightUnits = widthUnits;
    }
}
