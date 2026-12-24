using Gum.Tests.Shared;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

public class GeneratedCodeCompilerTests
{
    [Fact]
    public void Run_CompilerThrows_FailureHoldsTheExceptionAndTheKeptSources()
    {
        const string first = "class First { }";
        const string second = "class Second { }";
        CSharpCompilation compilation = CSharpCompilation.Create("Crash", new[]
        {
            CSharpSyntaxTree.ParseText(first, path: "/game/Screens/Title.cs"),
            CSharpSyntaxTree.ParseText(second, path: "/game/Components/Title.cs"),
        });
        bool? parallelBuild = null;

        Exception failure = Should.Throw<Exception>(() => GeneratedCodeCompiler.Run<int>(compilation, item =>
        {
            parallelBuild = item.Options.ConcurrentBuild;
            throw new NullReferenceException("compiler bug");
        }));

        parallelBuild.ShouldBe(false);
        failure.Message.ShouldContain("System.NullReferenceException: compiler bug");
        failure.Message.ShouldContain("   at " + typeof(GeneratedCodeCompilerTests).FullName);
        Match folder = Regex.Match(failure.Message, @"sources it compiled are in (.+?)\r?\n");
        folder.Success.ShouldBeTrue(failure.Message);
        try
        {
            Directory.GetFiles(folder.Groups[1].Value).Order().Select(File.ReadAllText).ShouldBe(new[] { first, second });
        }
        finally
        {
            Directory.Delete(folder.Groups[1].Value, recursive: true);
        }
    }
}
