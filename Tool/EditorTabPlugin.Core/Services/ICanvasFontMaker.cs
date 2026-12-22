using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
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

/// <summary>Makes the fonts <see cref="CanvasZoomFontCache"/> keeps, in two steps so only the short one runs on the UI thread.</summary>
internal interface ICanvasFontMaker
{
    /// <summary>Draws the font's letters on a background thread. Writes no file.</summary>
    Task<RasterizedCanvasFont> Rasterize(BmfcSave font);

    /// <summary>Copies the pages to the graphics device. Runs on the UI thread. The font owns its textures.</summary>
    BitmapFont Upload(RasterizedCanvasFont font);
}
