using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

public class GumProjectSaveTests : BaseTestClass
{
    private static GumProjectSave RoundTrip(GumProjectSave project)
    {
        FileManager.XmlSerialize(project, out string xml);
        FileManager.CustomGetStreamFromFile = _ => new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return GumProjectSave.Load("fake.gumx")!;
    }

    private static GumProjectSave LoadFromXml(string xml)
    {
        FileManager.CustomGetStreamFromFile = _ => new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return GumProjectSave.Load("fake.gumx")!;
    }

    [Fact]
    public void GetFontRanges_PrefersTheFamilyEntry_ThenTheGlobalEntry()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRanges = "32-126";
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        project.GetFontRanges("IconFont").ShouldBe("57344-57400");
        project.GetFontRanges("iconfont").ShouldBe("57344-57400");
        project.GetFontRanges("Arial").ShouldBe("32-126");
        project.GetFontRanges(null).ShouldBe("32-126");
        project.GetFontRanges("").ShouldBe("32-126");
    }

    [Fact]
    public void GetFontRanges_FontFilePaths_MatchIgnoringSlashDirection_ButNotCaseOrFileNameAlone()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRanges = "32-126";
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts\\Icons.ttf", Ranges = "57344-57400" });

        project.GetFontRanges("Fonts/Icons.ttf").ShouldBe("57344-57400");
        project.GetFontRanges("fonts/icons.ttf").ShouldBe("32-126");
        project.GetFontRanges("Other/Icons.ttf").ShouldBe("32-126");
        project.GetFontRanges("Icons").ShouldBe("32-126");
    }

    [Fact]
    public void FontRangeEntries_FontFilesDifferingOnlyByCase_AreBothKeptOnSave_ButSystemFamiliesAreCollapsed()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts/Icons.ttf", Ranges = "1-2" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "fonts/icons.ttf", Ranges = "3-4" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Arial", Ranges = "5-6" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "ARIAL", Ranges = "7-8" });

        GumProjectSave loaded = RoundTrip(project);

        loaded.FontRangeEntries.Count.ShouldBe(4);
        loaded.GetFontRanges("Fonts/Icons.ttf").ShouldBe("1-2");
        loaded.GetFontRanges("fonts/icons.ttf").ShouldBe("3-4");
        loaded.GetFontRanges("arial").ShouldBe("5-6");
    }

    [Fact]
    public void FontRangeEntries_SameFontFileTypedWithDifferentSlashes_IsCollapsedOnSave()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts/Icons.ttf", Ranges = "1-2" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts\\Icons.ttf", Ranges = "3-4" });

        GumProjectSave loaded = RoundTrip(project);

        loaded.FontRangeEntries.Count.ShouldBe(2);
        loaded.GetFontRanges("Fonts/Icons.ttf").ShouldBe("1-2");
    }

    [Fact]
    public void GetFontRanges_ReportsWhetherTheRangesCameFromTheFontsOwnEntry()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRanges = "32-126";
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        project.GetFontRanges("IconFont", out bool iconIsFontSpecific).ShouldBe("57344-57400");
        project.GetFontRanges("Arial", out bool arialIsFontSpecific).ShouldBe("32-126");
        project.GetFontRanges(null, out bool globalIsFontSpecific).ShouldBe("32-126");

        iconIsFontSpecific.ShouldBeTrue();
        arialIsFontSpecific.ShouldBeFalse();
        globalIsFontSpecific.ShouldBeFalse();
    }

    [Fact]
    public void GetFontRanges_NoGlobalEntry_ReturnsNull()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Clear();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        project.GetFontRanges("Arial").ShouldBeNull();
    }

    [Fact]
    public void FontRanges_Setter_UpsertsTheGlobalEntryAndLeavesFamilyEntriesAlone()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        project.FontRanges = "32-126";
        project.FontRanges = "32-200";

        project.FontRanges.ShouldBe("32-200");
        project.FontRangeEntries.Count.ShouldBe(2);
        project.GetFontRanges("IconFont").ShouldBe("57344-57400");
    }

    [Fact]
    public void FontRanges_DefaultsToTheDefaultRanges()
    {
        new GumProjectSave().FontRanges.ShouldBe("32-126,160-255");
    }

    [Fact]
    public void FontRangeEntries_GlobalOnly_WritesOnlyTheLegacyElement()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRanges = "32-126";

        FileManager.XmlSerialize(project, out string xml);

        xml.ShouldContain("<FontRanges>32-126</FontRanges>");
        xml.ShouldNotContain("FontRangeEntr");
    }

    [Fact]
    public void FontRangeEntries_RoundTripWithFamilies_PreservesEveryEntry()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRanges = "32-126";
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        GumProjectSave loaded = RoundTrip(project);

        loaded.FontRanges.ShouldBe("32-126");
        loaded.FontRangeEntries.Count.ShouldBe(2);
        loaded.GetFontRanges("IconFont").ShouldBe("57344-57400");
        loaded.GetFontRanges("Arial").ShouldBe("32-126");
    }

    [Fact]
    public void FontRangeEntries_LegacyElement_AppearsBeforeTheListInSerializedXml()
    {
        // Same ordering contract as LocalizationFile: the list-replacing setter must fire after the
        // legacy setter, or a file with both elements would lose the list.
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "57344-57400" });

        FileManager.XmlSerialize(project, out string xml);

        int legacyIndex = xml.IndexOf("<FontRanges>", StringComparison.Ordinal);
        int listIndex = xml.IndexOf("<FontRangeEntries>", StringComparison.Ordinal);

        legacyIndex.ShouldBeGreaterThan(-1);
        listIndex.ShouldBeGreaterThan(-1);
        legacyIndex.ShouldBeLessThan(listIndex);
    }

    [Fact]
    public void FontRangeEntries_LegacyFileWithOnlyFontRanges_BecomesTheGlobalEntry()
    {
        GumProjectSave loaded = LoadFromXml(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<GumProjectSave>\n  <FontRanges>32-126,9632-9727</FontRanges>\n</GumProjectSave>");

        loaded.FontRanges.ShouldBe("32-126,9632-9727");
        loaded.FontRangeEntries.Count.ShouldBe(1);
        loaded.FontRangeEntries[0].FontFamily.ShouldBeNull();
    }

    [Fact]
    public void FontRangeEntries_HandEditedListWithoutAGlobalEntry_KeepsTheLegacyFontRangesAsTheGlobal()
    {
        GumProjectSave loaded = LoadFromXml(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<GumProjectSave>\n  <FontRanges>65-70,100-105</FontRanges>\n" +
            "  <FontRangeEntries>\n    <FontRangeEntry>\n      <FontFamily>Fonts/Icons.ttf</FontFamily>\n      <Ranges>1-2</Ranges>\n    </FontRangeEntry>\n  </FontRangeEntries>\n</GumProjectSave>");

        loaded.FontRanges.ShouldBe("65-70,100-105");
        loaded.GetFontRanges("Arial").ShouldBe("65-70,100-105");
        loaded.GetFontRanges("Fonts/Icons.ttf").ShouldBe("1-2");
    }

    [Fact]
    public void FontRangeEntries_DuplicateFamiliesAndDuplicateGlobals_AreCollapsedOnSave()
    {
        GumProjectSave project = new GumProjectSave();
        project.FontRangeEntries.Clear();
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = null, Ranges = "32-126" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "", Ranges = "32-200" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "IconFont", Ranges = "1-2" });
        project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "ICONFONT", Ranges = "3-4" });

        GumProjectSave loaded = RoundTrip(project);

        loaded.FontRangeEntries.Count.ShouldBe(2);
        loaded.GetFontRanges(null).ShouldBe("32-126");
        loaded.GetFontRanges("IconFont").ShouldBe("1-2");
    }

    [Fact]
    public void LocalizationFile_LegacyElement_AppearsBeforeLocalizationFilesInSerializedXml()
    {
        // Guard against silent reordering of the LocalizationFile / LocalizationFilesArray
        // properties in GumProjectSave. XmlSerializer applies properties in document order,
        // and the list-replacing setter of LocalizationFilesArray must fire AFTER the
        // legacy setter so that a file containing both elements round-trips with the full
        // list (not just the legacy first entry).
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("a.resx");
        project.LocalizationFiles.Add("b.resx");

        FileManager.XmlSerialize(project, out string xml);

        int legacyIndex = xml.IndexOf("<LocalizationFile>", StringComparison.Ordinal);
        int listIndex = xml.IndexOf("<LocalizationFiles>", StringComparison.Ordinal);

        legacyIndex.ShouldBeGreaterThan(-1);
        listIndex.ShouldBeGreaterThan(-1);
        legacyIndex.ShouldBeLessThan(listIndex);
    }

    [Fact]
    public void LocalizationFile_LegacyShim_GetterReturnsFirstEntry()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("a.resx");
        project.LocalizationFiles.Add("b.resx");

