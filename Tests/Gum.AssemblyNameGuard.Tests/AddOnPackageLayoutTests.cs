using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// Gum.Shapes, KernSmith, Gum.Expressions and Gum.DesignTokens set themselves up through files in buildTransitive: the package's own targets
/// compiles the registration .cs beside it into the game (#9366). Asks MSBuild for the files each package would contain,
/// without compiling or packing.
/// </summary>
public class AddOnPackageLayoutTests
{
    [Theory]
    [InlineData("Runtimes/GumShapes/MonoGameGumShapes.csproj", "Gum.Shapes.MonoGame.targets", "GumShapesRegistration.cs")]
    [InlineData("Runtimes/GumShapes/KniGumShapes.csproj", "Gum.Shapes.KNI.targets", "GumShapesRegistration.cs")]
    [InlineData("Integrations/KernSmith/KernSmith.MonoGameGum/KernSmith.MonoGameGum.csproj", "KernSmith.MonoGameGum.targets", "KernSmithGumRegistration.cs")]
    [InlineData("Integrations/KernSmith/KernSmith.KniGum/KernSmith.KniGum.csproj", "KernSmith.KniGum.targets", "KernSmithGumRegistration.cs")]
    [InlineData("Integrations/KernSmith/KernSmith.FnaGum/KernSmith.FnaGum.csproj", "KernSmith.FnaGum.targets", "KernSmithGumRegistration.cs")]
    [InlineData("Integrations/KernSmith/KernSmith.RaylibGum/KernSmith.RaylibGum.csproj", "KernSmith.RaylibGum.targets", "KernSmithGumRegistration.cs")]
    [InlineData("Runtimes/GumExpressions/GumExpressions.csproj", "Gum.Expressions.targets", "GumExpressionsRegistration.cs")]
    [InlineData("Runtimes/GumDesignTokens/GumDesignTokens.csproj", "Gum.DesignTokens.targets", "GumDesignTokensRegistration.cs")]
    public void Package_ContainsItsTargetsAndRegistrationInBuildTransitive(string project, string targets, string registration)
    {
        string csproj = Path.Combine(RepoPaths.RepoRoot, project.Replace('/', Path.DirectorySeparatorChar));

        ProcessStartInfo startInfo = new("dotnet", $"msbuild \"{csproj}\" -t:_GetPackageFiles -getItem:_PackageFiles -getProperty:IsPackable -nologo")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();

        process.ExitCode.ShouldBe(0, output);
        // A package that is never packed never reaches NuGet, whatever its layout.
        output.ShouldContain("\"IsPackable\": \"true\"", Case.Insensitive);
        foreach (string file in new[] { targets, registration })
        {
            output.ShouldContain($"\"PackagePath\": \"buildTransitive\\\\{file}\"", Case.Sensitive, file);
        }
    }
}
