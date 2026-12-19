using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.ToolStates;
using Moq;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// Covers <see cref="PreviewLauncher"/>'s pure selection-file formatting and its validation/branch
/// logic. Every scenario here either returns before <c>Process.Start</c> or lets it fail against a
/// fake (non-executable) file, which <see cref="PreviewLauncher.Launch"/> already catches and
/// reports as an error - so none of this spawns a real preview process.
/// </summary>
public class PreviewLauncherTests : IDisposable
{
    private static readonly string ExeName = OperatingSystem.IsWindows() ? "GumPreview.exe" : "GumPreview";

    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<IProjectManager> _projectManager = new();
    private readonly Mock<IOutputManager> _outputManager = new();
    private readonly Mock<IPreviewGumxProjectionService> _previewGumxProjectionService = new();
    private readonly string _headBaseDirectory;
    private bool _isSortByBatchKey;

    public PreviewLauncherTests()
    {
        _headBaseDirectory = Path.Combine(Path.GetTempPath(), "GumPreviewLauncherTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_headBaseDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_headBaseDirectory))
        {
            Directory.Delete(_headBaseDirectory, recursive: true);
        }
    }

    private PreviewLauncher CreateLauncher() =>
        new PreviewLauncher(_selectedState.Object, _projectManager.Object, _outputManager.Object, _previewGumxProjectionService.Object, new PreviewProcessStarter(_headBaseDirectory), new InlineDispatcher(), () => _isSortByBatchKey, PreviewStartRunners.Inline);

    [Fact]
    public void BuildMessage_WhenActivate_SetsTheActivateFlag()
    {
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns((StateSave?)null);

        PreviewSelectionMessage message = CreateLauncher().BuildMessage(new ScreenSave { Name = "MainMenu" }, activate: true);

        message.ElementName.ShouldBe("MainMenu");
        message.Activate.ShouldBeTrue();
    }

    [Fact]
    public void BuildMessage_WhenACategorizedStateIsSelected_CarriesCategoryAndState()
    {
        ComponentSave component = new ComponentSave { Name = "Button" };
        StateSave highlighted = new StateSave { Name = "Highlighted" };
        component.Categories.Add(new StateSaveCategory { Name = "ButtonCategory", States = { highlighted } });
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns(highlighted);

        PreviewSelectionMessage message = CreateLauncher().BuildMessage(component, activate: false);

        message.CategoryName.ShouldBe("ButtonCategory");
        message.StateName.ShouldBe("Highlighted");
        message.Activate.ShouldBeFalse();
    }

    [Fact]
    public void BuildMessage_WhenTheDefaultStateIsSelected_CarriesNoState()
    {
        ComponentSave component = new ComponentSave { Name = "Button" };
        StateSave defaultState = new StateSave { Name = "Default" };
        component.States.Add(defaultState);
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns(defaultState);

        PreviewSelectionMessage message = CreateLauncher().BuildMessage(component, activate: false);

        message.CategoryName.ShouldBeNull();
        message.StateName.ShouldBeNull();
    }

    [Fact]
    public void BuildMessage_WhenAnUncategorizedStateIsSelected_CarriesOnlyTheStateName()
    {
        ComponentSave component = new ComponentSave { Name = "Button" };
        StateSave big = new StateSave { Name = "Big" };
        component.States.Add(new StateSave { Name = "Default" });
        component.States.Add(big);
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns(big);

        PreviewSelectionMessage message = CreateLauncher().BuildMessage(component, activate: false);

        message.CategoryName.ShouldBeNull();
        message.StateName.ShouldBe("Big");
    }

    [Fact]
    public void BuildMessage_ReadsTheSortByBatchKeyFlagFromTheTool()
    {
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns((StateSave?)null);
        _isSortByBatchKey = true;

        CreateLauncher().BuildMessage(new ScreenSave { Name = "MainMenu" }, activate: false).SortByBatchKey.ShouldBeTrue();
    }

    [Fact]
    public void Launch_WhenNoProjectIsLoaded_ReportsErrorAndDoesNotThrow()
    {
        _projectManager.SetupGet(p => p.GumProjectSave).Returns((GumProjectSave?)null);

        CreateLauncher().Launch();

        _outputManager.Verify(o => o.AddError(It.Is<string>(m => m.Contains("saved Gum project"))), Times.Once);
    }

    [Fact]
    public void Launch_WhenProjectHasNoFullFileName_ReportsError()
    {
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(new GumProjectSave());

        CreateLauncher().Launch();

        _outputManager.Verify(o => o.AddError(It.Is<string>(m => m.Contains("saved Gum project"))), Times.Once);
    }

    [Fact]
    public void Launch_WhenNoElementIsSelected_ReportsError()
    {
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/MyGame/GumProject.gumx" });
        _selectedState.SetupGet(s => s.SelectedElement).Returns((ElementSave?)null);

        CreateLauncher().Launch();

        _outputManager.Verify(o => o.AddError(It.Is<string>(m => m.Contains("Select a screen or component"))), Times.Once);
    }

    [Fact]
    public void Launch_WhenPreviewExecutableIsNotFound_ReportsError()
    {
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/MyGame/GumProject.gumx" });
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });

