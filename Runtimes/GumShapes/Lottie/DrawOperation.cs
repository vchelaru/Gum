using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

internal enum DrawOperationKind
{
    Fill,
    Stroke,

    /// <summary>Limits what follows to the rectangle from (0, 0) to <see cref="DrawOperation.ClipSize"/>.</summary>
    PushClip,
    PopClip,

    /// <summary>Starts a mask: what is drawn up to <see cref="ApplyMask"/> decides where the rest shows.</summary>
    PushMask,

    /// <summary>Like <see cref="PushMask"/>, but the rest shows where the mask is empty.</summary>
    PushInvertedMask,
    ApplyMask,
    PopMask,

    /// <summary>Draws what follows as one picture with <see cref="DrawOperation.Opacity"/>.</summary>
    PushLayer,
    PopLayer
}

internal enum LineCap
{
    Butt = 1,
    Round = 2,
    Square = 3
}

internal enum LineJoin
{
    Miter = 1,
    Round = 2,
    Bevel = 3
}

/// <summary>A color of a gradient, 0 to 1 with straight alpha.</summary>
internal readonly record struct GradientStop(float Position, Vector4 Color);

/// <summary>A gradient in the coordinates of the path it paints.</summary>
internal sealed class GradientPaint
{
    public GradientPaint(bool isRadial, Vector2 start, Vector2 end, GradientStop[] stops)
    {
        IsRadial = isRadial;
        Start = start;
        End = end;
        Stops = stops;
    }

    public bool IsRadial { get; }
    public Vector2 Start { get; }
    public Vector2 End { get; }
    public GradientStop[] Stops { get; }
}

/// <summary>A dash and a gap in path units, with how far into the pattern the stroke starts.</summary>
internal readonly record struct DashPattern(float Dash, float Gap, float Offset);

/// <summary>
/// One step of drawing a frame. A <see cref="LottiePlayer"/> keeps one object for each paint and changes it from frame
/// to frame, so a renderer can keep what it built for the paint in <see cref="RendererState"/>.
/// </summary>
internal sealed class DrawOperation
{
    public DrawOperation(DrawOperationKind kind)
    {
        Kind = kind;
        Path = new List<Contour>();
        Opacity = 1;
        Transform = Matrix3x2.Identity;
    }

    public DrawOperationKind Kind { get; }

    /// <summary>The outlines of a fill or stroke. An outline that did not change is the same object as in the last frame.</summary>
    public List<Contour> Path { get; }

    /// <summary>From path coordinates to the animation's coordinates.</summary>
    public Matrix3x2 Transform { get; set; }

    /// <summary>0 to 1 with straight alpha. Ignored when <see cref="Gradient"/> is set.</summary>
    public Vector4 Color { get; set; }

    public GradientPaint? Gradient { get; set; }

    public float Opacity { get; set; }

    public bool IsEvenOdd { get; set; }

    /// <summary>In path units, so the transform scales it.</summary>
    public float StrokeWidth { get; set; }

    public LineCap Cap { get; set; }

    public LineJoin Join { get; set; }

    public float MiterLimit { get; set; }

    public DashPattern? Dash { get; set; }

    public Vector2 ClipSize { get; set; }

    /// <summary>Whatever the renderer wants to keep for this operation.</summary>
    public object? RendererState { get; set; }
}
