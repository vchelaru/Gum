using System;
using KernSmith;
using KernSmith.Gum;
using KernSmith.Rasterizer;
using KernSmith.Output;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Renderables;

/// <summary>
/// KernSmith's default backend (FreeType) is native code and cannot run in the browser, so with no backend argument the
/// browser uses StbTrueType, which every KernSmith package references (#9366). <see cref="GumFontGenerator.IsBrowserPlatform"/>
/// stands in for <see cref="OperatingSystem.IsBrowser"/>, which a desktop test run never sees as true.
/// </summary>
public class GumFontGeneratorBrowserDefaultTests : IDisposable
{
    private readonly Func<bool> _previousIsBrowserPlatform = GumFontGenerator.IsBrowserPlatform;
    private readonly Func<bool> _previousIsFreeTypeAvailable = GumFontGenerator.IsFreeTypeAvailable;
    private readonly Func<string, FontGeneratorOptions, BmFontResult> _previousGenerateFromSystem = GumFontGenerator.GenerateFromSystem;

    public void Dispose()
    {
        GumFontGenerator.IsBrowserPlatform = _previousIsBrowserPlatform;
        GumFontGenerator.IsFreeTypeAvailable = _previousIsFreeTypeAvailable;
        GumFontGenerator.GenerateFromSystem = _previousGenerateFromSystem;
    }

    [Fact]
    public void IsFreeTypeAvailable_WhereThePackageShipsFreeType_IsTrue()
    {
        GumFontGenerator.IsFreeTypeAvailable().ShouldBeTrue();
    }

    [Fact]
    public void Generate_WhereFreeTypeDoesNotLoad_RasterizesThroughStbTrueType()
    {
        GumFontGenerator.IsFreeTypeAvailable = () => false;
        RasterizerBackend? usedBackend = null;
        GumFontGenerator.GenerateFromSystem = (name, options) =>
        {
            usedBackend = options.Backend;
            return _previousGenerateFromSystem(name, options);
        };

        BmFontResult result = GumFontGenerator.Generate(new BmfcSave { FontName = "Arial", FontSize = 18, Ranges = "65" });

        usedBackend.ShouldBe(RasterizerBackend.StbTrueType);
        GumFontGenerator.SelectBackend().ShouldBe(RasterizerBackend.StbTrueType);
        result.Model.Characters.ShouldContain(character => character.Id == 'A');
    }

    [Fact]
    public void SelectBackend_OffBrowser_ReturnsNullForThePlatformDefault()
    {
        GumFontGenerator.IsBrowserPlatform = () => false;

        GumFontGenerator.SelectBackend().ShouldBeNull();
    }

    [Fact]
    public void SelectBackend_InTheBrowser_ReturnsStbTrueType()
    {
        GumFontGenerator.IsBrowserPlatform = () => true;

        GumFontGenerator.SelectBackend().ShouldBe(RasterizerBackend.StbTrueType);
    }

    [Fact]
    public void Generate_InTheBrowserWithNoBackend_RasterizesThroughStbTrueType()
    {
        GumFontGenerator.IsBrowserPlatform = () => true;
        // On desktop FreeType rasterizes too, so the backend handed to KernSmith is what shows the browser default.
        RasterizerBackend? usedBackend = null;
        GumFontGenerator.GenerateFromSystem = (name, options) =>
        {
            usedBackend = options.Backend;
            return _previousGenerateFromSystem(name, options);
        };

        BmFontResult result = GumFontGenerator.Generate(new BmfcSave { FontName = "Arial", FontSize = 18, Ranges = "65" });

        usedBackend.ShouldBe(RasterizerBackend.StbTrueType);
        result.Model.Characters.ShouldContain(character => character.Id == 'A');
    }

    [Fact]
    public void Generate_WithExplicitStbTrueType_RasterizesWithNoExtraPackage()
    {
        BmFontResult result = GumFontGenerator.Generate(
            new BmfcSave { FontName = "Arial", FontSize = 18, Ranges = "65" }, RasterizerBackend.StbTrueType);

        result.Model.Characters.ShouldContain(character => character.Id == 'A');
    }
}
