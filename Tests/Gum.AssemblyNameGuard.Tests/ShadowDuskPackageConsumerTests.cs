using System.Diagnostics;
using Shouldly;

namespace Gum.AssemblyNameGuard.Tests;

/// <summary>
/// Packs Gum.MonoGame.ShadowDusk (with Gum.MonoGame and GumCommon) into a temp feed, builds a fresh game that only references
/// the package and never calls UseShadowDusk(), and runs it: the module initializer the package's buildTransitive targets
/// compiled into the game must have registered ShadowDusk before Main (#9367). Rendering a shader needs a GPU, so the pixel
/// check lives in the NativeAOT harness, which uses the same targets.
/// </summary>
public class ShadowDuskPackageConsumerTests
{
    private const string Version = "0.0.0-consumertest";

    [Fact]
    public void FreshConsumerOfThePackage_RegistersShadowDuskBeforeMain_WithNoSetupCall()
    {
        string temp = Path.Combine(Path.GetTempPath(), "GumShadowDuskConsumer_" + Guid.NewGuid().ToString("N"));
        string feed = Path.Combine(temp, "feed");
        string game = Path.Combine(temp, "Game");
        Directory.CreateDirectory(game);
        try
        {
            foreach (string project in new[] { "GumCommon/GumCommon.csproj", "MonoGameGum/MonoGameGum.csproj", "Runtimes/GumShadowDusk/MonoGameGum.ShadowDusk.csproj" })
            {
                string csproj = Path.Combine(RepoPaths.RepoRoot, project.Replace('/', Path.DirectorySeparatorChar));
                Run($"pack \"{csproj}\" -c Release -o \"{feed}\" -p:Version={Version} -p:IncludeSymbols=false --nologo -v q", RepoPaths.RepoRoot);
            }

            File.WriteAllText(Path.Combine(game, "Game.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net8.0</TargetFramework>
                    <!-- Keeps this run's Gum packages out of the machine's package cache; everything else comes from it. -->
                    <RestorePackagesPath>{Path.Combine(temp, "packages")}</RestorePackagesPath>
                    <RestoreAdditionalProjectFallbackFolders>$(NuGetPackageRoot)</RestoreAdditionalProjectFallbackFolders>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="MonoGame.Framework.DesktopGL" Version="3.8.4.1" />
                    <PackageReference Include="Gum.MonoGame.ShadowDusk" Version="{Version}" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(game, "nuget.config"), $"""
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="local" value="{feed}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """);
            // No UseShadowDusk() anywhere: Register() runs only from the package's module initializer.
            File.WriteAllText(Path.Combine(game, "Program.cs"), """
                object? registered = typeof(Gum.GumServiceShadowDuskExtensions)
                    .GetField("_registered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                    .GetValue(null);
                System.Console.WriteLine("registered=" + registered);
                """);

            Run("build --nologo -v q", game);
            string output = Run($"\"{Path.Combine(game, "bin", "Debug", "net8.0", "Game.dll")}\"", game);

            output.ShouldContain("registered=True");
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static string Run(string arguments, string workingDirectory)
    {
        ProcessStartInfo startInfo = new("dotnet", arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process process = Process.Start(startInfo)!;
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd() + stderr.Result;
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, $"dotnet {arguments}\n{output}");
        return output;
    }
}
