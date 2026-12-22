using Gum.ProjectServices.FontGeneration;
using KernSmith.Output;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System.Linq;
using System.Threading.Tasks;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Makes canvas fonts with KernSmith, whichever generator the project's own fonts use: bmfont.exe would need a
/// file and a process per font.
/// </summary>
internal sealed class KernSmithCanvasFontMaker : ICanvasFontMaker
{
    private readonly GraphicsDevice _graphicsDevice;
    private readonly KernSmithFileGenerator _generator;

    public KernSmithCanvasFontMaker(GraphicsDevice graphicsDevice)
    {
        _graphicsDevice = graphicsDevice;
        _generator = new KernSmithFileGenerator();
    }

    /// <inheritdoc/>
    public Task<RasterizedCanvasFont> Rasterize(BmfcSave font) => Task.Run(() =>
    {
        BmFontResult result = _generator.GenerateInMemory(font);
        return new RasterizedCanvasFont(
            result.Pages.Select(page => new RasterizedCanvasFontPage(page.Width, page.Height, page.GetRgbaPixelData())).ToArray(),
            result.FntText,
            font.HasDropshadow ? result.GetVariantFntText("shadow") : null);
    });

    /// <inheritdoc/>
    public BitmapFont Upload(RasterizedCanvasFont font)
    {
        Texture2D[] pages = font.Pages.Select(page =>
        {
            Texture2D texture = new Texture2D(_graphicsDevice, page.Width, page.Height, false, SurfaceFormat.Color);
            texture.SetData(page.Pixels);
            return texture;
        }).ToArray();
        BitmapFont bitmapFont = new BitmapFont(pages, font.Fnt);
        if (font.ShadowFnt != null)
        {
            bitmapFont.ShadowFont = new BitmapFont(pages, font.ShadowFnt, ownsTextures: false);
        }
        return bitmapFont;
    }
}
