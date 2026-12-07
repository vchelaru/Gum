using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests.V3.Fonts;

/// <summary>
/// Font resolution checks every texture page of a resolved font for disposal: always on a cached custom .fnt, and
/// under FULL_DIAGNOSTICS on every baked font request.
/// </summary>
public class FontDisposedTextureCheckTests
{
    [Fact]
    public void HasDisposedTexture_WithLivePages_ReturnsFalseWithoutAllocating()
    {
        BitmapFont font = CreateFont(CreateTexture(), CreateTexture());
        bool result = true;

        AllocationResult allocation = AllocationMeasurer.Measure(
            () => result = CustomSetPropertyOnRenderable.HasDisposedTexture(font),
            warmupIterations: 50,
            measuredIterations: 500);

        result.ShouldBeFalse();
        allocation.TotalBytes.ShouldBe(0);
    }

    [Fact]
    public void HasDisposedTexture_WithADisposedLastPage_ReturnsTrue()
    {
        Texture2D disposedTexture = CreateTexture();
        disposedTexture.Dispose();
        BitmapFont font = CreateFont(CreateTexture(), disposedTexture);

        CustomSetPropertyOnRenderable.HasDisposedTexture(font).ShouldBeTrue();
    }

    [Fact]
    public void HasDisposedTexture_WithAMissingPage_ReturnsFalse()
    {
        BitmapFont font = CreateFont(new Texture2D?[] { null });

        CustomSetPropertyOnRenderable.HasDisposedTexture(font).ShouldBeFalse();
    }

    private static Texture2D CreateTexture() =>
        (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));

    private static BitmapFont CreateFont(params Texture2D?[] pages)
    {
        string data =
            "info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
            $"common lineHeight=12 base=10 scaleW=256 scaleH=256 pages={pages.Length} packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
            "chars count=1\n" +
            "char id=65 x=10 y=0 width=8 height=10 xoffset=1 yoffset=0 xadvance=10 page=0 chnl=15\n";

        return new BitmapFont(pages, data, ownsTextures: false);
    }
}
