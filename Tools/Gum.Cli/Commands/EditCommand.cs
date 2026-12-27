using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using ToolsUtilities;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli edit</c> command, which applies an operations file to a project through the tool's own
/// editing logic and saves it in the tool's format. All or nothing: it runs the <c>check</c> error check before and
/// after, and an error the edit introduces, like any operation that fails, leaves every file untouched.
/// </summary>
public static class EditCommand
{
    /// <summary>
    /// Creates the <c>edit</c> command definition.
    /// </summary>
    /// <param name="findReplacedStates">Finds which of the stored states, in the saved project at a path, a Forms control
    /// replaces. An argument because it takes a runtime, which Gum.Avalonia.Tests cannot compile in beside this file.</param>
    public static Command Create(Func<string, IReadOnlyList<StoredState>, IReadOnlyList<ReplacedState>> findReplacedStates)
    {
        // Both are optional only so that --schema can run without them; Execute requires them otherwise.
        Argument<string?> projectArgument = new Argument<string?>(
            "project",
            ProjectArgument.Description)
        {
            Arity = ArgumentArity.ZeroOrOne
        };

        Argument<string?> operationsArgument = new Argument<string?>(
            "operations",
            "Path to the JSON operations file.")
        {
            Arity = ArgumentArity.ZeroOrOne
        };

        Option<bool> jsonOption = new Option<bool>(
            "--json",
            "Report new errors (or the --schema output) as JSON.");

        Option<bool> schemaOption = new Option<bool>(
            "--schema",
            "Print every operation and its required and optional fields instead of editing. Takes no project.");

        Command command = new Command(
            "edit",
            "Apply an operations file to a Gum project's Screens, Components and standard elements. Nothing is saved if an operation fails or the edit adds an error.")
        {
            projectArgument,
            operationsArgument,
            jsonOption,
            schemaOption
        };

        command.SetHandler((InvocationContext context) =>
        {
            string? projectPath = context.ParseResult.GetValueForArgument(projectArgument);
            string? operationsPath = context.ParseResult.GetValueForArgument(operationsArgument);
            bool json = context.ParseResult.GetValueForOption(jsonOption);
            if (context.ParseResult.GetValueForOption(schemaOption))
            {
                context.ExitCode = WriteSchema(json);
            }
            else if (projectPath == null || operationsPath == null)
            {
                Console.Error.WriteLine("edit needs a project and an operations file, or --schema.");
                context.ExitCode = 2;
            }
            else
            {
                context.ExitCode = Execute(projectPath, operationsPath, json, findReplacedStates);
            }
        });

        return command;
    }

    /// <summary>
    /// Applies the operations file and saves the project. Returns the exit code. Without <paramref name="reportsSuccess"/>
    /// it leaves out the lines that only say that the edit worked.
    /// </summary>
    internal static int Execute(string projectPath, string operationsPath, bool json,
        Func<string, IReadOnlyList<StoredState>, IReadOnlyList<ReplacedState>> findReplacedStates, bool reportsSuccess = true)
    {
        string fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(operationsPath))
        {
            Console.Error.WriteLine($"Operations file not found: {Path.GetFullPath(operationsPath)}");
            return 2;
        }
        string operationsJson = File.ReadAllText(operationsPath);

        IProjectLoader loader = new ProjectLoader();
        ProjectLoadResult loadResult = loader.Load(fullPath);
        if (!loadResult.Success)
        {
            Console.Error.WriteLine(loadResult.ErrorMessage);
            return 2;
        }
        GumProjectSave project = loadResult.Project!;
        IProjectSaver saver = new ProjectSaver(new StateVariableSorter());
        ProjectContents loadedContents = saver.GetContents(project, fullPath);

        // Animation sidecars the edit changes are held here and written after the project saves.
        PendingAnimationEdits pendingAnimations = new PendingAnimationEdits(new FileElementAnimationsProvider());
        HeadlessErrorChecker checker = CheckCommand.CreateChecker(pendingAnimations);
        IReadOnlyList<ErrorResult> errorsBefore = checker.GetAllErrors(project);

