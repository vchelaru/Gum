using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using FlatRedBall.Glue.StateInterpolation;
using StateAnimationPlugin.Timeline;

namespace Gum.Avalonia.Plugins.StateAnimation;

/// <summary>
/// A small picture of an easing curve, stroked in the inherited foreground like the other chrome
/// icons (the FlatRedBall2 animation editor's curve-icon look). The curve is sampled from the real
/// easing function, so overshooting types (Back, Elastic) show their overshoot.
/// </summary>
public sealed class EasingCurveIcon : Control
{
    private const int Samples = 24;
    private const double DefaultSize = 16;

    /// <summary>Defines the <see cref="InterpolationType"/> property.</summary>
    public static readonly StyledProperty<InterpolationType> InterpolationTypeProperty =
        AvaloniaProperty.Register<EasingCurveIcon, InterpolationType>(nameof(InterpolationType));

    /// <summary>Defines the <see cref="Easing"/> property.</summary>
    public static readonly StyledProperty<Easing> EasingProperty =
        AvaloniaProperty.Register<EasingCurveIcon, Easing>(nameof(Easing));

    static EasingCurveIcon()
    {
        AffectsRender<EasingCurveIcon>(InterpolationTypeProperty, EasingProperty, TextElement.ForegroundProperty);
    }

    /// <summary>The interpolation type drawn.</summary>
    public InterpolationType InterpolationType
    {
        get => GetValue(InterpolationTypeProperty);
        set => SetValue(InterpolationTypeProperty, value);
    }

    /// <summary>The direction drawn; ignored by Linear and Instant.</summary>
    public Easing Easing
    {
        get => GetValue(EasingProperty);
        set => SetValue(EasingProperty, value);
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) =>
        new Size(double.IsNaN(Width) ? DefaultSize : Width, double.IsNaN(Height) ? DefaultSize : Height);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        IReadOnlyList<(double Time, double Value)> points = InterpolationCurve.Sample(InterpolationType, Easing, Samples);
        double min = 0;
        double max = 1;
        foreach ((double _, double value) in points)
        {
            min = System.Math.Min(min, value);
            max = System.Math.Max(max, value);
        }

        double size = System.Math.Min(Bounds.Width, Bounds.Height);
        double thickness = System.Math.Max(1, size / 10);
        // Inset by the stroke so round caps stay inside the box.
        double inset = thickness;
        double left = (Bounds.Width - size) / 2 + inset;
        double top = (Bounds.Height - size) / 2 + inset;
        double span = size - inset * 2;
        if (span <= 0)
        {
            return;
        }

        StreamGeometry geometry = new StreamGeometry();
        using (StreamGeometryContext stream = geometry.Open())
        {
            for (int i = 0; i < points.Count; i++)
            {
                Point point = new Point(left + points[i].Time * span, top + (max - points[i].Value) / (max - min) * span);
                if (i == 0)
                {
                    stream.BeginFigure(point, isFilled: false);
                }
                else
                {
                    stream.LineTo(point);
                }
            }
            stream.EndFigure(isClosed: false);
        }

        IBrush brush = TextElement.GetForeground(this) ?? Brushes.White;
        context.DrawGeometry(null, new Pen(brush, thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
    }
}
