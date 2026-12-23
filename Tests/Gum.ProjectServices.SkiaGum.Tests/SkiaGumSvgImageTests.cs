using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Screenshot;
using Gum.ProjectServices.SvgExport;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;
using Svg.Skia;
using System.Xml.Linq;

namespace Gum.ProjectServices.SkiaGum.Tests;

/// <summary>
/// Images in an exported SVG (#9509, #9512, #9513): each is there, in the colors <c>gumcli screenshot --backend skia</c>
/// draws, and each distinct image is embedded once.
/// </summary>
public class SkiaGumSvgImageTests : IDisposable
{
    private const int CanvasWidth = 160;
    private const int CanvasHeight = 120;
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(), "GumSvgImages_" + Guid.NewGuid().ToString("N"));
    private readonly ScreenSave _screen;

    public SkiaGumSvgImageTests()
    {
        Directory.CreateDirectory(_tempDirectory);
        WriteSheet(Path.Combine(_tempDirectory, "sheet.png"));
        _screen = new ScreenSave { Name = "Screen" };
        _screen.States.Add(new StateSave { Name = "Default", ParentContainer = _screen });
    }

    public static TheoryData<string, string, (string Name, string Type, object Value)[]> ImageCases => new()
    {
        { "plain sprite", "Sprite", [] },
        { "tinted sprite", "Sprite", [("Red", "int", 255), ("Green", "int", 0), ("Blue", "int", 100)] },
        { "translucent sprite", "Sprite", [("Alpha", "int", 100), ("Blue", "int", 0)] },
        { "cropped sprite", "Sprite", Crop(20, 10, 40, 50) },
        { "flipped tinted sprite", "Sprite", [("FlipHorizontal", "bool", true), ("Green", "int", 60)] },
        { "wrapped sprite", "Sprite", [("Wrap", "bool", true), ("Red", "int", 90), .. Crop(-16, 32, 128, 70)] },
        { "tinted nine-slice", "NineSlice", [("Width", "float", 128f), ("Height", "float", 96f), ("Red", "int", 6), ("Green", "int", 159)] },
        { "tiled nine-slice", "NineSlice", [("Width", "float", 150f), ("Height", "float", 100f), ("IsTilingMiddleSections", "bool", true), .. Crop(0, 0, 48, 48)] },
        { "custom frame nine-slice", "NineSlice", [("Width", "float", 112f), ("Height", "float", 112f), ("CustomFrameTextureCoordinateWidth", "float?", 8f), ("Alpha", "int", 128)] },
    };

    [Theory]
    [MemberData(nameof(ImageCases))]
    public void ExportSvg_Image_ShouldMatchTheScreenshot(string name, string baseType, (string Name, string Type, object Value)[] variables)
    {
        AddInstance("Image", baseType, [("SourceFile", "string", "sheet.png"), ("X", "float", 4f), ("Y", "float", 4f), .. variables]);

        XElement svg = Export();

        CountImages(svg).ShouldBe(1, name);
        ShouldMatchScreenshot(name);
    }

    // Browsers ignore a fill on an image, so the color has to be in a filter that covers the image.
    [Theory]
    [InlineData("Sprite", ColorOperation.Modulate, "1 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 1 0")]
    [InlineData("NineSlice", ColorOperation.Modulate, "1 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 1 0")]
    // The last column is an offset, which Svg.Skia reads on the wrong scale, so these two have no pixel comparison above.
    [InlineData("Sprite", ColorOperation.ColorTextureAlpha, "0 0 0 0 1 0 0 0 0 0 0 0 0 0 0 0 0 0 1 0")]
    [InlineData("Sprite", ColorOperation.Add, "1 0 0 0 1 0 1 0 0 0 0 0 1 0 0 0 0 0 1 0")]
    [InlineData("NineSlice", ColorOperation.Add, "1 0 0 0 1 0 1 0 0 0 0 0 1 0 0 0 0 0 1 0")]
    public void ExportSvg_TintedImage_ShouldCarryItsColorInAFilterAndNotAFill(
        string baseType, ColorOperation operation, string expectedMatrix)
    {
        AddInstance("Image", baseType, ("SourceFile", "string", "sheet.png"), ("ColorOperation", "ColorOperation", operation),
            ("Red", "int", 255), ("Green", "int", 0), ("Blue", "int", 0));

        XElement svg = Export();

        XElement matrix = svg.Descendants(Svg + "feColorMatrix").ShouldHaveSingleItem();
        matrix.Attribute("values")!.Value.ShouldBe(expectedMatrix);
        XElement[] uses = svg.Descendants(Svg + "use").ToArray();
        uses.ShouldNotBeEmpty();
        uses.ShouldAllBe(use => use.Attribute("fill") == null
            && use.Ancestors().Any(ancestor => (string?)ancestor.Attribute("filter") == $"url(#{matrix.Parent!.Attribute("id")!.Value})"));
    }

    [Fact]
    public void ExportSvg_ManyImagesFromOneSheet_ShouldEmbedTheSheetOnce()
    {
        for (int i = 0; i < 3; i++)
        {
            AddInstance("Panel" + i, "NineSlice", ("SourceFile", "string", "sheet.png"), ("X", "float", i * 40f),
                ("Width", "float", 100f), ("Height", "float", 100f), ("Red", "int", i * 80));
            AddInstance("Icon" + i, "Sprite", ("SourceFile", "string", "sheet.png"), ("X", "float", i * 40f), ("Y", "float", 60f), ("Green", "int", i * 80));
        }

        XElement svg = Export();

        CountImages(svg).ShouldBe(1);
        string id = svg.Descendants(Svg + "image").Single().Attribute("id")!.Value;
        svg.Descendants(Svg + "use").Count(use => use.Attribute(XLink + "href")!.Value == "#" + id).ShouldBe(3 * 9 + 3);
    }

    // Between device pixels (a rotation, a zoomed browser) two antialiased edges leave a line of background unless they add up.
    [Fact]
    public void ExportSvg_NineSlice_ShouldAddItsPiecesTogetherWithoutSeams()
    {
        AddInstance("Panel", "NineSlice", ("SourceFile", "string", "sheet.png"), ("Width", "float", 100f), ("Height", "float", 100f));

        XElement[] pieces = Export().Descendants(Svg + "svg").ToArray();

        pieces.Length.ShouldBe(9);
        pieces.ShouldAllBe(piece => (string?)piece.Attribute("style") == "mix-blend-mode:plus-lighter");
        pieces[0].Parent!.Attribute("style")!.Value.ShouldBe("isolation:isolate");
    }

    // The image keeps its place between the shapes drawn before and after it, inside the clip that cuts it.
    [Fact]
    public void ExportSvg_ClippedImageBetweenShapes_ShouldKeepItsOrderAndClip()
    {
        AddRectangle("Below", x: 0, width: 60, red: 0);
        AddInstance("Clip", "Container", ("Width", "float", 40f), ("Height", "float", 40f), ("ClipsChildren", "bool", true));
        AddInstance("Image", "Sprite", ("SourceFile", "string", "sheet.png"), ("Blue", "int", 0), ("Parent", "string", "Clip"));
        AddRectangle("Above", x: 20, width: 60, red: 255);

        Export();

        ShouldMatchScreenshot("clipped");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportSvg_TranslucentRenderTarget_ShouldMatchTheScreenshot(bool hasShader)
    {
        File.WriteAllText(Path.Combine(_tempDirectory, "Swap.sksl"),
            "uniform shader SpriteTexture; half4 main(float2 xy) { return SpriteTexture.eval(xy).gbra; }");
        AddInstance("Target", "Container", ("Width", "float", 80f), ("Height", "float", 80f), ("Alpha", "int", 100),
            ("IsRenderTarget", "bool", true), ("SourceShaderFile", "string", hasShader ? "Swap.sksl" : ""));
        AddInstance("Image", "Sprite", ("SourceFile", "string", "sheet.png"), ("Blue", "int", 0), ("Parent", "string", "Target"));

        Export();

        ShouldMatchScreenshot("render target");
    }

    // Skia's SVG canvas drops whatever is drawn in a layer.
    [Fact]
    public void ExportSvg_TextInFadedContainer_ShouldBeInAGroupWithThatOpacity()
    {
        AddInstance("Fade", "Container", ("Width", "float", 80f), ("Height", "float", 80f), ("Alpha", "int", 51));
        AddInstance("Label", "Text", ("Text", "string", "Hi"), ("Parent", "string", "Fade"));

        XElement text = Export().Descendants(Svg + "text").ShouldHaveSingleItem();

        text.Parent!.Attribute("opacity")!.Value.ShouldBe("0.2");
    }

    [Theory]
    [InlineData("Text", "text")]
    [InlineData("Sprite", "use")]
    [InlineData("Rectangle", "rect")]
    public void ExportSvg_AdditiveBlend_ShouldBeInAnAdditiveGroup(string baseType, string drawnElement)
    {
        (string Name, string Type, object Value) content = baseType switch
        {
            "Text" => ("Text", "string", "Hi"),
            "Sprite" => ("SourceFile", "string", "sheet.png"),
            _ => ("IsFilled", "bool", true),
        };
        AddInstance("Item", baseType, ("Blend", "Blend", global::Gum.RenderingLibrary.Blend.Additive), content);

        XElement svg = Export();

        XElement drawn = svg.Descendants(Svg + drawnElement).First();
        drawn.Ancestors().ShouldContain(ancestor => (string?)ancestor.Attribute("style") == "mix-blend-mode:plus-lighter");
    }

    // A rotated shape's shadow is an image filter on its paint, and Skia leaves such a shape out of the SVG.
    [Theory]
    [InlineData(0f)]
    [InlineData(15f)]
    public void ExportSvg_ShapeWithDropshadow_ShouldMatchTheScreenshot(float rotation)
    {
        AddInstance("Box", "Rectangle", ("X", "float", 20f), ("Y", "float", 40f), ("Width", "float", 60f), ("Height", "float", 40f),
            ("Rotation", "float", rotation), ("IsFilled", "bool", true), ("FillRed", "int", 255), ("FillGreen", "int", 200), ("FillBlue", "int", 0),
            ("HasDropshadow", "bool", true), ("DropshadowOffsetX", "float", 12f), ("DropshadowOffsetY", "float", 12f),
            ("DropshadowBlur", "float", 4f), ("DropshadowAlpha", "int", 255));

        XElement svg = Export();

        svg.Descendants(Svg + "feGaussianBlur").ShouldHaveSingleItem().Attribute("stdDeviation")!.Value.ShouldBe("1.6 1.6");
        ShouldMatchScreenshot("rotation " + rotation);
    }

    // The bundled font is a single regular file, so Gum draws its bold and italic synthetically (Skia writes neither).
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ExportSvg_TextWithSyntheticStyle_ShouldKeepItsWeightAndSlant(bool isBold, bool isItalic)
    {
        AddInstance("Label", "Text", ("Text", "string", "Hi"), ("IsBold", "bool", isBold), ("IsItalic", "bool", isItalic));

        XElement text = Export().Descendants(Svg + "text").ShouldHaveSingleItem();

        text.AncestorsAndSelf().Any(item => (string?)item.Attribute("font-weight") == "bold").ShouldBe(isBold);
        text.AncestorsAndSelf().Any(item => (string?)item.Attribute("font-style") == "italic").ShouldBe(isItalic);
    }

    [Fact]
    public void ExportSvg_Text_ShouldFallBackToASansSerifFont()
    {
        AddInstance("Label", "Text", ("Text", "string", "Hi"));

        XElement text = Export().Descendants(Svg + "text").ShouldHaveSingleItem();

        text.Attribute("font-family")!.Value.ShouldEndWith(", sans-serif");
    }

    [Fact]
    public void ExportSvg_TintedSvgInstance_ShouldMatchTheScreenshot()
    {
        File.WriteAllText(Path.Combine(_tempDirectory, "icon.svg"),
            """<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><rect width="40" height="40" fill="white"/><rect x="10" y="10" width="20" height="20" fill="#808080"/></svg>""");
        AddInstance("Icon", "Svg", ("SourceFile", "string", "icon.svg"), ("Width", "float", 80f), ("Height", "float", 80f),
            ("Red", "int", 255), ("Green", "int", 0), ("Blue", "int", 128), ("Alpha", "int", 128));

        Export();

        ShouldMatchScreenshot("svg instance");
    }

    private static (string, string, object)[] Crop(int left, int top, int width, int height) =>
    [
        ("TextureAddress", "TextureAddress", TextureAddress.Custom),
        ("TextureLeft", "int", left), ("TextureTop", "int", top), ("TextureWidth", "int", width), ("TextureHeight", "int", height),
    ];

    private void AddInstance(string name, string baseType, params (string Name, string Type, object Value)[] variables)
    {
        _screen.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = _screen });
        foreach ((string variable, string type, object value) in variables)
        {
            _screen.DefaultState!.Variables.Add(new VariableSave { Name = name + "." + variable, Type = type, Value = value, SetsValue = true });
        }
    }

    private void AddRectangle(string name, float x, float width, int red) => AddInstance(name, "Rectangle",
        ("X", "float", x), ("Y", "float", 10f), ("Width", "float", width), ("Height", "float", 20f),
        ("IsFilled", "bool", true), ("StrokeWidth", "float", 0f), ("FillRed", "int", red), ("FillGreen", "int", 128), ("FillBlue", "int", 255), ("FillAlpha", "int", 255));

    private string ProjectPath => Path.Combine(_tempDirectory, "Project.gumx");
    private string SvgPath => Path.Combine(_tempDirectory, "out.svg");

    private XElement Export()
    {
        GumProjectSave project = new ProjectCreator().Create(ProjectPath);
        project.DefaultCanvasWidth = CanvasWidth;
        project.DefaultCanvasHeight = CanvasHeight;
        StandardElementSave svgStandard = new StandardElementSave { Name = "Svg" };
        StateSave svgState = new StateSave { Name = "Default", ParentContainer = svgStandard };
        svgState.Variables.Add(new VariableSave { Name = "Visible", Type = "bool", Value = true, SetsValue = true });
        svgStandard.States.Add(svgState);
        project.StandardElements.Add(svgStandard);
        project.StandardElementReferences.Add(new ElementReference { Name = "Svg", ElementType = ElementType.Standard });
        project.Screens.Add(_screen);
        project.ScreenReferences.Add(new ElementReference { Name = _screen.Name, ElementType = ElementType.Screen });
        project.Save(ProjectPath, saveElements: true);

        SvgExportResult result = new SkiaGumSvgExportService().ExportSvg(new SvgExportRequest
        {
            ProjectPath = ProjectPath,
            ElementName = _screen.Name,
            OutputPath = SvgPath,
        });
        result.Success.ShouldBeTrue(result.ErrorMessage);
        return XDocument.Load(SvgPath).Root!;
    }

    private static int CountImages(XElement svg) => svg.Descendants(Svg + "image").Count();

    // Renders the SVG back to pixels and compares it with the normal render. Svg.Skia smooths images whatever the SVG
    // asks for, so only pixels inside a flat area of the screenshot are compared, and 1% may differ: at the seam of two
    // tiles the screenshot is flat but the smoothing takes in the texel next to the tile.
    private void ShouldMatchScreenshot(string name)
    {
        string screenshotPath = Path.Combine(_tempDirectory, "screenshot.png");
        ScreenshotResult result = new SkiaGumScreenshotService().TakeScreenshot(new ScreenshotRequest
        {
            ProjectPath = ProjectPath,
            ElementName = _screen.Name,
            OutputPath = screenshotPath,
        });
        result.Success.ShouldBeTrue(result.ErrorMessage);

        using SKBitmap screenshot = SKBitmap.Decode(screenshotPath);
        using SKBitmap expected = OnGray(canvas => canvas.DrawBitmap(screenshot, 0, 0, SKSamplingOptions.Default));
        using SKSvg svg = new SKSvg();
        svg.Load(SvgPath).ShouldNotBeNull();
        using SKBitmap actual = OnGray(canvas => canvas.DrawPicture(svg.Picture));

        List<string> differences = new List<string>();
        int drawnPixels = 0;
        int comparedPixels = 0;
        for (int y = 0; y < CanvasHeight; y++)
        {
            for (int x = 0; x < CanvasWidth; x++)
            {
                SKColor wanted = expected.GetPixel(x, y);
                if (!IsFlat(expected, x, y))
                {
                    continue;
                }
                comparedPixels++;
                SKColor got = actual.GetPixel(x, y);
                drawnPixels += wanted != Background ? 1 : 0;
                if (Math.Abs(wanted.Red - got.Red) > 8 || Math.Abs(wanted.Green - got.Green) > 8 || Math.Abs(wanted.Blue - got.Blue) > 8)
                {
                    differences.Add($"({x}, {y}): {wanted} in the screenshot, {got} in the SVG");
                }
            }
        }
        drawnPixels.ShouldBeGreaterThan(100, name);
        differences.Count.ShouldBeLessThan(comparedPixels / 100, name + Environment.NewLine + string.Join(Environment.NewLine, differences.Take(10)));
    }

    private static bool IsFlat(SKBitmap bitmap, int x, int y)
    {
        for (int nearX = Math.Max(0, x - 2); nearX <= Math.Min(bitmap.Width - 1, x + 2); nearX++)
        {
            for (int nearY = Math.Max(0, y - 2); nearY <= Math.Min(bitmap.Height - 1, y + 2); nearY++)
            {
                if (bitmap.GetPixel(nearX, nearY) != bitmap.GetPixel(x, y))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static readonly SKColor Background = new SKColor(64, 74, 96);

    private static SKBitmap OnGray(Action<SKCanvas> draw)
    {
        SKBitmap bitmap = new SKBitmap(CanvasWidth, CanvasHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
        using SKCanvas canvas = new SKCanvas(bitmap);
        canvas.Clear(Background);
        draw(canvas);
        return bitmap;
    }

    // 96 x 96: a different color in every 16 x 16 cell, with a transparent and a translucent one.
    private static void WriteSheet(string path)
    {
        using SKBitmap bitmap = new SKBitmap(new SKImageInfo(96, 96, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (int y = 0; y < 96; y++)
        {
            for (int x = 0; x < 96; x++)
            {
                int column = x / 16;
                int row = y / 16;
                byte alpha = (column + row) switch { 3 => 0, 5 => 128, _ => 255 };
                bitmap.SetPixel(x, y, new SKColor((byte)(column * 50), (byte)(row * 50), (byte)(250 - column * 20 - row * 20), alpha));
            }
        }
        using FileStream stream = File.Create(path);
        bitmap.Encode(stream, SKEncodedImageFormat.Png, 100).ShouldBeTrue();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
