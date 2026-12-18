using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// The MonoGame, KNI and FNA ShadowDusk packages set themselves up through files in buildTransitive: the wrapper targets
/// imports GumShadowDusk.AutoRegister.targets, which compiles GumShadowDuskRegistration.cs into the game (#9367). Asks MSBuild
/// for the files each package would contain, without compiling or packing.
/// </summary>
public class ShadowDuskPackageLayoutTests
{
    [Theory]
    [InlineData("MonoGameGum.ShadowDusk.csproj", "Gum.MonoGame.ShadowDusk.targets")]
    [InlineData("KniGum.ShadowDusk.csproj", "Gum.KNI.ShadowDusk.targets")]
    [InlineData("FnaGum.ShadowDusk.csproj", "Gum.FNA.ShadowDusk.targets")]
    public void Package_ContainsTheRegistrationFilesInBuildTransitive(string project, string wrapperTargets)
    {
        string csproj = Path.Combine(RepoPaths.RepoRoot, "Runtimes", "GumShadowDusk", project);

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
    }
}
