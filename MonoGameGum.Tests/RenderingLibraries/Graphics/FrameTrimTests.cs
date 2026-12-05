using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries.Graphics;

// The shared math every runtime's Sprite uses to place a trimmed atlas frame (#8876): where the packed
// pixels land inside the sprite's box, scaled by box size over original size and mirrored within the frame.
public class FrameTrimTests
{
    private static FrameTrim Trim(int originalWidth, int originalHeight, int trimX, int trimY)
    {
        FrameTrim.TryCreate(originalWidth, originalHeight, trimX, trimY, out FrameTrim trim).ShouldBeTrue();
        return trim;
    }

    [Theory]
    [InlineData(null, 30, 7, 5)]
    [InlineData(32, null, 7, 5)]
    [InlineData(32, 30, null, 5)]
    [InlineData(32, 30, 7, null)]
    [InlineData(0, 30, 7, 5)]
    [InlineData(32, -1, 7, 5)]
    public void TryCreate_PartialOrEmptyOriginal_ReturnsFalse(int? originalWidth, int? originalHeight, int? trimX, int? trimY)
    {
        FrameTrim.TryCreate(originalWidth, originalHeight, trimX, trimY, out _).ShouldBeFalse();
    }

    // A 32x30 original frame whose 20x10 packed pixels sat 7 texels in and 5 down, drawn into a box twice
    // its size, so every texel is 2 pixels.
    [Theory]
    [InlineData(false, false, 14, 10)]
    [InlineData(true, false, 10, 10)] // mirrored offset: 32 - 7 - 20 = 5
    [InlineData(false, true, 14, 30)] // mirrored offset: 30 - 5 - 10 = 15
    [InlineData(true, true, 10, 30)]
    public void GetDrawRectangle_OffsetScaledAndMirroredByFlips(bool flipHorizontal, bool flipVertical, float expectedX, float expectedY)
    {
        FrameTrim trim = Trim(originalWidth: 32, originalHeight: 30, trimX: 7, trimY: 5);

        var rectangle = trim.GetDrawRectangle(packedWidth: 20, packedHeight: 10, boxWidth: 64, boxHeight: 60,
            flipHorizontal, flipVertical, flipDiagonal: false);

        rectangle.ShouldBe((expectedX, expectedY, 40f, 20f));
    }

    [Fact]
    public void GetDrawRectangle_BoxAtOriginalSize_PlacesPackedPixelsAtTheTrimOffset()
    {
        FrameTrim trim = Trim(originalWidth: 32, originalHeight: 32, trimX: 6, trimY: 5);

        var rectangle = trim.GetDrawRectangle(packedWidth: 20, packedHeight: 22, boxWidth: 32, boxHeight: 32,
            flipHorizontal: false, flipVertical: false, flipDiagonal: false);

        rectangle.ShouldBe((6f, 5f, 20f, 22f));
    }

    // Transposed, the 32x30 frame is 30x32 and the packed 20x10 sits 5 in and 7 down as 10x20; the box is
    // 60x64 so a texel is still 2 pixels. Horizontal and vertical flips mirror within the frame first.
    [Theory]
    [InlineData(false, false, 10, 14)]
    [InlineData(true, false, 10, 10)]
    [InlineData(false, true, 30, 14)]
    public void GetDrawRectangle_FlipDiagonal_TransposesAfterTheFlips(bool flipHorizontal, bool flipVertical, float expectedX, float expectedY)
    {
        FrameTrim trim = Trim(originalWidth: 32, originalHeight: 30, trimX: 7, trimY: 5);

        var rectangle = trim.GetDrawRectangle(packedWidth: 20, packedHeight: 10, boxWidth: 60, boxHeight: 64,
            flipHorizontal, flipVertical, flipDiagonal: true);

        rectangle.ShouldBe((expectedX, expectedY, 20f, 40f));
    }

    // Gum rotation is counter-clockwise on a Y-down screen, the same convention as an animation frame's
    // RelativeX/Y offset: at 90 degrees the box's own +X points up and its +Y points right.
    [Theory]
    [InlineData(10, 0, 0, 10, 0)]
    [InlineData(10, 0, 90, 0, -10)]
    [InlineData(0, 10, 90, 10, 0)]
    [InlineData(10, 4, 180, -10, -4)]
    public void RotateLocalOffset_FollowsTheBoxsOwnAxes(float x, float y, float rotation, float expectedX, float expectedY)
    {
        var rotated = FrameTrim.RotateLocalOffset(x, y, rotation);

        rotated.X.ShouldBe(expectedX, tolerance: 0.0001f);
        rotated.Y.ShouldBe(expectedY, tolerance: 0.0001f);
    }
}
