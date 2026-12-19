using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// Every ShadowDusk package (MonoGame, KNI, FNA, raylib, SkiaSharp) sets itself up through files in buildTransitive: the wrapper targets
/// imports GumShadowDusk.AutoRegister.targets, which compiles GumShadowDuskRegistration.cs into the game (#9367, #9366). Asks MSBuild
/// for the files each package would contain, without compiling or packing.
/// </summary>
public class ShadowDuskPackageLayoutTests
{
    [Theory]
    [InlineData("GumShadowDusk/MonoGameGum.ShadowDusk.csproj", "Gum.MonoGame.ShadowDusk.targets")]
    [InlineData("GumShadowDusk/KniGum.ShadowDusk.csproj", "Gum.KNI.ShadowDusk.targets")]
    [InlineData("GumShadowDusk/FnaGum.ShadowDusk.csproj", "Gum.FNA.ShadowDusk.targets")]
    [InlineData("RaylibGum.ShadowDusk/RaylibGum.ShadowDusk.csproj", "Gum.raylib.ShadowDusk.targets")]
    [InlineData("SkiaGum.ShadowDusk/SkiaGum.ShadowDusk.csproj", "Gum.SkiaSharp.ShadowDusk.targets")]
    public void Package_ContainsTheRegistrationFilesInBuildTransitive(string project, string wrapperTargets)
    {
        string csproj = Path.Combine(RepoPaths.RepoRoot, "Runtimes", project);

        ProcessStartInfo startInfo = new("dotnet", $"msbuild \"{csproj}\" -t:_GetPackageFiles -getItem:_PackageFiles -nologo")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();

        process.ExitCode.ShouldBe(0, output);
        foreach (string file in new[] { wrapperTargets, "GumShadowDusk.AutoRegister.targets", "GumShadowDuskRegistration.cs" })
        {
            output.ShouldContain($"\"PackagePath\": \"buildTransitive\\\\{file}\"", Case.Sensitive, file);
        }
        // The wrapper NuGet imports is what pulls the module initializer into the game.
        string wrapper = Path.Combine(Path.GetDirectoryName(csproj)!, "build", wrapperTargets);
        File.ReadAllText(wrapper).ShouldContain("$(MSBuildThisFileDirectory)GumShadowDusk.AutoRegister.targets");
    }
}
