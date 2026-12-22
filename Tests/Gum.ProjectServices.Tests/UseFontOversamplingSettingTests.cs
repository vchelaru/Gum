using Gum.DataTypes;
using Shouldly;
using System;
using System.IO;

namespace Gum.ProjectServices.Tests;

/// <summary>The project's font oversampling setting (#9456) is saved in both formats, and only when on.</summary>
public class UseFontOversamplingSettingTests : BaseTestClass
{
    [Theory]
    [InlineData("Project.gumx", true)]
    [InlineData("Project.gumx", false)]
    [InlineData("Project.gumj", true)]
    [InlineData("Project.gumj", false)]
    public void Save_RoundTripsTheSetting_AndOmitsItWhenOff(string fileName, bool value)
    {
        string directory = Path.Combine(Path.GetTempPath(), "OversamplingSetting_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, fileName);
            new GumProjectSave { UseFontOversampling = value }.Save(path, saveElements: false);

            File.ReadAllText(path).Contains("UseFontOversampling").ShouldBe(value);
            GumProjectSave.Load(path, out GumLoadResult _)!.UseFontOversampling.ShouldBe(value);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
