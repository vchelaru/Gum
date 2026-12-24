using System.Numerics;
using Gum.Converters;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using ToolsUtilitiesStandard.Helpers;

namespace Gum.Wireframe;

/// <summary>Converts movements between the canvas and the rotated or flipped parent an object's X and Y are measured in.</summary>
public static class ParentRotationExtensions
{
    /// <summary>
    /// The rotation that turns a movement on the canvas into one along the axes of <paramref name="visual"/>'s parent.
    /// Exact at right angles, so whole numbers stay whole. Apply it with <see cref="Vector2.TransformNormal(Vector2, Matrix3x2)"/>.
    /// </summary>
    public static Matrix3x2 GetCanvasToParentRotation(this GraphicalUiElement? visual) =>
        GetCanvasToTurnedRotation(visual?.Parent?.GetAbsoluteRotation() ?? 0);

    /// <summary>The same for the axes of <paramref name="visual"/> itself, which its Width and Height are measured along.</summary>
    public static Matrix3x2 GetCanvasToObjectRotation(this IRenderableIpso visual) => GetCanvasToTurnedRotation(visual.GetAbsoluteRotation());

    /// <summary>The rotation that turns a movement along the axes of <paramref name="visual"/> into one along its parent's.</summary>
    public static Matrix3x2 GetObjectToParentRotation(this IRenderableIpso visual) =>
        GetCanvasToTurnedRotation((visual.Parent?.GetAbsoluteRotation() ?? 0) - visual.GetAbsoluteRotation());

    /// <summary>The rotation that turns a movement on the canvas into one along axes turned counterclockwise by <paramref name="degrees"/>.</summary>
    public static Matrix3x2 GetCanvasToTurnedRotation(float degrees) => Matrix3x2.CreateRotation(MathHelper.ToRadians(degrees));

    /// <summary>
    /// 1 on each axis where a larger X or Y moves <paramref name="visual"/> right or down in its parent, and -1 where it
    /// moves it left or up: X in a flipped parent, and Y measured up from the center.
    /// </summary>
    public static Vector2 GetPositionDirection(this GraphicalUiElement visual) =>
        new Vector2(visual.GetXDirection(), visual.YUnits.GetYDirection());

    /// <summary>The X part of <see cref="GetPositionDirection"/>.</summary>
    public static float GetXDirection(this GraphicalUiElement? visual) => visual?.Parent?.GetAbsoluteFlipHorizontal() == true ? -1 : 1;

    /// <summary>The Y part of <see cref="GetPositionDirection"/>.</summary>
    public static float GetYDirection(this GeneralUnitType yUnits) =>
#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
        yUnits == GeneralUnitType.PixelsFromMiddleInverted ? -1 : 1;
#pragma warning restore CS0618

    /// <summary>The opposite of <see cref="GetCanvasToParentRotation"/>.</summary>
    public static Matrix3x2 GetParentToCanvasRotation(this GraphicalUiElement? visual) =>
        GetCanvasToTurnedRotation(-(visual?.Parent?.GetAbsoluteRotation() ?? 0));
}
