using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Content;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.ToolsUtilities;

/// <summary>
/// A project file can name any path for a file it references. Gum refuses network (UNC) paths, device
/// paths and paths with invalid characters, and treats them as missing files (#8909).
/// </summary>
public class RefusedFilePathTests : BaseTestClass
{
    private readonly List<string> _hookRequests = new();

    [Theory]
    [InlineData(@"\\server\share\x.png")]
    [InlineData("//server/share/x.png")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData(@"\\?\C:\x.png")]
    [InlineData(@"\??\C:\x.png")]
    [InlineData("C:/dir/a|b.png")]
    [InlineData("dir/a<b.png")]
    [InlineData("dir/a\"b.png")]
    [InlineData("dir/a\tb.png")]
    public void IsRefusedPath_NetworkDeviceOrInvalidCharacters_IsTrue(string path)
    {
        FileManager.IsRefusedPath(path).ShouldBeTrue();
    }

    [Theory]
    [InlineData(@"..\..\x.png")]
    [InlineData("../../x.png")]
    [InlineData(@"D:\other\x.png")]
    [InlineData("D:/other/x.png")]
    [InlineData("/home/user/x.png")]
    [InlineData("./x.png")]
    [InlineData("x.png")]
    [InlineData("")]
    public void IsRefusedPath_RelativeOrLocalAbsolute_IsFalse(string path)
    {
        FileManager.IsRefusedPath(path).ShouldBeFalse();
    }

    // .NET on macOS and Linux sees a backslash network path as relative; Gum must not, or resolving it
    // against a root hides it from IsRefusedPath (#8949). Passes on Windows either way.
    [Theory]
    [InlineData(@"\\server\share\x.png")]
    [InlineData(@"\/server/share/x.png")]
    [InlineData("//server/share/x.png")]
    public void IsRelative_NetworkPath_IsFalseOnEveryOS(string path)
    {
        FileManager.IsRelative(path).ShouldBeFalse();
    }

