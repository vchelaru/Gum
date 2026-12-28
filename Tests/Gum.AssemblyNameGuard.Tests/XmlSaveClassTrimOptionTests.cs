using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// FlatRedBall.GumCommon.props lets a NativeAOT publish drop the save classes that only XML projects need. An iOS or
/// Android build that is not a publish runs on Mono, which loads .gumx, so it must keep them.
/// </summary>
public class XmlSaveClassTrimOptionTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("-p:PublishTrimmed=true", false)]
    [InlineData("-p:PublishAot=true", true)]
    [InlineData("-p:PublishAot=true -p:TargetPlatformIdentifier=ios", false)]
    [InlineData("-p:PublishAot=true -p:TargetPlatformIdentifier=android", false)]
    [InlineData("-p:PublishAot=true -p:TargetPlatformIdentifier=ios -p:_IsPublishing=true", true)]
    public void SaveClasses_AreDroppedOnlyInANativeAotBuild(string properties, bool isDropped)
    {
        string props = Path.Combine(RepoPaths.RepoRoot, "GumCommon", "build", "FlatRedBall.GumCommon.props");
        ProcessStartInfo startInfo = new("dotnet", $"msbuild \"{props}\" -getItem:RuntimeHostConfigurationOption -nologo {properties}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, output);

        output.Contains("Gum.KeepXmlSaveClasses").ShouldBe(isDropped, output);
    }
}
