using Gum.ProjectServices.FontGeneration;
using KernSmith.Output;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>Makes canvas fonts with KernSmith, as the project's own fonts are made.</summary>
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
    public Task<RasterizedCanvasFont> Rasterize(BmfcSave font, int maxPageSize) => Task.Run(() =>
    {
        BmFontResult result = _generator.GenerateInMemory(font, maxPageSize);
        return new RasterizedCanvasFont(
            result.Pages.Select(page => new RasterizedCanvasFontPage(page.Width, page.Height, page.GetRgbaPixelData())).ToArray(),
            result.FntText,
            font.HasDropshadow ? result.GetVariantFntText("shadow") : null);
    });

    /// <inheritdoc/>
    public ICanvasFontUpload BeginUpload(RasterizedCanvasFont font) => new Upload(_graphicsDevice, font);

    private sealed class Upload : ICanvasFontUpload
    {
        private readonly GraphicsDevice _graphicsDevice;
        private readonly RasterizedCanvasFont _font;
        private readonly List<Texture2D> _textures;
        private int _page;
        private int _row;
        private bool _isFinished;

        public Upload(GraphicsDevice graphicsDevice, RasterizedCanvasFont font)
        {
            _graphicsDevice = graphicsDevice;
            _font = font;
            _textures = new List<Texture2D>();
        }

        /// <inheritdoc/>
        public bool IsDone => _page == _font.Pages.Count;

        /// <inheritdoc/>
        public long Copy(long maxBytes)
        {
            long copied = 0;
            do
            {
                RasterizedCanvasFontPage page = _font.Pages[_page];
                if (_row == 0)
                {
                    _textures.Add(new Texture2D(_graphicsDevice, page.Width, page.Height, false, SurfaceFormat.Color));
                }
                int rowBytes = page.Width * 4;
                int rows = (int)Math.Clamp((maxBytes - copied) / rowBytes, 1, page.Height - _row);
                _textures[_page].SetData(0, new Rectangle(0, _row, page.Width, rows), page.Pixels, _row * rowBytes, rows * rowBytes);
                copied += rows * rowBytes;
                _row += rows;
                if (_row == page.Height)
                {
                    _row = 0;
                    _page++;
                }
            }
            while (!IsDone && copied < maxBytes);
            return copied;
        }

        /// <inheritdoc/>
        public BitmapFont Finish()
        {
            Texture2D[] pages = _textures.ToArray();
            BitmapFont bitmapFont = new BitmapFont(pages, _font.Fnt, ownsTextures: true, isOutlineBlack: true);
            if (_font.ShadowFnt != null)
            {
                bitmapFont.ShadowFont = new BitmapFont(pages, _font.ShadowFnt, ownsTextures: false, isOutlineBlack: false);
            }
            _isFinished = true;
            return bitmapFont;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!_isFinished)
            {
                _textures.ForEach(texture => texture.Dispose());
            }
        }
    }
}
