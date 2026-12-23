using System;
using System.IO;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using ToolsUtilities;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;
using static MonoGameGum.IntegrationTests.MonoGameGum.Rendering.AlphaModeRenderHarness;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// The pixels a registered <see cref="IImageDecoder"/> returns are what a Sprite or NineSlice with a Custom
/// texture rect draws, on the straight-alpha pipeline and on the premultiplied one.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class DecodedImageSpriteRenderTests : BaseTestClass
{
    private const int ElementX = 10;
    private const int ElementY = 8;

    private static readonly XnaColor Red = new((byte)255, (byte)0, (byte)0, (byte)255);
    private static readonly XnaColor HalfBlue = new((byte)0, (byte)0, (byte)255, (byte)128);

    public override void Dispose()
    {
        LoaderManager.Self.ImageDecoders.Clear();
        Renderer.UsePremultipliedAlpha = false;
        base.Dispose();
    }

    /// <summary>Decodes any .fake file as 4x2 straight-alpha pixels: opaque red on the left half, half transparent blue on the right.</summary>
    private sealed class FakeDecoder : IImageDecoder
    {
        public bool TryDecode(string fileName, Stream stream, out DecodedImage? image)
        {
            image = null;
            if (!fileName.EndsWith(".fake"))
            {
                return false;
            }
            byte[] rgba = new byte[4 * 2 * 4];
            for (int i = 0; i < 8; i++)
            {
                XnaColor texel = i % 4 < 2 ? Red : HalfBlue;
                rgba[i * 4] = texel.R;
                rgba[i * 4 + 1] = texel.G;
                rgba[i * 4 + 2] = texel.B;
                rgba[i * 4 + 3] = texel.A;
            }
            image = new DecodedImage(rgba, 4, 2);
            return true;
        }
    }

    private static XnaColor[] RenderDecoded(bool premultiplied, Func<GraphicalUiElement> create) =>
        Render(premultiplied, 1, 1, new[] { XnaColor.White }, _ =>
        {
            LoaderManager.Self.ImageDecoders.Add(new FakeDecoder());
            Func<string, Stream>? before = FileManager.CustomGetStreamFromFile;
            FileManager.CustomGetStreamFromFile = path => path.EndsWith("img.fake") ? new MemoryStream(new byte[] { 1 }) : before!(path);
            GraphicalUiElement element = create();
            element.X = ElementX;
            element.Y = ElementY;
            element.WidthUnits = DimensionUnitType.Absolute;
            element.HeightUnits = DimensionUnitType.Absolute;
            return element;
        });

    // Every pixel: the texel columns inside the element, the backdrop everywhere else.
    private static void ShouldShowColumns(XnaColor[] pixels, params XnaColor[] columns)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            int column = i % Width - ElementX;
            int row = i / Width - ElementY;
            bool isInside = column >= 0 && column < columns.Length && row is 0 or 1;
            XnaColor expected = isInside ? columns[column] : XnaColor.Transparent;
            MaxChannelDifference(pixels[i], Expected(expected, Variant.Plain)).ShouldBeLessThanOrEqualTo(3,
                $"column {column}, row {row}: got {pixels[i]}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sprite_FromARegisteredDecoder_DrawsTheDecodedPixels(bool premultiplied)
    {
        XnaColor[] pixels = RenderDecoded(premultiplied, () =>
        {
            SpriteRuntime sprite = new();
            sprite.SourceFileName = "img.fake";
            sprite.TextureAddress = TextureAddress.Custom;
            sprite.TextureLeft = 2;
            sprite.TextureWidth = 2;
            sprite.TextureHeight = 2;
            sprite.Width = 2;
            sprite.Height = 2;
            return sprite;
        });

        ShouldShowColumns(pixels, HalfBlue, HalfBlue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NineSlice_FromARegisteredDecoder_DrawsTheDecodedRect(bool premultiplied)
    {
        XnaColor[] pixels = RenderDecoded(premultiplied, () =>
        {
            NineSliceRuntime nineSlice = new();
            nineSlice.SourceFileName = "img.fake";
            nineSlice.TextureAddress = TextureAddress.Custom;
            nineSlice.TextureLeft = 1;
            nineSlice.TextureWidth = 3;
            nineSlice.TextureHeight = 2;
            nineSlice.CustomFrameTextureCoordinateWidth = 1;
            nineSlice.Width = 5;
            nineSlice.Height = 2;
            return nineSlice;
        });

        // The rect is one red texel then two blue ones; its middle texel stretches over three pixels.
        ShouldShowColumns(pixels, Red, HalfBlue, HalfBlue, HalfBlue, HalfBlue);
    }
}
