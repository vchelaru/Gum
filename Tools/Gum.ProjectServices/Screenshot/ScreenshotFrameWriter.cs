using Gum.Wireframe;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// The part of a screenshot every backend shares: renders the element once, or once per frame of an animation, and
/// writes the pixels as a PNG, an animated GIF, or a folder of numbered PNGs. The backend only draws.
/// </summary>
public static class ScreenshotFrameWriter
{
    /// <summary>The frame rate used when the request does not set one.</summary>
    public const int DefaultFramesPerSecond = 20;

    /// <summary>
    /// The highest frame rate a GIF plays back: GIF delays are whole hundredths of a second, and browsers slow any
    /// delay under 2 to 10.
    /// </summary>
    public const int MaxFramesPerSecond = 50;

    /// <summary>
    /// Whether <paramref name="outputPath"/> names a folder (no extension) rather than a file.
    /// </summary>
    public static bool IsFolderOutput(string outputPath) =>
        outputPath.EndsWith('/') || outputPath.EndsWith('\\') || !Path.HasExtension(outputPath);

    /// <summary>
    /// Whether <paramref name="outputPath"/> can receive an animation: a .gif file or a folder.
    /// </summary>
    public static bool IsAnimationOutput(string outputPath) =>
        IsFolderOutput(outputPath) || string.Equals(Path.GetExtension(outputPath), ".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The times, in seconds, at which an animation <paramref name="length"/> seconds long is sampled: every
    /// 1/<paramref name="framesPerSecond"/> second, so a looping animation gets <c>length * framesPerSecond</c>
    /// frames and its last frame leads back into its first. A non-looping animation also gets a frame at its end.
    /// </summary>
    public static IReadOnlyList<double> GetFrameTimes(double length, bool loops, int framesPerSecond)
    {
        int count = Math.Max(1, (int)Math.Round(length * framesPerSecond));
        List<double> times = new List<double>(count + 1);
        for (int i = 0; i < count; i++)
        {
            times.Add((double)i / framesPerSecond);
        }
        if (!loops && length > 0)
        {
            times.Add(length);
        }
        return times;
    }

    /// <summary>
    /// Renders <paramref name="element"/> through <paramref name="renderFrame"/> and writes the result to the
    /// request's output path. A <see cref="ScreenshotRequest.LayoutOnly"/> request gets the layout instead.
    /// </summary>
    /// <param name="request">The request being served.</param>
    /// <param name="element">The loaded, laid-out element.</param>
    /// <param name="width">Width of each rendered frame.</param>
    /// <param name="height">Height of each rendered frame.</param>
    /// <param name="renderFrame">
    /// Draws the element as it is now and returns its pixels: straight-alpha RGBA, top row first, already made
    /// opaque when the request has a background color.
    /// </param>
    /// <param name="getPolygonPoints">
    /// The points of an object that draws a polygon, or null for any other object. Each backend has its own polygon.
    /// </param>
    public static ScreenshotResult Write(
        ScreenshotRequest request, GraphicalUiElement element, int width, int height,
        Func<GraphicalUiElement, IReadOnlyList<Vector2>?> getPolygonPoints, Func<byte[]> renderFrame)
    {
        if (request.LayoutOnly)
        {
            return ScreenshotResult.LaidOut(ElementLayout.Read(request.ElementName, element, getPolygonPoints));
        }

        int scale = request.Scale;
        if (request.AnimationName == null)
        {
            byte[] pixels = renderFrame();
            string outputPath = request.PrepareOutputPath();
            WritePng(outputPath, PngUpscaler.Scale(pixels, width, height, scale), width * scale, height * scale);
            return ScreenshotResult.Succeeded(outputPath);
        }

        Gum.StateAnimation.Runtime.AnimationRuntime? animation = element.GetAnimation(request.AnimationName);
        if (animation == null)
        {
            List<string> names = element.Animations?.Select(item => item.Name ?? "").ToList() ?? new List<string>();
            string available = names.Count == 0
                ? "It has no animations."
                : $"Its animations: {string.Join(", ", names)}.";
            return ScreenshotResult.Failed(
                $"\"{request.ElementName}\" has no animation named \"{request.AnimationName}\". {available}");
        }

        List<byte[]> frames = new List<byte[]>();
        foreach (double time in GetFrameTimes(animation.Length, animation.Loops, request.FramesPerSecond))
        {
            element.ApplyAnimation(animation, time);
            element.UpdateLayout();
            frames.Add(PngUpscaler.Scale(renderFrame(), width, height, scale));
        }

        int outputWidth = width * scale;
        int outputHeight = height * scale;
        if (IsFolderOutput(request.OutputPath))
        {
            string folder = Path.GetFullPath(request.OutputPath);
            Directory.CreateDirectory(folder);
            int digits = Math.Max(3, (frames.Count - 1).ToString().Length);
            for (int i = 0; i < frames.Count; i++)
            {
                string name = $"{request.AnimationName}_{i.ToString().PadLeft(digits, '0')}.png";
                WritePng(Path.Combine(folder, name), frames[i], outputWidth, outputHeight);
            }
            return ScreenshotResult.Succeeded(folder);
        }

        string gifPath = request.PrepareOutputPath();
        using (FileStream stream = File.Create(gifPath))
        {
            GifWriter.Write(stream, outputWidth, outputHeight, frames, request.FramesPerSecond);
        }
        return ScreenshotResult.Succeeded(gifPath);
    }

    private static void WritePng(string path, byte[] rgba, int width, int height)
    {
        using SKBitmap bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
        using SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream stream = File.Create(path);
        png.SaveTo(stream);
    }
}
