using System.CommandLine;
using System.CommandLine.Builder;
using System.CommandLine.Parsing;
using System.Reflection;
using Gum.Cli.Commands;
using Gum.Expressions;
using Gum.ProjectServices.SkiaGum;

namespace Gum.Cli;

/// <summary>
/// Entry point for the Gum CLI.
/// </summary>
public class Program
{
    internal static string GetCliVersion() =>
        Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "unknown";

    public static int Main(string[] args)
    {
        string version = GetCliVersion();

        // Banner goes to stderr so stdout stays clean for machine-readable output
        // (e.g. `gumcli check foo.gumx --json | jq .`). This matches the convention
        // used by gh/aws/kubectl: informational chrome on stderr, command output on stdout.
        System.Console.Error.WriteLine($"gumcli v{version}");

        // Every command evaluates variable references the way the tool does: check's GUM0002, edit, codegen,
        // fonts and pack read them, and screenshot, svg and diff-screenshots apply them while rendering.
        GumExpressionService.Initialize();
        Gum.ProjectServices.DesignTokenResolution.Install();

        var rootCommand = new RootCommand($"gumcli v{version} - create projects, check for errors, and generate code.");

        rootCommand.AddCommand(NewCommand.Create());
        rootCommand.AddCommand(AddFormsCommand.Create());
        rootCommand.AddCommand(CheckCommand.Create());
        rootCommand.AddCommand(CheckReferencesCommand.Create());
        rootCommand.AddCommand(DiffStandardsCommand.Create());
        rootCommand.AddCommand(ConvertToJsonCommand.Create());
        rootCommand.AddCommand(ResaveCommand.Create());
        rootCommand.AddCommand(EditCommand.Create(FormsStateCheck.FindReplaced));
        rootCommand.AddCommand(MockCommand.Create());
        rootCommand.AddCommand(DescribeCommand.Create());
        rootCommand.AddCommand(StageFormsBehaviorsCommand.Create());
        rootCommand.AddCommand(PackCommand.Create());
        rootCommand.AddCommand(ImportScreenCommand.Create());
        rootCommand.AddCommand(CodegenCommand.Create());
        rootCommand.AddCommand(CodegenInitCommand.Create());
        rootCommand.AddCommand(FontsCommand.Create());
        rootCommand.AddCommand(ScreenshotCommand.Create());
        rootCommand.AddCommand(LayoutCommand.Create());
        rootCommand.AddCommand(DiffScreenshotsCommand.Create());
        rootCommand.AddCommand(SvgCommand.Create());

        return new CommandLineBuilder(rootCommand).UseDefaults().UseEditHelp().Build().Invoke(args);
    }
}