        CreateLauncher().Launch();

        _outputManager.Verify(o => o.AddError(It.Is<string>(m => m.Contains("Preview executable"))), Times.Once);
    }

    [Fact]
    public void Launch_WithJsonProject_WhenPreviewExecutableIsNotFound_ReportsError()
    {
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" });
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });

        CreateLauncher().Launch();

        _outputManager.Verify(o => o.AddError(It.Is<string>(m => m.Contains("Preview executable"))), Times.Once);
    }

    [Fact]
    public void Launch_WithGumxProject_WhenNativeAotBuildIsPresent_ConvertsProjectToJsonFirst()
    {
        // issue #4748: the Native AOT build can't load .gumx directly, so a .gumx project must be
        // converted to a temporary JSON copy before launch. The fake exe below isn't a real
        // executable, so Process.Start fails and is reported as an error afterward - that's fine,
        // this test only cares that the conversion happened first.
        string aotPreviewFolder = Path.Combine(_headBaseDirectory, "Preview-Aot");
        Directory.CreateDirectory(aotPreviewFolder);
        File.WriteAllText(Path.Combine(aotPreviewFolder, ExeName), "");
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumx" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });
        _previewGumxProjectionService
            .Setup(s => s.Project(project))
            .Returns(new PreviewGumxProjection("/Temp/abc/GumProject.gumj", "/MyGame/"));

        CreateLauncher().Launch();

        _previewGumxProjectionService.Verify(s => s.Project(project), Times.Once);
    }

    [Fact]
    public void Launch_WithJsonProject_WhenNativeAotBuildIsPresent_DoesNotConvert()
    {
        string aotPreviewFolder = Path.Combine(_headBaseDirectory, "Preview-Aot");
        Directory.CreateDirectory(aotPreviewFolder);
        File.WriteAllText(Path.Combine(aotPreviewFolder, ExeName), "");
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });

        CreateLauncher().Launch();

        _previewGumxProjectionService.Verify(s => s.Project(It.IsAny<GumProjectSave>()), Times.Never);
    }

    [Fact]
    public void RefreshIfRunning_WhenNoPreviewIsRunning_DoesNotConvert()
    {
        CreateLauncher().RefreshIfRunning();

        _previewGumxProjectionService.Verify(s => s.Project(It.IsAny<GumProjectSave>()), Times.Never);
    }

    [Fact]
    public void PushSelection_WhenNoPreviewIsRunning_DoesNothing()
    {
        CreateLauncher().PushSelection(new ScreenSave { Name = "MainMenu" });

        _outputManager.VerifyNoOtherCalls();
    }

    [Fact]
    public void Launch_WhileThePreviewRuns_PushesTheSelectionWithActivate_InsteadOfStartingAgain()
    {
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });
        RecordingPreviewStarter starter = new RecordingPreviewStarter("/Preview/GumPreview");
        PreviewLauncher launcher = CreateLauncher();
        launcher.ProcessStarter = starter;

        launcher.Launch();
        launcher.Launch();

        starter.Started.Count.ShouldBe(1);
        List<string> arguments = starter.Started[0].ArgumentList.ToList();
        string selectionFile = arguments[arguments.IndexOf("--selection-file") + 1];
        PreviewSelectionMessage? pushed = PreviewSelectionMessage.TryParse(File.ReadAllLines(selectionFile));
        File.Delete(selectionFile);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("MainMenu");
        pushed.Activate.ShouldBeTrue();
    }

    // Launches against a running stand-in preview showing "Dialogue" and returns the launcher.
    private PreviewLauncher LaunchShowing(ElementSave shown, out RecordingPreviewStarter starter)
    {
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(shown);
        starter = new RecordingPreviewStarter("/Preview/GumPreview");
        PreviewLauncher launcher = CreateLauncher();
        launcher.ProcessStarter = starter;
        launcher.Launch();
        return launcher;
    }

    private static PreviewSelectionMessage? LastPushed(RecordingPreviewStarter starter)
    {
        List<string> arguments = starter.Started[0].ArgumentList.ToList();
        string selectionFile = arguments[arguments.IndexOf("--selection-file") + 1];
        return PreviewSelectionMessage.TryParse(File.ReadAllLines(selectionFile));
    }

    private static void DeleteSelectionFile(RecordingPreviewStarter starter)
    {
        List<string> arguments = starter.Started[0].ArgumentList.ToList();
        File.Delete(arguments[arguments.IndexOf("--selection-file") + 1]);
    }

    [Fact]
    public void Launch_WhileThePreviewRuns_ActivatesItsWindow_InsteadOfStartingAgain()
    {
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });
        RecordingPreviewStarter starter = new RecordingPreviewStarter("/Preview/GumPreview");
        PreviewLauncher launcher = CreateLauncher();
        launcher.ProcessStarter = starter;

        launcher.Launch();
        starter.ActivateCount.ShouldBe(0);
        launcher.Launch();

        starter.Started.Count.ShouldBe(1);
        starter.ActivateCount.ShouldBe(1);
        DeleteSelectionFile(starter);
    }

    [Fact]
    public void Launch_WhenThePreviewHasExited_StartsANewOneWithoutActivating()
    {
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumj" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(new ScreenSave { Name = "MainMenu" });
        RecordingPreviewStarter starter = new RecordingPreviewStarter("/Preview/GumPreview");
        PreviewLauncher launcher = CreateLauncher();
        launcher.ProcessStarter = starter;

        launcher.Launch();
        starter.HasExited = true;
        launcher.Launch();

        starter.Started.Count.ShouldBe(2);
        starter.ActivateCount.ShouldBe(0);
        DeleteSelectionFile(starter);
    }

    [Fact]
    public void Pin_WhenNoPreviewIsRunning_DoesNotPin()
    {
        PreviewLauncher launcher = CreateLauncher();

        launcher.Pin().ShouldBeFalse();

        launcher.PinnedElement.ShouldBeNull();
    }

    [Fact]
    public void Pin_WhileThePreviewRuns_BringsItsWindowToTheFront_LikeLaunch()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        starter.ActivateCount.ShouldBe(0);

        launcher.Pin().ShouldBeTrue();

        starter.ActivateCount.ShouldBe(1);
        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("Dialogue");
        pushed.Activate.ShouldBeTrue();
        launcher.PinnedElement.ShouldBe(dialogue);
    }

    [Fact]
    public void Unpin_BringsThePreviewToTheFront_ShowingTheCurrentSelection()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        ComponentSave button = new ComponentSave { Name = "ButtonStandard" };
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        launcher.Pin();
        int activationsAfterPin = starter.ActivateCount;
        _selectedState.SetupGet(s => s.SelectedElement).Returns(button);

        launcher.Unpin();

        starter.ActivateCount.ShouldBe(activationsAfterPin + 1);
        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("ButtonStandard");
        pushed.Activate.ShouldBeTrue();
    }

    [Fact]
    public void PushSelection_WhilePinned_IgnoresAnotherElement()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        ComponentSave button = new ComponentSave { Name = "ButtonStandard" };
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        launcher.Pin().ShouldBeTrue();

        launcher.PushSelection(button);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("Dialogue");
    }

    [Fact]
    public void PushSelection_WhilePinned_ForwardsAStateOfThePinnedElement()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        StateSave open = new StateSave { Name = "Open" };
        dialogue.Categories.Add(new StateSaveCategory { Name = "Mode", States = { open } });
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        launcher.Pin();
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns(open);

        launcher.PushSelection(dialogue);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.StateName.ShouldBe("Open");
        pushed.CategoryName.ShouldBe("Mode");
    }

    [Fact]
    public void BuildMessage_WhenTheSelectedStateBelongsToAnotherElement_CarriesNoState()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        StateSave pressed = new StateSave { Name = "Pressed" };
        _selectedState.SetupGet(s => s.SelectedStateSave).Returns(pressed);

        PreviewSelectionMessage message = CreateLauncher().BuildMessage(dialogue, activate: false);

        message.StateName.ShouldBeNull();
        message.CategoryName.ShouldBeNull();
    }

    [Fact]
    public void Unpin_PushesTheCurrentSelection_AndFollowsSelectionAgain()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        ComponentSave button = new ComponentSave { Name = "ButtonStandard" };
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        launcher.Pin();
        _selectedState.SetupGet(s => s.SelectedElement).Returns(button);

        launcher.Unpin();

        launcher.PinnedElement.ShouldBeNull();
        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("ButtonStandard");
    }

    [Fact]
    public void Launch_WhilePinned_RaisesThePinnedElementInsteadOfTheSelection()
    {
        ScreenSave dialogue = new ScreenSave { Name = "Dialogue" };
        ComponentSave button = new ComponentSave { Name = "ButtonStandard" };
        PreviewLauncher launcher = LaunchShowing(dialogue, out RecordingPreviewStarter starter);
        launcher.Pin();
        _selectedState.SetupGet(s => s.SelectedElement).Returns(button);

        launcher.Launch();

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("Dialogue");
        pushed.Activate.ShouldBeTrue();
    }

    [Fact]
    public void Pin_RaisesPinnedChanged_AndUnpinRaisesItAgain()
    {
        PreviewLauncher launcher = LaunchShowing(new ScreenSave { Name = "Dialogue" }, out RecordingPreviewStarter starter);
        int raised = 0;
        launcher.PinnedChanged += () => raised++;

        launcher.Pin();
        launcher.Unpin();
        launcher.Unpin();

        raised.ShouldBe(2);
        DeleteSelectionFile(starter);
    }

    [Fact]
    public void Close_WhenAPreviewIsRunning_ClosesItAndDeletesItsSelectionFile()
    {
        PreviewLauncher launcher = LaunchShowing(new ScreenSave { Name = "Dialogue" }, out RecordingPreviewStarter starter);
        List<string> arguments = starter.Started[0].ArgumentList.ToList();
        string selectionFile = arguments[arguments.IndexOf("--selection-file") + 1];

        launcher.Close();

        starter.CloseCount.ShouldBe(1);
        launcher.IsRunning.ShouldBeFalse();
        File.Exists(selectionFile).ShouldBeFalse();
    }

    [Fact]
    public void Close_WhenAPreviewIsPinned_Unpins()
    {
        PreviewLauncher launcher = LaunchShowing(new ScreenSave { Name = "Dialogue" }, out RecordingPreviewStarter starter);
        launcher.Pin();

        launcher.Close();

        launcher.PinnedElement.ShouldBeNull();
    }

    [Fact]
    public void ReactToElementRenamed_WhenTheShownElementIsRenamed_PushesTheNewName()
    {
        ScreenSave menu = new ScreenSave { Name = "MainMenu" };
        PreviewLauncher launcher = LaunchShowing(menu, out RecordingPreviewStarter starter);

        menu.Name = "MainMenu1234";
        launcher.ReactToElementRenamed(menu);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("MainMenu1234");
    }

    [Fact]
    public void ReactToElementRenamed_WhenTheShownElementMovesIntoAFolder_PushesThePath()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        PreviewLauncher launcher = LaunchShowing(button, out RecordingPreviewStarter starter);

        button.Name = "Controls/Button";
        launcher.ReactToElementRenamed(button);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("Controls/Button");
    }

    [Fact]
    public void ReactToElementRenamed_WhenAnotherElementIsRenamed_PushesNothing()
    {
        ScreenSave menu = new ScreenSave { Name = "MainMenu" };
        ScreenSave other = new ScreenSave { Name = "Other" };
        PreviewLauncher launcher = LaunchShowing(menu, out RecordingPreviewStarter starter);

        other.Name = "Other2";
        launcher.ReactToElementRenamed(other);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("MainMenu");
    }

    [Fact]
    public void ReactToElementRenamed_WhenNoPreviewIsRunning_DoesNothing()
    {
        CreateLauncher().ReactToElementRenamed(new ScreenSave { Name = "MainMenu" });

        _outputManager.VerifyNoOtherCalls();
    }

    [Fact]
    public void ReactToElementRenamed_WhenThePinnedElementIsRenamed_StaysPinnedAndPushesTheNewName()
    {
        ScreenSave menu = new ScreenSave { Name = "MainMenu" };
        PreviewLauncher launcher = LaunchShowing(menu, out RecordingPreviewStarter starter);
        launcher.Pin().ShouldBeTrue();

        menu.Name = "MainMenu1234";
        launcher.ReactToElementRenamed(menu);

        PreviewSelectionMessage? pushed = LastPushed(starter);
        DeleteSelectionFile(starter);
        launcher.PinnedElement.ShouldBeSameAs(menu);
        pushed.ShouldNotBeNull();
        pushed.ElementName.ShouldBe("MainMenu1234");
    }

    [Fact]
    public void ReactToProjectLoaded_WhenThePinnedElementExistsInTheNewProject_PinsTheNewObject()
    {
        ScreenSave oldMenu = new ScreenSave { Name = "MainMenu" };
        PreviewLauncher launcher = LaunchShowing(oldMenu, out RecordingPreviewStarter starter);
        launcher.Pin().ShouldBeTrue();
        GumProjectSave reloaded = new GumProjectSave();
        ScreenSave newMenu = new ScreenSave { Name = "MainMenu" };
        reloaded.Screens.Add(newMenu);

        launcher.ReactToProjectLoaded(reloaded);

        DeleteSelectionFile(starter);
        launcher.PinnedElement.ShouldBeSameAs(newMenu);
    }

    [Fact]
    public void ReactToProjectLoaded_WhenThePinnedElementIsNotInTheNewProject_Unpins()
    {
        ScreenSave menu = new ScreenSave { Name = "MainMenu" };
        PreviewLauncher launcher = LaunchShowing(menu, out RecordingPreviewStarter starter);
        launcher.Pin().ShouldBeTrue();

        launcher.ReactToProjectLoaded(new GumProjectSave());

        DeleteSelectionFile(starter);
        launcher.PinnedElement.ShouldBeNull();
    }

    [Fact]
    public void Close_WhenNoPreviewWasLaunched_DoesNothing()
    {
        PreviewLauncher launcher = CreateLauncher();

        Should.NotThrow(() => launcher.Close());

        launcher.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public void Close_WhenThePreviewAlreadyExited_DoesNotCloseItAgain()
    {
        PreviewLauncher launcher = LaunchShowing(new ScreenSave { Name = "Dialogue" }, out RecordingPreviewStarter starter);
        starter.HasExited = true;

        launcher.Close();

        starter.CloseCount.ShouldBe(0);
    }
}
