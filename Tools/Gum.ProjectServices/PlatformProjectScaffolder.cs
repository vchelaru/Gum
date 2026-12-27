using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public class PlatformProjectScaffolder : IPlatformProjectScaffolder
{
    private const string ResourcePrefix = "Gum.ProjectServices.Templates.Platforms.";

    // Each is the assembly name of a Gum runtime package. A host project with the same name writes a
    // same-named DLL over the runtime's copy in bin/ and fails at runtime with no build warning.
    private static readonly IReadOnlyList<string> ReservedProjectNames = HostPlatformInfo.ReservedAssemblyNames;

    private static readonly Regex ValidProjectName = new Regex("^[A-Za-z_][A-Za-z0-9_.-]*$");
    private static readonly Regex PackageReferenceInclude = new Regex("<PackageReference\\s+Include=\"([^\"]+)\"");

    /// <inheritdoc/>
    public PlatformProjectResult Create(
        string projectDirectory, HostPlatform platform, bool includeFormsTemplate, string? gumSourceDirectory = null,
        string? themeDirectory = null, bool useXmlFormat = false, IReadOnlyList<string>? linkedAddOns = null, bool preview = false,
        bool includeDemoScreen = true)
    {
        string fullDirectory = GetFullDirectory(projectDirectory);
        string projectName = Path.GetFileName(fullDirectory);

        NewProjectError? preflightError = GetPreflightError(fullDirectory, platform);
        if (preflightError != null)
        {
            return Fail(preflightError.Message);
        }

        (string csprojPath, string gumProjectPath) = GetProjectPaths(fullDirectory, platform, useXmlFormat);
        string gumFolder = Path.GetDirectoryName(gumProjectPath)!;

        (string packageName, string runtimeProjectPath) = GetGumRuntime(platform);
        string gumReference = $"<PackageReference Include=\"{packageName}\" Version=\"{(preview ? "*-*" : "*")}\" />";
        List<string> linkedProjects = new List<string>();
        List<string> linkedImports = new List<string>();
        if (gumSourceDirectory != null)
        {
            string runtimeCsproj = Path.GetFullPath(Path.Combine(gumSourceDirectory, runtimeProjectPath));
            if (!File.Exists(runtimeCsproj))
            {
                return Fail($"Gum source not found: {runtimeCsproj} does not exist. Pass the root of a Gum checkout.");
            }

            // MSBuild paths use backslashes by convention; the syntax version detection also expects them.
            gumReference = ProjectReferenceLine(fullDirectory, runtimeCsproj);
            linkedProjects.Add(runtimeCsproj);

            foreach (string addOn in linkedAddOns ?? Array.Empty<string>())
            {
                string addOnCsproj = Path.GetFullPath(Path.Combine(gumSourceDirectory, RecommendedPackages.GetSourceProject(addOn)));
                if (!File.Exists(addOnCsproj))
                {
                    return Fail($"Gum source not found: {addOnCsproj} does not exist. Pass the root of a Gum checkout.");
                }

                gumReference += Environment.NewLine + "    " + ProjectReferenceLine(fullDirectory, addOnCsproj);
                linkedProjects.Add(addOnCsproj);

                string? import = RecommendedPackages.GetSourceImport(addOn);
                if (import != null)
                {
                    linkedImports.Add(Path.GetFullPath(Path.Combine(gumSourceDirectory, import)));
                }
            }
        }

        Directory.CreateDirectory(gumFolder);

        string rootNamespace = NameRules.ToCSharpIdentifier(projectName);
        WriteHostFiles(fullDirectory, csprojPath, projectName, platform, gumReference, Path.GetFileName(gumProjectPath), linkedProjects, linkedImports);

        GumProjectTemplateWriter.Write(gumProjectPath, includeFormsTemplate, themeDirectory, includeDemoScreen);

        CodeOutputProjectSettings settings = WriteCodeGenerationSettings(gumProjectPath, csprojPath);

        // The screen is found from what was just written; the host is written last so it shows it.
        DemoScreenInfo? demoScreen = FindDemoScreen(gumProjectPath, settings);
        WriteHostSources(
            fullDirectory, projectName, rootNamespace, platform, Path.GetFileName(gumProjectPath),
            demoScreen, screenCodeGenerated: false, addedPackages: gumSourceDirectory != null ? linkedAddOns ?? Array.Empty<string>() : Array.Empty<string>());

        return new PlatformProjectResult
        {
            Success = true,
            CsprojPath = csprojPath,
            GumProjectPath = gumProjectPath,
            DemoScreen = demoScreen
        };
    }

    // The class code generation makes for the demo screen: its name and the namespace the settings give it.
    private static DemoScreenInfo? FindDemoScreen(string gumProjectPath, CodeOutputProjectSettings settings)
    {
        string? name = DemoScreenRule.FindDemoScreenName(gumProjectPath);
        if (name == null)
        {
            return null;
        }

        string[] segments = name.Split('/');
        string ns = settings.RootNamespace + ".Screens";
        if (settings.AppendFolderToNamespace)
        {
            foreach (string folder in segments.Take(segments.Length - 1))
            {
                ns += "." + NameRules.ToCSharpIdentifier(folder);
            }
        }

        return new DemoScreenInfo { Name = name, ClassName = NameRules.ToCSharpIdentifier(segments[^1]), Namespace = ns };
    }

    /// <summary>
    /// Writes the host game's startup code again for what exists now: the packages that were added and whether the demo
    /// screen's code was generated. The host only ever names what is in the project, so a step that did not finish leaves a
    /// host that still builds.
    /// </summary>
    internal static void RewriteHostSources(
        string directory, HostPlatform platform, string gumProjectFileName, DemoScreenInfo? demoScreen, bool screenCodeGenerated,
        IReadOnlyList<string> addedPackages)
    {
        string fullDirectory = GetFullDirectory(directory);
        string projectName = Path.GetFileName(fullDirectory);
        WriteHostSources(
            fullDirectory, projectName, NameRules.ToCSharpIdentifier(projectName), platform, gumProjectFileName, demoScreen,
            screenCodeGenerated, addedPackages);
    }

    // MSBuild paths use backslashes by convention; the syntax version detection also expects them.
    private static string ProjectReferenceLine(string fromDirectory, string projectPath)
    {
        string include = Path.GetRelativePath(fromDirectory, projectPath).Replace('/', '\\');
        return $"<ProjectReference Include=\"{EscapeForIncludeAttribute(include)}\" />";
    }

    // MSBuild reads %XX in an item include as a character, splits it at ';', expands '*' and '?' and
    // evaluates $(...) and @(...); the XML escape comes last.
    private static string EscapeForIncludeAttribute(string include)
    {
        StringBuilder builder = new StringBuilder(include.Length);
        foreach (char c in include)
        {
            if (c is '%' or ';' or '*' or '?' or '$' or '@')
            {
                builder.Append('%').Append(((int)c).ToString("X2"));
            }
            else
            {
                builder.Append(c);
            }
        }

        return SecurityElement.Escape(builder.ToString());
    }

    internal static string GetFullDirectory(string projectDirectory) =>
        Path.GetFullPath(projectDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    internal static (string CsprojPath, string GumProjectPath) GetProjectPaths(string fullDirectory, HostPlatform platform, bool useXmlFormat)
    {
        string projectName = Path.GetFileName(fullDirectory);
        string gumProjectFile = NewProjectLayout.GetGumProjectFile(platform, useXmlFormat).Replace('/', Path.DirectorySeparatorChar);
        return (Path.Combine(fullDirectory, projectName + ".csproj"), Path.Combine(fullDirectory, gumProjectFile));
    }

    internal static string GetSolutionPath(string fullDirectory) =>
        Path.Combine(fullDirectory, NewProjectLayout.GetSolutionFileName(Path.GetFileName(fullDirectory)));

    /// <summary>
    /// The reason a project cannot be created in <paramref name="fullDirectory"/> (bad name, or a project already there),
    /// checked before anything is written; <see langword="null"/> when it can.
    /// </summary>
    internal static NewProjectError? GetPreflightError(string fullDirectory, HostPlatform platform)
    {
        string projectName = Path.GetFileName(fullDirectory);

        string? nameError = GetProjectNameError(projectName, platform);
        if (nameError != null)
        {
            return new NewProjectError(NewProjectErrorKind.InvalidProjectName, nameError);
        }

        (string csprojPath, string gumProjectPath) = GetProjectPaths(fullDirectory, platform, useXmlFormat: false);
        if (File.Exists(csprojPath))
        {
            return new NewProjectError(NewProjectErrorKind.ProjectAlreadyExists, $"Project already exists: {csprojPath}");
        }

        // The solution is refused like the .csproj: writing over it would destroy a file the user made.
        string slnxPath = GetSolutionPath(fullDirectory);
        if (File.Exists(slnxPath))
        {
            return new NewProjectError(NewProjectErrorKind.ProjectAlreadyExists, $"Solution already exists: {slnxPath}");
        }

        // Either format counts: a .gumx beside a new .gumj would leave two Gum projects in one folder.
        foreach (bool useXmlFormat in new[] { false, true })
        {
            string existing = GetProjectPaths(fullDirectory, platform, useXmlFormat).GumProjectPath;
            if (File.Exists(existing))
            {
                return new NewProjectError(NewProjectErrorKind.ProjectAlreadyExists, $"Gum project already exists: {existing}");
            }
        }

        return null;
    }

    internal static string? GetProjectNameError(string projectName, HostPlatform platform)
    {
        if (!ValidProjectName.IsMatch(projectName))
        {
            return $"\"{projectName}\" is not a valid project name. Use letters, digits, '_', '-' and '.', starting with a letter or '_'.";
        }

        if (ReservedProjectNames.Contains(projectName, StringComparer.OrdinalIgnoreCase))
        {
            return $"\"{projectName}\" is a Gum package name. Pick another project name.";
        }

        // The Program class that top-level statements create in the global namespace clashes (CS0101) with a
        // root namespace of the same name.
        if (NameRules.ToCSharpIdentifier(projectName) == "Program")
        {
            return $"\"{projectName}\" is reserved. Pick another project name.";
        }

        // A project named like a package it references fails to restore with NU1108 (a cycle).
        if (GetReferencedPackageIds(platform).Contains(projectName, StringComparer.OrdinalIgnoreCase))
        {
            return $"\"{projectName}\" is a package the project uses. Pick another project name.";
        }

        return null;
    }

    // Every package id the generated csproj references: the Gum package from the runtime table plus the
    // PackageReference lines of the platform's own template, the two places that write them.
    private static string[] GetReferencedPackageIds(HostPlatform platform)
    {
        string template = ReadTemplate(platform.ToString(), "Host.csproj.template", "", "", "");
        return PackageReferenceInclude.Matches(template)
            .Select(match => match.Groups[1].Value)
            .Append(GetGumRuntime(platform).PackageName)
            .ToArray();
    }

    // Each platform's Gum package, and the location of that package's project inside a Gum checkout.
    private static (string PackageName, string RuntimeProjectPath) GetGumRuntime(HostPlatform platform)
    {
        HostPlatformInfo info = HostPlatformInfo.For(platform);
        return (info.PackageId!, info.ProjectPath);
    }

    private static void WriteHostFiles(
        string directory, string csprojPath, string projectName, HostPlatform platform, string gumReference, string gumProjectFileName,
        IReadOnlyList<string> linkedProjects, IReadOnlyList<string> linkedImports)
    {
        string rootNamespace = NameRules.ToCSharpIdentifier(projectName);
        string csproj = ReadTemplate(platform.ToString(), "Host.csproj.template", projectName, rootNamespace, gumProjectFileName)
            .Replace("{{GumReference}}", gumReference);
        if (linkedImports.Count > 0)
        {
            // A ProjectReference does not import a package's buildTransitive targets, so the game imports them itself.
            int end = csproj.LastIndexOf("</Project>", StringComparison.Ordinal);
            string imports = string.Concat(linkedImports.Select(import =>
                $"  <Import Project=\"{SecurityElement.Escape(Path.GetRelativePath(directory, import).Replace('/', '\\'))}\" />{Environment.NewLine}"));
            csproj = csproj.Substring(0, end) + imports + Environment.NewLine + csproj.Substring(end);
        }

        File.WriteAllText(csprojPath, csproj);

        foreach (string pageFile in NewProjectLayout.GetPageFiles(platform))
        {
            string path = Path.Combine(directory, pageFile.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(
                path, ReadTemplate(platform.ToString(), Path.GetFileName(path) + ".template", projectName, rootNamespace, gumProjectFileName));
        }

        // The game comes first so it is the startup project. The linked Gum projects and everything they reference follow,
        // as `dotnet sln add` lists them, so building the solution builds them.
        IEnumerable<string> solutionProjects = GetProjectClosure(linkedProjects)
            .Select(project => Path.GetRelativePath(directory, project).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .Prepend(projectName + ".csproj");
        StringBuilder solution = new StringBuilder("<Solution>" + Environment.NewLine);
        foreach (string path in solutionProjects)
        {
            solution.Append($"  <Project Path=\"{SecurityElement.Escape(path)}\" />").Append(Environment.NewLine);
        }

        File.WriteAllText(
            Path.Combine(directory, NewProjectLayout.GetSolutionFileName(projectName)),
            solution.Append("</Solution>").Append(Environment.NewLine).ToString());
    }

    // The projects and every project they reference, directly or through another, as full paths. Gum's runtime and add-on
    // projects reference each other with plain, unconditional ProjectReference items, so reading the XML finds them all.
    private static HashSet<string> GetProjectClosure(IEnumerable<string> projects)
    {
        HashSet<string> closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Stack<string> pending = new Stack<string>(projects);
        while (pending.Count > 0)
        {
            string project = pending.Pop();
            if (!closure.Add(project))
            {
                continue;
            }

            // Loaded from a stream: XDocument.Load(path) treats the path as a URI and would decode a '%' in a folder name.
            XDocument document;
            using (FileStream stream = File.OpenRead(project))
            {
                document = XDocument.Load(stream);
            }

            string projectFolder = Path.GetDirectoryName(project)!;
            IEnumerable<string> includes = document.Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .OfType<string>();
            foreach (string include in includes)
            {
                pending.Push(Path.GetFullPath(Path.Combine(projectFolder, include.Replace('\\', Path.DirectorySeparatorChar))));
            }
        }

        return closure;
    }

    // Program.cs, and Game1.cs where the platform has one: the part of the host that initializes Gum and shows a screen.
    private static void WriteHostSources(
        string directory, string projectName, string rootNamespace, HostPlatform platform, string gumProjectFileName,
        DemoScreenInfo? demoScreen, bool screenCodeGenerated, IReadOnlyList<string> addedPackages)
    {
        string platformFolder = platform.ToString();
        // The XNA-style hosts (KNI Skia included, since its service owns the Skia target) share Program.cs
        // and Game1.cs. A browser host starts Blazor instead, so only its Game1.cs is shared.
        bool isXnaGame = NewProjectLayout.WritesGame1(platform);
        string programFolder = isXnaGame && platform != HostPlatform.KniWeb ? "Xna" : platformFolder;

        string gum = PlatformHostContent.GetGumReceiver(platform);
        string Fill(string folder, string fileName)
        {
            string text = ReadTemplate(folder, fileName, projectName, rootNamespace, gumProjectFileName)
                .Replace("{{GumProjectFolder}}", PlatformHostContent.GetGumProjectFolder(platform));
            text = PlatformHostContent.Expand(text, "{{WindowLines}}", PlatformHostContent.GetWindowLines(addedPackages));
            text = PlatformHostContent.Expand(text, "{{HostUsings}}", PlatformHostContent.GetUsings(demoScreen, screenCodeGenerated, addedPackages));
            return PlatformHostContent.Expand(text, "{{ScreenLines}}", PlatformHostContent.GetScreenLines(demoScreen, screenCodeGenerated, gum));
        }

        File.WriteAllText(Path.Combine(directory, NewProjectLayout.ProgramFileName), Fill(programFolder, "Program.cs.template"));

        if (isXnaGame)
        {
            File.WriteAllText(Path.Combine(directory, NewProjectLayout.Game1FileName), Fill("Xna", "Game1.cs.template"));
        }
    }

    private static string ReadTemplate(string folder, string fileName, string projectName, string rootNamespace, string gumProjectFileName)
    {
        string resourceName = ResourcePrefix + folder + "." + fileName;
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded template {resourceName}");
        using StreamReader reader = new StreamReader(stream);

        return reader.ReadToEnd()
            .Replace("{{ProjectName}}", projectName)
            .Replace("{{RootNamespace}}", rootNamespace)
            .Replace("{{GumProjectFile}}", gumProjectFileName);
    }

    // Every runtime uses the same Gum Forms output (GumForms), so the library does not depend on the platform.
    private static CodeOutputProjectSettings WriteCodeGenerationSettings(string gumProjectPath, string csprojPath)
    {
        AutoSetupResult setup = new CodeGenerationAutoSetupService().Run(gumProjectPath, csprojPath);
        CodeOutputProjectSettings settings = setup.Settings
            ?? throw new InvalidOperationException(setup.ErrorMessage);

        settings.OutputLibrary = OutputLibrary.GumForms;

        string gumFolder = Path.GetDirectoryName(gumProjectPath)! + Path.DirectorySeparatorChar;
        new CodeOutputProjectSettingsManager(new NullCodeGenLogger(), new FixedProjectDirectoryProvider(gumFolder))
            .WriteSettingsForProject(settings);
        return settings;
    }

    private static PlatformProjectResult Fail(string message) =>
        new PlatformProjectResult { Success = false, ErrorMessage = message };

    private class NullCodeGenLogger : ICodeGenLogger
    {
        public void PrintOutput(string message) { }

        public void PrintError(string message) { }
    }
}