        // The editing logic resolves types and base elements through ObjectFinder.
        ObjectFinder.Self.GumProjectSave = project;
        HashSet<FilePath> elementFilesBefore = saver.GetElementFiles(project, fullPath);
        ProjectEditResult editResult = CreateEditService(pendingAnimations).Apply(project, operationsJson);
        if (!editResult.Succeeded)
        {
            Console.Error.WriteLine($"error: {editResult.Message}");
            return editResult.Failure == ProjectEditFailure.InvalidFile ? 2 : 1;
        }

        // The animation files a rename changes are checked as they will be saved, not as they sit on disk.
        PendingFileChanges? pendingFiles = editResult.PendingFiles;
        HeadlessErrorChecker checkerAfter = pendingFiles?.HasChanges == true ? CheckCommand.CreateChecker(pendingFiles) : checker;
        List<ErrorResult> newErrors = GetNewErrors(errorsBefore, checkerAfter.GetAllErrors(project));
        if (reportsSuccess || newErrors.Count > 0)
        {
            CheckCommand.WriteReport(newErrors, json);
        }
        if (newErrors.Any(error => error.Severity == ErrorSeverity.Error))
        {
            return 1;
        }

        IReadOnlyList<ElementSave> changedElements;
        try
        {
            // Sidecars first: a failed write leaves the project unsaved, and a failed project save puts them back.
            pendingAnimations.Save(project);
            changedElements = saver.SaveChanges(project, fullPath, loadedContents);

            // Removed elements' files go only once the saved project no longer references them, so a failed save
            // leaves every file in place. A file a later operation wrote again (remove, then add the same name) stays.
            elementFilesBefore.ExceptWith(saver.GetElementFiles(project, fullPath));
            foreach (FilePath removedFile in elementFilesBefore)
            {
                File.Delete(removedFile.FullPath);
            }
            pendingFiles?.Commit(project);
        }
        catch (Exception ex)
        {
            pendingAnimations.Rollback();
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }

        foreach (string warning in pendingFiles?.Warnings ?? Array.Empty<string>())
        {
            Console.Error.WriteLine($"warning: {warning}");
        }

