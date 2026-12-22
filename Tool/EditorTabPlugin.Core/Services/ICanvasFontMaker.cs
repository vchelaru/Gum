using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>One atlas page of a <see cref="RasterizedCanvasFont"/>, as RGBA bytes.</summary>
internal sealed record RasterizedCanvasFontPage(int Width, int Height, byte[] Pixels);

/// <summary>A font drawn into memory but not yet on the graphics device.</summary>
/// <param name="Pages">The atlas pages.</param>
/// <param name="Fnt">The .fnt text describing the letters.</param>
/// <param name="ShadowFnt">The .fnt text of the drop shadow's letters on the same pages, or null without one.</param>
internal sealed record RasterizedCanvasFont(IReadOnlyList<RasterizedCanvasFontPage> Pages, string Fnt, string? ShadowFnt);

/// <summary>
/// Makes the fonts <see cref="CanvasZoomFontCache"/> keeps, in steps so that the slow one is off the UI thread and the
/// others can be spread over frames.
/// </summary>
internal interface ICanvasFontMaker
{
    /// <summary>
    /// Draws the font's letters on a background thread, onto pages of at most <paramref name="maxPageSize"/> pixels a
    /// side. Writes no file.
    /// </summary>
    Task<RasterizedCanvasFont> Rasterize(BmfcSave font, int maxPageSize);

    /// <summary>Starts copying the pages to the graphics device.</summary>
    ICanvasFontUpload BeginUpload(RasterizedCanvasFont font);
}

/// <summary>
/// A font on its way to the graphics device. Used on the UI thread. Disposing it before <see cref="Finish"/> gives up
/// the font.
/// </summary>
internal interface ICanvasFontUpload : IDisposable
{
    /// <summary>Whether every page is copied.</summary>
    bool IsDone { get; }

    /// <summary>Copies up to <paramref name="maxBytes"/> more, but at least one row, and returns how much it was.</summary>
    long Copy(long maxBytes);

    /// <summary>Makes the font once <see cref="IsDone"/>. The font owns its textures.</summary>
    BitmapFont Finish();
}
