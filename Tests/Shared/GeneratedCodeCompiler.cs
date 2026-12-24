using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Gum.Tests.Shared;

/// <summary>
/// Runs Roslyn for the tests that compile C# in process. Roslyn's parallel build is off: 4.12.0, the version
/// Gum.Expressions brings in, initializes symbols without the memory barriers ARM needs (dotnet/roslyn#75759).
/// When the compiler itself throws, the failure holds the whole exception and where the sources were kept.
/// </summary>
internal static class GeneratedCodeCompiler
{
    /// <summary>Compiles source files into <paramref name="assembly"/>; returns the first errors.</summary>
    public static List<string> CompileFiles(IEnumerable<string> paths, IEnumerable<MetadataReference> references,
        CSharpCompilationOptions options, out byte[] assembly)
    {
        CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Generated_" + Guid.NewGuid().ToString("N"),
            paths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path)),
            references,
            options);
        return Emit(compilation, out assembly);
    }

    /// <summary>Emits the compilation into <paramref name="assembly"/>; returns the first errors.</summary>
    public static List<string> Emit(CSharpCompilation compilation, out byte[] assembly)
    {
        using MemoryStream stream = new MemoryStream();
        EmitResult result = Run(compilation, item => item.Emit(stream));
        assembly = stream.ToArray();
        return result.Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .Take(10)
            .ToList();
    }

    /// <summary>Runs a compile step on the compilation, without Roslyn's parallel build.</summary>
    public static T Run<T>(CSharpCompilation compilation, Func<CSharpCompilation, T> compile)
    {
        try
        {
            return compile(compilation.WithOptions(compilation.Options.WithConcurrentBuild(false)));
        }
        catch (Exception exception)
        {
            string folder = KeepSources(compilation);
            throw new InvalidOperationException(
                $"The C# compiler threw. The sources it compiled are in {folder}{Environment.NewLine}{exception}");
        }
    }

    // Numbered, because files from different folders can share a name.
    private static string KeepSources(CSharpCompilation compilation)
    {
        string folder = Path.Combine(Path.GetTempPath(), "GumCompilerCrash", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        int index = 0;
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            string name = tree.FilePath.Length == 0 ? "Source.cs" : Path.GetFileName(tree.FilePath);
            File.WriteAllText(Path.Combine(folder, $"{index:000}_{name}"), tree.ToString());
            index++;
        }
        return folder;
    }
}
