using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MonoGameGumWorldSpaceUi;

/// <summary>
/// Maps a screen pixel to a pixel on a render target drawn on a flat quad in 3D. The quad is centered
/// on its own origin in the z = 0 plane, with the render target's top-left at its top-left corner.
/// </summary>
public class WorldQuadProjection
{
    /// <summary>Places the quad in the world.</summary>
    public Matrix QuadWorld { get; set; } = Matrix.Identity;
    public Matrix View { get; set; } = Matrix.Identity;
    public Matrix Projection { get; set; } = Matrix.Identity;

    /// <summary>The viewport the 3D scene is drawn into, in screen pixels.</summary>
    public Viewport Viewport { get; set; }

    /// <summary>Width and height of the quad in world units.</summary>
    public Vector2 QuadSize { get; set; }

    /// <summary>Width and height of the render target Gum draws into, in pixels.</summary>
    public Vector2 CanvasSize { get; set; }

    /// <summary>
    /// The quad as a four-vertex triangle strip in its own space, textured so the render target's
    /// top-left is the quad's top-left, which is the mapping <see cref="ScreenToCanvas"/> assumes.
    /// </summary>
    public VertexPositionTexture[] CreateQuadVertices()
    {
        float halfWidth = QuadSize.X / 2;
        float halfHeight = QuadSize.Y / 2;
        return new[]
        {
            new VertexPositionTexture(new Vector3(-halfWidth,  halfHeight, 0), new Vector2(0, 0)),
            new VertexPositionTexture(new Vector3( halfWidth,  halfHeight, 0), new Vector2(1, 0)),
            new VertexPositionTexture(new Vector3(-halfWidth, -halfHeight, 0), new Vector2(0, 1)),
            new VertexPositionTexture(new Vector3( halfWidth, -halfHeight, 0), new Vector2(1, 1)),
        };
    }

    bool _pushStartedOnQuad;

    /// <summary>
    /// A <see cref="Gum.Input.Cursor.PositionMapper"/> for <paramref name="cursor"/>: the mouse or touch in
    /// screen pixels to render-target pixels, or null when the ray misses the quad. While a press that
    /// started on the quad is held, a point off the quad is clamped to its edge, so a drag (a slider thumb,
    /// a scroll bar) stops at the edge instead of leaving the UI.
    /// </summary>
    public Vector2? MapCursorPosition(Vector2 screen, Gum.Input.Cursor cursor)
    {
        bool clamp = cursor.PrimaryDown && !cursor.PrimaryPush && _pushStartedOnQuad;
        Vector2? canvas = ScreenToCanvas(screen, clampToEdge: clamp);
        if (cursor.PrimaryPush)
        {
            _pushStartedOnQuad = canvas != null;
        }
        return canvas;
    }

    /// <summary>
    /// Casts a ray from the camera through <paramref name="screen"/> and returns where it hits the quad,
    /// in render-target pixels. Returns null if the ray misses the quad, or if <paramref name="clampToEdge"/>
    /// is true, only if it misses the quad's plane; otherwise the hit is clamped to the nearest edge.
    /// </summary>
    public Vector2? ScreenToCanvas(Vector2 screen, bool clampToEdge)
    {
        Vector3 near = Viewport.Unproject(new Vector3(screen, 0), Projection, View, Matrix.Identity);
        Vector3 far = Viewport.Unproject(new Vector3(screen, 1), Projection, View, Matrix.Identity);

        // In the quad's own space the quad is the z = 0 plane, so the hit is where the ray's z reaches 0.
        Matrix toLocal = Matrix.Invert(QuadWorld);
        Vector3 localNear = Vector3.Transform(near, toLocal);
        Vector3 direction = Vector3.Transform(far, toLocal) - localNear;
        if (MathF.Abs(direction.Z) < 1e-6f)
        {
            return null;
        }
        float distance = -localNear.Z / direction.Z;
        if (distance < 0)
        {
            return null;
        }
        Vector3 hit = localNear + direction * distance;

        float u = hit.X / QuadSize.X + 0.5f;
        float v = 0.5f - hit.Y / QuadSize.Y;
        bool isOnQuad = u >= 0 && u <= 1 && v >= 0 && v <= 1;
        if (!isOnQuad)
        {
            if (!clampToEdge)
            {
                return null;
            }
            u = MathHelper.Clamp(u, 0, 1);
            v = MathHelper.Clamp(v, 0, 1);
        }
        return new Vector2(u * CanvasSize.X, v * CanvasSize.Y);
    }
}
