using System;
using System.Numerics;

namespace Gum.Lottie;

internal enum LottieLayerKind
{
    /// <summary>Draws nothing itself. It may still move the layers that name it as their parent.</summary>
    None,
    Shapes,
    Solid,
    Composition
}

internal enum MaskMode
{
    Add,
    Subtract,
    Intersect
}

internal sealed class LottieMask
{
    public LottieMask(MaskMode mode, bool isInverted, AnimatedPath path, AnimatedValue opacity)
    {
        Mode = mode;
        IsInverted = isInverted;
        Path = path;
        Opacity = opacity;
    }

    public MaskMode Mode { get; }
    public bool IsInverted { get; }
    public AnimatedPath Path { get; }
    public AnimatedValue Opacity { get; }
}

internal sealed class LottieLayer
{
    public LottieLayer(LottieLayerKind kind, LottieTransform transform)
    {
        Kind = kind;
        Transform = transform;
        Shapes = Array.Empty<ShapeItem>();
        Masks = Array.Empty<LottieMask>();
        Composition = Array.Empty<LottieLayer>();
        Stretch = 1;
    }

    public LottieLayerKind Kind { get; }

    public LottieTransform Transform { get; }

    /// <summary>The layer whose transform also moves this one.</summary>
    public LottieLayer? Parent { get; set; }

    public float InPoint { get; init; }

    public float OutPoint { get; init; }

    public float StartTime { get; init; }

    public float Stretch { get; init; }

    public ShapeItem[] Shapes { get; init; }

    /// <summary>How many paints and groups <see cref="Shapes"/> holds, at any depth.</summary>
    public int ShapeOperationCount { get; init; }

    public LottieMask[] Masks { get; init; }

    /// <summary>The layers of the composition this layer plays.</summary>
    public LottieLayer[] Composition { get; set; }

    /// <summary>In seconds, which time of its composition the layer shows. Null when it plays along.</summary>
    public AnimatedValue? TimeRemap { get; init; }

    /// <summary>The size of a solid or of the composition.</summary>
    public Vector2 Size { get; init; }

    public Vector4 SolidColor { get; init; }

    /// <summary>From the layer's coordinates to those of its composition.</summary>
    public Matrix3x2 MatrixAt(float time)
    {
        Matrix3x2 matrix = Transform.MatrixAt(time);
        for (LottieLayer? parent = Parent; parent != null; parent = parent.Parent)
        {
            matrix *= parent.Transform.MatrixAt(time);
        }
        return matrix;
    }
}
