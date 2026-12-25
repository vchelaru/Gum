using Apos.Shapes;
using Gum.Forms;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;

namespace Gum.Renderables;

using ExtendedMatrix3x2 = MonoGame.Extended.Matrix3x2;
using ExtendedRectangleF = MonoGame.Extended.RectangleF;
using GumSprite = global::RenderingLibrary.Graphics.Sprite;

/// <summary>
/// Draws a Forms Image's radial fill with Apos.Shapes: each swept quarter of the sprite is a textured
/// quad, and the partly swept quarter is cut along the hand by a rotated clip rectangle, which gives
/// the cut an anti-aliased edge without a shader of Gum's own. Apos.Shapes takes only premultiplied textures,
/// so a straight-alpha one is drawn opaque and masked by its own alpha.
/// </summary>
internal sealed class RadialImageFillRenderer : IRadialImageFillRenderer
{
    public static RadialImageFillRenderer Instance { get; } = new RadialImageFillRenderer();

    // A run of its own, so no shape's blend applies to the textures.
    public string BatchKey => "Apos.Shapes.Texture";

    public void StartBatch(ISystemManagers systemManagers)
    {
        ShapeBatch sb = ShapeRenderer.Self.ShapeBatch;
        SystemManagers? managers = systemManagers as SystemManagers;
        RenderableShapeBase.GetBatchViewAndRasterizer(managers, sb, out Matrix? view, out RasterizerState? rasterizerState);
        bool isBaking = managers?.Renderer?.IsBakingRenderTarget ?? false;
        ShapeRenderer.Self.BeginTextureBatch(view, rasterizerState, GetSamplerState(managers, wrap: false), managers?.Renderer?.RenderStateChangeStatistics, isBaking);
    }

    private static SamplerState? GetSamplerState(SystemManagers? managers, bool wrap) =>
        managers?.Renderer?.SpriteRenderer?.GetCurrentSamplerState(wrap);

    public void EndBatch(ISystemManagers systemManagers) => ShapeRenderer.Self.EndBatch();

    public void RenderRadialFill(IRenderableIpso sprite, float fillAmount, ISystemManagers managers)
    {
        if (sprite is not GumSprite gumSprite || gumSprite.Texture == null ||
            sprite.Width <= 0 || sprite.Height <= 0)
        {
            return;
        }

        Texture2D texture = gumSprite.Texture;
        System.Drawing.Rectangle source = gumSprite.EffectiveRectangle
            ?? new System.Drawing.Rectangle(0, 0, texture.Width, texture.Height);
        IDrawnFlip drawnFlip = gumSprite;
        bool flipHorizontal = drawnFlip.IsDrawnFlippedHorizontally;
        bool flipVertical = drawnFlip.IsDrawnFlippedVertically;

        float width = sprite.Width;
        float height = sprite.Height;
        Vector2 origin = new Vector2(sprite.GetAbsoluteLeft(), sprite.GetAbsoluteTop());
        // Gum turns counterclockwise, so the sprite's local axes point along these in the y-down world.
        double radians = sprite.GetAbsoluteRotation() * Math.PI / 180;
        Vector2 axisX = new Vector2((float)Math.Cos(radians), -(float)Math.Sin(radians));
        Vector2 axisY = new Vector2((float)Math.Sin(radians), (float)Math.Cos(radians));
        Color tint = ContainerAlpha.ApplyTo(gumSprite.Color).ToXNA();

        ShapeRenderer.Self.EnsureSampler(GetSamplerState(managers as SystemManagers, gumSprite.Wrap));
        ShapeBatch sb = ShapeRenderer.Self.ShapeBatch;
        Span<RadialFillPiece> pieces = stackalloc RadialFillPiece[4];
        pieces = pieces.Slice(0, RadialFillGeometry.GetPieces(fillAmount, pieces));

        if (global::RenderingLibrary.Graphics.Renderer.NormalBlendState.ColorSourceBlend != Gum.Blend.SourceAlpha)
        {
            DrawPieces(pieces, Color.FromNonPremultiplied(tint.R, tint.G, tint.B, tint.A));
            return;
        }

        // The mask keeps the texture's and the tint's alpha and the cut. What it cuts is opaque: over black, the
        // straight color comes out as it is, and the mask then multiplies it by the alpha once.
        sb.PushMask();
        DrawPieces(pieces, new Color(Color.White, tint.A));
        sb.ApplyMask();
        sb.FillRectangle(origin + ((axisX * width) + (axisY * height) - new Vector2(width, height)) / 2,
            new Vector2(width, height), Color.Black, rotation: (float)-radians, aaSize: 0);
        DrawPieces(stackalloc RadialFillPiece[] { new RadialFillPiece(0, 0, 1, 1, hasCut: false, cutAngleDegrees: 0) },
            new Color(tint, 255));
        sb.PopMask();

        void DrawPieces(ReadOnlySpan<RadialFillPiece> pieces, Color color)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                RadialFillPiece piece = pieces[i];
                if (piece.HasCut)
                {
                    SetCut(sb, piece.CutAngleDegrees, origin, axisX * width, axisY * height);
                }

                Vector2 pieceOrigin = origin + (axisX * (piece.Left * width)) + (axisY * (piece.Top * height));
                Vector2 pieceX = axisX * (piece.Width * width);
                Vector2 pieceY = axisY * (piece.Height * height);
                ExtendedMatrix3x2 world = new ExtendedMatrix3x2(pieceX.X, pieceX.Y, pieceY.X, pieceY.Y, pieceOrigin.X, pieceOrigin.Y);

                // A flipped sprite reads its source mirrored, so a piece on the left reads the source's right.
                float sourceLeft = flipHorizontal
                    ? source.X + (source.Width * (1 - piece.Left))
                    : source.X + (source.Width * piece.Left);
                float sourceTop = flipVertical
                    ? source.Y + (source.Height * (1 - piece.Top))
                    : source.Y + (source.Height * piece.Top);
                ExtendedMatrix3x2 sourceMatrix = new ExtendedMatrix3x2(
                    (flipHorizontal ? -1 : 1) * source.Width * piece.Width, 0,
                    0, (flipVertical ? -1 : 1) * source.Height * piece.Height,
                    sourceLeft, sourceTop);

                sb.Draw(texture, world, sourceMatrix, color);

                if (piece.HasCut)
                {
                    sb.SetClipRect(null);
                }
            }
        }
    }

    // Clips to the half of the world on the swept side of the hand, a line through the box's center.
    private static void SetCut(ShapeBatch sb, float cutAngleDegrees, Vector2 origin, Vector2 boxX, Vector2 boxY)
    {
        System.Numerics.Vector2 fraction = RadialFillGeometry.GetDirection(cutAngleDegrees);
        Vector2 hand = (boxX * fraction.X) + (boxY * fraction.Y);
        hand.Normalize();
        // Swept points are counterclockwise of the hand on screen.
        Vector2 sweptSide = new Vector2(hand.Y, -hand.X);
        Vector2 center = origin + ((boxX + boxY) / 2);

        // A square far larger than the box with one edge on the hand.
        float size = 4 * (boxX.Length() + boxY.Length());
        Vector2 clipCenter = center + (sweptSide * (size / 2));
        float rotation = (float)Math.Atan2(hand.Y, hand.X);
        sb.SetClipRect(new ExtendedRectangleF(clipCenter.X - (size / 2), clipCenter.Y - (size / 2), size, size),
            rounding: 0, rotation: rotation);
    }
}
