using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public class ProjectLoader : IProjectLoader
{
    /// <inheritdoc/>
    public ProjectLoadResult Load(string filePath)
    {
        var result = new ProjectLoadResult();

        if (!File.Exists(filePath))
        {
            result.ErrorMessage = $"Project file not found: {filePath}";
            return result;
        }

        string projectDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? "";

        // A merge/rebase can leave git conflict markers in the .gumx, which makes it invalid XML.
        // Detect that here, before deserialization, so the user gets an actionable message instead
        // of the parser's cryptic line/column error. A conflicted .gumx can't load, so this is fatal.
        if (ContainsGitConflictMarkers(File.ReadAllText(filePath)))
        {
            result.ErrorMessage = ConflictMarkerMessage(Path.GetFileName(filePath));
            return result;
        }

        StandardElementsManager.Self.Initialize();
        // INTERIM: bridges shapes (Arc/ColoredCircle/RoundedRectangle/Line) and Skia
        // (Canvas/Svg/LottieAnimation) into headless loading. Remove once these are
        // promoted to first-class standard types in StandardElementsManager.RefreshDefaults().
        StandardElementsManager.Self.RegisterExtendedDefaultStates();

        var gumLoadResult = new GumLoadResult();
        try
        {
            var project = GumProjectSave.Load(filePath, out gumLoadResult);
            result.Project = project;

            if (project == null)
            {
                result.ErrorMessage = gumLoadResult.ErrorMessage ?? "Failed to load project";
            }
            else
            {
                // Initialize repairs a derived element that lacks its base's instances, silently. Doing it
                // first lets check say that the file on disk is out of date (GUM0016).
                List<MissingBaseInstanceRepair> missingBaseInstances = new List<MissingBaseInstanceRepair>();
                project.RepairMissingDefinedByBaseInstances(missingBaseInstances);
                // Same tolerance as the tool's load, so check accepts a project the tool opens: an instance of
                // a standard type with no registered default state (e.g. one a tool plugin adds) is kept as-is.
                project.Initialize(tolerateMissingDefaultStates: true);
                ElementAnimationFiles.ListExistingSidecars(project);
                PromoteEnumValues(project);
                StripRemovedVariables(project);
                ReapplyDesignTokens(project);

                bool isJsonFormat = GumProjectSave.IsJsonFormat(filePath);
                var elementLoadErrors = ParseElementLoadErrors(gumLoadResult.ErrorMessage, isJsonFormat);
                var conflictErrors = DetectConflictMarkers(project, projectDirectory, isJsonFormat);

                // A conflicted element file is invalid XML, so it ALSO failed to deserialize and
                // produced a cryptic "Malformed XML" entry via ParseElementLoadErrors. Drop those
                // duplicates so the clear conflict-marker message is the only error for that element.
                var conflictElementNames = new HashSet<string>(
                    conflictErrors.Select(e => e.ElementName));
                elementLoadErrors.RemoveAll(e => conflictElementNames.Contains(e.ElementName));

                result.LoadErrors.AddRange(elementLoadErrors);
                result.LoadErrors.AddRange(conflictErrors);
                result.LoadErrors.AddRange(
                    ConvertMissingFiles(gumLoadResult.MissingFiles, projectDirectory));
                result.LoadErrors.AddRange(
                    DetectSilentlyDroppedContent(project, projectDirectory, isJsonFormat));
                result.LoadErrors.AddRange(
                    missingBaseInstances.Select(ToMissingBaseInstanceError));
            }
        }
        catch (Exception ex)
        {
            result.ErrorMessage = $"Failed to load project: {ex.Message}";
        }

        return result;
    }

    // A token file may have changed while nothing had the project open, so token rows and the elements reading them bake
    // the current values, as the tool's load does (#8975). Only where a resolver is installed (gumcli, the tool).
    private static void ReapplyDesignTokens(GumProjectSave project)
    {
        if (!project.UsesDesignTokens || project.DesignTokenFiles.Count == 0 || GumRuntime.ElementSaveExtensions.CustomResolveDesignTokens == null)
        {
            return;
        }
        // The resolver and the reader cascade read the project through ObjectFinder.
        GumProjectSave? previous = ObjectFinder.Self.GumProjectSave;
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            DesignTokenResolution.Invalidate();
            DesignTokenReapplier.Reapply(project);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = previous;
        }
    }

    // GUM0016. The loader already adds the missing instance in memory, so nothing breaks at runtime
    // or in codegen; the row exists because the file on disk is out of date.
    private static ErrorResult ToMissingBaseInstanceError(MissingBaseInstanceRepair repair)
    {
        return new ErrorResult
        {
            ElementName = repair.Element.Name,
            Code = "GUM0016",
            Severity = ErrorSeverity.Warning,
            Message = $"\"{repair.Element.Name}\" derives from \"{repair.OwnerName}\" but does not list its instance " +
                $"\"{repair.InstanceName}\" ({repair.InstanceBaseType}) with DefinedByBase true, so Gum adds it in memory at load. " +
                $"Add an <Instance> named \"{repair.InstanceName}\" with <DefinedByBase>true</DefinedByBase> to the file, " +
                $"or run gumcli resave to write it.",
            Details = new MissingBaseInstanceDetails
            {
                BaseElementName = repair.OwnerName,
                InstanceName = repair.InstanceName,
                InstanceType = repair.InstanceBaseType
            }
        };
    }

    /// <summary>
    /// Turns an int read from disk into the enum its variable's type names (a StackPanel's <c>Orientation</c>), as the
    /// tool's load does through its TypeManager. <c>GumProjectSave.Initialize</c> knows only a fixed list of
    /// enums, so without this a Forms enum stays an int, a behavior line such as <c>Orientation == "Horizontal"</c>
    /// reads it as false, and the next edit drops the <c>ChildrenLayout</c> it derived (#8753). Only the in-memory
    /// value changes; the enum is saved as the same int.
    /// </summary>
    private static void PromoteEnumValues(GumProjectSave project)
    {
        DefaultTypeResolver typeResolver = new DefaultTypeResolver();
        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableSave variable in state.Variables)
                {
                    if (variable.Value is not int asInt || string.IsNullOrEmpty(variable.Type))
                    {
                        continue;
                    }

                    string typeName = variable.Type.EndsWith('?') ? variable.Type.Substring(0, variable.Type.Length - 1) : variable.Type;
                    Type? enumType = typeResolver.GetTypeFromString(typeName);
                    if (enumType != null && enumType.IsEnum && Enum.IsDefined(enumType, asInt))
                    {
                        variable.Value = Enum.ToObject(enumType, asInt);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Applies the same load-time cleanup as the tool's load, so headless codegen never emits a
    /// variable the runtime no longer has (#6612). The cleanup resolves instance base types through
    /// <see cref="ObjectFinder"/>, so the project is given to a finder of its own on this thread. Setting it on
    /// the shared one would swap the tool's open project for the duration, which the UI thread reads while the
    /// New Project dialog loads template projects on a background thread.
    /// </summary>
    private static void StripRemovedVariables(GumProjectSave project)
    {
        using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = project }))
        {
            project.StripCircleRectangleGradientColor1();
        }
    }

    /// <summary>
    /// Parses the concatenated error string from <see cref="GumLoadResult.ErrorMessage"/>
    /// into individual <see cref="ErrorResult"/> entries.
    /// The format from GumProjectSave is: "\nError loading Name:\nmessage"
    /// and name mismatches as: "\nThe project references an element named ..."
    /// </summary>
    private static List<ErrorResult> ParseElementLoadErrors(string? errorMessage, bool isJsonFormat)
    {
        var errors = new List<ErrorResult>();

        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return errors;
        }

        string[] lines = errorMessage.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i].Trim();

            if (line.StartsWith("Error loading ") && line.EndsWith(":"))
            {
                string elementName = line.Substring(
                    "Error loading ".Length,
                    line.Length - "Error loading ".Length - 1);
                string message = (i + 1 < lines.Length)
                    ? lines[i + 1].Trim()
                    : "Unknown error";
                string format = isJsonFormat ? "JSON" : "XML";
                errors.Add(new ErrorResult
                {
                    ElementName = elementName,
                    Code = "GUM0038",
                    Message = $"Malformed {format}: {message}",
                    Severity = ErrorSeverity.Error,
                    Details = new MalformedFileDetails { Format = format, ParserMessage = message }
                });
                i += 2;
            }
            else if (!string.IsNullOrWhiteSpace(line))
            {
                errors.Add(new ErrorResult
                {
                    ElementName = "",
                    Code = "GUM0039",
                    Message = line,
                    Severity = ErrorSeverity.Warning
                });
                i++;
            }
            else
            {
                i++;
            }
        }

        return errors;
    }

    // XmlSerializer silently ignores unknown elements. The patterns below are wrong XML element
    // names or wrapper elements that an AI (or developer) might write instead of the correct ones.
    // Each entry is (bad pattern to detect, message describing the fix).

    /// <summary>Wrong patterns valid for all element file types (components, screens, standards, behaviors).</summary>
    private static readonly (string Pattern, string Message)[] CommonWrongPatterns =
    [
        ("<States>",           "States must be <State> directly under the root, not wrapped in <States>."),
        ("<StateSave>",        "States must be <State>, not <StateSave>."),
        ("<Categories>",       "Categories must be <Category> directly under the root, not wrapped in <Categories>."),
        ("<StateSaveCategory>","Categories must be <Category>, not <StateSaveCategory>."),
        ("<Variables>",        "Variables must be <Variable> directly under <State>, not wrapped in <Variables>."),
        ("<VariableSave>",     "Variables must be <Variable>, not <VariableSave>."),
        ("<VariableLists>",    "Variable lists must be <VariableList> directly under <State>, not wrapped in <VariableLists>."),
        ("<VariableListSave>", "Variable lists must be <VariableList>, not <VariableListSave>."),
    ];

    /// <summary>Wrong instance patterns for component and screen files (where InstanceSave is never correct).</summary>
    private static readonly (string Pattern, string Message)[] ElementInstanceWrongPatterns =
    [
        ("<Instances>",   "Instances must be <Instance> directly under the root, not wrapped in <Instances>."),
        ("<InstanceSave>","Instances must be <Instance>, not <InstanceSave>."),
    ];

    /// <summary>Wrong instance patterns for behavior files (where InstanceSave IS correct inside RequiredInstances).</summary>
    private static readonly (string Pattern, string Message)[] BehaviorInstanceWrongPatterns =
    [
        ("<BehaviorInstanceSave>",
            "Required instances in behaviors must be <InstanceSave> inside <RequiredInstances>, not <BehaviorInstanceSave>."),
    ];

    /// <summary>
    /// Checks element files for XML content that XmlSerializer silently drops because element
    /// names or structure don't match the expected schema. Without this check, AI-generated files
    /// with structurally wrong XML would load as empty elements with no error reported.
    /// </summary>
    private static List<ErrorResult> DetectSilentlyDroppedContent(
        GumProjectSave project, string projectDirectory, bool isJsonFormat)
    {
        if (isJsonFormat)
        {
            return JsonDroppedContentScanner.Scan(project, projectDirectory);
        }

        var errors = new List<ErrorResult>();

        foreach (var component in project.Components)
        {
            if (component.IsSourceFileMissing) continue;
            string path = Path.Combine(projectDirectory,
                ElementReference.ComponentSubfolder,
                component.Name + "." + GumProjectSave.ComponentExtension);
            errors.AddRange(CheckFileForWrongPatterns(path, component.Name,
                CommonWrongPatterns, ElementInstanceWrongPatterns));
        }

        foreach (var screen in project.Screens)
        {
            if (screen.IsSourceFileMissing) continue;
            string path = Path.Combine(projectDirectory,
                ElementReference.ScreenSubfolder,
                screen.Name + "." + GumProjectSave.ScreenExtension);
            errors.AddRange(CheckFileForWrongPatterns(path, screen.Name,
                CommonWrongPatterns, ElementInstanceWrongPatterns));
        }

        foreach (var standard in project.StandardElements)
        {
            if (standard.IsSourceFileMissing) continue;
            string path = Path.Combine(projectDirectory,
                ElementReference.StandardSubfolder,
                standard.Name + "." + GumProjectSave.StandardExtension);
            errors.AddRange(CheckFileForWrongPatterns(path, standard.Name,
                CommonWrongPatterns));
        }

        foreach (var behavior in project.Behaviors)
        {
            if (behavior.IsSourceFileMissing) continue;
            string path = Path.Combine(projectDirectory,
                BehaviorReference.Subfolder,
                behavior.Name + "." + BehaviorReference.Extension);
            errors.AddRange(CheckFileForWrongPatterns(path, behavior.Name,
                CommonWrongPatterns, BehaviorInstanceWrongPatterns));
        }

        return errors;
    }

    private static List<ErrorResult> CheckFileForWrongPatterns(
        string filePath, string elementName,
        params (string Pattern, string Message)[][] patternSets)
    {
        var errors = new List<ErrorResult>();

        if (!File.Exists(filePath))
        {
            return errors;
        }

        string content = File.ReadAllText(filePath);

        foreach (var patternSet in patternSets)
        {
            foreach (var (pattern, message) in patternSet)
            {
                if (content.Contains(pattern))
                {
                    errors.Add(new ErrorResult
                    {
                        ElementName = elementName,
                        Code = "GUM0040",
                        Message = message,
                        Severity = ErrorSeverity.Error,
                        Details = new IgnoredContentDetails { Content = pattern }
                    });
                }
            }
        }

        return errors;
    }

    /// <summary>
    /// Scans each referenced element/behavior file for unresolved git conflict markers and reports
    /// an <see cref="ErrorSeverity.Error"/> per conflicted file. Iterates the project's references
    /// (not the loaded element lists) because a conflicted file is invalid XML and never makes it
    /// into those lists. Mirrors the per-element error model used by <see cref="DetectSilentlyDroppedContent"/>.
    /// </summary>
    private static List<ErrorResult> DetectConflictMarkers(
        GumProjectSave project, string projectDirectory, bool isJsonFormat)
    {
        var errors = new List<ErrorResult>();

        void Check(string name, string subfolder, string extension)
        {
            string path = Path.Combine(projectDirectory, subfolder, name + "." + extension);
            if (File.Exists(path) && ContainsGitConflictMarkers(File.ReadAllText(path)))
            {
                string fileName = name + "." + extension;
                errors.Add(new ErrorResult
                {
                    ElementName = name,
                    Code = "GUM0041",
                    Message = ConflictMarkerMessage(fileName),
                    Severity = ErrorSeverity.Error,
                    FilePath = path,
                    Details = new ConflictMarkerDetails { FileName = fileName }
                });
            }
        }

        foreach (var reference in project.ScreenReferences)
        {
            Check(reference.Name, ElementReference.ScreenSubfolder,
                isJsonFormat ? GumProjectSave.ScreenJsonExtension : GumProjectSave.ScreenExtension);
        }
        foreach (var reference in project.ComponentReferences)
        {
            Check(reference.Name, ElementReference.ComponentSubfolder,
                isJsonFormat ? GumProjectSave.ComponentJsonExtension : GumProjectSave.ComponentExtension);
        }
        foreach (var reference in project.StandardElementReferences)
        {
            Check(reference.Name, ElementReference.StandardSubfolder,
                isJsonFormat ? GumProjectSave.StandardJsonExtension : GumProjectSave.StandardExtension);
        }
        foreach (var reference in project.BehaviorReferences)
        {
            Check(reference.Name, BehaviorReference.Subfolder,
                isJsonFormat ? BehaviorReference.JsonExtension : BehaviorReference.Extension);
        }

        return errors;
    }

    /// <summary>
    /// Returns true if the raw file text contains an unresolved git conflict marker. Git always
    /// writes the markers (<c>&lt;&lt;&lt;&lt;&lt;&lt;&lt;</c>, <c>=======</c>, <c>&gt;&gt;&gt;&gt;&gt;&gt;&gt;</c>)
    /// at the start of a line; valid Gum XML never does (angle brackets in content are escaped),
    /// so a start-of-line match is an unambiguous signal with effectively no false positives.
    /// </summary>
    private static bool ContainsGitConflictMarkers(string content)
    {
        foreach (string line in content.Split('\n'))
        {
            if (line.StartsWith("<<<<<<<") ||
                line.StartsWith("=======") ||
                line.StartsWith(">>>>>>>"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds the shared, actionable conflict-marker error message for the given file.</summary>
    private static string ConflictMarkerMessage(string fileName) =>
        $"{fileName} contains unresolved git conflict markers (<<<<<<< / ======= / >>>>>>>). " +
        "Resolve the conflict in your editor (e.g. VS Code) and reload.";

    /// <summary>
    /// Converts missing file paths into <see cref="ErrorResult"/> entries with Warning severity.
    /// </summary>
    private static List<ErrorResult> ConvertMissingFiles(
        List<string> missingFiles, string projectDirectory)
    {
        var errors = new List<ErrorResult>();

        foreach (string filePath in missingFiles)
        {
            string elementName = Path.GetFileNameWithoutExtension(filePath);
            string relativePath = filePath;
            if (filePath.StartsWith(projectDirectory, StringComparison.OrdinalIgnoreCase))
            {
                relativePath = filePath.Substring(projectDirectory.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            errors.Add(new ErrorResult
            {
                ElementName = elementName,
                Code = "GUM0004",
                Message = $"Referenced file not found: {relativePath}",
                Details = new MissingFileDetails { ExpectedPath = relativePath },
                Severity = ErrorSeverity.Warning
            });
        }

        return errors;
    }
}
