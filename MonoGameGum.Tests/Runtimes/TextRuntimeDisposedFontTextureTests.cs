using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Runtime.CompilerServices;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Gum caches fonts, but another system (such as FlatRedBall) can dispose their page textures. A cached custom .fnt
/// reloads its pages when one is disposed, and under FULL_DIAGNOSTICS a baked font with a disposed page throws.
/// </summary>
public class TextRuntimeDisposedFontTextureTests : BaseTestClass
{
    private const string OnePageFntData =
        "info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
        "common lineHeight=12 base=10 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
        "chars count=1\n" +
        "char id=65 x=10 y=0 width=8 height=10 xoffset=1 yoffset=0 xadvance=10 page=0 chnl=15\n";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CustomFontFile_CachedFont_ReloadsItsPagesOnlyWhenOneIsDisposed(bool isPageDisposed)
    {
        string fontFile = $"Fonts/Reload_{Guid.NewGuid():N}.fnt";
        const string pageName = "Fonts/Reload_0.png";
        Texture2D originalPage = CreateTexture();
        if (isPageDisposed)
        {
            originalPage.Dispose();
        }
        Texture2D reloadedPage = CreateTexture();
        BitmapFont cachedFont = new BitmapFont(new Texture2D?[] { originalPage }, OnePageFntData, ownsTextures: false);
        cachedFont.mTextureNames[0] = pageName;
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(pageName)).Returns(reloadedPage);
        LoaderManager.Self.ContentLoader = loader.Object;
        string cacheKey = FileManager.Standardize(fontFile, preserveCase: true, makeAbsolute: true);
        LoaderManager.Self.AddDisposable(cacheKey, cachedFont);

        try
        {
            TextRuntime text = new();
            text.UseCustomFont = true;
            text.CustomFontFile = fontFile;

            ((Text)text.RenderableComponent!).BitmapFont.ShouldBeSameAs(cachedFont);
            cachedFont.Textures[0].ShouldBeSameAs(isPageDisposed ? reloadedPage : originalPage);
        }
        finally
        {
            LoaderManager.Self.Dispose(cacheKey);
        }
    }

#if FULL_DIAGNOSTICS
    [Fact]
    public void Font_ResolvingAFontWithADisposedLaterPage_Throws()
    {
        string embeddedKey = "EmbeddedResource.MonoGameGum.Content." + FileManager.RemovePath(
            BmfcSave.GetFontCacheFileNameFor(18, "Arial", 0, true, isBold: true, isItalic: true));
        // The assembly's stub fonts are gone once an earlier test's teardown has cleared the cache.
        IDisposable? originalFont = LoaderManager.Self.GetDisposable(embeddedKey);
        Texture2D disposedPage = CreateTexture();
        disposedPage.Dispose();
        BitmapFont fontWithDisposedPage = new BitmapFont(
            new Texture2D?[] { CreateTexture(), disposedPage }, OnePageFntData, ownsTextures: false);
        LoaderManager.Self.AddDisposable(embeddedKey, fontWithDisposedPage, LoaderManager.ExistingContentBehavior.Replace);

        try
        {
            TextRuntime text = new();
            text.Font = "Arial";
            text.FontSize = 18;
            text.IsBold = true;

            InvalidOperationException exception = Should.Throw<InvalidOperationException>(() => text.IsItalic = true);

            exception.Message.ShouldContain("disposed texture");
        }
        finally
        {
            if (originalFont != null)
            {
                LoaderManager.Self.AddDisposable(embeddedKey, originalFont, LoaderManager.ExistingContentBehavior.Replace);
            }
            else
            {
                LoaderManager.Self.Dispose(embeddedKey);
            }
        }
    }
#endif

    private static Texture2D CreateTexture() =>
        (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
}
