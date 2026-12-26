using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// When the canvas cannot make a font for its text scale (#9431). Making one is covered on the real canvas by
/// ZoomedTextScenarioTests.
/// </summary>
public class CanvasScaledFontMakerTests
{
    private sealed class FailingMaker : ICanvasFontMaker
    {
        public int Calls { get; private set; }

        public Task<RasterizedCanvasFont> Rasterize(BmfcSave font, int maxPageSize)
        {
            Calls++;
            return Task.FromException<RasterizedCanvasFont>(new InvalidOperationException("boom"));
        }

        public ICanvasFontUpload BeginUpload(RasterizedCanvasFont font) => throw new NotSupportedException();
    }

    private readonly FailingMaker _maker = new FailingMaker();
    private readonly List<string> _errors = new List<string>();
    private readonly BmfcSave _font = new BmfcSave { FontName = "Arial", FontSize = 22.5f };

    private CanvasScaledFontMaker Create(FontGeneratorType generator) =>
        new CanvasScaledFontMaker(_maker, () => new GumProjectSave { FontGenerator = generator }, _errors.Add);

    [Fact]
    public void Make_WhenTheFontFails_ReportsAndTriesOnce_UntilFailuresAreForgotten()
    {
        CanvasScaledFontMaker fonts = Create(FontGeneratorType.KernSmith);

        fonts.Make(_font).ShouldBeNull();
        fonts.Make(_font).ShouldBeNull();

        _maker.Calls.ShouldBe(1);
        _errors.Count.ShouldBe(1);
        _errors[0].ShouldContain("Arial 22.5 px");
        _errors[0].ShouldContain("boom");

        fonts.ForgetFailures();
        fonts.Make(_font).ShouldBeNull();
        _maker.Calls.ShouldBe(2);
    }

    [Fact]
    public void Make_WhenTheFontFileIsMissing_LeavesTheReportToTheTextsOwnFont()
    {
        _font.FontFile = "/no/such/font.ttf";
        using CapturedToolLog log = new CapturedToolLog();

        Create(FontGeneratorType.KernSmith).Make(_font).ShouldBeNull();

        _maker.Calls.ShouldBe(0);
        _errors.ShouldBeEmpty();
        log.Lines("scalefont.failed").Length.ShouldBe(1);
    }
}
