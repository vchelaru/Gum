#nullable enable

namespace RenderingLibrary.Graphics;

/// <summary>
/// A trimmed atlas frame (TexturePacker, Aseprite, libGDX): the packed pixels had their transparent border
/// cut off, and this says how big the frame was before and where the packed pixels sat in it. Whole texels,
/// top-left origin, Y down. Built from an animation frame's OriginalWidth/OriginalHeight/TrimX/TrimY.
/// </summary>
internal readonly struct FrameTrim
{
    /// <summary>The untrimmed frame's width in texels.</summary>
    public int OriginalWidth { get; }

    /// <summary>The untrimmed frame's height in texels.</summary>
    public int OriginalHeight { get; }

    /// <summary>Texels from the original frame's left edge to the packed pixels' left edge.</summary>
    public int TrimX { get; }

    /// <summary>Texels from the original frame's top edge to the packed pixels' top edge (Y down).</summary>
    public int TrimY { get; }

    FrameTrim(int originalWidth, int originalHeight, int trimX, int trimY)
    {
        OriginalWidth = originalWidth;
        OriginalHeight = originalHeight;
        TrimX = trimX;
        TrimY = trimY;
    }

    /// <summary>
    /// Builds the trim when all four values are set and the original size is positive. A partial set is
    /// ignored, as FlatRedBall2 specifies, so the frame draws and lays out untrimmed.
    /// </summary>
    public static bool TryCreate(int? originalWidth, int? originalHeight, int? trimX, int? trimY, out FrameTrim trim)
    {
        if (originalWidth > 0 && originalHeight > 0 && trimX.HasValue && trimY.HasValue)
        {
            trim = new FrameTrim(originalWidth.Value, originalHeight.Value, trimX.Value, trimY.Value);
            return true;
        }
        trim = default;
        return false;
    }

    /// <summary>
    /// Where the packed pixels are drawn inside a box laid out at the original size, in the box's own
    /// unrotated space (top-left origin, Y down). Scales by box size over original size, so the packed pixels
    /// grow with the box. A horizontal or vertical flip mirrors the offset within the frame
    /// (original - trim - packed), and a diagonal flip then transposes it, the order the Sprite draws in.
    /// </summary>
    /// <param name="packedWidth">The packed region's width in texels (the frame's source rectangle).</param>
    /// <param name="packedHeight">The packed region's height in texels.</param>
    /// <param name="boxWidth">The sprite's width, laid out from the original size.</param>
    /// <param name="boxHeight">The sprite's height, laid out from the original size.</param>
    /// <param name="flipHorizontal">Whether the texture is drawn mirrored horizontally.</param>
    /// <param name="flipVertical">Whether the texture is drawn mirrored vertically.</param>
    /// <param name="flipDiagonal">Whether the texture is drawn transposed, after the other flips.</param>
    public (float X, float Y, float Width, float Height) GetDrawRectangle(float packedWidth, float packedHeight,
        float boxWidth, float boxHeight, bool flipHorizontal, bool flipVertical, bool flipDiagonal)
    {
        float left = flipHorizontal ? OriginalWidth - TrimX - packedWidth : TrimX;
        float top = flipVertical ? OriginalHeight - TrimY - packedHeight : TrimY;
        float width = packedWidth;
        float height = packedHeight;
        float frameWidth = OriginalWidth;
        float frameHeight = OriginalHeight;

        if (flipDiagonal)
        {
            (left, top) = (top, left);
            (width, height) = (height, width);
            (frameWidth, frameHeight) = (frameHeight, frameWidth);
        }

        float scaleX = boxWidth / frameWidth;
        float scaleY = boxHeight / frameHeight;
        return (left * scaleX, top * scaleY, width * scaleX, height * scaleY);
    }

    /// <summary>
    /// Turns an offset in a box's own space (Y down) into screen space for a box rotated by
    /// <paramref name="rotationDegrees"/> (Gum's counter-clockwise rotation), the same convention as an
    /// animation frame's RelativeX/RelativeY offset.
    /// </summary>
    public static (float X, float Y) RotateLocalOffset(float x, float y, float rotationDegrees)
    {
        if (rotationDegrees == 0)
        {
            return (x, y);
        }
        double radians = rotationDegrees * System.Math.PI / 180.0;
        float cos = (float)System.Math.Cos(radians);
        float sin = (float)System.Math.Sin(radians);
        return (x * cos + y * sin, -x * sin + y * cos);
    }
}

/// <summary>
/// A renderable that can show a trimmed atlas frame. Layout reads the untrimmed size from it, so
/// PercentageOfSourceFile and MaintainFileAspectRatio size the element as if the frame were not trimmed.
/// </summary>
internal interface ITrimmedFrameSource
{
    /// <summary>The trim of the frame currently shown, or false when it is not trimmed or the trim does not apply.</summary>
    bool TryGetFrameTrim(out FrameTrim trim);
}
