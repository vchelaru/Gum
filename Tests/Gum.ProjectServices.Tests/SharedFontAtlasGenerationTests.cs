using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.FontGeneration;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9066: a KernSmith project can pack every generated font into one shared atlas. Each .fnt keeps its
/// own name and names the shared page PNGs; the atlas is rebuilt from the sorted font set only when
/// that set changes, so the output depends on the project alone.
/// </summary>
public class SharedFontAtlasGenerationTests : BaseTestClass
{
    private const string FontFile = "Fonts/DejaVuSansMono.ttf";
    private readonly List<string> _directories = new();

    public SharedFontAtlasGenerationTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;
    }

    public override void Dispose()
    {
        foreach (string directory in _directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
        base.Dispose();
    }

    private string CreateProjectDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "GumSharedAtlas_" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
        _directories.Add(directory);
        Directory.CreateDirectory(Path.Combine(directory, "Fonts"));
        File.Copy(RepoPaths.TestFontFile, Path.Combine(directory, "Fonts", "DejaVuSansMono.ttf"));
        return directory;
    }

    private static string FntPath(string projectDirectory, GumProjectSave project, ExtraFontRequest font) =>
        Path.Combine(projectDirectory, font.ToBmfcSave(project).FontCacheFileName);

    [Fact]
    public async Task CreateAllMissingFontFiles_SharedAtlas_WritesOnePngThatEveryFntNames_AndSkipsAnUnchangedSet()
    {
        Project.FontGenerator = FontGeneratorType.KernSmith;
        Project.PackFontsIntoSharedAtlas = true;
        Project.FontRanges = "32-126";
        string directory = CreateProjectDirectory();
        ExtraFontRequest small = new(FontFile, 18);
        ExtraFontRequest large = new(FontFile, 30);
        ExtraFontRequest outlined = new(FontFile, 18, OutlineThickness: 1);
        HeadlessFontGenerationService service = new(new KernSmithFileGenerator());

        int firstCount = await service.CreateAllMissingFontFiles(Project, directory, new[] { small, large });
        int unchangedCount = await service.CreateAllMissingFontFiles(Project, directory, new[] { small, large });
        int addedCount = await service.CreateAllMissingFontFiles(Project, directory, new[] { small, large, outlined });

        firstCount.ShouldBe(2);
        unchangedCount.ShouldBe(0);
        addedCount.ShouldBe(3);
        string fontCache = Path.Combine(directory, "FontCache");
        Directory.GetFiles(fontCache, "*.png").Select(Path.GetFileName).ShouldBe(new[] { "FontAtlas_0.png" });
        foreach (ExtraFontRequest font in new[] { small, large, outlined })
        {
            string text = File.ReadAllText(FntPath(directory, Project, font));
            text.ShouldContain("page id=0 file=\"FontAtlas_0.png\"");
            new ParsedFontFile(text).Chars.Count.ShouldBe(126 - 32 + 1);
        }
    }

    [Fact]
    public async Task CreateAllMissingFontFiles_SharedAtlas_SameProjectWritesByteIdenticalFiles()
    {
        Project.FontGenerator = FontGeneratorType.KernSmith;
        Project.PackFontsIntoSharedAtlas = true;
        Project.FontRanges = "32-126";
        ExtraFontRequest[] fonts = { new(FontFile, 30), new(FontFile, 18), new(FontFile, 18, IsBold: true) };
        string first = CreateProjectDirectory();
        string second = CreateProjectDirectory();

        await new HeadlessFontGenerationService(new KernSmithFileGenerator()).CreateAllMissingFontFiles(Project, first, fonts);
        // The same set requested in a different order is the same project.
        await new HeadlessFontGenerationService(new KernSmithFileGenerator()).CreateAllMissingFontFiles(Project, second, fonts.Reverse().ToArray());

        string[] names = Directory.GetFiles(Path.Combine(first, "FontCache")).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray()!;
        names.Count(name => name.EndsWith(".png")).ShouldBe(1);
        names.ShouldContain("FontAtlas_0.png");
        Directory.GetFiles(Path.Combine(second, "FontCache")).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(names);
        foreach (string name in names)
        {
            File.ReadAllBytes(Path.Combine(second, "FontCache", name))
                .ShouldBe(File.ReadAllBytes(Path.Combine(first, "FontCache", name)), name);
        }
    }

    [Fact]
    public void Generate_FontLargerThanOnePage_SpansPagesThatAreAllTheSameSize()
    {
        string directory = CreateProjectDirectory();
        string fontCache = Path.Combine(directory, "FontCache");
        BmfcSave font = new BmfcSave { FontName = "DejaVuSansMono", FontFile = Path.Combine(directory, "Fonts", "DejaVuSansMono.ttf"), FontSize = 30, Ranges = "32-126" };
        string fnt = Path.Combine(fontCache, "Font30DejaVuSansMono.fnt");
        SharedFontAtlasGenerator generator = new(maxPageSize: 128);

        GeneralResponse response = generator.Generate(new[] { (font, fnt) }, fontCache);

        response.Succeeded.ShouldBeTrue(response.Message);
        ParsedFontFile parsed = new ParsedFontFile(File.ReadAllText(fnt));
        parsed.Pages.Count.ShouldBeGreaterThan(1);
        parsed.Chars.Select(character => character.Page).Distinct().Count().ShouldBe(parsed.Pages.Count);
        for (int i = 0; i < parsed.Pages.Count; i++)
        {
            parsed.GetPagesAsArrayOfStrings[i].ShouldBe($"FontAtlas_{i}.png");
            using SkiaSharp.SKBitmap page = SkiaSharp.SKBitmap.Decode(Path.Combine(fontCache, $"FontAtlas_{i}.png"));
            (page.Width, page.Height).ShouldBe((128, 128));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackFontsIntoSharedAtlas_RoundTripsThroughJson_AndIsOmittedWhenOff(bool value)
    {
        GumProjectSave project = new GumProjectSave { PackFontsIntoSharedAtlas = value };

        string json = Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.SerializeProject(project);

        json.Contains(nameof(GumProjectSave.PackFontsIntoSharedAtlas)).ShouldBe(value);
        Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.DeserializeProject(json).PackFontsIntoSharedAtlas.ShouldBe(value);
        project.ShouldSerializePackFontsIntoSharedAtlas().ShouldBe(value);
    }

    [SkippableFact]
    public async Task CreateAllMissingFontFiles_BmFontGenerator_IgnoresTheSharedAtlasSetting()
    {
        Skip.IfNot(FontGeneratorResolver.IsBmFontSupported, "BmFont resolves to KernSmith where bmfont.exe cannot run");
        Project.FontGenerator = FontGeneratorType.BmFont;
        Project.PackFontsIntoSharedAtlas = true;
        string directory = CreateProjectDirectory();
        RecordingGenerator generator = new();

        await new HeadlessFontGenerationService(generator).CreateAllMissingFontFiles(Project, directory, new[] { new ExtraFontRequest(FontFile, 18) });

        generator.Calls.ShouldBe(1);
        File.Exists(Path.Combine(directory, "FontCache", "FontAtlas_0.png")).ShouldBeFalse();
    }

    private void UseSharedAtlas()
    {
        Project.FontGenerator = FontGeneratorType.KernSmith;
        Project.PackFontsIntoSharedAtlas = true;
        Project.FontRanges = "32-126";
    }

    private static string Stamp(string fnt) => File.ReadLines(fnt).Single(line => line.StartsWith("gum atlas="));

    [Fact]
    public async Task RemovedFont_StaleFntShouldNotNameTheRebuiltAtlas()
    {
        UseSharedAtlas();
        string dir = CreateProjectDirectory();
        ExtraFontRequest small = new(FontFile, 18), large = new(FontFile, 40);
        HeadlessFontGenerationService service = new(new KernSmithFileGenerator());
        await service.CreateAllMissingFontFiles(Project, dir, new[] { small, large });
        await service.CreateAllMissingFontFiles(Project, dir, new[] { small });

        string largeFnt = FntPath(dir, Project, large);
        bool staleNamesAtlas = File.Exists(largeFnt) && File.ReadAllText(largeFnt).Contains("FontAtlas_0.png")
            && Stamp(largeFnt) != Stamp(FntPath(dir, Project, small));
        staleNamesAtlas.ShouldBeFalse("removed font's .fnt still exists, names FontAtlas_0.png, built from the old set");
    }

    [Fact]
    public async Task RemovedFont_ThenSingleFontPath_ShouldNotTreatStaleFntAsCurrent()
    {
        UseSharedAtlas();
        string dir = CreateProjectDirectory();
        ExtraFontRequest small = new(FontFile, 18), large = new(FontFile, 40);
        HeadlessFontGenerationService service = new(new KernSmithFileGenerator());
        await service.CreateAllMissingFontFiles(Project, dir, new[] { small, large });
        string largeFnt = FntPath(dir, Project, large);
        string before = File.ReadAllText(largeFnt);
        await service.CreateAllMissingFontFiles(Project, dir, new[] { small });

        BmfcSave bmfc = large.ToBmfcSave(Project);
        bmfc.FontFileAsReferenced = bmfc.FontFile;
        bmfc.FontFile = Path.Combine(dir, FontFile);
        FontFileStatus status = service.CreateFontIfNecessary(bmfc, dir, autoSizeFontOutputs: false);

        status.ShouldBe(FontFileStatus.Ready);
        File.ReadAllText(largeFnt).ShouldNotBe(before, "stale .fnt left in place and treated as current");
    }

    [Fact]
    public async Task SingleFontPath_FontNotInAtlas_WritesLoadableMix_AndSharedFntScaleMatchesPage()
    {
        UseSharedAtlas();
        string dir = CreateProjectDirectory();
        ExtraFontRequest small = new(FontFile, 18), extra = new(FontFile, 26);
        HeadlessFontGenerationService service = new(new KernSmithFileGenerator());
        await service.CreateAllMissingFontFiles(Project, dir, new[] { small });
        BmfcSave bmfc = extra.ToBmfcSave(Project);
        bmfc.FontFileAsReferenced = bmfc.FontFile;
        bmfc.FontFile = Path.Combine(dir, FontFile);
        FontFileStatus status = service.CreateFontIfNecessary(bmfc, dir, autoSizeFontOutputs: false);

        string fontCache = Path.Combine(dir, "FontCache");
        ParsedFontFile parsed = new ParsedFontFile(File.ReadAllText(FntPath(dir, Project, extra)));
        foreach (string page in parsed.GetPagesAsArrayOfStrings)
        {
            File.Exists(Path.Combine(fontCache, page)).ShouldBeTrue($"status={status} page {page}");
        }
        File.Exists(Path.Combine(fontCache, "FontAtlas_0.png")).ShouldBeTrue();
        // scaleW in the shared .fnt matches the written page.
        string smallText = File.ReadAllText(FntPath(dir, Project, small));
        int scaleW = int.Parse(Regex.Match(smallText, @"scaleW=(\d+)").Groups[1].Value);
        using SkiaSharp.SKBitmap atlas = SkiaSharp.SKBitmap.Decode(Path.Combine(fontCache, "FontAtlas_0.png"));
        scaleW.ShouldBe(atlas.Width);
    }

    private sealed class RecordingGenerator : IFontFileGenerator
    {
        public int Calls { get; private set; }
        public bool RequiresSizeEstimation => false;

        public Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
        {
            Calls++;
            return Task.FromResult(GeneralResponse.SuccessfulResponse);
        }
    }
}
