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
