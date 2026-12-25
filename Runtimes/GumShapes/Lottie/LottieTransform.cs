using System;
using System.Numerics;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>The animated position, scale, rotation, skew and opacity of a layer or group.</summary>
internal sealed class LottieTransform
{
    private const float DegreesToRadians = MathF.PI / 180f;

    private readonly AnimatedValue _anchor;
    private readonly AnimatedValue _position;
    private readonly AnimatedValue? _positionX;
    private readonly AnimatedValue? _positionY;
    private readonly AnimatedValue _scale;
    private readonly AnimatedValue _rotation;
    private readonly AnimatedValue _skew;
    private readonly AnimatedValue _skewAxis;
    private readonly AnimatedValue _opacity;

    public LottieTransform(JsonElement element)
    {
        JsonElement? position = LottieJson.Get(element, "p");
        if (position is { } split && LottieJson.Get(split, "x") is { ValueKind: JsonValueKind.Object } x)
        {
            _positionX = AnimatedValue.Parse(x, 0);
            _positionY = AnimatedValue.Parse(LottieJson.Get(split, "y"), 0);
            position = null;
        }
        _position = AnimatedValue.Parse(position, 0, 0);
        _anchor = AnimatedValue.Parse(LottieJson.Get(element, "a"), 0, 0);
        _scale = AnimatedValue.Parse(LottieJson.Get(element, "s"), 100, 100);
        _rotation = AnimatedValue.Parse(LottieJson.Get(element, "r") ?? LottieJson.Get(element, "rz"), 0);
        _skew = AnimatedValue.Parse(LottieJson.Get(element, "sk"), 0);
        _skewAxis = AnimatedValue.Parse(LottieJson.Get(element, "sa"), 0);
        _opacity = AnimatedValue.Parse(LottieJson.Get(element, "o"), 100);
    }

    public float OpacityAt(float time) => Math.Clamp(_opacity.NumberAt(time) / 100f, 0f, 1f);

    public Matrix3x2 MatrixAt(float time)
    {
        Vector2 position = _positionX != null && _positionY != null
            ? new Vector2(_positionX.NumberAt(time), _positionY.NumberAt(time))
            : _position.VectorAt(time);
        Matrix3x2 matrix = Matrix3x2.CreateTranslation(-_anchor.VectorAt(time))
            * Matrix3x2.CreateScale(_scale.VectorAt(time) / 100f);
        float skew = _skew.NumberAt(time);
        if (skew != 0)
        {
            float axis = _skewAxis.NumberAt(time) * DegreesToRadians;
            matrix *= Matrix3x2.CreateRotation(-axis)
                * Matrix3x2.CreateSkew(-skew * DegreesToRadians, 0)
                * Matrix3x2.CreateRotation(axis);
        }
        return matrix
            * Matrix3x2.CreateRotation(_rotation.NumberAt(time) * DegreesToRadians)
            * Matrix3x2.CreateTranslation(position);
    }
}
