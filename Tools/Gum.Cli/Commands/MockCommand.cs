using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Linq;
using System.Threading;
using Gum.DataTypes;
using Gum.ProjectServices;
using Gum.ProjectServices.FontGeneration;
using Gum.ProjectServices.Screenshot;
using Gum.ProjectServices.SkiaGum;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli mock</c> command, which turns an operations file into a picture: <c>new</c>, <c>edit</c>,
/// <c>fonts</c> and <c>screenshot</c> in one run, on a project that is deleted afterwards unless <c>--keep</c> is given.
/// </summary>
public static class MockCommand
{
    /// <summary>
    /// Creates the <c>mock</c> command definition.
    /// </summary>
    public static Command Create()
    {
        Argument<string> operationsArgument = new Argument<string>(
            "operations",
            "Path to the JSON operations file, as for edit. It applies to a new project with the Forms controls.");

        Argument<string?> elementArgument = new Argument<string?>(
            "element",
            "Name of the Screen or Component to render. Defaults to the Screen the file adds, if it adds only one.")
        {
            Arity = ArgumentArity.ZeroOrOne
        };

        Option<string?> outputOption = new Option<string?>(
            "--output",
            "Path for the output PNG file. Defaults to <element>.png in the current directory.");

        Option<string?> keepOption = new Option<string?>(
            "--keep",
            "Folder to save the project in. It cannot have a project already.");

        Option<int?> widthOption = RenderOptions.CreateWidthOption();
        Option<int?> heightOption = RenderOptions.CreateHeightOption();
        Option<string[]> sizeOption = RenderOptions.CreateImageSizeOption();
        Option<string?> backgroundOption = RenderOptions.CreateBackgroundOption();

        Command command = new Command("mock", "Turn an operations file into a picture, without a project.")
        {
            operationsArgument,
            elementArgument,
            outputOption,
            keepOption,
            widthOption,
            heightOption,
            sizeOption,
            backgroundOption
        };

        command.SetHandler((InvocationContext context) =>
        {
            context.ExitCode = Execute(
                context.ParseResult.GetValueForArgument(operationsArgument),
                context.ParseResult.GetValueForArgument(elementArgument),
                context.ParseResult.GetValueForOption(outputOption),
                context.ParseResult.GetValueForOption(keepOption),
                context.ParseResult.GetValueForOption(widthOption),
                context.ParseResult.GetValueForOption(heightOption),
                context.ParseResult.GetValueForOption(sizeOption)!,
                context.ParseResult.GetValueForOption(backgroundOption));
        });

        return command;
    }

    // Synchronous, because macOS creates the window that renders only on the main thread.
    private static int Execute(string operationsPath, string? elementName, string? outputPath, string? keepFolder,
        int? width, int? height, string[] sizeTexts, string? background)
    {
        if (RenderOptions.ParseImageSizes(sizeTexts, width, height) is not { } sizes
            || !RenderOptions.TryParseBackground(background, out ScreenshotColor? backgroundColor))
        {
            return 2;
        }

        INewProjectService service = NewCommand.CreateService(
            FormsThemeLocator.CreateDefault(AppContext.BaseDirectory, Directory.GetCurrentDirectory()));
        NewProjectValidation validation = service.Validate(new NewProjectRequest
        {
            Path = keepFolder ?? Path.Combine(Path.GetTempPath(), "GumMock_" + Guid.NewGuid().ToString("N")),
            IncludeDemoScreen = false
        });
        if (validation.Resolved is not { } newProject)
        {
            Console.Error.WriteLine(validation.Error!.Message);
            return 2;
        }
        // Validate finds only a project named after the folder.
        string projectFolder = newProject.RootDirectory;
        if (Directory.Exists(projectFolder)
            && Directory.EnumerateFiles(projectFolder).FirstOrDefault(GumProjectSave.IsProjectFile) is { } existing)
        {
            Console.Error.WriteLine($"Project already exists: {existing}");
            return 2;
        }

        // The project is made where it stays, because the paths it stores are relative to its folder.
        NewProjectJournal journal = NewProjectJournal.Begin(projectFolder, projectFolder);
        bool isKept = false;
        try
        {
            NewProjectFilesResult files = service.CreateFilesAsync(newProject, CancellationToken.None).GetAwaiter().GetResult();
            if (!files.Success)
            {
                Console.Error.WriteLine(files.ErrorMessage);
                return 2;
            }

            string projectPath = files.GumProjectPath!;
            int exitCode = EditCommand.Execute(projectPath, operationsPath, json: false, FormsStateCheck.FindReplaced, reportsSuccess: false);
            if (exitCode != 0)
            {
                return exitCode;
            }

            GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
            elementName ??= FindOnlyScreen(project);
            if (elementName == null)
            {
                return 2;
            }

            exitCode = FontsCommand.Generate(project, projectPath, Array.Empty<ExtraFontRequest>(), Console.Error).GetAwaiter().GetResult();
            if (exitCode != 0)
            {
                return exitCode;
            }

            IEnumerable<ScreenshotRequest> requests = RenderOptions.CreateRequests(sizes, width, height, outputPath ?? $"{elementName}.png",
                (imageWidth, imageHeight, imagePath) => new ScreenshotRequest
                {
                    ProjectPath = projectPath,
                    ElementName = elementName,
                    OutputPath = imagePath,
                    Width = imageWidth,
                    Height = imageHeight,
                    BackgroundColor = backgroundColor
                });
            exitCode = RenderOptions.Run(RenderOptions.CreateDefaultService(), requests, projectPath, hasOverrides: false,
                result => Console.WriteLine($"Screenshot written to: {result.OutputPath}"));
            if (exitCode == 0 && keepFolder != null)
            {
                isKept = true;
                Console.WriteLine($"Created project: {projectPath}");
            }
            return exitCode;
        }
        finally
        {
            if (!isKept)
            {
                journal.Undo();
            }
        }
    }

    // A new project has no Screens, so all of them come from the file.
    private static string? FindOnlyScreen(GumProjectSave project)
    {
        if (project.Screens.Count == 1)
        {
            return project.Screens[0].Name;
        }
        string found = project.Screens.Count == 0 ? "no Screen" : $"{project.Screens.Count} Screens";
        Console.Error.WriteLine($"error: The operations file adds {found}, so name the element to draw: gumcli mock <operations> <element>.");
        return null;
    }
}
