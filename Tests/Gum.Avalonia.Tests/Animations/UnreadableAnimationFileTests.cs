using System.Reflection;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>An animation file that cannot be read is a row in the Errors tab, and the tab keeps working (#9861).</summary>
public class UnreadableAnimationFileTests
{
    private const string XmlRoot = "<ElementAnimationsSave xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><Animations>";
    private const string XmlEnd = "</Animations></ElementAnimationsSave>";

    [AvaloniaTheory]
    [InlineData(true, "null")]
    [InlineData(true, "{\"Animations\":null}")]
    [InlineData(true, "{\"Animations\":[null]}")]
    [InlineData(false, XmlRoot + "<AnimationSave xsi:nil=\"true\" />" + XmlEnd)]
    [InlineData(false, XmlRoot + "<AnimationSave><Name>Walk</Name><States><AnimatedStateSave xsi:nil=\"true\" /></States></AnimationSave>" + XmlEnd)]
    [InlineData(false, XmlRoot + "<AnimationSave><Name>Walk</Name><Events><NamedEventSave xsi:nil=\"true\" /></Events></AnimationSave>" + XmlEnd)]
    public void SelectingAnElementWithNullInItsAnimationFile_ShowsGum0042_AndKeepsTheTabs(bool isJson, string content)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness(isJson);
        ComponentSave button = SelectButtonWithAnimationFile(editor, content);

        editor.ThrowIfPluginFailed();
        ErrorsPlugin(editor).Value.IsEnabled.ShouldBeTrue(ErrorsPlugin(editor).Value.FailureDetails);
        ErrorViewModel shown = TestAppBuilder.Services.GetRequiredService<IErrorChecker>()
            .GetErrorsFor(button, editor.Project).Single(error => error.Code == "GUM0042");
        ErrorResult checkedByGumcli = new AnimationKeyframeErrorSource(new FileElementAnimationsProvider())
            .GetErrors(button, editor.Project).ShouldHaveSingleItem();
        shown.Message.ShouldBe(checkedByGumcli.Message);
    }

    [AvaloniaTheory]
    [InlineData("\"States\":[{\"StateName\":null,\"Time\":1}]")]
    [InlineData("\"States\":[{\"Time\":1}]")]
    [InlineData("\"Animations\":[{\"Name\":null,\"Time\":1}]")]
    [InlineData("\"Events\":[{\"Time\":1}]")]
    public void AKeyframeWithoutAName_IsARow_KeepsTheTab_AndIsSavedBackAsTheSameKind(string keyframes)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness(jsonProject: true);
        ComponentSave button = SelectButtonWithAnimationFile(editor, "{\"Animations\":[{\"Name\":\"Walk\"," + keyframes + "}]}");

        editor.ThrowIfPluginFailed();
        TestAppBuilder.Services.GetRequiredService<IErrorChecker>().GetErrorsFor(button, editor.Project)
            .ShouldContain(error => error.Code == "GUM0057");
        AnimationSave loaded = ElementAnimationsSave.Load(editor.AnimationFilePath(button)).Animations.Single();
        AnimationSave saved = editor.ViewModel.ToSave().Animations.Single();
        saved.States.Count.ShouldBe(loaded.States.Count);
        saved.Animations.Count.ShouldBe(loaded.Animations.Count);
        saved.Events.Count.ShouldBe(loaded.Events.Count);
    }

    [AvaloniaFact]
    public void RepairingTheFileOfTheSelectedElement_RemovesTheRow()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness(jsonProject: true);
        ComponentSave button = SelectButtonWithAnimationFile(editor, "null");
        AllErrorsViewModel errors = (AllErrorsViewModel)typeof(MainErrorsPlugin)
            .GetField("_viewModel", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(ErrorsPlugin(editor).Key)!;
        errors.Errors.ShouldContain(error => error.Code == "GUM0042");

        string animationFile = editor.AnimationFilePath(button);
        File.WriteAllText(animationFile, "{\"Animations\":[{\"Name\":\"Walk\"}]}");
        editor.PluginManager.ReactToFileChanged(new FilePath(animationFile));

        editor.WaitUntil(() => errors.Errors.All(error => error.Code != "GUM0042"), TimeSpan.FromSeconds(10), "the row to go");
    }

    private static ComponentSave SelectButtonWithAnimationFile(AnimationEditorHarness editor, string content)
    {
        ComponentSave button = editor.AddComponent("Button", "Category", "Pressed");
        ComponentSave other = editor.AddComponent("Other", "Category", "Pressed");
        editor.Select(other);
        string animationFile = editor.AnimationFilePath(button);
        Directory.CreateDirectory(Path.GetDirectoryName(animationFile)!);
        File.WriteAllText(animationFile, content);
        editor.Select(button);
        return button;
    }

    private static KeyValuePair<IPlugin, PluginContainer> ErrorsPlugin(AnimationEditorHarness editor) =>
        editor.PluginManager.PluginContainers.Single(pair => pair.Key is MainErrorsPlugin);
}
