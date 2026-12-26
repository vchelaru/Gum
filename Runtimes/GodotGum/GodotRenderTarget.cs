#nullable enable

using SkiaGameRendering;
using SkiaGum.Helpers;
using SkiaSharp;

namespace Gum;

/// <summary>A SkiaGameRendering Godot <see cref="SkiaRenderTarget2D"/> as an <see cref="ISkiaHostTarget"/>.</summary>
internal sealed class GodotRenderTarget : ISkiaHostTarget
{
    private readonly SkiaRenderTarget2D _target;

    public GodotRenderTarget(int width, int height) => _target = new SkiaRenderTarget2D(width, height);

    public SKCanvas Canvas => _target.Canvas;

    /// <summary>The frame, with premultiplied alpha.</summary>
    public Godot.Texture2D Texture => _target.Texture;

    // Begin clears the texture to transparent.
    public void Begin() => _target.Begin();

    // Godot draws the texture itself, so ending the pass is all there is.
    public void EndWithoutDrawing() => _target.End();

    public void Dispose() => _target.Dispose();
}
