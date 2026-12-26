using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// A game that builds Gum from source on its own FNA checkout sets FnaCoreProject. One project that still
/// references the fna submodule would bring a second FNA into the game.
/// </summary>
public class FnaProjectOptionTests
{
    [Theory]
    [InlineData("MonoGameGum/FnaGum/FnaGum.csproj")]
    [InlineData("Integrations/KernSmith/KernSmith.FnaGum/KernSmith.FnaGum.csproj")]
    [InlineData("Runtimes/GumShadowDusk/FnaGum.ShadowDusk.csproj")]
    public void FnaCoreProject_ReplacesTheSubmoduleReference(string project)
    {
        GetProjectReferences(project, "").ShouldContain("fna/FNA.Core.csproj");

        string references = GetProjectReferences(project, "-p:FnaCoreProject=OwnFna.csproj");

        references.ShouldContain("OwnFna.csproj");
        references.ShouldNotContain("FNA.Core.csproj");
    }

    private static string GetProjectReferences(string project, string option)
    {
        string csproj = Path.Combine(RepoPaths.RepoRoot, project.Replace('/', Path.DirectorySeparatorChar));
        ProcessStartInfo startInfo = new("dotnet", $"msbuild \"{csproj}\" -getItem:ProjectReference -nologo {option}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, output);
        // msbuild prints JSON-escaped backslashes on Windows and forward slashes elsewhere.
        return output.Replace("\\\\", "/");
    }
}
