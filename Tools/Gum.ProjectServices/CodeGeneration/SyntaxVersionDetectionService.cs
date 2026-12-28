using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Holds the result of syntax version detection, including the resolved version number
/// and how it was determined.
/// </summary>
public class SyntaxVersionResult
{
    /// <summary>
    /// The resolved syntax version number. 0 is the baseline (pre-unification).
    /// </summary>
    public int Version { get; init; }

    /// <summary>
    /// How the version was determined.
    /// </summary>
    public SyntaxVersionSource Source { get; init; }

    /// <summary>
    /// A human-readable description of the detection result, suitable for display in the UI.
    /// </summary>
    public string Description { get; init; } = "";
}

/// <summary>
/// Indicates how the syntax version was determined.
/// </summary>
public enum SyntaxVersionSource
{
    /// <summary>The user set an explicit version in the .codsj file.</summary>
    ManualOverride,

    /// <summary>Auto-detected from a NuGet PackageReference.</summary>
    NuGetPackage,

    /// <summary>Auto-detected from a direct ProjectReference.</summary>
    ProjectReference,

    /// <summary>Auto-detected from a plain assembly Reference's HintPath (e.g. Unity's generated .csproj).</summary>
    AssemblyReference,

    /// <summary>Auto-detection failed; fell back to default version 0.</summary>
    Fallback
}

/// <inheritdoc/>
public class SyntaxVersionDetectionService : ISyntaxVersionDetectionService
{
    // Published NuGet package IDs of the Gum runtimes. Runtime project and dll names follow a rule
    // instead (see IsRuntimeName), but package IDs do not: add-on packages such as Gum.Expressions and
    // Gum.Shapes.MonoGame share the "Gum." prefix, and FindRuntimePackageVersion needs the runtime's.
    private static readonly IReadOnlyList<string> GumPackageNames = HostPlatformInfo.PackageIds;

    // The subset of the runtimes above that shipped before the namespace unification. Only these can
    // be an old build whose version is unreadable; every other runtime started on the current conventions.
    private static readonly string[] LegacyEraRuntimeNames = { "MonoGameGum", "KniGum", "FnaGum", "SkiaGum", "SkiaGum.Maui", "SkiaGum.Wpf" };
    private static readonly string[] LegacyEraPackageNames = { "Gum.MonoGame", "Gum.KNI", "Gum.FNA", "Gum.SkiaSharp", "Gum.SkiaSharp.Maui" };

    private static readonly HostPlatformInfo[] CurrentEraRuntimes =
        HostPlatformInfo.All.Where(info => !LegacyEraRuntimeNames.Contains(info.AssemblyName)).ToArray();

    private readonly ICodeGenLogger _logger;
    private readonly string _nuGetCacheRoot;

    public SyntaxVersionDetectionService(ICodeGenLogger logger)
        : this(logger, nuGetCacheRoot: null)
    {
    }

    /// <summary>
    /// Test seam allowing the NuGet global-packages cache root to be overridden, so the
    /// NuGet PackageReference detection path is testable without a populated ~/.nuget/packages.
    /// </summary>
    internal SyntaxVersionDetectionService(ICodeGenLogger logger, string? nuGetCacheRoot)
    {
        _logger = logger;
        _nuGetCacheRoot = nuGetCacheRoot
            ?? GetDefaultNuGetCacheRoot(Environment.GetEnvironmentVariable("NUGET_PACKAGES"));
    }

    internal static string GetDefaultNuGetCacheRoot(string? nuGetPackagesEnvironmentValue)
    {
        if (!string.IsNullOrEmpty(nuGetPackagesEnvironmentValue))
        {
            return nuGetPackagesEnvironmentValue;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".nuget", "packages");
    }

