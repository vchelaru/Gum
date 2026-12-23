using Gum.ProjectServices.FontGeneration;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using System.Reflection;

namespace Gum.ProjectServices.Tests;

public class BmFontExeFileGeneratorTests : IDisposable
{
    private readonly string _toolsDirectory =
        Path.Combine(Path.GetTempPath(), "GumBmFontTools_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_toolsDirectory))
        {
            Directory.Delete(_toolsDirectory, recursive: true);
        }
    }

    [Fact]
    public void EnsureToolsExtracted_ShouldExtractIntoToolsDirectory_NotAppBaseDirectory()
    {
        BmFontExeFileGenerator generator = new BmFontExeFileGenerator(callbacks: null, toolsDirectory: _toolsDirectory);

        generator.EnsureToolsExtracted();

        File.Exists(Path.Combine(_toolsDirectory, "Libraries", "bmfont.exe")).ShouldBeTrue();
        File.Exists(Path.Combine(_toolsDirectory, "Content", "BmfcTemplate.bmfc")).ShouldBeTrue();
    }

    [Fact]
    public void IsEmbedded_ShouldBeFalse_WhenAssemblyLacksBmFontResource()
    {
        // The test assembly never embeds bmfont.exe, like a ProjectServices published for macOS/Linux (#5457).
        BmFontExeFileGenerator.IsEmbedded(typeof(BmFontExeFileGeneratorTests).Assembly).ShouldBeFalse();
    }

    [Fact]
    public void IsEmbedded_ShouldBeTrue_WhenAssemblyHasBmFontResource()
    {
        Assembly projectServices = typeof(BmFontExeFileGenerator).Assembly;

        BmFontExeFileGenerator.IsEmbedded(projectServices).ShouldBeTrue();
    }

    [Fact]
    public void Save_ShouldReadTemplateFromGivenPath()
    {
        string templatePath = Path.Combine(_toolsDirectory, "template.bmfc");
        Directory.CreateDirectory(_toolsDirectory);
        File.WriteAllText(templatePath, "face=FontNameVariable");
        string outputPath = Path.Combine(_toolsDirectory, "out.bmfc");
        BmfcSave bmfcSave = new BmfcSave { FontName = "Arial", FontSize = 24 };

        bmfcSave.Save(outputPath, templatePath);

        File.ReadAllText(outputPath).ShouldContain("face=Arial");
    }

    [Theory]
    [InlineData("32-126,160-255,8226,8722,8734,9679", new[] { "chars=32-126,160-255,8226,8722,8734,9679" })]
    [InlineData("32-126,160-255,300,302,304,306,308,310,312,314,316,318",
        new[] { "chars=32-126,160-255,300,302,304,306,308,310,312,314", "chars=316,318" })]
    public void Save_WritesSingleCodePointsAndSpacing_IntoTheBmfc(string ranges, string[] expectedCharsLines)
    {
        BmFontExeFileGenerator generator = new BmFontExeFileGenerator(callbacks: null, toolsDirectory: _toolsDirectory);
        generator.EnsureToolsExtracted();
        string outputPath = Path.Combine(_toolsDirectory, "out.bmfc");
        BmfcSave bmfcSave = new BmfcSave { FontName = "Arial", FontSize = 12, Ranges = ranges, SpacingHorizontal = 2, SpacingVertical = 3 };

        bmfcSave.Save(outputPath, Path.Combine(_toolsDirectory, "Content", "BmfcTemplate.bmfc"));

        string[] lines = File.ReadAllLines(outputPath);
        lines.Where(line => line.StartsWith("chars=")).ShouldBe(expectedCharsLines);
        lines.ShouldContain("spacingHoriz=2");
        lines.ShouldContain("spacingVert=3");
    }

    // The .bmfc sits in the project's FontCache, so the machine's absolute path never goes into it (#6722).
    [Fact]
    public void WriteBmfc_ShouldWriteFontFileRelativeToTheBmfc()
    {
        string templatePath = Path.Combine(_toolsDirectory, "template.bmfc");
        Directory.CreateDirectory(_toolsDirectory);
        File.WriteAllText(templatePath, "fontFile=FontFileVariable");
        string fontFile = Path.Combine(_toolsDirectory, "Project", "Fonts", "Body.ttf");
        string bmfcPath = Path.Combine(_toolsDirectory, "Project", "FontCache", "Font15Body.bmfc");
        Directory.CreateDirectory(Path.GetDirectoryName(bmfcPath)!);
        BmfcSave bmfcSave = new BmfcSave { FontName = "Body", FontSize = 15, FontFile = fontFile };

        BmFontExeFileGenerator.WriteBmfc(bmfcSave, bmfcPath, templatePath);

        File.ReadAllText(bmfcPath).ShouldBe("fontFile=" + Path.Combine("..", "Fonts", "Body.ttf"));
        bmfcSave.FontFile.ShouldBe(fontFile);
    }

