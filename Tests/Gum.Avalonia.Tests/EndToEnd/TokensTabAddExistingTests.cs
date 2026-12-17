using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Tokens tab's Add existing file (#9018): lists a token file under an alias. A file outside the project folder is
/// referenced where it is or copied in, as a texture picked from outside the folder is.
/// </summary>
[Trait("Category", "EndToEnd")]
public class TokensTabAddExistingTests
{
    private const string Tokens = """{ "colors": { "$type": "color", "primary": { "$value": "#2255ff" } } }""";

    [AvaloniaFact]
    public void AFileInTheProjectFolder_IsListedUnderTheAliasGiven_AndShown()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensAddExisting9018");
        Directory.CreateDirectory(Path.Combine(fixture.ProjectFolder, "Tokens"));
        string file = Path.Combine(fixture.ProjectFolder, "Tokens", "Brand.tokens.json");
        File.WriteAllText(file, Tokens);
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        viewModel.Refresh();
        fixture.Dialogs.AnswerNextOpenFile(file);
        fixture.Dialogs.AnswerNextUserString("Theme");

        viewModel.AddExistingTokenFileCommand.Execute(null);

        fixture.Dialogs.LastUserStringPrompt!.Value.Options!.InitialValue.ShouldBe("Brand");
        DesignTokenFileReference listed = fixture.Project.DesignTokenFiles.ShouldHaveSingleItem();
        listed.Alias.ShouldBe("Theme");
        listed.Path.ShouldBe("Tokens/Brand.tokens.json");
        viewModel.SelectedFile!.Alias.ShouldBe("Theme");
        viewModel.Rows.ShouldContain(row => row.Path == "colors.primary");
    }

    [AvaloniaFact]
    public void AFileOutsideTheProjectFolder_CanBeCopiedIn()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensAddExisting9018");
        string outside = Path.Combine(Path.GetTempPath(), "GumTokensOutside_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            string file = Path.Combine(outside, "Shared.tokens.json");
            File.WriteAllText(file, Tokens);
            TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
            viewModel.Refresh();
            fixture.Dialogs.AnswerNextOpenFile(file);
            fixture.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
            {
                dialog.SelectedValue = dialog.OptionValues.Single(option => option.StartsWith("Copy", StringComparison.Ordinal));
                return true;
            });
            fixture.Dialogs.AnswerNextUserString("Shared");

            viewModel.AddExistingTokenFileCommand.Execute(null);

            File.ReadAllText(Path.Combine(fixture.ProjectFolder, "Shared.tokens.json")).ShouldBe(Tokens);
            fixture.Project.DesignTokenFiles.ShouldHaveSingleItem().Path.ShouldBe("Shared.tokens.json");
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [AvaloniaFact]
    public void AFileOutsideTheProjectFolder_CanBeReferencedWhereItIs()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensAddExisting9018");
        string outside = Path.Combine(Path.GetDirectoryName(fixture.ProjectFolder)!, "Shared_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            string file = Path.Combine(outside, "Shared.tokens.json");
            File.WriteAllText(file, Tokens);
            TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
            viewModel.Refresh();
            fixture.Dialogs.AnswerNextOpenFile(file);
            fixture.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
            {
                dialog.SelectedValue = dialog.OptionValues.Single(option => option.StartsWith("Reference", StringComparison.Ordinal));
                return true;
            });
            fixture.Dialogs.AnswerNextUserString("Shared");

            viewModel.AddExistingTokenFileCommand.Execute(null);

            File.Exists(Path.Combine(fixture.ProjectFolder, "Shared.tokens.json")).ShouldBeFalse();
            fixture.Project.DesignTokenFiles.ShouldHaveSingleItem().Path.ShouldBe("../" + Path.GetFileName(outside) + "/Shared.tokens.json");
            viewModel.Rows.ShouldContain(row => row.Path == "colors.primary");
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [AvaloniaFact]
    public void AnAliasTheProjectAlreadyUses_IsRefusedInTheDialog()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensAddExisting9018");
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Design.tokens.json"), Tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        string file = Path.Combine(fixture.ProjectFolder, "Other.tokens.json");
        File.WriteAllText(file, Tokens);
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        viewModel.Refresh();
        fixture.Dialogs.AnswerNextOpenFile(file);
        fixture.Dialogs.AnswerNextUserString(null);

        viewModel.AddExistingTokenFileCommand.Execute(null);

        Func<string?, string?> validator = fixture.Dialogs.LastUserStringPrompt!.Value.Options!.Validator!;
        validator("Design").ShouldBe("The project already has a token file with alias Design.");
        validator("Bad:Alias").ShouldNotBeNull();
        validator("Other").ShouldBeNull();
        fixture.Project.DesignTokenFiles.Count.ShouldBe(1);
    }

    [AvaloniaFact]
    public void AFileTheProjectAlreadyLists_IsRefused_HoweverItsPathIsSpelled()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensAddExisting9018");
        Directory.CreateDirectory(Path.Combine(fixture.ProjectFolder, "Tokens"));
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Design.tokens.json"), Tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        viewModel.Refresh();
        // The same file through a ../ spelling, and in another case where the file system ignores case.
        fixture.Dialogs.AnswerNextOpenFile(Path.Combine(fixture.ProjectFolder, "Tokens", "..", OperatingSystem.IsLinux() ? "Design.tokens.json" : "DESIGN.tokens.json"));
        fixture.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        viewModel.AddExistingTokenFileCommand.Execute(null);

        fixture.Project.DesignTokenFiles.ShouldHaveSingleItem().Alias.ShouldBe("Design");
        fixture.Dialogs.Messages.ShouldContain("\"Design.tokens.json\" is already in the project as \"Design\".");
    }
}