    /// <inheritdoc/>
    public SyntaxVersionResult Detect(CodeOutputProjectSettings settings, string? projectDirectory)
    {
        string syntaxSetting = settings.SyntaxVersion ?? "*";

        if (syntaxSetting != "*" && int.TryParse(syntaxSetting, out int explicitVersion))
        {
            return new SyntaxVersionResult
            {
                Version = explicitVersion,
                Source = SyntaxVersionSource.ManualOverride,
                Description = $"Syntax Version: {explicitVersion} (manual override)"
            };
        }

        string? codeProjectRoot = CodeProjectCsprojLocator.ResolveCodeProjectRoot(settings, projectDirectory);
        string? configuredCsproj = CodeProjectCsprojLocator.ResolveConfiguredCsproj(settings, projectDirectory);
        if (codeProjectRoot == null && configuredCsproj == null)
        {
            return CreateFallback("No project directory or CodeProjectRoot configured.");
        }

        if (configuredCsproj != null && !File.Exists(configuredCsproj))
        {
            return CreateFallback($"CsprojPath {configuredCsproj} not found.");
        }

        string? csprojPath = CodeProjectCsprojLocator.FindCsproj(settings, projectDirectory);
        if (csprojPath == null)
        {
            return CreateFallback($"No .csproj found in {codeProjectRoot}.");
        }

        string csprojContents;
        try
        {
            csprojContents = ReadWithoutComments(csprojPath);
        }
        catch (Exception ex)
        {
            return CreateFallback($"Could not read {csprojPath}: {ex.Message}");
        }

        // The runtime can come in through a project this one references (a shared game library), so every
        // project in the ProjectReference graph is checked, nearest first. Per project: a ProjectReference to
        // a runtime (source linking), then a NuGet PackageReference, then a plain assembly Reference with a
        // HintPath to a runtime dll (e.g. Unity, which copies dlls into the project).
        List<CodeProjectFile> projects = ReadProjectGraph(csprojPath, csprojContents);
        foreach (CodeProjectFile project in projects)
        {
            string via = project.Path == csprojPath ? "" : $", through {Path.GetFileName(project.Path)}";
            SyntaxVersionResult? result = TryDetectFromProjectReference(project.Contents, project.Path, via)
                ?? TryDetectFromNuGetPackage(project.Contents, project.Path, via)
                ?? TryDetectFromAssemblyReference(project.Contents, project.Path, via);
            if (result != null)
            {
                return result;
            }
        }

        // SkiaGum is a dependency of BRUTAL, Stride and the other Skia hosts, so it is often listed beside them. A
        // runtime that never had the legacy conventions proves that the SkiaGum it runs on is not an old build.
        if (projects.Any(project => ReferencesLegacyEraRuntime(project.Contents))
            && !projects.Any(project => ReferencesCurrentEraRuntime(project.Contents)))
        {
            return CreateLegacyFallback("A Gum runtime is referenced but its version could not be read.");
        }

        return CreateFallback("No Gum runtime with a legacy version found in the .csproj or the projects it references.");
    }

    /// <summary>
    /// Returns the version of the Gum runtime NuGet package the project's .csproj references, with a
    /// floating version resolved from the NuGet cache, or null when no runtime is referenced that way
    /// (a ProjectReference or HintPath carries no package version). The result may still be a
    /// floating or range expression when it could not be resolved.
    /// </summary>
    public string? FindRuntimePackageVersion(CodeOutputProjectSettings settings, string? projectDirectory)
    {
        string? csprojPath = CodeProjectCsprojLocator.FindCsproj(settings, projectDirectory);
        if (csprojPath == null || !File.Exists(csprojPath))
        {
            return null;
        }

        string csprojContents;
        try
        {
            csprojContents = ReadWithoutComments(csprojPath);
        }
        catch
        {
            return null;
        }

        foreach (CodeProjectFile project in ReadProjectGraph(csprojPath, csprojContents))
        {
            foreach (string packageName in GumPackageNames)
            {
                string? packageVersion = ResolvePackageReferenceVersion(project.Contents, project.Path, packageName);
                if (packageVersion != null)
                {
                    return ResolveFloatingVersion(packageName, packageVersion);
                }
            }
        }

        return null;
    }

    // The files are searched as text, so a commented-out reference would otherwise count as a real one.
    private static string ReadWithoutComments(string msBuildFilePath) =>
        XmlCommentRegex.Replace(File.ReadAllText(msBuildFilePath), "");

    private readonly record struct CodeProjectFile(string Path, string Contents);

