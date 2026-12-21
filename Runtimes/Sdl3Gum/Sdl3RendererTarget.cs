#if SDL3
#nullable enable

using SkiaGameRendering;
using SkiaGum.Helpers;
using SkiaSharp;
using System;

namespace Gum;

/// <summary>
/// The render target <see cref="GumService"/> draws into on an SDL_Renderer, as <see cref="SkiaTargetHolder{TTarget}"/>
/// sees it. <see cref="End"/> finishes Skia's pass; the service then draws <see cref="Texture"/> with SDL_RenderTexture.
/// </summary>
internal interface ISdl3RendererTarget : ISkiaHostTarget
{
    /// <summary>The SDL_Texture* holding the frame (premultiplied alpha, premultiplied blend mode).</summary>
    IntPtr Texture { get; }

    /// <summary>Ends the pass; the texture is ready to draw.</summary>
    void End();
}

/// <summary>A SkiaGameRendering SDL_Renderer <see cref="SkiaRenderTarget2D"/> as an <see cref="ISdl3RendererTarget"/>.</summary>
internal sealed class Sdl3RendererTarget : ISdl3RendererTarget
{
    private readonly SkiaRenderTarget2D _target;

    public Sdl3RendererTarget(SkiaSdlRendererContext context, int width, int height) =>
        _target = new SkiaRenderTarget2D(context, width, height);

    public SKCanvas Canvas => _target.Canvas;

    public IntPtr Texture => _target.Texture;

    // Begin clears the texture to transparent.
    public void Begin() => _target.Begin();

    public void End() => _target.End();

    // SDL_Renderer targets have no separate present step: ending the pass is all there is.
    public void EndWithoutDrawing() => _target.End();

    public void Dispose() => _target.Dispose();
}
#endif
