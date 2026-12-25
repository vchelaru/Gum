using Apos.Shapes;
using Gum.Lottie;
using Microsoft.Xna.Framework;
using MonoGame.Extended;
using System;
using System.Collections.Generic;
using Matrix3x2 = System.Numerics.Matrix3x2;
using NumericsVector2 = System.Numerics.Vector2;
using NumericsVector4 = System.Numerics.Vector4;

namespace Gum.Renderables;

/// <summary>
/// Draws the frames of a <see cref="LottiePlayer"/> into an open <see cref="ShapeBatch"/>, keeping the path of each
/// paint until its outline changes.
/// </summary>
internal sealed class LottieShapeDrawer
{
    /// <summary>What was built for one paint, kept in its <see cref="DrawOperation.RendererState"/>.</summary>
    private sealed class PaintState
    {
        public PaintState()
        {
            Sources = new List<Contour>();
            Path = new ShapePath();
        }

        public List<Contour> Sources { get; }
        public DashPattern? SourceDash { get; set; }

        /// <summary>The matrix the points went through before they were added to <see cref="Path"/>.</summary>
        public Matrix3x2 Bake { get; set; }
        public ShapePath Path { get; }

        /// <summary>How far into the outline its path starts, when it was cut to begin on a dash.</summary>
        public float DashStart { get; set; }
        public bool IsEmpty { get; set; }

        public GradientStop[]? RampSource { get; set; }
        public float RampOpacity { get; set; }
        public ColorRamp? Ramp { get; set; }
        public float LastOpacity { get; set; }
    }

    // The least a stroke or clip can be scaled by and still be worth drawing.
    private const float SmallestScale = 1e-5f;

    // How much two axes may differ in length or lean and still count as even and square.
    private const float ShapeTolerance = 1e-3f;

    private readonly Stack<bool> _areClipsMasks;

    public LottieShapeDrawer()
    {
        _areClipsMasks = new Stack<bool>();
    }

    /// <summary>How many outlines the last <see cref="Draw"/> had to build.</summary>
    public int RebuiltOutlines { get; private set; }

    /// <param name="batch">An open batch, left with the settings it came with.</param>
    /// <param name="player">What to draw.</param>
    /// <param name="frame">Which frame to draw.</param>
    /// <param name="placement">From the animation's coordinates to the batch's.</param>
    /// <param name="opacity">Applied to the picture as a whole.</param>
    /// <param name="isAntialiased">Whether edges are smoothed.</param>
    public void Draw(ShapeBatch batch, LottiePlayer player, float frame, Matrix3x2 placement, float opacity, bool isAntialiased)
    {
        RebuiltOutlines = 0;
        IReadOnlyList<DrawOperation> operations = player.Evaluate(frame);
        if (operations.Count == 0 || opacity <= 0)
        {
            return;
        }
        float aaSize = isAntialiased ? 1 : 0;
        AAStyle previousStyle = batch.AAStyle;
        // Smooths across the edge instead of outside it, so shapes that share an edge don't grow over each other.
        batch.AAStyle = AAStyle.Centered;
        if (opacity < 1)
        {
            batch.PushLayer(opacity);
        }
        NumericsVector2 size = new NumericsVector2(player.File.Width, player.File.Height);
        PushClip(batch, size, placement, aaSize);
        // An index, because enumerating the interface would allocate.
        for (int i = 0; i < operations.Count; i++)
        {
            Draw(batch, operations[i], placement, aaSize);
        }
        PopClip(batch);
        if (opacity < 1)
        {
            batch.PopLayer();
        }
        batch.AAStyle = previousStyle;
    }

    private void Draw(ShapeBatch batch, DrawOperation operation, Matrix3x2 placement, float aaSize)
    {
        switch (operation.Kind)
        {
            case DrawOperationKind.Fill:
            case DrawOperationKind.Stroke:
                DrawPaint(batch, operation, operation.Transform * placement, aaSize);
                break;
            case DrawOperationKind.PushClip:
                PushClip(batch, operation.ClipSize, operation.Transform * placement, aaSize);
                break;
            case DrawOperationKind.PopClip:
                PopClip(batch);
                break;
            case DrawOperationKind.PushMask:
                batch.PushMask();
                break;
            case DrawOperationKind.PushInvertedMask:
                batch.PushMask(invert: true);
                break;
            case DrawOperationKind.ApplyMask:
                batch.ApplyMask();
                break;
            case DrawOperationKind.PopMask:
                batch.PopMask();
                break;
            case DrawOperationKind.PushLayer:
                batch.PushLayer(operation.Opacity);
                break;
            case DrawOperationKind.PopLayer:
                batch.PopLayer();
                break;
        }
    }

