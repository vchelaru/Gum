using System;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Vector2 = System.Numerics.Vector2;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// Issue #8998: a sprite turned by whole quarter turns snaps to pixels but keeps its own width and height.
/// A size swapped at an odd quarter turn stretched every rotated font glyph along its line, so glyphs taller
/// than they are wide overlapped their neighbors.
/// </summary>
public class SpriteRendererQuarterTurnSizeTests
{
    public static TheoryData<float, DimensionSnapping, float> QuarterTurns()
    {
        TheoryData<float, DimensionSnapping, float> data = new();
        // 90.05 is within the tolerance that still snaps as a quarter turn.
        foreach (float degrees in new[] { 0f, 90, 180, 270, -90, 450, 90.05f })
        foreach (DimensionSnapping snapping in new[] { DimensionSnapping.DimensionSnapping, DimensionSnapping.SideSnapping })
        foreach (float zoom in new[] { 1f, 2 })
        {
            data.Add(degrees, snapping, zoom);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(QuarterTurns))]
    public void Draw_QuarterTurn_KeepsTheSourceWidthAndHeight(float degrees, DimensionSnapping snapping, float zoom)
    {
        // 8 wide and 7 tall, so a swap shows in both scales.
        Rectangle source = new(10, 0, 8, 7);
        Texture2D texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        SpriteRenderer spriteRenderer = new() { CurrentZoom = zoom };
        Vector2 drawnScale = default;
        spriteRenderer.DrawCommandObserver = command => drawnScale = command.Scale;
        float radians = -degrees * MathF.PI / 180;

        spriteRenderer.Draw(texture, new Vector2(40, 60), source, Color.White, radians, Vector2.Zero, new Vector2(1, 1),
            SpriteEffects.None, 0, objectRequestingChange: null!, dimensionSnapping: snapping);

        drawnScale.X.ShouldBe(1, 0.0001f);
        drawnScale.Y.ShouldBe(1, 0.0001f);
    }
}
