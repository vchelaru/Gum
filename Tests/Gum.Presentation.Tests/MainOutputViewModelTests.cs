using System.Collections.Generic;
using Gum.Managers;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Characterization (pinning) tests for MainOutputViewModel, relocated out of Gum.csproj into
/// the headless Gum.Presentation assembly (ADR-0005, #3754) as a clean leaf VM with no injected
/// interfaces.
/// </summary>
public class MainOutputViewModelTests
{
    [Fact]
    public void DefaultConstructor_EchoesToStandardError_WhenTheEnvironmentVariableIsSet()
    {
        string? original = System.Environment.GetEnvironmentVariable(MainOutputViewModel.EchoEnvironmentVariable);
        System.IO.TextWriter originalError = System.Console.Error;
        System.IO.StringWriter captured = new();
        try
        {
            System.Environment.SetEnvironmentVariable(MainOutputViewModel.EchoEnvironmentVariable, "1");
            MainOutputViewModel viewModel = new();
            System.Console.SetError(captured);
            viewModel.AddOutput("hello from the tool");
        }
        finally
        {
            System.Console.SetError(originalError);
            System.Environment.SetEnvironmentVariable(MainOutputViewModel.EchoEnvironmentVariable, original);
        }

        captured.ToString().ShouldContain("hello from the tool");
    }

    [Fact]
    public void AddError_PrefixesValueWithError()
    {
        MainOutputViewModel viewModel = new();

        viewModel.AddError("bad thing");

        viewModel.OutputText.ShouldContain("ERROR:  bad thing");
    }

    [Fact]
    public void AddError_RaisesErrorAdded_SoTheOutputTabCanSurfaceItself()
    {
        MainOutputViewModel viewModel = new();
        int errorAddedCount = 0;
        viewModel.ErrorAdded += () => errorAddedCount++;

        viewModel.AddError("bad thing");

        errorAddedCount.ShouldBe(1);
    }

    [Fact]
    public void AddOutput_DoesNotRaiseErrorAdded()
    {
        MainOutputViewModel viewModel = new();
        int errorAddedCount = 0;
        viewModel.ErrorAdded += () => errorAddedCount++;

        viewModel.AddOutput("hello");

        errorAddedCount.ShouldBe(0);
    }

    [Fact]
    public void AddOutput_AppendsValue_AndRaisesPropertyChanged()
    {
        MainOutputViewModel viewModel = new();
        List<string?> changedProperties = new();
        viewModel.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        viewModel.AddOutput("hello");

        viewModel.OutputText.ShouldContain("hello");
        changedProperties.ShouldContain(nameof(MainOutputViewModel.OutputText));
    }

    [Fact]
    public void AddOutput_TruncatesWhenExceedingMaxLength()
    {
        MainOutputViewModel viewModel = new();
        string longValue = new string('x', 60_000);

        viewModel.AddOutput(longValue);

        viewModel.OutputText.Length.ShouldBeLessThan(60_000);
    }

    [Fact]
    public void ClearOutputCommand_ResetsOutputTextToEmpty()
    {
        MainOutputViewModel viewModel = new();
        viewModel.AddOutput("hello");

        viewModel.ClearOutputCommand.Execute(null);

        viewModel.OutputText.ShouldBe(string.Empty);
    }

    [Fact]
    public void Constructor_InitializesOutputTextToEmpty()
    {
        MainOutputViewModel viewModel = new();

        viewModel.OutputText.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddingALineThatTrimsTheText_RaisesOneChange(bool isError)
    {
        MainOutputViewModel viewModel = new MainOutputViewModel(echoToConsole: false);
        viewModel.AddOutput(new string('x', 49_960));
        List<string> shown = new List<string>();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainOutputViewModel.OutputText))
            {
                shown.Add(viewModel.OutputText);
            }
        };
        string line = "The line that goes over the limit of the text kept";

        if (isError)
        {
            viewModel.AddError(line);
        }
        else
        {
            viewModel.AddOutput(line);
        }

        string text = shown.ShouldHaveSingleItem();
        text.Length.ShouldBeLessThan(26_000);
        text.ShouldEndWith(line);
    }
}
