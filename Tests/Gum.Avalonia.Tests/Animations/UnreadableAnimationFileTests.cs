using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>An animation file that cannot be read is a row in the Errors tab, and the tab keeps working (#9861).</summary>
public class UnreadableAnimationFileTests
{
    [AvaloniaTheory]
    [InlineData("null")]
    [InlineData("{\"Animations\":null}")]
    [InlineData("{\"Animations\":[null]}")]
    public void SelectingAnElementWithNullInItsAnimationFile_ShowsGum0042_AndKeepsTheErrorsTab(string content)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness(jsonProject: true);
        ComponentSave button = editor.AddComponent("Button", "Category", "Pressed");
        ComponentSave other = editor.AddComponent("Other", "Category", "Pressed");
        editor.Select(other);
        string animationFile = editor.AnimationFilePath(button);
        Directory.CreateDirectory(Path.GetDirectoryName(animationFile)!);
        File.WriteAllText(animationFile, content);

        editor.Select(button);

        PluginContainer errorsPlugin = editor.PluginManager.PluginContainers.Single(pair => pair.Key is MainErrorsPlugin).Value;
        errorsPlugin.IsEnabled.ShouldBeTrue(errorsPlugin.FailureDetails);
        ErrorViewModel shown = TestAppBuilder.Services.GetRequiredService<IErrorChecker>()
            .GetErrorsFor(button, editor.Project).Single(error => error.Code == "GUM0042");
        ErrorResult checkedByGumcli = new AnimationKeyframeErrorSource(new FileElementAnimationsProvider())
            .GetErrors(button, editor.Project).ShouldHaveSingleItem();
        shown.Message.ShouldBe(checkedByGumcli.Message);
    }
}
