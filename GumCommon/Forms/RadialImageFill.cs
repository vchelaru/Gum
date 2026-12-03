using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Numerics;

namespace Gum.Forms;

/// <summary>
/// Draws a sprite cut to a radial fill for <see cref="Gum.Forms.Controls.Image"/>. A runtime's sprite
/// implements it when it can clip itself (Skia), and an add-on package registers one with
/// <see cref="Gum.GueDeriving.RenderableRegistry"/> otherwise (Gum.Shapes on MonoGame and KNI).
/// Its batch members replace the sprite's for the length of a radial draw.
/// </summary>
internal interface IRadialImageFillRenderer
{
    string BatchKey { get; }
    void StartBatch(ISystemManagers systemManagers);
    void EndBatch(ISystemManagers systemManagers);

    /// <summary>Draws <paramref name="sprite"/> cut to <paramref name="fillAmount"/>, which is above 0 and below 1.</summary>
    void RenderRadialFill(IRenderableIpso sprite, float fillAmount, ISystemManagers managers);
}

/// <summary>
/// An axis-aligned part of the sprite in fractions of its box (0 to 1, y down). When
/// <see cref="HasCut"/> is set, only the part of it on the swept side of the line from the box's
/// center along <see cref="CutAngleDegrees"/> is drawn.
/// </summary>
internal readonly struct RadialFillPiece
{
    public RadialFillPiece(float left, float top, float width, float height, bool hasCut, float cutAngleDegrees)
    {
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        HasCut = hasCut;
        CutAngleDegrees = cutAngleDegrees;
    }

    public float Left { get; }
    public float Top { get; }
    public float Width { get; }
    public float Height { get; }
    public bool HasCut { get; }

    /// <summary>Clockwise from the top, in the box's own fractions (45 points at the top-right corner).</summary>
    public float CutAngleDegrees { get; }
}

/// <summary>
/// The shape of a radial fill: a hand sweeping clockwise from the top of the box around its center.
/// Angles are measured in the box's fractions, so 45 degrees (a fill of 0.125) always reaches the
/// top-right corner, whatever the box's aspect ratio.
/// </summary>
internal static class RadialFillGeometry
{
    // Quarters of the box in sweep order: top-right, bottom-right, bottom-left, top-left.
    private static readonly float[] QuarterLefts = { .5f, .5f, 0, 0 };
    private static readonly float[] QuarterTops = { 0, .5f, .5f, 0 };

    /// <summary>
    /// Fills <paramref name="pieces"/> (at least 4 long) with the parts to draw and returns how many.
    /// Whole quarters come first; a partly swept quarter is last and has a cut.
    /// </summary>
    public static int GetPieces(float fillAmount, Span<RadialFillPiece> pieces)
    {
        float sweptDegrees = Math.Clamp(fillAmount, 0, 1) * 360;
        int count = 0;
        for (int quarter = 0; quarter < 4; quarter++)
        {
            float quarterStart = quarter * 90;
            if (sweptDegrees <= quarterStart)
            {
                break;
            }
            bool isWhole = sweptDegrees >= quarterStart + 90;
            pieces[count] = new RadialFillPiece(QuarterLefts[quarter], QuarterTops[quarter], .5f, .5f,
                hasCut: !isWhole, cutAngleDegrees: isWhole ? 0 : sweptDegrees);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Fills <paramref name="points"/> (at least 7 long) with the swept region's outline in the box's
    /// fractions and returns how many points it has: the center, the top middle, every corner the
    /// hand has passed, and the point where the hand meets the box.
    /// </summary>
    public static int GetPolygon(float fillAmount, Span<Vector2> points)
    {
        float sweptDegrees = Math.Clamp(fillAmount, 0, 1) * 360;
        int count = 0;
        points[count++] = new Vector2(.5f, .5f);
        points[count++] = new Vector2(.5f, 0);
        // The corners in sweep order, at 45, 135, 225 and 315 degrees.
        if (sweptDegrees > 45) points[count++] = new Vector2(1, 0);
        if (sweptDegrees > 135) points[count++] = new Vector2(1, 1);
        if (sweptDegrees > 225) points[count++] = new Vector2(0, 1);
        if (sweptDegrees > 315) points[count++] = new Vector2(0, 0);
        points[count++] = GetEdgePoint(sweptDegrees);
        return count;
    }

    /// <summary>The direction of the hand at <paramref name="degrees"/> in the box's fractions (y down).</summary>
    public static Vector2 GetDirection(float degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new Vector2((float)Math.Sin(radians), -(float)Math.Cos(radians));
    }

    private static Vector2 GetEdgePoint(float degrees)
    {
        Vector2 direction = GetDirection(degrees);
        float reach = .5f / Math.Max(Math.Abs(direction.X), Math.Abs(direction.Y));
        return new Vector2(.5f, .5f) + (direction * reach);
    }
}
