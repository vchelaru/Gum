using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.ToolsUtilities;
public class FileManagerTests : IDisposable
{
    private readonly Func<string, Stream>? _previousHook = FileManager.CustomGetStreamFromFile;
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;
    private readonly bool? _previousIsMobileOverride = FileManager.IsMobileOverride;

    public void Dispose()
    {
        FileManager.IsMobileOverride = _previousIsMobileOverride;
        FileManager.CustomGetStreamFromFile = _previousHook;
        CultureInfo.CurrentCulture = _previousCulture;
    }

    // "." segments name the directory they are in, so a path spelled with one is the same file as without (#6910).
    // A leading "./" stays: on mobile it marks a path that is already resolved (#4548).
    [Theory]
    [InlineData("c/dir/./sheet.png", "c/dir/sheet.png")]
    [InlineData("c/dir/././sheet.png", "c/dir/sheet.png")]
    [InlineData("c\\dir\\.\\sheet.png", "c/dir/sheet.png")]
    [InlineData("c/dir/./../sheet.png", "c/sheet.png")]
    [InlineData("./c/dir/sheet.png", "./c/dir/sheet.png")]
    [InlineData("c/dir/.hidden/sheet.png", "c/dir/.hidden/sheet.png")]
    [InlineData("c/dir/sheet.v1.png", "c/dir/sheet.v1.png")]
    public void RemoveDotDotSlash_CollapsesDotSegmentsAndKeepsALeadingDotSlash(string input, string expected)
    {
        string result = FileManager.RemoveDotDotSlash(input);

        result.ShouldBe(expected.Replace('/', Path.DirectorySeparatorChar));
    }

    // Shapes the callers already rely on: content loaders prefix RelativeDirectory (absolute, with a
    // trailing separator) and FilePath rejects a result that still starts with "..".
    [Theory]
    [InlineData("c/a/../b.png", "c/b.png")]
    [InlineData("a/../../b.png", "../b.png")]
    [InlineData("../a/b.png", "../a/b.png")]
    [InlineData("C:/a/../b.png", "C:/b.png")]
    [InlineData("/home/user/../x.png", "/home/x.png")]
    [InlineData("c/dir/", "c/dir/")]
    [InlineData("c/dir/sub/../", "c/dir/")]
    [InlineData("./c/a/../b.png", "./c/b.png")]
    [InlineData("", "")]
    public void RemoveDotDotSlash_KeepsTheShapesCallersDependOn(string input, string expected)
    {
        FileManager.RemoveDotDotSlash(input).ShouldBe(expected.Replace('/', Path.DirectorySeparatorChar));
    }

    // #6927: a one-character first directory lost the leading separator, a ".." above the root threw, a
    // trailing "." stayed, and "a/.//b" left a doubled separator, so each spelled one file differently.
    [Theory]
    [InlineData("/a/../b.png", "/b.png")]
    [InlineData("/../b.png", "/b.png")]
    [InlineData("C:/../b.png", "C:/b.png")]
    [InlineData("c/dir/.", "c/dir/")]
    [InlineData("c/dir/sub/..", "c/dir/")]
    [InlineData("a/.//b.png", "a/b.png")]
    [InlineData("a//b.png", "a/b.png")]
    public void RemoveDotDotSlash_KeepsALeadingSeparatorAndCollapsesEveryDotSegment(string input, string expected)
    {
        FileManager.RemoveDotDotSlash(input).ShouldBe(expected.Replace('/', Path.DirectorySeparatorChar));
    }

    // A URL is not a file path: its "//" is part of the scheme and must survive.
    [Fact]
    public void RemoveDotDotSlash_LeavesTheSchemeSeparatorOfAUrl()
    {
        FileManager.RemoveDotDotSlash("https://example.com/a.png")
            .ShouldBe("https://example.com/a.png".Replace('/', Path.DirectorySeparatorChar));
    }