    // The code project first, then the projects it references, breadth-first, so nearer references win.
    // Only XML is read, no MSBuild evaluation: an Include built from properties or a missing file is skipped.
    // Each project is read once, which also ends a reference cycle.
    private static List<CodeProjectFile> ReadProjectGraph(string csprojPath, string csprojContents)
    {
        List<CodeProjectFile> projects = new() { new CodeProjectFile(csprojPath, csprojContents) };
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(csprojPath) };
        for (int i = 0; i < projects.Count; i++)
        {
            foreach (Match referenceMatch in ProjectReferenceIncludeRegex.Matches(projects[i].Contents))
            {
                string? referencedPath = ResolveProjectReferencePath(projects[i].Path, referenceMatch.Groups[1].Value);
                if (referencedPath == null || !visited.Add(referencedPath) || !File.Exists(referencedPath))
                {
                    continue;
                }

                try
                {
                    projects.Add(new CodeProjectFile(referencedPath, ReadWithoutComments(referencedPath)));
                }
                catch
                {
                    // An unreadable project contributes nothing.
                }
            }
        }

        return projects;
    }

    private static string? ResolveProjectReferencePath(string csprojPath, string include)
    {
        // The attribute text is XML-escaped, and MSBuild reads %XX as a character. csproj Include paths use
        // backslash separators by MSBuild convention, even in projects authored on macOS/Linux, where '\'
        // is not a separator, so normalize to forward slashes before the Path APIs see them.
        string relativePath = Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(include)).Replace('\\', '/');
        string csprojDir = Path.GetDirectoryName(csprojPath) ?? csprojPath;
        try
        {
            return Path.GetFullPath(Path.Combine(csprojDir, relativePath));
        }
        catch
        {
            return null;
        }
    }

    private SyntaxVersionResult? TryDetectFromProjectReference(string csprojContents, string csprojPath, string via)
    {
        // Look for a ProjectReference to a Gum runtime that stamps a GumSyntaxVersion.
        foreach (Match referenceMatch in ProjectReferenceIncludeRegex.Matches(csprojContents))
        {
            string? referencedPath = ResolveProjectReferencePath(csprojPath, referenceMatch.Groups[1].Value);
            string projectName = Path.GetFileNameWithoutExtension(referencedPath ?? "");
            string? referencedProjectDir = Path.GetDirectoryName(referencedPath ?? "");
            if (referencedProjectDir == null || !IsRuntimeName(projectName))
            {
                continue;
            }

            // KniGum and FnaGum compile MonoGameGum's source, stamp included, from the folder above them.
            int? version = ParseVersionFromSourceFile(Path.Combine(referencedProjectDir, "AssemblyAttributes.cs"));
            string? parentDir = Path.GetDirectoryName(referencedProjectDir);
            if (!version.HasValue && parentDir != null)
            {
                version = ParseVersionFromSourceFile(Path.Combine(parentDir, "AssemblyAttributes.cs"));
            }

            if (version.HasValue)
            {
                return new SyntaxVersionResult
                {
                    Version = version.Value,
                    Source = SyntaxVersionSource.ProjectReference,
                    Description = $"Syntax Version: {version.Value} (auto-detected from ProjectReference to {projectName}{via})"
                };
            }
        }

        return null;
    }

    private SyntaxVersionResult? TryDetectFromAssemblyReference(string csprojContents, string csprojPath, string via)
    {
        foreach (Match referenceMatch in ReferenceHintPathRegex.Matches(csprojContents))
        {
            // Same separator normalization as TryDetectFromProjectReference. A relative HintPath
            // is relative to the .csproj; Path.Combine keeps an absolute one as-is.
            string hintPath = referenceMatch.Groups[1].Value.Replace('\\', '/');
            string runtimeName = Path.GetFileNameWithoutExtension(hintPath);
            if (!hintPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !IsRuntimeName(runtimeName))
            {
                continue;
            }

            string csprojDir = Path.GetDirectoryName(csprojPath) ?? csprojPath;
            string dllPath;
            try
            {
                dllPath = Path.GetFullPath(Path.Combine(csprojDir, hintPath));
            }
            catch
            {
                continue;
            }

            if (!File.Exists(dllPath))
            {
                _logger.PrintOutput($"Referenced {runtimeName} dll not found at \"{dllPath}\".");
                continue;
            }

            int? version = ReadVersionFromAssembly(dllPath);
            if (version.HasValue)
            {
                return new SyntaxVersionResult
                {
                    Version = version.Value,
                    Source = SyntaxVersionSource.AssemblyReference,
                    Description = $"Syntax Version: {version.Value} (auto-detected from assembly Reference to {Path.GetFileName(dllPath)}{via})"
                };
            }
        }

        return null;
    }

    private SyntaxVersionResult? TryDetectFromNuGetPackage(string csprojContents, string csprojPath, string via)
    {
        foreach (string packageName in GumPackageNames)
        {
            string? packageVersion = ResolvePackageReferenceVersion(csprojContents, csprojPath, packageName);
            if (packageVersion == null)
            {
                continue;
            }

            string? dllPath = FindDllInNuGetCache(packageName, ResolveFloatingVersion(packageName, packageVersion));
            if (dllPath == null)
            {
                _logger.PrintOutput($"Could not locate {packageName} {packageVersion} in NuGet cache.");
                continue;
            }

            int? version = ReadVersionFromAssembly(dllPath);
            if (version.HasValue)
            {
                return new SyntaxVersionResult
                {
                    Version = version.Value,
                    Source = SyntaxVersionSource.NuGetPackage,
                    Description = $"Syntax Version: {version.Value} (auto-detected from NuGet package {packageName} {packageVersion}{via})"
                };
            }
        }

        return null;
    }

    private static readonly Regex XmlCommentRegex = new Regex("<!--.*?-->", RegexOptions.Singleline);

    private static readonly Regex ProjectReferenceIncludeRegex =
        new Regex("<ProjectReference\\s+Include=\"([^\"]*)\"", RegexOptions.IgnoreCase);

    private static readonly Regex ReferenceHintPathRegex =
        new Regex(@"<Reference\b[^>]*>(?:(?!</Reference>).)*?<HintPath>\s*([^<]*?)\s*</HintPath>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

    // Every Gum runtime's project and dll is named <Engine>Gum (MonoGameGum, KniSkiaGum, UnityGum),
    // or <Engine>Gum.<Host> for a host built on one (SkiaGum.Standalone), so a new runtime is found
    // without being listed. GumCommon is stamped too but is not a runtime. A matching name with no
    // stamp is skipped.
    private static bool IsRuntimeName(string name)
    {
        int dotIndex = name.IndexOf('.');
        string engineName = dotIndex < 0 ? name : name.Substring(0, dotIndex);
        return engineName.EndsWith("Gum", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? ExtractReferenceHintPath(string csprojContents, string assemblyName)
    {
        // Match a HintPath to the runtime's dll anywhere inside a plain assembly Reference,
        // whatever children come before it:
        // <Reference Include="SkiaGum">
        //   <Private>False</Private>
        //   <HintPath>D:\Game\Assets\Gum\DLLs\SkiaGum.dll</HintPath>
        // </Reference>
        string pattern = $@"<Reference\b[^>]*>(?:(?!</Reference>).)*?<HintPath>\s*((?:[^<]*[\\/])?{Regex.Escape(assemblyName)}\.dll)\s*</HintPath>";
        Match match = Regex.Match(csprojContents, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static string? ExtractProjectReferencePath(string csprojContents, string projectName)
    {
        // Match: <ProjectReference Include="..\..\MonoGameGum\MonoGameGum.csproj" />
        // or: <ProjectReference Include="path\to\MonoGameGum.csproj">
        // The file name must equal the project name, so SkiaGum does not match KniSkiaGum or SkiaGum.Standalone.
        string pattern = $"<ProjectReference\\s+Include=\"((?:[^\"]*[\\\\/])?{Regex.Escape(projectName)}\\.csproj)\"";
        Match match = Regex.Match(csprojContents, pattern, RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    // The version a PackageReference asks for: VersionOverride or Version on the reference, otherwise
    // (Central Package Management) the PackageVersion in Directory.Packages.props. Null when the package
    // is not referenced or no version is found.
    private static string? ResolvePackageReferenceVersion(string csprojContents, string csprojPath, string packageName)
    {
        Match? element = FindPackageReferenceElement(csprojContents, packageName);
        if (element == null)
        {
            return null;
        }

        return ReadPackageReferenceVersion(element)
            ?? FindCentralPackageVersion(Path.GetDirectoryName(csprojPath), packageName);
    }

    // MSBuild imports the nearest Directory.Packages.props above the project. A nearer one that lacks the
    // package usually imports its parent, so the search continues upward rather than evaluating the import.
    internal static string? FindCentralPackageVersion(string? directory, string packageName)
    {
        string pattern =
            $"<PackageVersion\\b(?=[^>]*\\bInclude=\"{Regex.Escape(packageName)}\")[^>]*?\\bVersion=\"([^\"]*)\"";
        for (; directory != null; directory = Path.GetDirectoryName(directory))
        {
            string propsPath = Path.Combine(directory, "Directory.Packages.props");
            if (!File.Exists(propsPath))
            {
                continue;
            }

            try
            {
                Match match = Regex.Match(ReadWithoutComments(propsPath), pattern, RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    return match.Groups[1].Value;
                }
            }
            catch
            {
                // An unreadable props file contributes nothing.
            }
        }

        return null;
    }

    private static Match? FindPackageReferenceElement(string csprojContents, string packageName)
    {
        // Capture the whole element so Version can be found either as an attribute
        // (<PackageReference Include="X" Version="Y" />) or, for csproj files migrated
        // from packages.config, as a nested child element:
        // <PackageReference Include="X"><Version>Y</Version></PackageReference>
        string elementPattern =
            $"<PackageReference\\b(?=[^>]*\\bInclude=\"{Regex.Escape(packageName)}\")[^>]*?(?:/>|>(?<body>.*?)</PackageReference>)";
        Match elementMatch = Regex.Match(csprojContents, elementPattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return elementMatch.Success ? elementMatch : null;
    }

    internal static string? ExtractPackageReferenceVersion(string csprojContents, string packageName)
    {
        Match? elementMatch = FindPackageReferenceElement(csprojContents, packageName);
        return elementMatch == null ? null : ReadPackageReferenceVersion(elementMatch);
    }

    private static string? ReadPackageReferenceVersion(Match elementMatch)
    {
        // Under Central Package Management, VersionOverride replaces the central version for this project.
        Match versionAttribute = Regex.Match(elementMatch.Value, "\\bVersionOverride=\"([^\"]*)\"", RegexOptions.IgnoreCase);
        if (!versionAttribute.Success)
        {
            versionAttribute = Regex.Match(elementMatch.Value, "\\bVersion=\"([^\"]*)\"", RegexOptions.IgnoreCase);
        }

        if (versionAttribute.Success)
        {
            return versionAttribute.Groups[1].Value;
        }

        if (elementMatch.Groups["body"].Success)
        {
            Match versionElement = Regex.Match(elementMatch.Groups["body"].Value, "<Version>([^<]*)</Version>", RegexOptions.IgnoreCase);
            if (versionElement.Success)
            {
                return versionElement.Groups[1].Value;
            }
        }

        return null;
    }

    // A floating version ("*" or "2026.*") names no folder in the NuGet cache, so it maps to the
    // highest restored stable version it matches. The prerelease-aware "*-*" (New Project's Preview channel) also
    // accepts prerelease folders such as 2026.10.29.1-preview.12. Anything else is returned unchanged.
    private string ResolveFloatingVersion(string packageName, string version)
    {
        int starIndex = version.IndexOf('*');
        if (starIndex < 0)
        {
            return version;
        }

        string packageRoot = Path.Combine(_nuGetCacheRoot, packageName.ToLowerInvariant());
        if (!Directory.Exists(packageRoot))
        {
            return version;
        }

        string prefix = version.Substring(0, starIndex);
        bool includePrerelease = version.Substring(starIndex).EndsWith("-*", StringComparison.Ordinal);

        Version? highest = null;
        string? highestPrerelease = null;
        string? highestName = null;
        foreach (string directory in Directory.EnumerateDirectories(packageRoot))
        {
            string name = Path.GetFileName(directory);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int dash = name.IndexOf('-');
            string? prerelease = dash < 0 ? null : name.Substring(dash + 1);
            if ((prerelease != null && !includePrerelease)
                || !Version.TryParse(dash < 0 ? name : name.Substring(0, dash), out Version? parsed))
            {
                continue;
            }

            int comparison = highest == null ? 1 : parsed.CompareTo(highest);
            if (comparison == 0)
            {
                comparison = ComparePrerelease(prerelease, highestPrerelease);
            }

            if (comparison > 0)
            {
                highest = parsed;
                highestPrerelease = prerelease;
                highestName = name;
            }
        }

        return highestName ?? version;
    }

    // SemVer order of two prerelease labels: a stable version (null) is higher than any prerelease, and the dot-separated
    // identifiers compare numerically when both are numbers (preview.12 is above preview.9), otherwise by text.
    private static int ComparePrerelease(string? left, string? right)
    {
        if (left == null || right == null)
        {
            return left == right ? 0 : left == null ? 1 : -1;
        }

        string[] leftParts = left.Split('.');
        string[] rightParts = right.Split('.');
        for (int i = 0; i < Math.Min(leftParts.Length, rightParts.Length); i++)
        {
            int result = int.TryParse(leftParts[i], out int leftNumber) && int.TryParse(rightParts[i], out int rightNumber)
                ? leftNumber.CompareTo(rightNumber)
                : string.CompareOrdinal(leftParts[i], rightParts[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    internal string? FindDllInNuGetCache(string packageName, string version)
    {
        string packageDir = Path.Combine(_nuGetCacheRoot, packageName.ToLowerInvariant(), version, "lib");

        if (!Directory.Exists(packageDir))
        {
            return null;
        }

        // Look through TFM folders in preference order
        string[] preferredTfms = { "net8.0", "net7.0", "net6.0", "netstandard2.1", "netstandard2.0" };

        foreach (string tfm in preferredTfms)
        {
            string tfmDir = Path.Combine(packageDir, tfm);
            if (Directory.Exists(tfmDir))
            {
                string? dll = Directory
                    .EnumerateFiles(tfmDir, "*.dll", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault();
                if (dll != null)
                {
                    return dll;
                }
            }
        }

        // Fallback: try any subfolder
        try
        {
            return Directory
                .EnumerateFiles(packageDir, "*.dll", SearchOption.AllDirectories)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private int? ReadVersionFromAssembly(string dllPath)
    {
        try
        {
            // Read the assembly-level custom attribute via raw ECMA-335 metadata rather than
            // MetadataLoadContext/reflection. A real Gum.MonoGame/etc. package's dll declares
            // [assembly: GumSyntaxVersion] using a type defined in GumCommon, which ships as its
            // own separate NuGet package -- reflection-based resolution would need every
            // transitively-referenced assembly (GumCommon, and whatever it references) available
            // to the resolver just to identify one attribute's name and read one int field.
            // Reading the metadata tables directly needs none of that: type references are just
            // names/strings in the tables, never resolved to their declaring assembly.
            using FileStream stream = File.OpenRead(dllPath);
            using var peReader = new PEReader(stream);
            MetadataReader reader = peReader.GetMetadataReader();
            AssemblyDefinition assemblyDefinition = reader.GetAssemblyDefinition();

            foreach (CustomAttributeHandle attributeHandle in assemblyDefinition.GetCustomAttributes())
            {
                CustomAttribute customAttribute = reader.GetCustomAttribute(attributeHandle);
                if (GetAttributeTypeName(reader, customAttribute) != nameof(Gum.DataTypes.GumSyntaxVersionAttribute))
                {
                    continue;
                }

                CustomAttributeValue<string> decoded = customAttribute.DecodeValue(NullCustomAttributeTypeProvider.Instance);
                foreach (CustomAttributeNamedArgument<string> namedArgument in decoded.NamedArguments)
                {
                    if (namedArgument.Name == "Version" && namedArgument.Value is int version)
                    {
                        return version;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.PrintError($"Error reading syntax version from {dllPath}: {ex.Message}");
        }

        return null;
    }

    private static string? GetAttributeTypeName(MetadataReader reader, CustomAttribute customAttribute)
    {
        StringHandle nameHandle;
        switch (customAttribute.Constructor.Kind)
        {
            case HandleKind.MemberReference:
                MemberReference memberReference = reader.GetMemberReference((MemberReferenceHandle)customAttribute.Constructor);
                nameHandle = memberReference.Parent.Kind switch
                {
                    HandleKind.TypeReference => reader.GetTypeReference((TypeReferenceHandle)memberReference.Parent).Name,
                    HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)memberReference.Parent).Name,
                    _ => default
                };
                break;
            case HandleKind.MethodDefinition:
                MethodDefinition methodDefinition = reader.GetMethodDefinition((MethodDefinitionHandle)customAttribute.Constructor);
                nameHandle = reader.GetTypeDefinition(methodDefinition.GetDeclaringType()).Name;
                break;
            default:
                return null;
        }

        return nameHandle.IsNil ? null : reader.GetString(nameHandle);
    }

    /// <summary>
    /// Minimal <see cref="ICustomAttributeTypeProvider{TType}"/> for decoding
    /// <see cref="Gum.DataTypes.GumSyntaxVersionAttribute"/>'s single primitive named argument. Only the
    /// argument's runtime <c>Value</c> (decoded directly by the blob reader for primitives)
    /// is needed here, never the reported <c>TType</c>, so every type-lookup method is a stub.
    /// </summary>
    private sealed class NullCustomAttributeTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public static readonly NullCustomAttributeTypeProvider Instance = new();

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSystemType() => "Type";
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => "";
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => "";
        public string GetTypeFromSerializedName(string name) => name;
        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
        public bool IsSystemType(string type) => false;
    }

    internal static int? ParseVersionFromSourceFile(string filePath)
    {
        try
        {
            string contents = File.ReadAllText(filePath);
            // Match: [assembly: GumSyntaxVersion(Version = 0)]
            Match match = Regex.Match(contents, @"GumSyntaxVersion\s*\(\s*Version\s*=\s*(\d+)\s*\)");
            if (match.Success && int.TryParse(match.Groups[1].Value, out int version))
            {
                return version;
            }
        }
        catch
        {
            // Fall through
        }

        return null;
    }

    // Nothing is referenced, or a runtime that never had the legacy conventions such as Stride, Silk.NET or
    // raylib is, so the project gets the current conventions.
    private SyntaxVersionResult CreateFallback(string reason) => CreateFallback(reason, LatestSyntaxVersion);

    // Only runtimes from before the unification are referenced and their version could not be read. The
    // attribute is absent on old builds, so this stays on the legacy conventions rather than guessing newer.
    private SyntaxVersionResult CreateLegacyFallback(string reason) => CreateFallback(reason, 0);

    private SyntaxVersionResult CreateFallback(string reason, int version)
    {
        _logger.PrintOutput($"Syntax version auto-detection: {reason} Falling back to version {version}.");
        return new SyntaxVersionResult
        {
            Version = version,
            Source = SyntaxVersionSource.Fallback,
            Description = $"Syntax Version: {version} (fallback — {reason})"
        };
    }

    /// <summary>
    /// The newest syntax version this build of the tool knows, read from the stamp on GumCommon.
    /// </summary>
    internal static int LatestSyntaxVersion { get; } =
        typeof(Gum.DataTypes.GumSyntaxVersionAttribute).Assembly
            .GetCustomAttributes(typeof(Gum.DataTypes.GumSyntaxVersionAttribute), inherit: false)
            .Cast<Gum.DataTypes.GumSyntaxVersionAttribute>()
            .FirstOrDefault()?.Version ?? 0;

    private static bool ReferencesLegacyEraRuntime(string csprojContents) =>
        LegacyEraRuntimeNames.Any(name => ReferencesProjectOrDll(csprojContents, name))
        || LegacyEraPackageNames.Any(name => FindPackageReferenceElement(csprojContents, name) != null);

    private static bool ReferencesCurrentEraRuntime(string csprojContents) =>
        CurrentEraRuntimes.Any(info => ReferencesProjectOrDll(csprojContents, info.AssemblyName)
            || (info.PackageId != null && FindPackageReferenceElement(csprojContents, info.PackageId) != null));

    private static bool ReferencesProjectOrDll(string csprojContents, string runtimeName) =>
        ExtractProjectReferencePath(csprojContents, runtimeName) != null
        || ExtractReferenceHintPath(csprojContents, runtimeName) != null;
}