    // A clip is a rectangle that can only be turned, so one that leans is drawn as a mask instead.
    private void PushClip(ShapeBatch batch, NumericsVector2 size, Matrix3x2 matrix, float aaSize)
    {
        Axes axes = new Axes(matrix);
        _areClipsMasks.Push(axes.IsSkewed);
        if (axes.IsSkewed)
        {
            ShapePath path = new ShapePath();
            path.MoveTo(ToXna(NumericsVector2.Transform(NumericsVector2.Zero, matrix)));
            path.LineTo(ToXna(NumericsVector2.Transform(new NumericsVector2(size.X, 0), matrix)));
            path.LineTo(ToXna(NumericsVector2.Transform(size, matrix)));
            path.LineTo(ToXna(NumericsVector2.Transform(new NumericsVector2(0, size.Y), matrix)));
            path.Close();
            batch.PushMask();
            batch.FillPath(path, Vector2.Zero, Color.White, aaSize: aaSize);
            batch.ApplyMask();
            return;
        }
        float width = size.X * axes.ScaleX;
        float height = size.Y * axes.ScaleY;
        NumericsVector2 center = NumericsVector2.Transform(size / 2, matrix);
        batch.PushClip(
            new RectangleF(center.X - width / 2, center.Y - height / 2, width, height), 0, axes.Rotation, aaSize);
    }

    private void PopClip(ShapeBatch batch)
    {
        if (_areClipsMasks.Pop())
        {
            batch.PopMask();
        }
        else
        {
            batch.PopClip();
        }
    }

    private void DrawPaint(ShapeBatch batch, DrawOperation operation, Matrix3x2 matrix, float aaSize)
    {
        Axes axes = new Axes(matrix);
        if (axes.ScaleX < SmallestScale || axes.ScaleY < SmallestScale)
        {
            return;
        }
        bool isStroke = operation.Kind == DrawOperationKind.Stroke;
        // FillPath and BorderPath can turn and scale a path but not skew it, and a stroke's width has a single scale, so
        // the rest goes into the points. The width of an unevenly scaled stroke is then the average of the two.
        bool isBaked = axes.IsSkewed || (isStroke && axes.IsUneven);
        Matrix3x2 bake = isBaked
            ? new Matrix3x2(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0)
            : Matrix3x2.Identity;

        PaintState state = GetState(operation);
        UpdatePath(state, operation, bake);
        if (state.IsEmpty)
        {
            return;
        }

        Vector2 position = new Vector2(matrix.M31, matrix.M32);
        float rotation = isBaked ? 0 : axes.Rotation;
        Vector2 scale = isBaked ? Vector2.One : new Vector2(axes.ScaleX, axes.IsMirrored ? -axes.ScaleY : axes.ScaleY);
        Gradient paint = GetPaint(operation, matrix, axes, state, out float layerOpacity);
        if (layerOpacity < 1)
        {
            batch.PushLayer(layerOpacity);
        }
        if (isStroke)
        {
            float strokeScale = MathF.Sqrt(Math.Abs(matrix.GetDeterminant()));
            batch.BorderPath(
                state.Path, position, paint, operation.StrokeWidth * strokeScale, rotation, scale,
                join: ToPathJoin(operation.Join),
                cap: ToPathCap(operation.Cap),
                miterLimit: operation.MiterLimit,
                aaSize: aaSize,
                dash: GetDash(operation, state.DashStart, strokeScale));
        }
        else
        {
            batch.FillPath(
                state.Path, position, paint, rotation, scale,
                fillRule: operation.IsEvenOdd ? FillRule.EvenOdd : FillRule.NonZero,
                aaSize: aaSize);
        }
        if (layerOpacity < 1)
        {
            batch.PopLayer();
        }
    }

    private static PaintState GetState(DrawOperation operation)
    {
        if (operation.RendererState is not PaintState state)
        {
            operation.RendererState = state = new PaintState();
        }
        return state;
    }

