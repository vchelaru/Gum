using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Shouldly;
using System;
using System.IO;

namespace Gum.ProjectServices.Tests;

/// <summary>The project's whole-pixel layout setting (#9455) is saved in both formats, and only when on.</summary>
public class SnapLayoutToWholePixelsSettingTests : BaseTestClass
{
    [Theory]
    [InlineData("Project.gumx", true)]
    [InlineData("Project.gumx", false)]
    [InlineData("Project.gumj", true)]
    [InlineData("Project.gumj", false)]
    public void Save_RoundTripsTheSetting_AndOmitsItWhenOff(string fileName, bool value)
    {
        string directory = Path.Combine(Path.GetTempPath(), "SnapSetting_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, fileName);
            new GumProjectSave { SnapLayoutToWholePixels = value }.Save(path, saveElements: false);

            File.ReadAllText(path).Contains("SnapLayoutToWholePixels").ShouldBe(value);
            GumProjectSave.Load(path, out GumLoadResult _)!.SnapLayoutToWholePixels.ShouldBe(value);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // How a tool or runtime older than a setting reads a file that has it.
    [Theory]
    [InlineData("Project.gumx")]
    [InlineData("Project.gumj")]
    public void Load_IgnoresASettingItDoesNotKnow(string fileName)
    {
        string directory = Path.Combine(Path.GetTempPath(), "SnapSetting_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, fileName);
            new GumProjectSave { SnapLayoutToWholePixels = true, DefaultCanvasWidth = 640 }.Save(path, saveElements: false);
            File.WriteAllText(path, File.ReadAllText(path).Replace("SnapLayoutToWholePixels", "SettingFromTheFuture"));

            GumProjectSave loaded = GumProjectSave.Load(path, out GumLoadResult result)!;

            result.ErrorMessage.ShouldBeNullOrEmpty();
            loaded.DefaultCanvasWidth.ShouldBe(640);
            loaded.SnapLayoutToWholePixels.ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
