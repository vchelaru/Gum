using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli check</c> command which loads a project and reports errors.
/// </summary>
public static class CheckCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Enums in details are written by name, like severity.
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// Creates the <c>check</c> command definition.
    /// </summary>
    public static Command Create()
    {
        var projectArgument = new Argument<string>(
            "project",
            ProjectArgument.Description);

        var jsonOption = new Option<bool>(
            "--json",
            "Output errors as a JSON array.");

        var warnMissingTexturesOption = new Option<bool>(
            "--warn-missing-textures",
            "Also warn (GUM0050) about visible Sprites and NineSlices with no Source File. Off by default, since textures are often assigned in code.");

        var command = new Command("check", "Check a Gum project for errors.")
        {
            projectArgument,
            jsonOption,
            warnMissingTexturesOption
        };

        command.SetHandler((InvocationContext context) =>
        {
            string projectPath = context.ParseResult.GetValueForArgument(projectArgument);
            bool json = context.ParseResult.GetValueForOption(jsonOption);
            bool warnMissingTextures = context.ParseResult.GetValueForOption(warnMissingTexturesOption);
            context.ExitCode = Execute(projectPath, json, warnMissingTextures);
        });

        return command;
    }

    private static int Execute(string projectPath, bool json, bool warnMissingTextures)
    {
        var fullPath = Path.GetFullPath(projectPath);

        string extension = Path.GetExtension(fullPath).TrimStart('.').ToLowerInvariant();
        if (ElementFileExtensions.Contains(extension))
        {
            Console.Error.WriteLine(FormatElementFileMessage(fullPath));
            return 2;
        }

        IProjectLoader loader = new ProjectLoader();
        ProjectLoadResult loadResult = loader.Load(fullPath);

        if (!loadResult.Success)
        {
            Console.Error.WriteLine(loadResult.ErrorMessage);
            return 2;
        }

        IReadOnlyList<ErrorResult> checkerErrors = CreateChecker(new FileElementAnimationsProvider(), warnMissingTextures)
            .GetAllErrors(loadResult.Project!);

        var allErrors = new List<ErrorResult>();
        allErrors.AddRange(loadResult.LoadErrors);
        allErrors.AddRange(checkerErrors);

        WriteReport(allErrors, json);

        return allErrors.Any(e => e.Severity == ErrorSeverity.Error) ? 1 : 0;
    }

    /// <summary>More sources for <see cref="CreateChecker"/>, for a test that needs a check to fail.</summary>
    internal static IReadOnlyList<IAdditionalErrorSource> ExtraErrorSources { get; set; } = [];

    /// <summary>
    /// The checker <c>check</c> runs, which <c>edit</c> also runs before and after its changes, reading element
    /// animations through <paramref name="animationsProvider"/>. <paramref name="warnMissingTextures"/> adds the
    /// opt-in GUM0050, which <c>edit</c> never reports.
    /// </summary>
    internal static HeadlessErrorChecker CreateChecker(IElementAnimationsProvider animationsProvider, bool warnMissingTextures = false) =>
        new HeadlessErrorChecker(
            new DefaultTypeResolver(),
            [new AnimationKeyframeErrorSource(animationsProvider), .. ExtraErrorSources],
            new HeadlessOrphanCodeFileProvider(Console.Error))
        {
            ReportsLeftoverInstanceVariables = true,
            ReportsMissingTextures = warnMissingTextures,
            LogFailedCheck = (description, exception) => Console.Error.WriteLine($"{description}: {exception}")
        };

    /// <summary>
    /// Writes <paramref name="errors"/> to stdout the way <c>check</c> reports them.
    /// </summary>
    internal static void WriteReport(IReadOnlyList<ErrorResult> errors, bool json)
    {
        if (json)
        {
            WriteJson(errors);
        }
        else
        {
            WriteHumanReadable(errors);
        }
    }

    private static readonly HashSet<string> ElementFileExtensions = new HashSet<string>
    {
        GumProjectSave.ScreenExtension, GumProjectSave.ScreenJsonExtension,
        GumProjectSave.ComponentExtension, GumProjectSave.ComponentJsonExtension,
        GumProjectSave.StandardExtension, GumProjectSave.StandardJsonExtension,
        BehaviorReference.Extension, BehaviorReference.JsonExtension
    };

    private static string FormatElementFileMessage(string elementPath)
    {
        string message = $"{elementPath} is an element file, not a project file. Pass the project file (.gumx or .gumj).";

        for (string? directory = Path.GetDirectoryName(elementPath); directory != null; directory = Path.GetDirectoryName(directory))
        {
            string? projectFile = Directory.EnumerateFiles(directory)
                .FirstOrDefault(file => file.EndsWith("." + GumProjectSave.ProjectExtension, StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith("." + GumProjectSave.ProjectJsonExtension, StringComparison.OrdinalIgnoreCase));
            if (projectFile != null)
            {
                return message + $" The project file is probably \"{projectFile}\".";
            }
        }

        return message;
    }

    private static void WriteJson(IReadOnlyList<ErrorResult> errors)
    {
        var output = errors.Select(e => new
        {
            element = e.ElementName,
            message = e.Message,
            severity = e.Severity.ToString(),
            code = e.Code,
            // As object, so the serializer writes the subclass's fields rather than the empty base type's.
            details = (object?)e.Details
        });

        Console.WriteLine(JsonSerializer.Serialize(output, JsonOptions));
    }

    private static void WriteHumanReadable(IReadOnlyList<ErrorResult> errors)
    {
        if (errors.Count == 0)
        {
            Console.WriteLine("No errors found.");
            return;
        }

        foreach (ErrorResult error in errors)
        {
            string severity = error.Severity == ErrorSeverity.Warning ? "warning" : "error";
            Console.WriteLine($"{severity}: {error.ElementName}: {error.Message}");
        }

        int errorCount = errors.Count(e => e.Severity == ErrorSeverity.Error);
        int warningCount = errors.Count(e => e.Severity == ErrorSeverity.Warning);

        Console.WriteLine();
        Console.WriteLine(FormatSummary(errorCount, warningCount));
    }

    private static string FormatSummary(int errorCount, int warningCount)
    {
        if (errorCount == 0)
        {
            return warningCount == 0 ? "No errors found." : $"No errors found. {warningCount} warning(s) found.";
        }

        if (warningCount == 0)
        {
            return $"{errorCount} error(s) found.";
        }

        return $"{errorCount} error(s), {warningCount} warning(s) found.";
    }
}