    private void UpdatePath(PaintState state, DrawOperation operation, Matrix3x2 bake)
    {
        // Only a round dash changes the outline. See EndOnDashes.
        DashPattern? dash = operation.Cap == LineCap.Round ? operation.Dash : null;
        if (state.Bake == bake && state.SourceDash == dash && AreSame(state.Sources, operation.Path))
        {
            return;
        }
        state.Bake = bake;
        state.SourceDash = dash;
        state.Sources.Clear();
        state.Sources.AddRange(operation.Path);

        List<Contour> contours = state.Sources;
        state.DashStart = 0;
        if (operation.Kind == DrawOperationKind.Stroke && dash is { Gap: > 0 } pattern && !HasClosed(contours))
        {
            contours = EndOnDashes(contours, pattern, out float dashStart);
            state.DashStart = dashStart;
        }
        RebuiltOutlines++;
        Build(state.Path, contours, bake, skipRepeats: !operation.IsEvenOdd);
        state.IsEmpty = contours.Count == 0;
    }

    // The player hands over the same objects while nothing about an outline changes. An outline that was built again with
    // the same points, such as a trim that stands still, counts as unchanged too.
    private static bool AreSame(List<Contour> first, List<Contour> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }
        for (int i = 0; i < first.Count; i++)
        {
            if (!IsSame(first[i], second[i]))
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsSame(Contour first, Contour second) =>
        ReferenceEquals(first, second)
        || (first.IsClosed == second.IsClosed && first.Points.AsSpan().SequenceEqual(second.Points));

    private static bool HasClosed(List<Contour> contours)
    {
        foreach (Contour contour in contours)
        {
            if (contour.IsClosed)
            {
                return true;
            }
        }
        return false;
    }

    private static void Build(ShapePath path, List<Contour> contours, Matrix3x2 bake, bool skipRepeats)
    {
        path.Clear();
        for (int i = 0; i < contours.Count; i++)
        {
            // Apos.Shapes adds up the edge coverage of the outlines in a path, so one listed twice, as some exporters do,
            // gets a hard edge that is about half a pixel too far out.
            if (skipRepeats && i > 0 && IsSame(contours[i], contours[i - 1]))
            {
                continue;
            }
            NumericsVector2[] points = contours[i].Points;
            path.MoveTo(ToXna(NumericsVector2.Transform(points[0], bake)));
            for (int p = 0; p + 3 < points.Length; p += 3)
            {
                Vector2 end = ToXna(NumericsVector2.Transform(points[p + 3], bake));
                if (points[p + 1] == points[p] && points[p + 2] == points[p + 3])
                {
                    path.LineTo(end);
                }
                else
                {
                    path.CubicTo(
                        ToXna(NumericsVector2.Transform(points[p + 1], bake)),
                        ToXna(NumericsVector2.Transform(points[p + 2], bake)),
                        end);
                }
            }
            if (contours[i].IsClosed)
            {
                path.Close();
            }
        }
    }

    // Apos.Shapes also shows the part of a round dash that starts beyond the end of a stroke but reaches into its cap.
    // Lottie doesn't, so an open outline is cut to run from its first dash to its last.
    private static List<Contour> EndOnDashes(List<Contour> contours, DashPattern dash, out float start)
    {
        float period = dash.Dash + dash.Gap;
        float firstDash = MathF.Ceiling((dash.Offset - dash.Dash) / period) * period - dash.Offset;
        start = Math.Max(0, firstDash);
        List<Contour> result = new List<Contour>(contours.Count);
        foreach (Contour contour in contours)
        {
            float length = contour.Length;
            if (start > length || length <= 0)
            {
                continue;
            }
            float lastDash = MathF.Floor((length + dash.Offset) / period) * period - dash.Offset;
            // A dash can have no length. The stroke still needs some for its cap to show.
            float end = Math.Max(Math.Min(length, lastDash + dash.Dash), start + length * 0.001f);
            result.AddRange(PathTrimmer.Trim(new[] { contour }, start / length, Math.Min(1, end / length), 0));
        }
        return result;
    }

    private static DashStyle GetDash(DrawOperation operation, float start, float scale)
    {
        if (operation.Dash is not { Gap: > 0 } dash)
        {
            return default;
        }
        float period = dash.Dash + dash.Gap;
        float offset = -(dash.Offset + start) / period;
        // An unsnapped pattern starts on a whole dash on an open outline but halfway through one on a closed outline.
        if (operation.Path[0].IsClosed)
        {
            offset += dash.Dash / period * 0.5f;
        }
        DashCap cap = operation.Cap == LineCap.Round ? DashCap.Round : DashCap.Butt;
        return new DashStyle(dash.Dash * scale, dash.Gap * scale, offset, cap, DashSnap.Off);
    }

    /// <param name="operation">The paint.</param>
    /// <param name="matrix">From path coordinates to the batch's.</param>
    /// <param name="axes">The scales of <paramref name="matrix"/>.</param>
    /// <param name="state">Where the color ramp is kept.</param>
    /// <param name="layerOpacity">What the paint has to be faded by as a layer, or 1 when it carries its opacity itself.</param>
    private static Gradient GetPaint(DrawOperation operation, Matrix3x2 matrix, Axes axes, PaintState state, out float layerOpacity)
    {
        layerOpacity = 1;
        if (operation.Gradient is not { } gradient)
        {
            return ToColor(operation.Color, operation.Opacity);
        }

        NumericsVector2 start = NumericsVector2.Transform(gradient.Start, matrix);
        NumericsVector2 end = NumericsVector2.Transform(gradient.End, matrix);
        if (!gradient.IsRadial && (axes.IsSkewed || axes.IsUneven) && gradient.Start != gradient.End)
        {
            // Lines of equal color stay parallel to the transformed perpendicular, so only the part across them counts.
            NumericsVector2 along = gradient.End - gradient.Start;
            NumericsVector2 equal = NumericsVector2.Normalize(
                NumericsVector2.TransformNormal(new NumericsVector2(-along.Y, along.X), matrix));
            end -= equal * NumericsVector2.Dot(end - start, equal);
        }
        Gradient.Shape shape = gradient.IsRadial ? Gradient.Shape.Radial : Gradient.Shape.Linear;
        GradientStop[] stops = gradient.Stops;
        if (stops.Length == 2 && stops[0].Position == 0 && stops[1].Position == 1)
        {
            return new Gradient(
                ToXna(start), ToColor(stops[0].Color, operation.Opacity),
                ToXna(end), ToColor(stops[1].Color, operation.Opacity), shape);
        }

        // A ramp takes space in a table on the GPU, so a gradient that is fading keeps the ramp it has and fades as a layer.
        bool isFading = state.LastOpacity != operation.Opacity && state.Ramp != null;
        state.LastOpacity = operation.Opacity;
        if (!ReferenceEquals(state.RampSource, stops) || (state.RampOpacity != operation.Opacity && !isFading))
        {
            state.Ramp = CreateRamp(stops, operation.Opacity);
            state.RampSource = stops;
            state.RampOpacity = operation.Opacity;
        }
        else if (state.RampOpacity != operation.Opacity)
        {
            if (state.RampOpacity != 1)
            {
                state.Ramp = CreateRamp(stops, 1);
                state.RampOpacity = 1;
            }
            layerOpacity = operation.Opacity;
        }
        return new Gradient(ToXna(start), ToXna(end), state.Ramp!, shape);
    }

    private static ColorRamp CreateRamp(GradientStop[] source, float opacity)
    {
        (float, Color)[] stops = new (float, Color)[source.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = (source[i].Position, ToColor(source[i].Color, opacity));
        }
        return new ColorRamp(stops);
    }

    private static PathJoin ToPathJoin(LineJoin join) => join switch
    {
        LineJoin.Miter => PathJoin.Miter,
        LineJoin.Bevel => PathJoin.Bevel,
        _ => PathJoin.Round
    };

    private static PathCap ToPathCap(LineCap cap) => cap switch
    {
        LineCap.Butt => PathCap.Butt,
        LineCap.Square => PathCap.Square,
        _ => PathCap.Round
    };

    private static Color ToColor(NumericsVector4 color, float opacity) =>
        new Color(color.X, color.Y, color.Z, color.W * opacity);

    private static Vector2 ToXna(NumericsVector2 value) => new Vector2(value.X, value.Y);

    /// <summary>How a matrix scales, turns and leans.</summary>
    private readonly struct Axes
    {
        public Axes(Matrix3x2 matrix)
        {
            NumericsVector2 x = new NumericsVector2(matrix.M11, matrix.M12);
            NumericsVector2 y = new NumericsVector2(matrix.M21, matrix.M22);
            ScaleX = x.Length();
            ScaleY = y.Length();
            Rotation = MathF.Atan2(x.Y, x.X);
            IsMirrored = matrix.GetDeterminant() < 0;
            IsSkewed = Math.Abs(NumericsVector2.Dot(x, y)) > ShapeTolerance * ScaleX * ScaleY;
            IsUneven = Math.Abs(ScaleX - ScaleY) > ShapeTolerance * Math.Max(ScaleX, ScaleY);
        }

        public float ScaleX { get; }
        public float ScaleY { get; }
        public float Rotation { get; }
        public bool IsMirrored { get; }
        public bool IsSkewed { get; }
        public bool IsUneven { get; }
    }
}
