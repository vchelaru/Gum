using Microsoft.CodeAnalysis;
using System.Reflection;

namespace Gum.Cli.Tests;

/// <summary>
/// The references a generated MonoGame game compiles against: the framework and the MonoGame runtime only
/// (RaylibGum and the Forms placeholders declare the same type names). Built once per test run and shared by
/// every compilation, so Roslyn reuses the assembly symbols instead of re-reading about 200 framework
/// assemblies for each compile.
/// </summary>
internal static class GeneratedCodeReferences
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> monoGame = new(CreateMonoGame);

    public static IReadOnlyList<MetadataReference> MonoGame => monoGame.Value;

    private static IReadOnlyList<MetadataReference> CreateMonoGame()
    {
        string frameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        HashSet<string> referencePaths = new HashSet<string>(
            Directory.GetFiles(frameworkDirectory, "*.dll").Where(IsManagedAssembly),
            StringComparer.OrdinalIgnoreCase)
        {
            Assembly.Load("GumCommon").Location,
            Assembly.Load("MonoGameGum").Location,
            Assembly.Load("MonoGame.Framework").Location,
        };

        return referencePaths
            .Where(File.Exists)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
