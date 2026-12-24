using System.Numerics;
using RenderingLibrary;
using ToolsUtilitiesStandard.Helpers;

namespace Gum.Wireframe;

/// <summary>Converts movements between the canvas and the rotated parent an object's X and Y are measured in.</summary>
public static class ParentRotationExtensions
{
    /// <summary>
    /// The rotation that turns a movement on the canvas into one along the axes of <paramref name="visual"/>'s parent.
    /// Exact at right angles, so whole numbers stay whole. Apply it with <see cref="Vector2.TransformNormal(Vector2, Matrix3x2)"/>.
    /// </summary>
    public static Matrix3x2 GetCanvasToParentRotation(this GraphicalUiElement? visual) =>
        Matrix3x2.CreateRotation(MathHelper.ToRadians(visual?.Parent?.GetAbsoluteRotation() ?? 0));

    /// <summary>The opposite of <see cref="GetCanvasToParentRotation"/>.</summary>
    public static Matrix3x2 GetParentToCanvasRotation(this GraphicalUiElement? visual) =>
        Matrix3x2.CreateRotation(-MathHelper.ToRadians(visual?.Parent?.GetAbsoluteRotation() ?? 0));
}
