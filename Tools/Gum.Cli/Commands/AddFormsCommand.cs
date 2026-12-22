using System;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using Gum.DataTypes;
using Gum.ProjectServices;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli add-forms</c> command which merges the Forms control template into an
/// already-existing Gum project.
/// </summary>
public static class AddFormsCommand
{
    /// <summary>
    /// Creates the <c>add-forms</c> command definition.
    /// </summary>
    public static Command Create()
    {
        var pathArgument = new Argument<string>(
            "path",
            "Path to an existing Gum project file (.gumx or .gumj) to add Forms controls to.");

        var behaviorsOnlyOption = new Option<bool>(
            "--behaviors-only",
            "Add only the Forms behaviors the project is missing; components, standards, fonts and the sprite sheet are left alone.");

        var overwriteBehaviorsOption = new Option<bool>(
            "--overwrite-behaviors",
            "Replace each Forms behavior the project already has with this release's version when they differ. Edits made to those behavior files are lost. Behaviors linked to a shared file (SourcePath) are skipped.");

        var command = new Command("add-forms", "Add Forms controls to an already-existing Gum project.")
        {
            pathArgument,
            behaviorsOnlyOption,
            overwriteBehaviorsOption
        };

        command.SetHandler((InvocationContext context) =>
        {
            string path = context.ParseResult.GetValueForArgument(pathArgument);
            var options = new AddFormsOptions
            {
                BehaviorsOnly = context.ParseResult.GetValueForOption(behaviorsOnlyOption),
                OverwriteBehaviors = context.ParseResult.GetValueForOption(overwriteBehaviorsOption)
            };
            context.ExitCode = Execute(path, options);
        });

        return command;
    }

    private static int Execute(string path, AddFormsOptions options)
    {
        if (!GumProjectSave.IsProjectFile(path))
        {
            Console.Error.WriteLine($"Not a Gum project file (expected .gumx or .gumj): {path}");
            return 2;
        }

        string fullPath = Path.GetFullPath(path);

        if (!File.Exists(fullPath))
        {
            Console.Error.WriteLine($"Project not found: {fullPath}");
            return 2;
        }

        IAddFormsToProjectService addFormsService = new AddFormsToProjectService();
        AddFormsResult result = addFormsService.AddFormsTo(fullPath, options);

        if (!result.Success)
        {
            Console.Error.WriteLine(result.ErrorMessage);
            return 2;
        }

        Console.WriteLine(
            $"Added {result.AddedComponents.Count} component(s), {result.AddedStandards.Count} standard(s), " +
            $"and {result.AddedBehaviors.Count} behavior(s) to: {fullPath}");

        if (options.OverwriteBehaviors)
        {
            Console.WriteLine($"Replaced {result.ReplacedBehaviors.Count} behavior(s) that differed from this release's.");
            foreach (string name in result.ReplacedBehaviors)
            {
                Console.WriteLine($"  {name}");
            }

            if (result.ElementsGainingStates.Count > 0)
            {
                Console.WriteLine($"Added the replaced behaviors' new states to {result.ElementsGainingStates.Count} element(s).");
                foreach (string name in result.ElementsGainingStates)
                {
                    Console.WriteLine($"  {name}");
                }
            }

            if (result.SkippedLinkedBehaviors.Count > 0)
            {
                Console.WriteLine($"Skipped {result.SkippedLinkedBehaviors.Count} linked behavior(s) (linked file, not overwritten).");
                foreach (string name in result.SkippedLinkedBehaviors)
                {
                    Console.WriteLine($"  {name}");
                }
            }
        }

        return 0;
    }
}