        // On stderr with --json, so stdout stays a JSON document.
        TextWriter notesWriter = json ? Console.Error : Console.Out;
        foreach (string note in editResult.Notes)
        {
            notesWriter.WriteLine(note);
        }
        foreach (string note in GetReplacedStateNotes(fullPath, editResult.StoredStates, findReplacedStates))
        {
            notesWriter.WriteLine(note);
        }
        List<string> alsoChanged = changedElements.Except(editResult.NamedElements).Select(element => element.Name).ToList();
        if (alsoChanged.Count > 0)
        {
            notesWriter.WriteLine(DescribeAlsoChanged(alsoChanged));
        }
        if (!json && reportsSuccess)
        {
            Console.WriteLine($"Saved {fullPath}");
        }
        WriteUpgradeReport(editResult.UpgradeReport);
        return 0;
    }

    private static IEnumerable<string> GetReplacedStateNotes(string projectPath, IReadOnlyList<StoredState> storedStates,
        Func<string, IReadOnlyList<StoredState>, IReadOnlyList<ReplacedState>> findReplacedStates)
    {
        // The project is saved, so a failure here does not fail the edit.
        IReadOnlyList<ReplacedState> replaced;
        try
        {
            replaced = findReplacedStates(projectPath, storedStates);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"warning: Could not check whether the stored states last: {ex.Message}");
            return Array.Empty<string>();
        }
        return replaced
            .GroupBy(item => (item.Stored.Owner, item.Stored.CategoryName, item.Stored.Value, item.ShownState))
            .Select(group =>
            {
                List<string> names = group.Select(item => item.Stored.VariableName).ToList();
                return $"{group.Key.Owner}: {string.Join(", ", names)} = {group.Key.Value} has no effect, in a game or in a picture: "
                    + $"the Forms control sets {group.Key.ShownState} when it loads. "
                    + $"For a picture of it, use gumcli screenshot --set {names[0]}={group.Key.Value}.";
            });
    }

    // References, inheritance and renames reach elements the operations never name.
    private static string DescribeAlsoChanged(List<string> names)
    {
        const int maxNames = 5;
        string listed = string.Join(", ", names.Take(maxNames));
        string more = names.Count > maxNames ? $" and {names.Count - maxNames} more" : "";
        return $"Also changed {names.Count} {(names.Count == 1 ? "element" : "elements")} the edit does not name: {listed}{more}";
    }

    // On stderr, so --json output stays a JSON document.
    private static void WriteUpgradeReport(ProjectUpgradeReport? report)
    {
        if (report == null)
        {
            return;
        }
        foreach (ProjectUpgradeWarning warning in report.Warnings)
        {
            Console.Error.WriteLine($"warning: {warning.FullText}");
        }
        if (report.UncheckedNote.Length > 0)
        {
            Console.Error.WriteLine($"note: {report.UncheckedNote}");
        }
    }

    private static int WriteSchema(bool json)
    {
        IProjectEditService editService = CreateEditService();
        IReadOnlyList<EditOperationSchema> schemas = editService.GetOperationSchemas();
        IReadOnlyList<ProjectPropertySchema> projectProperties = editService.GetProjectPropertySchemas();
        if (json)
        {
            var document = new
            {
                version = ProjectEditService.SupportedVersion,
                optional = new[] { new { name = ProjectEditService.ColorSetsField, type = "object" } },
                operations = schemas.Select(schema => new
                {
                    op = schema.Op,
                    standardElements = schema.AppliesToStandardElements,
                    required = schema.Required.Select(field => new { name = field.Name, type = field.TypeName }),
                    optional = schema.Optional.Select(field => new { name = field.Name, type = field.TypeName })
                }),
                projectProperties = projectProperties.Select(property => new
                {
                    name = property.Name,
                    type = property.TypeName,
                    allowed = property.AllowedValues,
                    description = property.Description
                })
            };
            Console.WriteLine(JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        Console.WriteLine($"Operations file version {ProjectEditService.SupportedVersion}. Fields in [brackets] are optional.");
        Console.WriteLine($"Fields of the file: version: int, operations: object[], [{ProjectEditService.ColorSetsField}: object]");
        Console.WriteLine("Operations marked * also accept a standard element such as Text as their element.");
        int width = schemas.Max(schema => schema.Op.Length) + 1;
        foreach (EditOperationSchema schema in schemas)
        {
            IEnumerable<string> fields = schema.Required.Select(field => $"{field.Name}: {field.TypeName}")
                .Concat(schema.Optional.Select(field => $"[{field.Name}: {field.TypeName}]"));
            Console.WriteLine($"  {(schema.Op + (schema.AppliesToStandardElements ? "*" : "")).PadRight(width)}  {string.Join(", ", fields)}");
        }

        Console.WriteLine("setProjectProperty names:");
        int nameWidth = projectProperties.Max(property => property.Name.Length) + 1;
        foreach (ProjectPropertySchema property in projectProperties)
        {
            string allowed = property.AllowedValues.Count == 0 ? "" : $" ({string.Join(" | ", property.AllowedValues)})";
            Console.WriteLine($"  {property.Name.PadRight(nameWidth)}  {property.TypeName}{allowed}: {property.Description}");
        }
        return 0;
    }

    /// <summary>
    /// Builds the edit service with the headless implementations of the tool's editing logic.
    /// </summary>
    public static IProjectEditService CreateEditService(PendingAnimationEdits? pendingAnimations = null)
    {
        ReferenceFinder referenceFinder = new ReferenceFinder(new ObjectFinderProjectProvider());
        VariableOverrideRemover overrideRemover = new VariableOverrideRemover();
        ElementCreationLogic elementCreation = new ElementCreationLogic();
        pendingAnimations ??= new PendingAnimationEdits(new FileElementAnimationsProvider());
        ElementNameValidator nameValidator = new ElementNameValidator(pendingAnimations);
        CircularReferenceManager circularReferences = new CircularReferenceManager(ObjectFinder.Self);
        InstanceAddRules instanceAddRules = new InstanceAddRules(circularReferences);
        VariableDefinedByTypeLogic variableDefinedByType = new VariableDefinedByTypeLogic();
        InheritanceSync inheritanceSync = new InheritanceSync();
        ExposedNameSync exposedNameSync = new ExposedNameSync();
        InstanceRemovalLogic instanceRemoval = new InstanceRemovalLogic(referenceFinder, overrideRemover);
        return new ProjectEditService(
            elementCreation,
            new InstanceCreationLogic(),
            instanceAddRules,
            new StateCreationLogic(),
            new CategoryVariablePropagator(),
            new CustomVariableLogic(new StateVariableSorter()),
            new ExposeVariableLogic(exposedNameSync, referenceFinder),
            new StateVariableWriter(),
            variableDefinedByType,
            nameValidator,
            new DefaultTypeResolver(),
            instanceRemoval,
            new StateRemovalLogic(referenceFinder, new ObjectFinderProjectProvider()),
            new VariableRemovalLogic(referenceFinder),
            overrideRemover,
            referenceFinder,
            new VariableClearLogic(),
            new ComponentExtractionLogic(elementCreation, inheritanceSync),
            new MovedInstanceReferenceDropLogic(referenceFinder),
            new ElementRemovalLogic(),
            new VariableReferenceValidator(),
            new VariableReferenceCascade(),
            inheritanceSync,
            new BaseTypeChangeLogic(instanceAddRules, new BaseTypeVariableRemover(variableDefinedByType, referenceFinder, overrideRemover, exposedNameSync), inheritanceSync, instanceRemoval),
            new InstanceCopyLogic(circularReferences),
            new AnimationEditOperations(new AnimationEditLogic(nameValidator), pendingAnimations));
    }

    /// <summary>
    /// The errors in <paramref name="after"/> that <paramref name="before"/> did not have, compared by element,
    /// code, severity and message, and counted so a second copy of an existing error is new.
    /// A check that already failed in <paramref name="before"/> cannot make an error new: neither when it fails again
    /// (on any element, since the edit may rename or add one), nor when it now works and lists what it could not before. The rows of a project check name elements, so one that
    /// failed is matched by the check alone.
    /// </summary>
    private static List<ErrorResult> GetNewErrors(IReadOnlyList<ErrorResult> before, IReadOnlyList<ErrorResult> after)
    {
        Dictionary<(string, string?, ErrorSeverity, string), int> remaining = before
            .GroupBy(Key)
            .ToDictionary(group => group.Key, group => group.Count());

        HashSet<(string?, string)> failedBefore = before
            .Where(error => error.Details is FailedCheckDetails)
            .Select(error => (error.CheckName, error.ElementName))
            .ToHashSet();
        HashSet<string?> failedBeforeAnywhere = failedBefore.Select(failure => failure.Item1).ToHashSet();

        List<ErrorResult> newErrors = new List<ErrorResult>();
        foreach (ErrorResult error in after)
        {
            if (error.Details is FailedCheckDetails
                ? failedBeforeAnywhere.Contains(error.CheckName)
                : failedBefore.Contains((error.CheckName, error.ElementName)) ||
                    failedBefore.Contains((error.CheckName, HeadlessErrorChecker.ProjectRowName)))
            {
                continue;
            }
            (string, string?, ErrorSeverity, string) key = Key(error);
            if (remaining.TryGetValue(key, out int count) && count > 0)
            {
                remaining[key] = count - 1;
            }
            else
            {
                newErrors.Add(error);
            }
        }
        return newErrors;
    }

    private static (string, string?, ErrorSeverity, string) Key(ErrorResult error) =>
        (error.ElementName, error.Code, error.Severity, error.Message);
}