#pragma warning disable CS0618
        project.LocalizationFile.ShouldBe("a.resx");
#pragma warning restore CS0618
    }

    [Fact]
    public void LocalizationFile_LegacyShim_SetterClearsAndAdds()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("a.resx");
        project.LocalizationFiles.Add("b.resx");

#pragma warning disable CS0618
        project.LocalizationFile = "replaced.csv";
#pragma warning restore CS0618

        project.LocalizationFiles.Count.ShouldBe(1);
        project.LocalizationFiles[0].ShouldBe("replaced.csv");
    }

    [Fact]
    public void LocalizationFile_LegacyShim_SetterWithEmptyClearsList()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("a.resx");

#pragma warning disable CS0618
        project.LocalizationFile = "";
#pragma warning restore CS0618

        project.LocalizationFiles.Count.ShouldBe(0);
    }

    [Fact]
    public void LocalizationFiles_BothOldAndNewElementsPresent_NewListWins()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <LocalizationFile>legacy.csv</LocalizationFile>
              <LocalizationFiles>
                <string>a.resx</string>
                <string>b.resx</string>
              </LocalizationFiles>
            </GumProjectSave>
            """;

        GumProjectSave project = LoadFromXml(xml);

        project.LocalizationFiles.ShouldBe(new[] { "a.resx", "b.resx" });
    }

    [Fact]
    public void LocalizationFiles_LegacySingleFileXml_PopulatesListWithOneEntry()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <LocalizationFile>Strings.csv</LocalizationFile>
            </GumProjectSave>
            """;

        GumProjectSave project = LoadFromXml(xml);

        project.LocalizationFiles.Count.ShouldBe(1);
        project.LocalizationFiles[0].ShouldBe("Strings.csv");
    }

    [Fact]
    public void LocalizationFiles_MultiFileXml_PopulatesListWithAllEntries()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <LocalizationFiles>
                <string>Strings.resx</string>
                <string>Buttons.resx</string>
                <string>Errors.resx</string>
              </LocalizationFiles>
            </GumProjectSave>
            """;

        GumProjectSave project = LoadFromXml(xml);

        project.LocalizationFiles.ShouldBe(new[] { "Strings.resx", "Buttons.resx", "Errors.resx" });
    }

    [Fact]
    public void LocalizationFiles_RoundTripEmpty_NeitherElementWritten()
    {
        GumProjectSave project = new GumProjectSave();

        FileManager.XmlSerialize(project, out string xml);

        xml.ShouldNotContain("<LocalizationFile>");
        xml.ShouldNotContain("<LocalizationFiles");

        GumProjectSave loaded = RoundTrip(project);
        loaded.LocalizationFiles.Count.ShouldBe(0);
    }

    [Fact]
    public void LocalizationFiles_RoundTripMultiFile_PreservesAllEntries()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("a.resx");
        project.LocalizationFiles.Add("b.resx");
        project.LocalizationFiles.Add("c.resx");

        GumProjectSave loaded = RoundTrip(project);

        loaded.LocalizationFiles.ShouldBe(new[] { "a.resx", "b.resx", "c.resx" });
    }

    [Fact]
    public void LocalizationFiles_RoundTripSingleFile_PreservesEntry()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("foo.csv");

        GumProjectSave loaded = RoundTrip(project);

        loaded.LocalizationFiles.Count.ShouldBe(1);
        loaded.LocalizationFiles[0].ShouldBe("foo.csv");
    }

    [Fact]
    public void LocalizationFiles_SerializedMultiFile_EmitsLegacyElementPointingAtFirstPath()
    {
        GumProjectSave project = new GumProjectSave();
        project.LocalizationFiles.Add("first.resx");
        project.LocalizationFiles.Add("second.resx");

        FileManager.XmlSerialize(project, out string xml);

        XDocument doc = XDocument.Parse(xml);
        XElement root = doc.Root!;
        XElement? legacy = root.Elements().FirstOrDefault(e => e.Name.LocalName == "LocalizationFile");
        legacy.ShouldNotBeNull();
        legacy!.Value.ShouldBe("first.resx");

        XElement? list = root.Elements().FirstOrDefault(e => e.Name.LocalName == "LocalizationFiles");
        list.ShouldNotBeNull();
        list!.Elements().Select(e => e.Value).ShouldBe(new[] { "first.resx", "second.resx" });
    }

    [Fact]
    public void Load_ShouldUseFileManagerCustomGetStreamFromFile_IfSet()
    {
        bool wasCalled = false;

        GumProjectSave gumProject = new GumProjectSave();
        FileManager.XmlSerialize(gumProject, out string xml);

        FileManager.CustomGetStreamFromFile = (filePath) =>
        {
            wasCalled = true;
            return new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        };
        string fakeFilePath = "fakeFilePath.gumx";
        Gum.DataTypes.GumProjectSave.Load(fakeFilePath);
        wasCalled.ShouldBeTrue();
    }

    // Repro for issue #2522: when the user installs a CustomGetStreamFromFile
    // hook before GumService.Initialize, SystemManagers.Initialize must not
    // replace it with its own TitleContainer-based hook.
    [Fact]
    public void SystemManagersInitialize_ShouldNotOverwriteUserCustomGetStreamFromFile()
    {
        Func<string, Stream> userHook = _ => new MemoryStream();
        FileManager.CustomGetStreamFromFile = userHook;

        try
        {
            new SystemManagers().Initialize(graphicsDevice: null!, fullInstantiation: false);
        }
        catch
        {
            // Renderer.Initialize requires a GraphicsDevice — that's fine, we only
            // care that the hook wasn't clobbered before it threw.
        }

        FileManager.CustomGetStreamFromFile.ShouldBeSameAs(userHook);
    }

    // Repro for issue #2522: loading a Gum project whose files live only inside a
    // zip (served via CustomGetStreamFromFile) must succeed — no files on disk,
    // the hook must be used for the .gumx and every referenced element.
    [Fact]
    public void Load_ShouldLoadEntireProjectThroughCustomGetStreamFromFile_WhenAllFilesComeFromZip()
    {
        var zipPath = Path.Combine(AppContext.BaseDirectory, "TestContent", "GumProject.zip");
        File.Exists(zipPath).ShouldBeTrue($"Test zip missing at {zipPath}");

        var contentRoot = Path.Combine(AppContext.BaseDirectory, "Content");
        var zipFileBytes = new Dictionary<string, byte[]>();

        using (var zipToOpen = new FileStream(zipPath, FileMode.Open, FileAccess.Read))
        using (var archive = new ZipArchive(zipToOpen, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName.EndsWith("/"))
                {
                    continue;
                }

                using var stream = entry.Open();
                using var ms = new MemoryStream();
                stream.CopyTo(ms);

                var fullPath = Path.Combine(contentRoot, entry.FullName);
                zipFileBytes.Add(fullPath.Replace("\\", "/"), ms.ToArray());
            }
        }

        var requestedPaths = new List<string>();
        FileManager.CustomGetStreamFromFile = fullPath =>
        {
            requestedPaths.Add(fullPath);
            var normalized = fullPath.Replace("\\", "/");
            return zipFileBytes.TryGetValue(normalized, out var bytes)
                ? new MemoryStream(bytes)
                : null;
        };

        var originalRelativeDirectory = FileManager.RelativeDirectory;
        FileManager.RelativeDirectory = "Content/";

        try
        {
            var project = GumProjectSave.Load(
                "GumProject/FromZipFileGumProject.gumx",
                out var loadResult);

            loadResult.ErrorMessage.ShouldBeNullOrEmpty();
            loadResult.MissingFiles.ShouldBeEmpty();
            project.ShouldNotBeNull();
            project!.Screens.ShouldNotBeEmpty();
            project.StandardElements.ShouldNotBeEmpty();
        }
        finally
        {
            FileManager.RelativeDirectory = originalRelativeDirectory;
        }
    }

    // Repro for #4548: on Android/iOS, FileManager has no filesystem root to detect an
    // already-resolved path, so it marks one by a leading "./" instead. GumBundleLoader.Resolve
    // absolutizes the project path once and hands GumProjectSave.Load a "./Content/..."-marked
    // path; per-screen loads inherit that same marker through projectRootDirectory. But
    // FileManager.XmlDeserialize strips the "./" marker (TitleContainer rejects it) *before*
    // calling GetStreamForFile, which then sees an unmarked, "looks relative again" path and
    // re-prepends RelativeDirectory - doubling the Content/ prefix.
    [Fact]
    public void Load_OnMobilePlatform_DoesNotDoublePrefixRelativeDirectoryForScreenReferences()
    {
        bool? originalIsMobileOverride = FileManager.IsMobileOverride;
        string originalRelativeDirectory = FileManager.RelativeDirectory;
        Func<string, Stream> originalCustomGetStreamFromFile = FileManager.CustomGetStreamFromFile;

        FileManager.IsMobileOverride = true;
        FileManager.RelativeDirectory = "Content/";

        const string projectXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <ScreenReference>
                <ElementType>Screen</ElementType>
                <LinkType>ReferenceOriginal</LinkType>
                <Name>OpeningScreen</Name>
              </ScreenReference>
            </GumProjectSave>
            """;
        const string screenXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>OpeningScreen</Name>
            </ScreenSave>
            """;

        // Keyed exactly like real Android asset paths (no leading "./"), matching how
        // RenderingLibrary.SystemManagers' real CustomGetStreamFromFile hook strips "./"
        // immediately before calling TitleContainer.OpenStream.
        Dictionary<string, string> files = new Dictionary<string, string>
        {
            ["Content/GumProject/Gum.gumx"] = projectXml,
            ["Content/GumProject/Screens/OpeningScreen.gusx"] = screenXml,
        };

        FileManager.CustomGetStreamFromFile = path =>
        {
            // Real Android/iOS always use forward slashes; normalize here purely because this test
            // forces IsMobileOverride while still running on a Windows/Unix desktop CLR, where
            // Path.DirectorySeparatorChar (used internally by FileManager) can still be '\'.
            string normalized = path.Replace('\\', '/');
            string stripped = normalized.StartsWith("./") ? normalized.Substring(2) : normalized;
            if (!files.TryGetValue(stripped, out string content))
            {
                throw new FileNotFoundException(path);
            }
            return new MemoryStream(Encoding.UTF8.GetBytes(content));
        };

        try
        {
            ProjectResolution resolution = GumBundleLoader.Resolve("GumProject/Gum.gumx");
            GumProjectSave project = GumProjectSave.Load(resolution.ResolvedGumxPath, out GumLoadResult loadResult);

            loadResult.ErrorMessage.ShouldBeNullOrEmpty();
            loadResult.MissingFiles.ShouldBeEmpty();
            project.ShouldNotBeNull();
            project!.Screens.ShouldContain(s => s.Name == "OpeningScreen");
        }
        finally
        {
            FileManager.IsMobileOverride = originalIsMobileOverride;
            FileManager.RelativeDirectory = originalRelativeDirectory;
            FileManager.CustomGetStreamFromFile = originalCustomGetStreamFromFile;
        }
    }

    [Fact]
    public void Load_V1Format_SetsVersionToInitialVersion()
    {
        // V1 files have no <Version> element; Load must explicitly set Version = 1
        const string v1Xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <DefaultCanvasWidth>800</DefaultCanvasWidth>
              <DefaultCanvasHeight>600</DefaultCanvasHeight>
            </GumProjectSave>
            """;

        FileManager.CustomGetStreamFromFile = filePath =>
            new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(v1Xml));

        var project = GumProjectSave.Load("fake.gumx");

        project.Version.ShouldBe((int)GumProjectSave.GumxVersions.InitialVersion);
    }

    [Fact]
    public void Load_V2Format_SetsVersionToAttributeVersion()
    {
        // V2 files have a <Version>2</Version> element; Load should read it correctly
        const string v2Xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Version>2</Version>
              <DefaultCanvasWidth>800</DefaultCanvasWidth>
              <DefaultCanvasHeight>600</DefaultCanvasHeight>
            </GumProjectSave>
            """;

        FileManager.CustomGetStreamFromFile = filePath =>
            new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(v2Xml));

        var project = GumProjectSave.Load("fake.gumx");

        project.Version.ShouldBe((int)GumProjectSave.GumxVersions.AttributeVersion);
    }

    [Fact]
    public void NativeVersion_MatchesDesignTokens()
    {
        // The v5 slot is reserved for the Sprite/NineSlice ColorOperation variable (#4880). Files
        // saved at v5 use the same XML format as v4; the bump only changes the rejection ceiling and
        // the back-fill gate so older runtimes that lack the property are not handed the variable.
        // The v6 slot (#6007) changes a font file's cache name, which is how the runtime finds its .fnt.
        ((int)GumProjectSave.GumxVersions.ColorOperationExpansion).ShouldBe(5);
        ((int)GumProjectSave.GumxVersions.FontCachePathHash).ShouldBe(6);
        // The v7 slot (#6988) reserves the Container ShaderParameters variable for the back-fill gate.
        ((int)GumProjectSave.GumxVersions.ShaderParametersExpansion).ShouldBe(7);
        // The v8 slot (#7412) reserves the RaiseChildrenEventsOutsideOfBounds variable; v7 had already shipped without it.
        ((int)GumProjectSave.GumxVersions.RaiseChildrenEventsExpansion).ShouldBe(8);
        // The v9 slot (#8310) turns on the built-in BBCode effect tags, which were literal text before.
        ((int)GumProjectSave.GumxVersions.BbCodeTextEffects).ShouldBe(9);
        // The v10 slot (#8605) reserves the Polygon fill variables; v9 had already shipped without them.
        ((int)GumProjectSave.GumxVersions.PolygonFillExpansion).ShouldBe(10);
        // The v11 slot (#7981) makes elements list their animation files instead of being found by name.
        ((int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences).ShouldBe(11);
        // The v12 slot (#8975) lets a reference row read a design token, which the tool bakes and the runtime skips.
        ((int)GumProjectSave.GumxVersions.DesignTokens).ShouldBe(12);
        GumProjectSave.NativeVersion.ShouldBe((int)GumProjectSave.GumxVersions.DesignTokens);
    }

    [Fact]
    public void MigrateCircleRadiusToWidthHeight_ConvertsQualifiedRadius_ToWidthAndHeight()
    {
        var component = new ComponentSave { Name = "MyComponent" };
        component.Instances.Add(new InstanceSave { Name = "CircleInstance", BaseType = "Circle" });
        var state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Radius", Type = "float", Value = 20.0f, SetsValue = true });
        component.States.Add(state);

        var project = new GumProjectSave();
        project.Components.Add(component);

        var didChange = project.MigrateCircleRadiusToWidthHeight();

        didChange.ShouldBeTrue();
        state.Variables.ShouldNotContain(v => v.Name == "CircleInstance.Radius");
        state.Variables.First(v => v.Name == "CircleInstance.Width").Value.ShouldBe(40.0f);
        state.Variables.First(v => v.Name == "CircleInstance.Height").Value.ShouldBe(40.0f);
    }

    [Fact]
    public void MigrateCircleRadiusToWidthHeight_ConvertsUnqualifiedRadius_OnCircleDerivedElement()
    {
        // A component deriving from Circle can override Radius in its own default state with
        // an unqualified "Radius" variable.
        var component = new ComponentSave { Name = "MyCircle", BaseType = "Circle" };
        var state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "Radius", Type = "float", Value = 8.0f, SetsValue = true });
        component.States.Add(state);

        var project = new GumProjectSave();
        project.Components.Add(component);

        project.MigrateCircleRadiusToWidthHeight();

        state.Variables.ShouldNotContain(v => v.Name == "Radius");
        state.Variables.First(v => v.Name == "Width").Value.ShouldBe(16.0f);
        state.Variables.First(v => v.Name == "Height").Value.ShouldBe(16.0f);
    }

    [Fact]
    public void MigrateCircleRadiusToWidthHeight_LeavesGradientAndCornerRadius_Untouched()
    {
        var component = new ComponentSave { Name = "MyComponent" };
        var state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "CircleInstance.GradientInnerRadius", Type = "float", Value = 5.0f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "CircleInstance.GradientOuterRadius", Type = "float", Value = 10.0f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "RoundedInstance.CornerRadius", Type = "float", Value = 3.0f, SetsValue = true });
        component.States.Add(state);

        var project = new GumProjectSave();
        project.Components.Add(component);

        var didChange = project.MigrateCircleRadiusToWidthHeight();

        didChange.ShouldBeFalse();
        state.Variables.ShouldContain(v => v.Name == "CircleInstance.GradientInnerRadius");
        state.Variables.ShouldContain(v => v.Name == "CircleInstance.GradientOuterRadius");
        state.Variables.ShouldContain(v => v.Name == "RoundedInstance.CornerRadius");
        state.Variables.ShouldNotContain(v => v.Name.EndsWith(".Width"));
    }

    // Components: Dot is based on Circle and BigDot on Dot. Holder exposes its Circle's Radius and OuterHolder its
    // Holder's, both as Radius. Card exposes a Rectangle's CornerRadius as Radius and BigCard is based on Card. Badge
    // is based on Circle and has a custom variable Radius. Ring is based on Circle and exposes a CornerRadius as Radius.
    // Loop contains itself and exposes that instance's Radius. Main has one instance of each, named like its type.
    private static (GumProjectSave Project, ComponentSave Main) MakeProjectWithRadiusVariables()
    {
        GumProjectSave project = MakeProjectWithShapeStandards();

        ComponentSave Add(string name, string baseType, string? instanceType = null, string? exposedVariable = null)
        {
            ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
            Gum.DataTypes.Variables.StateSave state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
            component.States.Add(state);
            if (instanceType != null)
            {
                component.Instances.Add(new InstanceSave { Name = "Inner", BaseType = instanceType });
                state.Variables.Add(new VariableSave { Name = "Inner." + exposedVariable, Type = "float", ExposedAsName = "Radius" });
            }
            project.Components.Add(component);
            return component;
        }

        Add("Dot", "Circle");
        Add("BigDot", "Dot");
        Add("Holder", "Container", "Circle", "Radius");
        Add("OuterHolder", "Container", "Holder", "Radius");
        Add("Card", "Container", "Rectangle", "CornerRadius");
        Add("BigCard", "Card");
        Add("Badge", "Circle").DefaultState!.Variables.Add(
            new VariableSave { Name = "Radius", Type = "float", Value = 3f, SetsValue = true, IsCustomVariable = true });
        Add("Ring", "Circle", "Rectangle", "CornerRadius");
        Add("Loop", "Container", "Loop", "Radius");
        ComponentSave main = Add("Main", "Container");
        foreach (string type in new[] { "Circle", "Rectangle", "Dot", "BigDot", "Holder", "OuterHolder", "Card", "BigCard", "Badge", "Ring", "Loop", "Deleted" })
        {
            main.Instances.Add(new InstanceSave { Name = type, BaseType = type });
        }
        return (project, main);
    }

    [Theory]
    [InlineData("Circle.Radius", true)]
    [InlineData("Dot.Radius", true)]
    [InlineData("BigDot.Radius", true)]
    [InlineData("Holder.Radius", true)]
    [InlineData("OuterHolder.Radius", true)]
    [InlineData("Holder.Inner.Radius", true)]
    [InlineData("Rectangle.Radius", false)]
    [InlineData("Card.Radius", false)]
    [InlineData("BigCard.Radius", false)]
    [InlineData("Badge.Radius", false)]
    [InlineData("Ring.Radius", false)]
    [InlineData("Loop.Radius", false)]
    [InlineData("Deleted.Radius", false)]
    [InlineData("Radius", false)]
    public void MigrateCircleRadiusToWidthHeight_ConvertsOnlyACirclesRadius(string variableName, bool isConverted)
    {
        foreach (bool isInCategory in new[] { false, true })
        {
            (GumProjectSave project, ComponentSave main) = MakeProjectWithRadiusVariables();
            Gum.DataTypes.Variables.StateSave state = main.DefaultState!;
            if (isInCategory)
            {
                state = new Gum.DataTypes.Variables.StateSave { Name = "Big" };
                StateSaveCategory category = new StateSaveCategory { Name = "Sizes" };
                category.States.Add(state);
                main.Categories.Add(category);
            }
            string prefix = variableName.Substring(0, variableName.Length - "Radius".Length);
            state.Variables.Add(new VariableSave { Name = prefix + "Width", Type = "float", Value = 80f, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = variableName, Type = "float", Value = 7f, SetsValue = true });

            project.MigrateCircleRadiusToWidthHeight().ShouldBe(isConverted);

            string[] expected = isConverted
                ? new[] { $"{prefix}Height=14", $"{prefix}Width=14" }
                : new[] { $"{variableName}=7", $"{prefix}Width=80" };
            state.Variables.Select(item => $"{item.Name}={item.Value}").ShouldBe(expected, ignoreOrder: true);
        }
    }

    [Theory]
    [InlineData("Dot", true)]
    [InlineData("BigDot", true)]
    [InlineData("Card", false)]
    [InlineData("Badge", false)]
    [InlineData("Ring", false)]
    public void MigrateCircleRadiusToWidthHeight_ConvertsAComponentsOwnRadius_OnlyWhenItIsTheCirclesOwn(string componentName, bool isConverted)
    {
        (GumProjectSave project, _) = MakeProjectWithRadiusVariables();
        ComponentSave component = project.Components.Single(item => item.Name == componentName);
        Gum.DataTypes.Variables.StateSave state = new Gum.DataTypes.Variables.StateSave { Name = "Big" };
        StateSaveCategory category = new StateSaveCategory { Name = "Sizes" };
        category.States.Add(state);
        component.Categories.Add(category);
        state.Variables.Add(new VariableSave { Name = "Radius", Type = "float", Value = 7f, SetsValue = true });

        project.MigrateCircleRadiusToWidthHeight().ShouldBe(isConverted);

        state.Variables.Select(item => $"{item.Name}={item.Value}").ShouldBe(
            isConverted ? new[] { "Width=14", "Height=14" } : new[] { "Radius=7" }, ignoreOrder: true);
    }

    [Fact]
    public void MigrateCircleRadiusToWidthHeight_ConvertsAnInstancesExposedRadius_WhenTheComponentHasAValueToo()
    {
        (GumProjectSave project, ComponentSave main) = MakeProjectWithRadiusVariables();
        VariableSave exposed = project.Components.Single(item => item.Name == "Holder").DefaultState!.Variables.Single();
        exposed.Value = 10f;
        main.DefaultState!.Variables.Add(new VariableSave { Name = "Holder.Radius", Type = "float", Value = 7f, SetsValue = true });

        // The order the elements are converted in must not matter, so Main comes last here.
        project.Components.IndexOf(main).ShouldBe(project.Components.Count - 1);
        project.MigrateCircleRadiusToWidthHeight();

        main.DefaultState!.Variables.Select(item => $"{item.Name}={item.Value}").ShouldBe(new[] { "Holder.Width=14", "Holder.Height=14" });
    }

    [Fact]
    public void Initialize_LegacyCircleStandardWithRadius_InstanceIsSizedFromRadius()
    {
        // Issue #5167 - a Circle saved before #2947 carries Radius alongside Width/Height (the
        // samples' Standards/Circle.gutx has Radius 16, Width 16, Height 16, in that file order).
        // The tool migrates Radius to Width = Height = Radius * 2 on load; the runtime must too,
        // or a game draws a different circle than the tool shows.
        GumProjectSave project = new GumProjectSave();
        StandardElementSave circle = new StandardElementSave { Name = "Circle" };
        Gum.DataTypes.Variables.StateSave circleDefault = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        circleDefault.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 16.0f, SetsValue = true });
        circleDefault.Variables.Add(new VariableSave { Name = "Radius", Type = "float", Value = 16.0f, SetsValue = true });
        circleDefault.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 16.0f, SetsValue = true });
        circle.States.Add(circleDefault);
        project.StandardElements.Add(circle);

        ScreenSave screen = new ScreenSave { Name = "StartScreen" };
        screen.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default" });
        screen.Instances.Add(new InstanceSave { Name = "CircleInstance", BaseType = "Circle" });
        project.Screens.Add(screen);

        project.Initialize();
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;
        // BaseTestClass.Dispose resets the registry, dropping this module-initializer default that
        // a running game always has.
        Gum.Renderables.DefaultStrokedCircleRenderable.RegisterRuntimeTypes();

        Gum.Wireframe.GraphicalUiElement screenGue = Gum.ElementSaveExtensionMethods.ToGraphicalUiElement(screen);
        Gum.Wireframe.GraphicalUiElement circleGue = screenGue.GetGraphicalUiElementByName("CircleInstance")!;

        circleGue.Width.ShouldBe(32.0f);
        circleGue.Height.ShouldBe(32.0f);
    }

    // Issue #3009 — Circle/Rectangle dropped the standalone gradient start (Red1/Green1/Blue1/
    // Alpha1); the start is now the active body color. The migration strips orphaned …1 channels
    // from Circle/Rectangle elements and instances, while leaving Arc (which keeps Color1 as an
    // obsolete shim) and Color2 untouched.
    private static GumProjectSave MakeProjectWithShapeStandards()
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string standardName in new[] { "Circle", "Rectangle", "Arc" })
        {
            StandardElementSave standard = new StandardElementSave { Name = standardName };
            standard.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default" });
            project.StandardElements.Add(standard);
        }
        return project;
    }

    [Fact]
    public void StripCircleRectangleGradientColor1_RemovesChannels_OnCircleInstance_KeepsColor2()
    {
        GumProjectSave project = MakeProjectWithShapeStandards();
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        component.Instances.Add(new InstanceSave { Name = "CircleInstance", BaseType = "Circle" });
        Gum.DataTypes.Variables.StateSave state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Red1", Type = "int", Value = 10, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Green1", Type = "int", Value = 20, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Blue1", Type = "int", Value = 30, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Alpha1", Type = "int", Value = 40, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "CircleInstance.Red2", Type = "int", Value = 50, SetsValue = true });
        component.States.Add(state);
        project.Components.Add(component);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;

        bool changed = project.StripCircleRectangleGradientColor1();

        changed.ShouldBeTrue();
        state.Variables.ShouldNotContain(v => v.Name == "CircleInstance.Red1");
        state.Variables.ShouldNotContain(v => v.Name == "CircleInstance.Green1");
        state.Variables.ShouldNotContain(v => v.Name == "CircleInstance.Blue1");
        state.Variables.ShouldNotContain(v => v.Name == "CircleInstance.Alpha1");
        state.Variables.ShouldContain(v => v.Name == "CircleInstance.Red2");
    }

    [Fact]
    public void StripCircleRectangleGradientColor1_RemovesUnqualifiedChannels_OnRectangleStandardElement()
    {
        GumProjectSave project = MakeProjectWithShapeStandards();
        StandardElementSave rectangle = project.StandardElements.First(s => s.Name == "Rectangle");
        Gum.DataTypes.Variables.StateSave state = rectangle.States.First();
        state.Variables.Add(new VariableSave { Name = "Red1", Type = "int", Value = 1, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Alpha1", Type = "int", Value = 2, SetsValue = true });
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;

        bool changed = project.StripCircleRectangleGradientColor1();

        changed.ShouldBeTrue();
        state.Variables.ShouldNotContain(v => v.Name == "Red1");
        state.Variables.ShouldNotContain(v => v.Name == "Alpha1");
    }

    [Fact]
    public void StripCircleRectangleGradientColor1_LeavesArcInstance_Untouched()
    {
        GumProjectSave project = MakeProjectWithShapeStandards();
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        component.Instances.Add(new InstanceSave { Name = "ArcInstance", BaseType = "Arc" });
        Gum.DataTypes.Variables.StateSave state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "ArcInstance.Red1", Type = "int", Value = 10, SetsValue = true });
        component.States.Add(state);
        project.Components.Add(component);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;

        bool changed = project.StripCircleRectangleGradientColor1();

        changed.ShouldBeFalse();
        state.Variables.ShouldContain(v => v.Name == "ArcInstance.Red1");
    }

    // Frame is based on Rectangle, so only its own Red1 is the old gradient start.
    [Fact]
    public void StripCircleRectangleGradientColor1_LeavesCustomAndExposedVariables_Untouched()
    {
        GumProjectSave project = MakeProjectWithShapeStandards();
        ComponentSave frame = new ComponentSave { Name = "Frame", BaseType = "Rectangle" };
        frame.Instances.Add(new InstanceSave { Name = "ArcInstance", BaseType = "Arc" });
        Gum.DataTypes.Variables.StateSave frameState = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        frameState.Variables.Add(new VariableSave { Name = "ArcInstance.Red1", Type = "int", Value = 10, ExposedAsName = "Red1", SetsValue = true });
        frameState.Variables.Add(new VariableSave { Name = "Blue1", Type = "int", Value = 20, IsCustomVariable = true, SetsValue = true });
        frame.States.Add(frameState);
        project.Components.Add(frame);
        ScreenSave screen = new ScreenSave { Name = "Main" };
        screen.Instances.Add(new InstanceSave { Name = "FrameInstance", BaseType = "Frame" });
        Gum.DataTypes.Variables.StateSave state = new Gum.DataTypes.Variables.StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "FrameInstance.Red1", Type = "int", Value = 30, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "FrameInstance.Blue1", Type = "int", Value = 40, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "FrameInstance.Green1", Type = "int", Value = 50, SetsValue = true });
        screen.States.Add(state);
        project.Screens.Add(screen);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;

        project.StripCircleRectangleGradientColor1();

        frameState.Variables.Select(item => item.Name).ShouldBe(new[] { "ArcInstance.Red1", "Blue1" });
        state.Variables.Select(item => item.Name).ShouldBe(new[] { "FrameInstance.Red1", "FrameInstance.Blue1" });
    }

    [Fact]
    public void V1GumxFormat_DeserializesScreenReferenceNamesCorrectly()
    {
        const string v1Xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <ScreenReference>
                <ElementType>Screen</ElementType>
                <LinkType>ReferenceOriginal</LinkType>
                <Name>MainMenu</Name>
              </ScreenReference>
            </GumProjectSave>
            """;

        var deserializer = FileManager.GetXmlSerializer(typeof(GumProjectSave));
        GumProjectSave project;
        using (var reader = new StringReader(v1Xml))
        {
            project = (GumProjectSave)deserializer.Deserialize(reader)!;
        }

        project.ScreenReferences.Count.ShouldBe(1);
        project.ScreenReferences[0].Name.ShouldBe("MainMenu");
    }

    [Fact]
    public void V2GumxFormat_DeserializesScreenReferenceNamesCorrectly()
    {
        const string v2Xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Version>2</Version>
              <ScreenReference Name="MainMenu" />
            </GumProjectSave>
            """;

        var deserializer = GumFileSerializer.GetGumProjectCompactSerializer();
        GumProjectSave project;
        using (var reader = new StringReader(v2Xml))
        {
            project = (GumProjectSave)deserializer.Deserialize(reader)!;
        }

        project.ScreenReferences.Count.ShouldBe(1);
        project.ScreenReferences[0].Name.ShouldBe("MainMenu");
    }

    // Czech collation sorts "ch" after "h", so a CurrentCulture sort orders these two names
    // differently on a cs-CZ machine than on an en-US one, and the project re-saves reordered
    // there (#5207).
    [Fact]
    public void SortElementsAndReferencesByName_OrdersTheSame_UnderADifferentCulture()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("cs-CZ");
            GumProjectSave project = new GumProjectSave();
            project.ComponentReferences.Add(new ElementReference { Name = "HealthBar", ElementType = ElementType.Component });
            project.ComponentReferences.Add(new ElementReference { Name = "CheckBox", ElementType = ElementType.Component });
            project.Components.Add(new ComponentSave { Name = "HealthBar" });
            project.Components.Add(new ComponentSave { Name = "CheckBox" });

            project.SortElementsAndReferencesByName();

            project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "CheckBox", "HealthBar" });
            project.Components.Select(item => item.Name).ShouldBe(new[] { "CheckBox", "HealthBar" });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    // Loading sorts every reference list by name, so a list saved in the order its entries were
    // added (a new project's standards, a component added after others) would reorder on the next
    // save after reopening (#5194). Save writes the same order load produces.
    [Theory]
    [InlineData("Project.gumx")]
    [InlineData("Project.gumj")]
    public void Save_WritesReferencesInNameOrder_WhenAddedOutOfOrder(string projectFileName)
    {
        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            GumProjectSave project = new GumProjectSave { Version = GumProjectSave.NativeVersion };
            project.ScreenReferences.Add(new ElementReference { Name = "Title", ElementType = ElementType.Screen });
            project.ScreenReferences.Add(new ElementReference { Name = "Options", ElementType = ElementType.Screen });
            project.ComponentReferences.Add(new ElementReference { Name = "Slider", ElementType = ElementType.Component });
            project.ComponentReferences.Add(new ElementReference { Name = "Button", ElementType = ElementType.Component });
            project.StandardElementReferences.Add(new ElementReference { Name = "Text", ElementType = ElementType.Standard });
            project.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
            project.BehaviorReferences.Add(new Gum.DataTypes.Behaviors.BehaviorReference { Name = "SliderBehavior" });
            project.BehaviorReferences.Add(new Gum.DataTypes.Behaviors.BehaviorReference { Name = "ButtonBehavior" });
            string projectPath = Path.Combine(folder, projectFileName);
            Directory.CreateDirectory(folder);

            project.Save(projectPath, saveElements: false);

            GumProjectSave loaded = GumProjectSave.Load(projectPath, out _)!;
            loaded.ScreenReferences.Select(item => item.Name).ShouldBe(new[] { "Options", "Title" });
            loaded.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Button", "Slider" });
            loaded.StandardElementReferences.Select(item => item.Name).ShouldBe(new[] { "Container", "Text" });
            loaded.BehaviorReferences.Select(item => item.Name).ShouldBe(new[] { "ButtonBehavior", "SliderBehavior" });
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void ContainingAssembly_EmbedsIlLinkDescriptor_PreservingSaveClassesForTrimmedPublish()
    {
        // Pins the fix for #4104: PublishTrimmed console/game builds crashed on GumProjectSave.Load
        // with "cannot be serialized because it does not have a parameterless constructor", because
        // the trimmer can't see the reflection-based construction XmlSerializer does internally.
        // This embedded resource tells the .NET trimmer to keep every save-class member instead.
        var assembly = typeof(GumProjectSave).Assembly;

        assembly.GetManifestResourceNames().ShouldContain("ILLink.Descriptors.xml");

        using var stream = assembly.GetManifestResourceStream("ILLink.Descriptors.xml")!;
        using var reader = new StreamReader(stream);
        string descriptorXml = reader.ReadToEnd();

        descriptorXml.ShouldContain($"assembly fullname=\"{assembly.GetName().Name}\"");
        descriptorXml.ShouldContain("preserve=\"all\"");
    }

    [Fact]
    public void GetXmlUnsupportedMessage_XmlProjectUnderNativeAot_NamesFileAndJsonConversion()
    {
        string? message = GumProjectSave.GetXmlUnsupportedMessage(
            "C:/Game/Content/GumProject/MyGame.gumx", isJsonFormat: false, isNativeAot: true);

        message.ShouldNotBeNull();
        message.ShouldContain("C:/Game/Content/GumProject/MyGame.gumx");
        message.ShouldContain("NativeAOT");
        message.ShouldContain("gumcli convert-to-json");
        message.ShouldContain(".gumj");
    }

    [Fact]
    public void GetXmlFileUnsupportedMessage_NamesFileAndJsonExtensions()
    {
        string message = GumProjectSave.GetXmlFileUnsupportedMessage("C:/Game/Snapshot.gumx");

        message.ShouldContain("C:/Game/Snapshot.gumx");
        message.ShouldContain("NativeAOT");
        message.ShouldContain(".gumj");
        message.ShouldContain(".gucj");
    }

    [Fact]
    public void GetXmlUnsupportedMessage_JsonProjectUnderNativeAot_ReturnsNull()
    {
        GumProjectSave.GetXmlUnsupportedMessage("MyGame.gumj", isJsonFormat: true, isNativeAot: true)
            .ShouldBeNull();
    }

    [Fact]
    public void GetXmlUnsupportedMessage_XmlProjectWithoutNativeAot_ReturnsNull()
    {
        GumProjectSave.GetXmlUnsupportedMessage("MyGame.gumx", isJsonFormat: false, isNativeAot: false)
            .ShouldBeNull();
    }
}