    // A project on a network share loads its own files; anything naming another server or share is refused.
    [Theory]
    [InlineData(@"\\nas\team\proj\Art\x.png", @"\\nas\team\proj\", false)]
    [InlineData(@"\\NAS\Team\other\x.png", @"\\nas\team\proj\", false)]
    [InlineData("//nas/team/proj/x.png", @"\\nas\team\proj\", false)]
    [InlineData(@"\\evil\team\proj\x.png", @"\\nas\team\proj\", true)]
    [InlineData(@"\\nas\other\x.png", @"\\nas\team\proj\", true)]
    [InlineData(@"\\nas\team\proj\x.png", @"C:\proj\", true)]
    [InlineData(@"\\nas\team\proj\x.png", "/home/user/proj/", true)]
    [InlineData(@"\\?\C:\x.png", @"\\nas\team\proj\", true)]
    [InlineData(@"\\.\pipe\x", @"\\.\pipe\", true)]
    [InlineData(@"..\..\x.png", @"\\nas\team\proj\", false)]
    public void IsRefusedPath_UncPath_IsAllowedOnlyOnTheRootsShare(string path, string root, bool expected)
    {
        FileManager.IsRefusedPath(path, root).ShouldBe(expected);
    }

    // The trusted share outlives the load: callers read the project's localization files, sidecars and
    // the .gumx itself after Load returns and before RelativeDirectory points at the project.
    [Fact]
    public void Load_TrustsTheProjectFolderUntilTheNextLoad()
    {
        string first = Path.Combine(Path.GetTempPath(), "RefusedFilePath8909_missing_a", "Project.gumx");
        string second = Path.Combine(Path.GetTempPath(), "RefusedFilePath8909_missing_b", "Project.gumx");

        global::Gum.DataTypes.GumProjectSave.Load(first, out _);
        FileManager.ProjectRootDirectory.ShouldBe(FileManager.GetDirectory(first));

        global::Gum.DataTypes.GumProjectSave.Load(second, out _);
        FileManager.ProjectRootDirectory.ShouldBe(FileManager.GetDirectory(second));
    }

    [Fact]
    public void ProjectOnShare_LocalizationFile_IsAllowedAfterTheLoad()
    {
        FileManager.ProjectRootDirectory = @"\\nas\team\proj\";

        // What ProjectLocalizationLoader passes to FileManager.FileExists and GetStreamForFile.
        string localizationFile = FileManager.Standardize(@"\\nas\team\proj\" + @"Loc\Strings.csv", preserveCase: true);

        FileManager.IsRefusedPath(localizationFile).ShouldBeFalse();
        FileManager.IsRefusedPath(@"\\nas\team\other\..\proj\Loc\Strings.csv").ShouldBeFalse();
        FileManager.IsRefusedPath(@"\\evil\team\proj\Loc\Strings.csv").ShouldBeTrue();
    }

    [Fact]
    public void ProjectOnShare_TheGumxAndItsSidecars_AreNotRefused()
    {
        FileManager.ProjectRootDirectory = @"\\nas\team\proj\";

        // The tool's "errors loading, don't let it save" guard checks FilePath.Exists on the .gumx, and
        // the .ganx sidecar listing goes through the same check; neither may be short-circuited to false.
        FileManager.IsRefusedPath(new FilePath(@"\\nas\team\proj\Project.gumx").StandardizedCaseSensitive).ShouldBeFalse();
        FileManager.IsRefusedPath(new FilePath(@"\\nas\team\proj\Animations\ButtonAnimations.ganx").StandardizedCaseSensitive).ShouldBeFalse();
    }

    [Fact]
    public void ProjectOnShare_DevicePathsAndInvalidCharacters_AreStillRefused()
    {
        FileManager.ProjectRootDirectory = @"\\nas\team\proj\";

        FileManager.IsRefusedPath(@"\\?\C:\x.png").ShouldBeTrue();
        FileManager.IsRefusedPath(@"\\nas\team\proj\a|b.png").ShouldBeTrue();
    }

    [Fact]
    public void AnimationChainListSave_FromFile_OnNetworkPath_ThrowsWithoutAskingTheHook()
    {
        InstallRecordingHook();

        Should.Throw<IOException>(() =>
            global::Gum.Content.AnimationChain.AnimationChainListSave.FromFile(@"\\gum-8909.invalid\share\x.achx"));

        _hookRequests.ShouldBeEmpty();
    }

    [Fact]
    public void FromFileText_FntOnNetworkPath_ThrowsWithoutAskingTheHook()
    {
        InstallRecordingHook();

        Should.Throw<IOException>(() => FileManager.FromFileText(@"\\gum-8909.invalid\share\x.fnt"));

        _hookRequests.ShouldBeEmpty();
    }

    [Fact]
    public void FileExists_RefusedPath_IsFalseWithoutAskingTheHook()
    {
        InstallRecordingHook();

        FileManager.FileExists(@"\\gum-8909.invalid\share\x.png").ShouldBeFalse();

        _hookRequests.ShouldBeEmpty();
    }

    [Fact]
    public void GetStreamForFile_RefusedPath_ThrowsMissingFileWithoutAskingTheHook()
    {
        InstallRecordingHook();

        IOException thrown = Should.Throw<IOException>(() => FileManager.GetStreamForFile(@"\\gum-8909.invalid\share\x.png"));

        thrown.InnerException.ShouldBeOfType<FileNotFoundException>();
        _hookRequests.ShouldBeEmpty();
    }

    // A device-path spelling of a file that exists on disk: without the refusal the OS opens it.
    [Fact]
    public void DevicePathToExistingFile_IsTreatedAsMissing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string file = Path.Combine(Path.GetTempPath(), "RefusedFilePath8909_" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "x");
        try
        {
            string devicePath = @"\\?\" + file;

            FileManager.FileExists(devicePath).ShouldBeFalse();
            new FilePath(devicePath).Exists().ShouldBeFalse();
            Should.Throw<IOException>(() => FileManager.GetStreamForFile(devicePath));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void LocalAbsoluteAndDotDotPaths_StillLoad()
    {
        string directory = Path.Combine(Path.GetTempPath(), "RefusedFilePath8909_" + Guid.NewGuid().ToString("N"));
        string sub = Path.Combine(directory, "a", "b");
        Directory.CreateDirectory(sub);
        string file = Path.Combine(directory, "x.txt");
        File.WriteAllText(file, "x");
        string previousRelativeDirectory = FileManager.RelativeDirectory;
        try
        {
            FileManager.RelativeDirectory = sub + Path.DirectorySeparatorChar;

            FileManager.FileExists(file).ShouldBeTrue();
            FileManager.FileExists(@"..\..\x.txt").ShouldBeTrue();
            new FilePath(file).Exists().ShouldBeTrue();
            using Stream stream = FileManager.GetStreamForFile("../../x.txt");
            stream.ReadByte().ShouldBe((int)'x');
        }
        finally
        {
            FileManager.RelativeDirectory = previousRelativeDirectory;
            Directory.Delete(directory, recursive: true);
        }
    }

    // End to end: a sprite whose texture names a network path loads no texture, and the load never
    // reaches the stream hook or the disk.
    [Fact]
    public void Sprite_SourceFileOnNetworkPath_LoadsNoTextureAndNeverRequestsIt()
    {
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        LoaderManager.Self.ContentLoader = new ContentLoader();
        InstallRecordingHook();
        SpriteRuntime sprite = new();

        sprite.SourceFileName = @"\\gum-8909.invalid\share\x.png";

        sprite.Texture.ShouldBeNull();
        _hookRequests.ShouldBeEmpty();
    }

    [Fact]
    public void Sprite_SourceFileOnNetworkPath_ThrowsMissingFileWhenThrowException()
    {
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
        LoaderManager.Self.ContentLoader = new ContentLoader();
        InstallRecordingHook();
        SpriteRuntime sprite = new();

        Should.Throw<FileNotFoundException>(() => sprite.SourceFileName = @"\\gum-8909.invalid\share\x.png");

        _hookRequests.ShouldBeEmpty();
    }

    private void InstallRecordingHook()
    {
        FileManager.CustomGetStreamFromFile = path =>
        {
            _hookRequests.Add(path);
            return null!;
        };
    }
}
