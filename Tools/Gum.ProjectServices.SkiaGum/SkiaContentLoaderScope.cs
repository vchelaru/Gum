using RenderingLibrary.Content;
using System;

namespace Gum.ProjectServices.SkiaGum;

/// <summary>
/// Loads content with SkiaGum's loader until disposed. SkiaGum's Initialize keeps a loader that is already
/// assigned, and one left by another runtime in this process can't load Skia's images, so sprites would
/// silently not draw.
/// </summary>
internal sealed class SkiaContentLoaderScope : IDisposable
{
    private readonly IContentLoader? _previous;

    public SkiaContentLoaderScope()
    {
        _previous = LoaderManager.Self.ContentLoader;
        LoaderManager.Self.ContentLoader = new ContentLoader();
    }

    /// <summary>Puts the earlier loader back. With none, Skia's stays: Initialize assigns one only the first time.</summary>
    public void Dispose()
    {
        if (_previous != null)
        {
            LoaderManager.Self.ContentLoader = _previous;
        }
    }
}
