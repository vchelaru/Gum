using System;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

/// <summary>An entry of a shape layer: a geometry, a trim, a paint or a group of those.</summary>
internal abstract class ShapeItem
{
}

internal abstract class GeometryItem : ShapeItem
{
    /// <summary>The outline at a time, as a list of one. While the outline does not change this is the same list.</summary>
    public abstract Contour[] At(float time);
}

internal sealed class PathItem : GeometryItem
{
    private readonly AnimatedPath _path;

    // Shared by every player of the file, which only means that two of them at different times each make their own list.
    private Contour[]? _last;

    public PathItem(AnimatedPath path)
    {
        _path = path;
    }

    public override Contour[] At(float time)
    {
        Contour contour = _path.At(time);
        Contour[]? last = _last;
        if (last == null || !ReferenceEquals(last[0], contour))
        {
            _last = last = new[] { contour };
        }
        return last;
    }
}

/// <summary>A geometry built from numbers. It is built once when none of them is animated.</summary>
internal abstract class GeneratedItem : GeometryItem
{
    private readonly Contour[]? _constant;

    protected GeneratedItem(AnimatedValue position, AnimatedValue size, AnimatedValue radius, bool isReversed)
    {
        Position = position;
        Size = size;
        Radius = radius;
        IsReversed = isReversed;
        if (!position.IsAnimated && !size.IsAnimated && !radius.IsAnimated)
        {
            _constant = new[] { Create(0) };
        }
    }

    protected AnimatedValue Position { get; }
    protected AnimatedValue Size { get; }
    protected AnimatedValue Radius { get; }
    protected bool IsReversed { get; }

    public override Contour[] At(float time) => _constant ?? new[] { Create(time) };

    protected abstract Contour Create(float time);
}

internal sealed class EllipseItem : GeneratedItem
{
    public EllipseItem(AnimatedValue position, AnimatedValue size, bool isReversed)
        : base(position, size, AnimatedValue.Parse(null, 0), isReversed)
    {
    }

    protected override Contour Create(float time) =>
        Contour.Ellipse(Position.VectorAt(time), Size.VectorAt(time), IsReversed);
}

internal sealed class RectangleItem : GeneratedItem
{
    public RectangleItem(AnimatedValue position, AnimatedValue size, AnimatedValue radius, bool isReversed)
        : base(position, size, radius, isReversed)
    {
    }

    protected override Contour Create(float time) =>
        Contour.Rectangle(Position.VectorAt(time), Size.VectorAt(time), Radius.NumberAt(time), IsReversed);
}

internal sealed class TrimItem : ShapeItem
{
    private readonly AnimatedValue _start;
    private readonly AnimatedValue _end;
    private readonly AnimatedValue _offset;
    private readonly bool _isAcrossAllPaths;

    /// <param name="start">Percent of the length.</param>
    /// <param name="end">Percent of the length.</param>
    /// <param name="offset">Degrees, where 360 is the whole length.</param>
    /// <param name="isAcrossAllPaths">Whether the paths are trimmed as if they were one, instead of each on its own.</param>
    public TrimItem(AnimatedValue start, AnimatedValue end, AnimatedValue offset, bool isAcrossAllPaths)
    {
        _start = start;
        _end = end;
        _offset = offset;
        _isAcrossAllPaths = isAcrossAllPaths;
    }

    /// <summary>Replaces each path with what is left of it.</summary>
    public void Apply(List<Contour[]> paths, float time)
    {
        float start = _start.NumberAt(time) / 100f;
        float end = _end.NumberAt(time) / 100f;
        float offset = _offset.NumberAt(time) / 360f;
        if (_isAcrossAllPaths && paths.Count > 1)
        {
            List<Contour> all = new List<Contour>();
            foreach (Contour[] path in paths)
            {
                all.AddRange(path);
            }
            paths.Clear();
            paths.Add(all.ToArray());
        }
        for (int i = 0; i < paths.Count; i++)
        {
            paths[i] = PathTrimmer.Trim(paths[i], start, end, offset);
        }
    }
}

internal sealed class GroupItem : ShapeItem
{
    public GroupItem(int index, LottieTransform? transform, ShapeItem[] items)
    {
        Index = index;
        Transform = transform;
        Items = items;
    }

    /// <summary>Unique within the layer, for the player to keep the group's operation.</summary>
    public int Index { get; }

    public LottieTransform? Transform { get; }

    public ShapeItem[] Items { get; }

    /// <summary>Whether a paint outside the group also covers the group's outlines.</summary>
    public bool AreOutlinesUsedOutside { get; set; }
}

internal sealed class PaintItem : ShapeItem
{
    public PaintItem(int index, bool isStroke, AnimatedValue opacity)
    {
        Index = index;
        IsStroke = isStroke;
        Opacity = opacity;
    }

    /// <summary>Unique within the layer, for the player to keep the paint's operation.</summary>
    public int Index { get; }

    public bool IsStroke { get; }

    public AnimatedValue Opacity { get; }

    public AnimatedValue? Color { get; init; }

    /// <summary>What turns the file's color numbers into 0 to 1.</summary>
    public float ColorScale { get; init; }

    public LottieGradient? Gradient { get; init; }

    public bool IsEvenOdd { get; init; }

    public AnimatedValue? Width { get; init; }

    public LineCap Cap { get; init; }

    public LineJoin Join { get; init; }

    public float MiterLimit { get; init; }

    public AnimatedValue? Dash { get; init; }

    public AnimatedValue? Gap { get; init; }

    public AnimatedValue? DashOffset { get; init; }

    public Vector4 ColorAt(float time)
    {
        if (Color == null)
        {
            return Vector4.One;
        }
        return new Vector4(
            Math.Clamp(Color.ComponentAt(time, 0) * ColorScale, 0f, 1f),
            Math.Clamp(Color.ComponentAt(time, 1) * ColorScale, 0f, 1f),
            Math.Clamp(Color.ComponentAt(time, 2) * ColorScale, 0f, 1f),
            1);
    }

    public DashPattern? DashAt(float time)
    {
        if (Dash == null)
        {
            return null;
        }
        float dash = Dash.NumberAt(time);
        return new DashPattern(dash, Gap?.NumberAt(time) ?? dash, DashOffset?.NumberAt(time) ?? 0);
    }
}
