using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using RenderingLibrary;
using RenderingLibrary.Graphics;

namespace Gum.Wireframe;

/// <summary>
/// The box the resize handles are drawn around. It is turned with the selected objects when they all have the same
/// rotation on the canvas, and upright around them when they do not.
/// </summary>
/// <param name="TopLeft">The top left corner on the canvas, which the box is turned about.</param>
/// <param name="Rotation">Counterclockwise, in degrees.</param>
public readonly record struct SelectionBox(Vector2 TopLeft, float Width, float Height, float Rotation)
{
    /// <summary>The box around <paramref name="objects"/>, of which there is at least one.</summary>
    public static SelectionBox Of(IReadOnlyCollection<IRenderableIpso> objects)
    {
        float rotation = GetSharedRotation(objects);
        Matrix3x2 toBox = ParentRotationExtensions.GetCanvasToTurnedRotation(rotation);
        List<Vector2> corners = objects.SelectMany(item => GetCorners(item, toBox)).ToList();
        Vector2 min = corners.Aggregate(Vector2.Min);
        Vector2 max = corners.Aggregate(Vector2.Max);
        return new SelectionBox(Vector2.TransformNormal(min, ParentRotationExtensions.GetCanvasToTurnedRotation(-rotation)),
            max.X - min.X, max.Y - min.Y, rotation);
    }

    /// <summary>
    /// The rotation on the canvas that all of <paramref name="objects"/> have, or 0 when they differ. Whole turns do not
    /// count, so 180 and -180 are the same.
    /// </summary>
    public static float GetSharedRotation(IEnumerable<IRenderableIpso> objects)
    {
        List<float> rotations = objects.Select(item => item.GetAbsoluteRotation()).ToList();
        return rotations.Count > 0 && rotations.All(rotation => MathF.Abs(MathF.IEEERemainder(rotation - rotations[0], 360)) < .001f)
            ? rotations[0] : 0;
    }

    private static IEnumerable<Vector2> GetCorners(IRenderableIpso item, Matrix3x2 toBox)
    {
        Vector2 topLeft = Vector2.TransformNormal(new Vector2(item.GetAbsoluteX(), item.GetAbsoluteY()), toBox);
        // From the object's axes to the canvas, and from there to the box's.
        Matrix3x2 objectToBox = ParentRotationExtensions.GetCanvasToTurnedRotation(-item.GetAbsoluteRotation()) * toBox;
        foreach (Vector2 offset in new[] { Vector2.Zero, new Vector2(item.Width, 0), new Vector2(0, item.Height), new Vector2(item.Width, item.Height) })
        {
            yield return topLeft + Vector2.TransformNormal(offset, objectToBox);
        }
    }
}