    // Differential against a walk: following the segments of the input and of the result from the same
    // starting folder must end in the same place, and the result must be fully collapsed.
    [Fact]
    public void RemoveDotDotSlash_MatchesAWalkOfTheSegments_ForRandomPaths()
    {
        string[] prefixes = { "", "", "/", "./", "C:/", "//" };
        string[] segmentPool = { "a", "bb", "c.png", ".hidden", "..", "..", ".", "" };
        Random random = new(6927);
        char separator = Path.DirectorySeparatorChar;

        int cases = SweepScale.Cases(3000);
        for (int caseIndex = 0; caseIndex < cases; caseIndex++)
        {
            StringBuilder builder = new(prefixes[random.Next(prefixes.Length)]);
            int segmentCount = random.Next(1, 7);
            for (int i = 0; i < segmentCount; i++)
            {
                if (i > 0)
                {
                    builder.Append(random.Next(2) == 0 ? '/' : '\\');
                }
                builder.Append(segmentPool[random.Next(segmentPool.Length)]);
            }
            string input = builder.ToString();

            string result = Should.NotThrow(() => FileManager.RemoveDotDotSlash(input), input);

            Walk(result).ShouldBe(Walk(input), $"input: {input}  result: {result}");
            FileManager.RemoveDotDotSlash(result).ShouldBe(result, $"not idempotent for input: {input}");

            int prefixLength = result.TakeWhile(c => c == separator).Count();
            result.Substring(0, prefixLength).ShouldBe(
                new string(input.Replace('\\', separator).Replace('/', separator).TakeWhile(c => c == separator).ToArray()),
                $"leading separators changed for input: {input}");

            string[] segments = result.Substring(prefixLength).TrimEnd(separator).Split(separator);
            bool isRooted = prefixLength > 0 || (segments[0].Length == 2 && segments[0][1] == ':');
            bool pastLeadingDots = false;
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                if (segments.Length == 1 && segment.Length == 0)
                {
                    continue;
                }
                segment.ShouldNotBeEmpty($"doubled separator in result: {result}");
                if (segment == ".")
                {
                    (i == 0 && prefixLength == 0).ShouldBeTrue($"'.' left in result: {result}");
                }
                else if (segment == "..")
                {
                    (!isRooted && !pastLeadingDots).ShouldBeTrue($"uncollapsed '..' in result: {result}");
                }
                else
                {
                    pastLeadingDots = true;
                }
            }
        }
    }

    // Where a path leads when its segments are followed one at a time: from the root for a rooted path,
    // from a folder eight levels deep for a relative one.
    private static string Walk(string path)
    {
        string normalized = path.Replace('\\', '/');
        string body = normalized.TrimStart('/');
        string root;
        List<string> location = new();
        List<string> segments = body.Split('/').ToList();
        if (body.Length != normalized.Length)
        {
            root = "/";
        }
        else if (segments[0].Length == 2 && segments[0][1] == ':')
        {
            root = segments[0];
            segments.RemoveAt(0);
        }
        else
        {
            root = "relative";
            location.AddRange(new[] { "r1", "r2", "r3", "r4", "r5", "r6", "r7", "r8" });
        }

        foreach (string segment in segments)
        {
            if (segment == "" || segment == ".")
            {
                continue;
            }
            if (segment == "..")
            {
                if (location.Count > 0)
                {
                    location.RemoveAt(location.Count - 1);
                }
                continue;
            }
            location.Add(segment);
        }
        return root + ":" + string.Join("/", location);
    }

    // FilePath collapsed doubled separators with Replace("//", "/"), which does nothing on Windows, where
    // RemoveDotDotSlash has already turned every separator into a backslash (#6910). The collapse is
    // tested with an explicit separator so both platforms' behavior is pinned on any OS.
    [Theory]
    [InlineData("art\\\\sheet.png", '\\', "art\\sheet.png")]
    [InlineData("art//sheet.png", '/', "art/sheet.png")]
    [InlineData("art///sheet.png", '/', "art/sheet.png")]
    [InlineData("C:\\art\\\\x\\\\\\sheet.png", '\\', "C:\\art\\x\\sheet.png")]
    [InlineData("\\\\server\\\\share\\sheet.png", '\\', "\\\\server\\share\\sheet.png")]
    [InlineData("art\\sheet.png", '\\', "art\\sheet.png")]
    public void CollapseDoubledSeparators_CollapsesRunsAndKeepsANetworkPrefix(string input, char separator, string expected)
    {
        FilePath.CollapseDoubledSeparators(input, separator).ShouldBe(expected);
    }

    // GetExtension read the final dot with the ordinal char overload but located the separators with
    // LastIndexOf(string), which compares by the current culture. Where that reported a separator
    // past the dot, every path returned no extension at all - which silently emptied every
    // extension-filtered file search, including the one that finds plugins and the one a game uses
    // to resolve a content file whose extension was not given.
    [Theory]
    // th-TH is the culture this was reported under: a Thai user saw no plugins at all, because
    // every path parsed as having no extension.
    [InlineData("th-TH")]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    [InlineData("")]
    public void GetExtension_ReadsTheExtension_WhateverTheCurrentCulture(string cultureName)
    {
        CultureInfo.CurrentCulture = new CultureInfo(cultureName);

        FileManager.GetExtension(@"C:\Gum Tool\Test\Plugins\CodeOutputPlugin\CodeOutputPlugin.dll")
            .ShouldBe("dll");
        FileManager.GetExtension("C:/Gum Tool/Test/Plugins/CodeOutputPlugin/CodeOutputPlugin.dll")
            .ShouldBe("dll");
        // A dot in a folder name, with no extension on the file itself, still has none.
        FileManager.GetExtension(@"C:\folder.with.dots\FileWithNoExtension").ShouldBe("");
    }

    // Android and iOS file systems are case-sensitive and use '/', so a lowercased,
    // backslashed app directory names a folder that does not exist on the device.
    [Fact]
    public void ExeLocation_OnMobile_ShouldPreserveTheAppDirectoryCaseAndSeparators()
    {
        FileManager.IsMobileOverride = true;

        FileManager.ExeLocation.ShouldBe(AppContext.BaseDirectory);
    }

    // Blazor WebAssembly reports "/" as its base directory. A doubled separator ("//") reads as a
    // network path, which IsRefusedPath refuses, so no loose file loads on the web (#9122).
    [Fact]
    public void ExeLocationFrom_RootBaseDirectory_ShouldNotDoubleTheSeparator()
    {
        string root = Path.GetPathRoot(Path.GetTempPath())!;

        FileManager.ExeLocationFrom("/").ShouldBe(Path.DirectorySeparatorChar.ToString());
        FileManager.ExeLocationFrom(root).ShouldBe(root);
    }

    [Fact]
    public void ExeLocationFrom_AppDirectory_ShouldEndWithOneSeparator()
    {
        char separator = Path.DirectorySeparatorChar;
        string appDirectory = Path.Combine(Path.GetTempPath(), "GumApp") + separator;

        FileManager.ExeLocationFrom(appDirectory).ShouldBe(appDirectory);
    }

    [Fact]
    public void GetStreamForFile_ShouldThrowFileNotFoundException_WhenCustomHookReturnsNull()
    {
        FileManager.CustomGetStreamFromFile = _ => null!;

        var ex = Should.Throw<IOException>(() => FileManager.GetStreamForFile("anything.gumx"));

        ex.InnerException.ShouldBeOfType<FileNotFoundException>();
        // GetStreamForFile normalizes the path to absolute before invoking the hook so that
        // it agrees with FileExists on what file is being asked for. The FileNotFoundException
        // therefore carries the absolute path, not the original relative input.
        ((FileNotFoundException)ex.InnerException!).FileName.ShouldEndWith("anything.gumx");
        Path.IsPathRooted(((FileNotFoundException)ex.InnerException!).FileName).ShouldBeTrue();
    }

    // The web hook reports a file the server doesn't have (a 404) as a plain IOException.
    [Fact]
    public void FileExists_ShouldReturnFalse_WhenCustomHookThrowsIOException()
    {
        FileManager.CustomGetStreamFromFile = requestedPath =>
            throw new IOException("HTTP request failed. Status:404");

        FileManager.FileExists("NotOnTheServer_" + Guid.NewGuid().ToString("N") + ".json").ShouldBeFalse();
    }

    // #5225: a .gumpkg hook serves only its bundle and throws for anything else. FileExists reports a
    // loose file as existing, so GetStreamForFile must read it from disk rather than asking only the hook.
    [Fact]
    public void GetStreamForFile_WhenLooseFileExistsAndHookDoesNotServeIt_ShouldReadTheLooseFile()
    {
        string loosePath = Path.Combine(Path.GetTempPath(), "GumLooseOverHook_" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(loosePath, "loose");
        FileManager.CustomGetStreamFromFile = requestedPath =>
            throw new FileNotFoundException("Not in the bundle.", requestedPath);

        try
        {
            FileManager.FileExists(loosePath).ShouldBeTrue();
            using StreamReader reader = new(FileManager.GetStreamForFile(loosePath));

            reader.ReadToEnd().ShouldBe("loose");
        }
        finally
        {
            File.Delete(loosePath);
        }
    }

    // A loaded .gumpkg must override stale loose copies at the same path (gumcli pack writes the bundle
    // next to the .gumx by default), so the hook wins whenever it serves the file.
    [Fact]
    public void GetStreamForFile_WhenHookServesAFileThatIsAlsoOnDisk_ShouldReturnTheHookContent()
    {
        string loosePath = Path.Combine(Path.GetTempPath(), "GumHookOverLoose_" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(loosePath, "loose");
        FileManager.CustomGetStreamFromFile = _ => new MemoryStream(Encoding.UTF8.GetBytes("bundled"));

        try
        {
            using StreamReader reader = new(FileManager.GetStreamForFile(loosePath));

            reader.ReadToEnd().ShouldBe("bundled");
        }
        finally
        {
            File.Delete(loosePath);
        }
    }

    // #5222: callers pair FileExists(p) with GetStreamForFile(p), so the hook must see one path shape
    // for both, including an absolute path with ".." and mixed separators.
    [Fact]
    public void GetStreamForFile_ShouldHandTheHookTheSamePathAsFileExists_ForAnAbsolutePath()
    {
        string root = Path.Combine(Path.GetTempPath(), "GumHookPathShape_" + Guid.NewGuid().ToString("N"));
        string requested = root + "/Project/../Shared\\X.behx";
        List<string> hookPaths = new();
        FileManager.CustomGetStreamFromFile = requestedPath =>
        {
            hookPaths.Add(requestedPath);
            return new MemoryStream(Encoding.UTF8.GetBytes("bundled"));
        };

        FileManager.FileExists(requested).ShouldBeTrue();
        using (Stream stream = FileManager.GetStreamForFile(requested)) { }

        hookPaths.Count.ShouldBe(2);
        hookPaths[1].ShouldBe(hookPaths[0]);
        hookPaths[0].ShouldNotContain("..");
        // Case must survive normalization; Linux and macOS CI read files case-sensitively.
        hookPaths[0].ShouldEndWith(Path.DirectorySeparatorChar + "Shared" + Path.DirectorySeparatorChar + "X.behx", Case.Sensitive);
    }

    [Fact]
    public void FromFileText_ShouldLoad_WhenPathHasDotDotSlash()
    {
        System.IO.Directory.CreateDirectory("DirectoryA1");
        System.IO.Directory.CreateDirectory("DirectoryB1");

        System.IO.File.WriteAllText("DirectoryA1/test.txt", "Test content A");

        var text = FileManager.FromFileText("DirectoryB1/../DirectoryA1/test.txt");

        text.ShouldBe("Test content A");
    }

    [Fact]
    public void FromFileText_ShouldLoad_WhenPathHasBackSlashes()
    {

        System.IO.Directory.CreateDirectory("DirectoryA2");
        System.IO.Directory.CreateDirectory("DirectoryB2");

        System.IO.File.WriteAllText("DirectoryA2/test.txt", "Test content A");
        System.IO.File.WriteAllText("DirectoryA2/test2.txt", "Test content A2");

        var text = FileManager.FromFileText("DirectoryA2\\test.txt");
        var text2 = FileManager.FromFileText("DirectoryB2\\..\\DirectoryA2\\test2.txt");

        text.ShouldBe("Test content A");
        text2.ShouldBe("Test content A2");
    }

    // --- macOS .app bundle content resolution (issue #731) ---------------------------------------
    // In a macOS .app bundle the executable lives in <Bundle>.app/Contents/MacOS/ but loose content
    // ships in <Bundle>.app/Contents/Resources/. GetMacOSBundleResourcesPath is the pure path-math
    // seam that rebases an exe-relative absolute path onto the sibling Resources directory. It is OS-
    // and filesystem-agnostic (it takes the exe directory as a parameter), so these tests exercise the
    // real fix logic on every CI OS, not just macos-15. The end-to-end "launch from a real .app" check
    // lives in the macOS-only CI step.

    private static string Bundle(params string[] segments) =>
        Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, segments);

    [Fact]
    public void GetMacOSBundleResourcesPath_ShouldRebaseOntoResources_WhenExeIsInMacOSBundle()
    {
        string exeDirectory = Bundle("Apps", "MyGame.app", "Contents", "MacOS") + Path.DirectorySeparatorChar;
        string absolutePath = exeDirectory + Path.Combine("Content", "fonts", "test.fnt");

        string? result = FileManager.GetMacOSBundleResourcesPath(absolutePath, exeDirectory);

        result.ShouldBe(Bundle("Apps", "MyGame.app", "Contents", "Resources", "Content", "fonts", "test.fnt"));
    }

    [Fact]
    public void GetMacOSBundleResourcesPath_ShouldReturnNull_WhenExeIsNotInBundle()
    {
        string exeDirectory = Bundle("Apps", "MyGame") + Path.DirectorySeparatorChar;
        string absolutePath = exeDirectory + Path.Combine("Content", "fonts", "test.fnt");

        FileManager.GetMacOSBundleResourcesPath(absolutePath, exeDirectory).ShouldBeNull();
    }

    [Fact]
    public void GetMacOSBundleResourcesPath_ShouldReturnNull_WhenPathIsNotUnderExeDirectory()
    {
        string exeDirectory = Bundle("Apps", "MyGame.app", "Contents", "MacOS") + Path.DirectorySeparatorChar;
        string absolutePath = Bundle("SomewhereElse", "Content", "fonts", "test.fnt");

        FileManager.GetMacOSBundleResourcesPath(absolutePath, exeDirectory).ShouldBeNull();
    }

    [Fact]
    public void ClearDirectoryContents_ShouldDeleteFilesAndSubdirectories_ButKeepDirectoryItself()
    {
        string root = Path.Combine(Path.GetTempPath(), "GumClearDirectoryContentsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string subDirectory = Path.Combine(root, "SubDirectory");
        Directory.CreateDirectory(subDirectory);
        File.WriteAllText(Path.Combine(root, "file.txt"), "contents");
        File.WriteAllText(Path.Combine(subDirectory, "nested.txt"), "contents");

        try
        {
            FileManager.ClearDirectoryContents(root);

            Directory.Exists(root).ShouldBeTrue();
            Directory.GetFileSystemEntries(root).ShouldBeEmpty();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // A save that would write the bytes already on disk leaves the file alone, so a watcher sees no event (#8445).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_ShouldLeaveTheFileUntouched_WhenItAlreadyHoldsTheSameBytes(bool json)
    {
        string root = Path.Combine(Path.GetTempPath(), "GumXmlSerializeTests_" + Guid.NewGuid().ToString("N"));
        string fileName = Path.Combine(root, "Sub", "values.txt");
        DateTime oldTime = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        void Save(string value)
        {
            if (json)
            {
                Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.WriteToFile(fileName, "\"" + value + "\"");
            }
            else
            {
                FileManager.XmlSerialize(new List<string> { value }, fileName);
            }
        }

        try
        {
            Save("a");
            File.SetLastWriteTimeUtc(fileName, oldTime);

            Save("a");
            File.GetLastWriteTimeUtc(fileName).ShouldBe(oldTime);

            Save("b");
            File.GetLastWriteTimeUtc(fileName).ShouldNotBe(oldTime);
            File.ReadAllText(fileName).ShouldContain("b");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // Unix would let the save replace it, since only the folder has to be writable there (#9529).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_ShouldLeaveAReadOnlyFileAlone_OnEveryOperatingSystem(bool json)
    {
        string root = Path.Combine(Path.GetTempPath(), "GumReadOnlySaveTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string fileName = Path.Combine(root, "values.txt");
        File.WriteAllText(fileName, "old");
        File.SetAttributes(fileName, FileAttributes.ReadOnly);

        try
        {
            UnauthorizedAccessException exception = Should.Throw<UnauthorizedAccessException>(() =>
            {
                if (json)
                {
                    Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.WriteToFile(fileName, "1");
                }
                else
                {
                    FileManager.XmlSerialize(new List<string> { "new" }, fileName);
                }
            });

            exception.Message.ShouldContain("'" + fileName + "'");
            File.ReadAllText(fileName).ShouldBe("old");
            Directory.GetFiles(root).ShouldHaveSingleItem();
            FileManager.WriteBytesIfChanged(fileName, System.Text.Encoding.UTF8.GetBytes("old")).ShouldBeFalse();
        }
        finally
        {
            File.SetAttributes(fileName, FileAttributes.Normal);
            Directory.Delete(root, recursive: true);
        }
    }

    // A full disk, for example (#9529).
    [Fact]
    public void ReplaceFile_ShouldKeepTheOldFile_WhenTheWriteFailsPartway()
    {
        string root = Path.Combine(Path.GetTempPath(), "GumFailedSaveTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string fileName = Path.Combine(root, "values.txt");
        File.WriteAllText(fileName, "old");

        try
        {
            Should.Throw<IOException>(() => FileManager.ReplaceFile(fileName, stream =>
            {
                stream.WriteByte(1);
                throw new IOException("No space left on device");
            }));

            Directory.GetFiles(root).ShouldBe(new[] { fileName });
            File.ReadAllText(fileName).ShouldBe("old");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ClearDirectoryContents_ShouldNotThrow_WhenDirectoryDoesNotExist()
    {
        string missingDirectory = Path.Combine(Path.GetTempPath(), "GumClearDirectoryContentsTests_Missing_" + Guid.NewGuid().ToString("N"));

        Should.NotThrow(() => FileManager.ClearDirectoryContents(missingDirectory));
    }

    [Fact]
    public void GetAllFilesInDirectory_ShouldPreserveCase_WhenNoFileTypeSpecified()
    {
        // Regression for #4481: the no-fileType branch standardized each result through
        // Standardize(files[i]) (default preserveCase: false), lowercasing every enumerated
        // filename even though Directory.GetFiles returns the real on-disk casing.
        string directory = Path.Combine(Path.GetTempPath(), "GumGetAllFilesInDirectoryTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "MyFile.txt"), "contents");

            List<string> files = FileManager.GetAllFilesInDirectory(directory, null);

            files.ShouldContain(f => Path.GetFileName(f) == "MyFile.txt");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FindAndAddExtension_ShouldPreserveCase_WhenMatchFound()
    {
        // Regression for #4481: FindAndAddExtension lowercased its input fileName via
        // Standardize(fileName) (default preserveCase: false) before comparing it against
        // case-preserved entries from GetAllFilesInDirectory, so a mixed-case lookup mismatched
        // the actual on-disk file case.
        string directory = Path.Combine(Path.GetTempPath(), "GumFindAndAddExtensionTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string realFile = Path.Combine(directory, "MyFile.txt");
            File.WriteAllText(realFile, "contents");

            string result = FileManager.FindAndAddExtension(Path.Combine(directory, "MyFile"));

            Path.GetFileName(result).ShouldBe("MyFile.txt");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GetMacOSBundleResourcesPath_ShouldResolveRealFile_WhenContentShippedInResources()
    {
        // Build a real .app directory layout in a temp dir: content physically in Resources, nothing
        // under MacOS. This proves the rebased path points at the actual on-disk file.
        string bundleRoot = Path.Combine(Path.GetTempPath(), "GumBundleTest_" + Guid.NewGuid().ToString("N"));
        string exeDirectory = Path.Combine(bundleRoot, "MyGame.app", "Contents", "MacOS") + Path.DirectorySeparatorChar;
        string resourcesContentDirectory = Path.Combine(bundleRoot, "MyGame.app", "Contents", "Resources", "Content", "fonts");
        try
        {
            Directory.CreateDirectory(exeDirectory);
            Directory.CreateDirectory(resourcesContentDirectory);
            string realFile = Path.Combine(resourcesContentDirectory, "test.fnt");
            File.WriteAllText(realFile, "font data");

            string exeRelativePath = exeDirectory + Path.Combine("Content", "fonts", "test.fnt");
            File.Exists(exeRelativePath).ShouldBeFalse();

            string? rebased = FileManager.GetMacOSBundleResourcesPath(exeRelativePath, exeDirectory);

            rebased.ShouldNotBeNull();
            File.Exists(rebased).ShouldBeTrue();
            File.ReadAllText(rebased!).ShouldBe("font data");
        }
        finally
        {
            if (Directory.Exists(bundleRoot))
            {
                Directory.Delete(bundleRoot, recursive: true);
            }
        }
    }
}