    // A font on another drive has no path relative to the .bmfc, so it stays absolute; bmfont still finds it.
    [SkippableFact]
    public void WriteBmfc_ShouldKeepFontFileAbsolute_WhenOnAnotherDrive()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "drive letters are Windows-only");
        string templatePath = Path.Combine(_toolsDirectory, "template.bmfc");
        Directory.CreateDirectory(_toolsDirectory);
        File.WriteAllText(templatePath, "fontFile=FontFileVariable");
        string bmfcPath = Path.Combine(_toolsDirectory, "FontCache", "Font15Body.bmfc");
        Directory.CreateDirectory(Path.GetDirectoryName(bmfcPath)!);
        char otherDrive = char.ToUpperInvariant(Path.GetPathRoot(bmfcPath)![0]) == 'Z' ? 'Y' : 'Z';
        string fontFile = otherDrive + @":\Fonts\Body.ttf";
        BmfcSave bmfcSave = new BmfcSave { FontName = "Body", FontSize = 15, FontFile = fontFile };

        BmFontExeFileGenerator.WriteBmfc(bmfcSave, bmfcPath, templatePath);

        File.ReadAllText(bmfcPath).ShouldBe("fontFile=" + fontFile);
    }

    // bmfont.exe looks a font file's face up by family name, so the file name would bake the system default font (#9446).
    [Fact]
    public void WriteBmfc_ShouldWriteFontFilesFamilyName_WhenFileNameDiffers()
    {
        string templatePath = Path.Combine(_toolsDirectory, "template.bmfc");
        Directory.CreateDirectory(_toolsDirectory);
        File.WriteAllText(templatePath, "fontName=FontNameVariable");
        string fontFile = Path.Combine(_toolsDirectory, "Project", "Fonts", "LiberationSans-Regular.ttf");
        Directory.CreateDirectory(Path.GetDirectoryName(fontFile)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestFonts", "LiberationSans-Regular.ttf"), fontFile);
        string bmfcPath = Path.Combine(_toolsDirectory, "Project", "FontCache", "Font18LiberationSans-Regular_ttf.bmfc");
        Directory.CreateDirectory(Path.GetDirectoryName(bmfcPath)!);
        BmfcSave bmfcSave = new BmfcSave { FontName = "LiberationSans-Regular", FontSize = 18, FontFile = fontFile };
        string cacheFileName = bmfcSave.FontCacheFileName;

        BmFontExeFileGenerator.WriteBmfc(bmfcSave, bmfcPath, templatePath);

        File.ReadAllText(bmfcPath).ShouldBe("fontName=Liberation Sans");
        bmfcSave.FontName.ShouldBe("LiberationSans-Regular");
        bmfcSave.FontCacheFileName.ShouldBe(cacheFileName);
    }

    // GDI (and so bmfont.exe) finds a non-regular weight by its legacy family, name ID 1, not the typographic family.
    [Fact]
    public void GetFamilyName_ShouldReturnLegacyFamily_ForNonRegularWeight()
    {
        string fontFile = Path.Combine(AppContext.BaseDirectory, "TestFonts", "OpenSans-Semibold.ttf");

        BmFontExeFileGenerator.GetFamilyName(fontFile).ShouldBe("Open Sans SemiBold");
    }

    [Fact]
    public void WriteBmfc_ShouldKeepFontName_WhenFontFileIsUnreadable()
    {
        string templatePath = Path.Combine(_toolsDirectory, "template.bmfc");
        Directory.CreateDirectory(_toolsDirectory);
        File.WriteAllText(templatePath, "fontName=FontNameVariable");
        string fontFile = Path.Combine(_toolsDirectory, "Project", "Fonts", "Broken.ttf");
        Directory.CreateDirectory(Path.GetDirectoryName(fontFile)!);
        File.WriteAllText(fontFile, "not a font");
        string bmfcPath = Path.Combine(_toolsDirectory, "Project", "FontCache", "Font18Broken_ttf.bmfc");
        Directory.CreateDirectory(Path.GetDirectoryName(bmfcPath)!);
        BmfcSave bmfcSave = new BmfcSave { FontName = "Broken", FontSize = 18, FontFile = fontFile };

        BmFontExeFileGenerator.WriteBmfc(bmfcSave, bmfcPath, templatePath);

        File.ReadAllText(bmfcPath).ShouldBe("fontName=Broken");
    }

    [SkippableFact]
    public async Task GenerateFont_ShouldBakeTheFontFilesFace_WhenFileNameDiffersFromFamilyName()
    {
        Skip.IfNot(OperatingSystem.IsWindows() && BmFontExeFileGenerator.IsEmbeddedInThisAssembly, "bmfont.exe only runs on Windows");
        string fontFile = Path.Combine(_toolsDirectory, "Project", "Fonts", "LiberationSans-Regular.ttf");
        Directory.CreateDirectory(Path.GetDirectoryName(fontFile)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestFonts", "LiberationSans-Regular.ttf"), fontFile);
        string fntPath = Path.Combine(_toolsDirectory, "Project", "FontCache", "Font18LiberationSans-Regular_ttf.fnt");
        Directory.CreateDirectory(Path.GetDirectoryName(fntPath)!);
        BmfcSave bmfcSave = new BmfcSave
        {
            FontName = "LiberationSans-Regular", FontSize = 18, FontFile = fontFile,
            Ranges = "65-70", OutputWidth = 256, OutputHeight = 256
        };
        BmFontExeFileGenerator generator = new BmFontExeFileGenerator(callbacks: null, toolsDirectory: Path.Combine(_toolsDirectory, "Tools"));

        (await generator.GenerateFont(bmfcSave, fntPath, createTask: true)).Succeeded.ShouldBeTrue();

        File.ReadLines(fntPath).First().ShouldStartWith("info face=\"Liberation Sans\"");
    }
}
