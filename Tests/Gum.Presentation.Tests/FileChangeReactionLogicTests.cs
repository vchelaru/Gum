using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

public class FileChangeReactionLogicTests : BaseTestClass
{
    private static FileChangeReactionLogic BuildSut(
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IFileCommands> fileCommandsMock,
        out Mock<IPluginManager> pluginManagerMock)
    {
        return BuildSut(out guiCommandsMock, out fileCommandsMock, out pluginManagerMock, out _);
    }

    private static FileChangeReactionLogic BuildSut(
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IFileCommands> fileCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IProjectState> projectStateMock)
    {
        return BuildSut(out guiCommandsMock, out fileCommandsMock, out pluginManagerMock, out projectStateMock, out _, out _);
    }

    private static FileChangeReactionLogic BuildSut(
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IFileCommands> fileCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IProjectState> projectStateMock,
        out Mock<ISelectedState> selectedStateMock,
        out Mock<IWireframeObjectManager> wireframeObjectManagerMock)
    {
        return BuildSut(out guiCommandsMock, out fileCommandsMock, out pluginManagerMock, out projectStateMock,
            out selectedStateMock, out wireframeObjectManagerMock, new Mock<IDialogService>().Object, new UnsavedChangesTracker());
    }

    private static FileChangeReactionLogic BuildSut(
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IFileCommands> fileCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IProjectState> projectStateMock,
        out Mock<ISelectedState> selectedStateMock,
        out Mock<IWireframeObjectManager> wireframeObjectManagerMock,
        IDialogService dialogService,
        IUnsavedChangesTracker unsavedChangesTracker,
        IOutputManager? outputManager = null)
    {
        guiCommandsMock = new Mock<IGuiCommands>();
        fileCommandsMock = new Mock<IFileCommands>();
        pluginManagerMock = new Mock<IPluginManager>();
        projectStateMock = new Mock<IProjectState>();
        selectedStateMock = new Mock<ISelectedState>();

        wireframeObjectManagerMock = new Mock<IWireframeObjectManager>();
        wireframeObjectManagerMock.Setup(w => w.AllIpsos).Returns(new List<GraphicalUiElement>());

        return new FileChangeReactionLogic(
            selectedStateMock.Object,
            new Mock<IWireframeCommands>().Object,
            guiCommandsMock.Object,
            fileCommandsMock.Object,
            outputManager ?? new Mock<IOutputManager>().Object,
            wireframeObjectManagerMock.Object,
            projectStateMock.Object,
            new Mock<IStandardElementsManagerGumTool>().Object,
            pluginManagerMock.Object,
            dialogService,
            unsavedChangesTracker,
            new Mock<IVariableReferenceLogic>().Object,
            new Mock<Gum.Undo.IUndoManager>().Object);
    }

    [Fact]
    public void ReactToFileDeleted_ShouldFlagElementAndRefresh_WhenElementFileWasDeleted()
    {
        // Covers the delete WIRING end-to-end at the reaction layer (issue #3367): a deleted
        // element file must flag the loaded element IsSourceFileMissing and refresh the tree + errors
        // so the red "!" appears. The leaf FlagElementForDeletedFile is tested separately; this pins
        // that ReactToFileDeleted actually calls it and fires the UI refresh.
        string tempDir = Path.Combine(Path.GetTempPath(), "GumDeleteWiringTest_" + Guid.NewGuid().ToString("N"));
        FilePath projectDirectory = new FilePath(tempDir);
        FilePath deletedFile = new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucx")); // never created -> "deleted"

        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock);
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(projectDirectory);

        GumProjectSave project = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            sut.ReactToFileDeleted(deletedFile);

            component.IsSourceFileMissing.ShouldBeTrue();
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(component), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileDeleted_ShouldFlagElementAndRefresh_WhenJsonElementFileWasDeleted()
    {
        // Same wiring as above, but for a JSON-converted project's .gucj element (issue #4182).
        string tempDir = Path.Combine(Path.GetTempPath(), "GumJsonDeleteWiringTest_" + Guid.NewGuid().ToString("N"));
        FilePath projectDirectory = new FilePath(tempDir);
        FilePath deletedFile = new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucj")); // never created -> "deleted"

        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock);
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(projectDirectory);

        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(tempDir, "Project.gumj") };
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            sut.ReactToFileDeleted(deletedFile);

            component.IsSourceFileMissing.ShouldBeTrue();
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(component), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileDeleted_ShouldNotFlagElement_WhenDeletedFileIsTheOtherFormatsSibling()
    {
        // Issue #4926: after Convert to JSON trashes the old XML, each .gucx delete must not flag the
        // element, whose source is now the .gucj.
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock);
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(new FilePath("/proj/"));

        GumProjectSave project = new GumProjectSave { FullFileName = "/proj/Project.gumj" };
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            sut.ReactToFileDeleted(new FilePath("/proj/Components/MyButton.gucx"));

            component.IsSourceFileMissing.ShouldBeFalse();
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Never);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Never);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldNotReloadElement_WhenChangedFileIsTheOtherFormatsSibling()
    {
        // A leftover .gucx changing next to a JSON project must not reload the element, which is
        // backed by its .gucj (issue #4926).
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock,
            out Mock<IProjectState> projectStateMock);
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(new FilePath("/proj/"));

        GumProjectSave project = new GumProjectSave { FullFileName = "/proj/Project.gumj" };
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            sut.ReactToFileChanged(new FilePath("/proj/Components/MyButton.gucx"));

            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Never);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadElement_WhenJsonComponentFileChanges()
    {
        // A JSON-converted project's .gucj element change must reach the same reload path as .gucx
        // (issue #4182). GumProjectSave.ReloadElement already picks the right XML/JSON extension
        // once invoked - only the top-level extension dispatch was missing the JSON siblings.
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock,
            out Mock<IProjectState> projectStateMock);
        FilePath projectDirectory = new FilePath(@"C:\proj\");
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(projectDirectory);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumj" };
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            FilePath changedFile = new FilePath(@"C:\proj\Components\MyButton.gucj");

            sut.ReactToFileChanged(changedFile);

            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(component), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldAskAndKeepTheElement_WhenItHasUnsavedChangesAndTheUserKeepsThem()
    {
        // Issue #5379: with Auto Save off, reloading would drop the element's unsaved edits.
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock,
            out string tempDir, out GumProjectSave project);
        ComponentSave component = new ComponentSave { Name = "MyButton", IsSourceFileMissing = true };
        project.Components.Add(component);
        tracker.MarkUnsaved(component);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucx")));

            dialogServiceMock.Verify(d => d.ShowMessage(It.Is<string>(m => m.Contains("MyButton")), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
            project.Components.ShouldContain(component);
            tracker.HasUnsavedChanges(component).ShouldBeTrue();
            // The file is back, so the kept element can be saved over it.
            component.IsSourceFileMissing.ShouldBeFalse();
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(component), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadTheElement_WhenItHasUnsavedChangesAndTheUserReloads()
    {
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Affirmative);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock,
            out string tempDir, out GumProjectSave project);
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        tracker.MarkUnsaved(component);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucx")));

            dialogServiceMock.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldReselectInstancesByName_WhenSelectedElementReloads()
    {
        // #8013: the reload swaps in new InstanceSave objects, so the selected instance must be found again by name.
        FileChangeReactionLogic sut = BuildSelectedReloadSut(
            fileInstanceNames: new[] { "Button", "Other" },
            selectedInstanceNames: new[] { "Button" },
            out Mock<ISelectedState> selectedStateMock,
            out ComponentSave oldHost, out string hostFile, out string tempDir);
        try
        {
            sut.ReactToFileChanged(new FilePath(hostFile));

            ComponentSave reloaded = ObjectFinder.Self.GumProjectSave!.Components.Single();
            reloaded.ShouldNotBeSameAs(oldHost);
            selectedStateMock.Object.SelectedElement.ShouldBeSameAs(reloaded);
            InstanceSave selected = selectedStateMock.Object.SelectedInstances.ShouldHaveSingleItem();
            selected.Name.ShouldBe("Button");
            selected.ShouldBeSameAs(reloaded.Instances.Single(i => i.Name == "Button"));
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldSkipInstancesMissingFromTheFile_WhenSelectedElementReloads()
    {
        // #8013: an instance deleted or renamed by the outside edit is dropped from the selection without throwing.
        FileChangeReactionLogic sut = BuildSelectedReloadSut(
            fileInstanceNames: new[] { "Keep", "RenamedNow" },
            selectedInstanceNames: new[] { "Keep", "Gone" },
            out Mock<ISelectedState> selectedStateMock,
            out _, out string hostFile, out _);
        try
        {
            sut.ReactToFileChanged(new FilePath(hostFile));

            ComponentSave reloaded = ObjectFinder.Self.GumProjectSave!.Components.Single();
            selectedStateMock.Object.SelectedElement.ShouldBeSameAs(reloaded);
            selectedStateMock.Object.SelectedInstances.Select(i => i.Name).ShouldBe(new[] { "Keep" });
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldLeaveOnlyTheElementSelected_WhenNoSelectedInstanceSurvivesTheReload()
    {
        FileChangeReactionLogic sut = BuildSelectedReloadSut(
            fileInstanceNames: new[] { "Other" },
            selectedInstanceNames: new[] { "Gone" },
            out Mock<ISelectedState> selectedStateMock,
            out _, out string hostFile, out _);
        try
        {
            Should.NotThrow(() => sut.ReactToFileChanged(new FilePath(hostFile)));

            selectedStateMock.Object.SelectedElement.ShouldBeSameAs(ObjectFinder.Self.GumProjectSave!.Components.Single());
            selectedStateMock.Object.SelectedInstances.ShouldBeEmpty();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    /// <summary>
    /// Builds a project whose component "Host" is on disk with <paramref name="fileInstanceNames"/> and in memory
    /// (selected, with <paramref name="selectedInstanceNames"/> selected) as a separate copy, like after an outside edit.
    /// The selected-state mock mimics the real one: setting the element clears the selected instances.
    /// </summary>
    private static FileChangeReactionLogic BuildSelectedReloadSut(
        string[] fileInstanceNames,
        string[] selectedInstanceNames,
        out Mock<ISelectedState> selectedStateMock,
        out ComponentSave inMemoryHost,
        out string hostFile,
        out string tempDir)
    {
        FileChangeReactionLogic sut = BuildSut(
            out _, out Mock<IFileCommands> fileCommandsMock, out _,
            out Mock<IProjectState> projectStateMock,
            out selectedStateMock, out _,
            new Mock<IDialogService>().Object, new UnsavedChangesTracker());

        tempDir = Path.Combine(Path.GetTempPath(), "GumSelectedReloadTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempDir, "Components"));
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(new FilePath(tempDir + Path.DirectorySeparatorChar));

        ComponentSave onDisk = new ComponentSave { Name = "Host", BaseType = "Container" };
        onDisk.States.Add(new StateSave { Name = "Default", ParentContainer = onDisk });
        foreach (string name in fileInstanceNames)
        {
            onDisk.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = onDisk });
        }
        hostFile = Path.Combine(tempDir, "Components", "Host.gucx");
        onDisk.Save(hostFile);

        inMemoryHost = new ComponentSave { Name = "Host", BaseType = "Container" };
        inMemoryHost.States.Add(new StateSave { Name = "Default", ParentContainer = inMemoryHost });
        foreach (string name in selectedInstanceNames)
        {
            inMemoryHost.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = inMemoryHost });
        }

        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(tempDir, "Project.gumx") };
        project.Components.Add(inMemoryHost);
        project.ComponentReferences.Add(new ElementReference { Name = "Host", ElementType = ElementType.Component });
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        ObjectFinder.Self.GumProjectSave = project;

        ElementSave? selectedElement = inMemoryHost;
        List<InstanceSave> selectedInstances = inMemoryHost.Instances.ToList();
        selectedStateMock.SetupGet(s => s.SelectedElement).Returns(() => selectedElement);
        selectedStateMock.SetupSet(s => s.SelectedElement = It.IsAny<ElementSave?>())
            .Callback<ElementSave?>(value => { selectedElement = value; selectedInstances = new List<InstanceSave>(); });
        selectedStateMock.SetupGet(s => s.SelectedInstances).Returns(() => selectedInstances);
        selectedStateMock.SetupSet(s => s.SelectedInstances = It.IsAny<IEnumerable<InstanceSave>>())
            .Callback<IEnumerable<InstanceSave>>(value => selectedInstances = value.ToList());
        return sut;
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadWithoutAsking_WhenTheElementHasNoUnsavedChanges()
    {
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock,
            out string tempDir, out GumProjectSave project);
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucx")));

            dialogServiceMock.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Theory]
    [InlineData(MessageDialogResult.Negative, 0)]
    [InlineData(MessageDialogResult.Affirmative, 1)]
    public void ReactToFileChanged_ShouldAskBeforeReloadingTheProject_WhenAnElementInItHasUnsavedChanges(
        MessageDialogResult answer, int expectedLoads)
    {
        // #5388: a project reload replaces every element, dropping any unsaved edit.
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(answer);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out _, out _, out Mock<IFileCommands> fileCommandsMock, out string tempDir, out GumProjectSave project);
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        tracker.MarkUnsaved(component);
        try
        {
            sut.ReactToFileChanged(new FilePath(project.FullFileName!));

            dialogServiceMock.Verify(d => d.ShowMessage(
                It.Is<string>(m => m.Contains(FileChangeReactionLogic.ProjectPromptName) && m.Contains("Project.gumx")),
                FileChangeReactionLogic.UnsavedChangesPromptTitle, It.IsAny<MessageDialogStyle?>()), Times.Once);
            fileCommandsMock.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Exactly(expectedLoads));
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Theory]
    [InlineData(MessageDialogResult.Affirmative, false)]
    [InlineData(MessageDialogResult.Negative, true)]
    public void ReactToFileChanged_ProjectReloadChosen_ForgetsTheUnsavedMarks_SoTheLoadDoesNotAskAgain(
        MessageDialogResult answer, bool expectStillUnsaved)
    {
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(answer);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out _, out _, out Mock<IFileCommands> fileCommandsMock, out string tempDir, out GumProjectSave project);
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        tracker.MarkUnsaved(component);
        tracker.MarkUnsaved(project);
        try
        {
            sut.ReactToFileChanged(new FilePath(project.FullFileName!));

            tracker.HasAnyUnsavedChanges(project).ShouldBe(expectStillUnsaved);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadTheProjectWithoutAsking_WhenNothingIsUnsaved()
    {
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, new UnsavedChangesTracker(),
            out _, out _, out Mock<IFileCommands> fileCommandsMock, out string tempDir, out GumProjectSave project);
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        project.Components.Add(new ComponentSave { Name = "MyButton" });
        try
        {
            sut.ReactToFileChanged(new FilePath(project.FullFileName!));

            dialogServiceMock.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
            // The file's own casing: a lowercased path is another file on a case-sensitive file system.
            fileCommandsMock.Verify(f => f.LoadProjectAsync(new FilePath(project.FullFileName!).FullPath), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldAskAndKeepTheBehavior_WhenItHasUnsavedChangesAndTheUserKeepsThem()
    {
        // #5388: a behavior reload replaces the behavior, dropping its unsaved edits.
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out Mock<IGuiCommands> guiCommandsMock, out _, out _, out string tempDir, out GumProjectSave project);
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        project.Behaviors.Add(behavior);
        tracker.MarkUnsaved(behavior);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Behaviors", "Clickable.behx")));

            dialogServiceMock.Verify(d => d.ShowMessage(It.Is<string>(m => m.Contains("Clickable")), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
            project.Behaviors.ShouldBe(new[] { behavior });
            tracker.HasUnsavedChanges(behavior).ShouldBeTrue();
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Never);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Theory]
    [InlineData(MessageDialogResult.Affirmative, "Reloaded MyButton: Components/MyButton.gucx changed on disk")]
    [InlineData(MessageDialogResult.Negative, "Kept unsaved changes to MyButton: Components/MyButton.gucx changed on disk")]
    public void ReactToFileChanged_PrintsWhatItDidWithTheElement_WhenItsFileChanges(MessageDialogResult answer, string expectedLine)
    {
        // A reload replaces the element and reselects it, so it must never happen silently (#8414).
        Mock<IDialogService> dialogServiceMock = new Mock<IDialogService>();
        dialogServiceMock
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(answer);
        UnsavedChangesTracker tracker = new UnsavedChangesTracker();
        Mock<IOutputManager> outputMock = new Mock<IOutputManager>();
        FileChangeReactionLogic sut = BuildReloadSut(dialogServiceMock.Object, tracker,
            out _, out _, out _, out string tempDir, out GumProjectSave project, outputMock.Object);
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        tracker.MarkUnsaved(component);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Components", "MyButton.gucx")));

            outputMock.Verify(o => o.AddOutput(expectedLine), Times.Once);
            outputMock.Verify(o => o.AddOutput(It.IsAny<string>()), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_PrintsTheProjectReload_AndNothingForAFileNoReactionUses()
    {
        Mock<IOutputManager> outputMock = new Mock<IOutputManager>();
        FileChangeReactionLogic sut = BuildReloadSut(new Mock<IDialogService>().Object, new UnsavedChangesTracker(),
            out _, out _, out Mock<IFileCommands> fileCommandsMock, out string tempDir, out GumProjectSave project, outputMock.Object);
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        try
        {
            sut.ReactToFileChanged(new FilePath(Path.Combine(tempDir, "Unreferenced.png")));
            outputMock.Verify(o => o.AddOutput(It.IsAny<string>()), Times.Never);

            sut.ReactToFileChanged(new FilePath(project.FullFileName!));
            outputMock.Verify(o => o.AddOutput("Reloaded the project: Project.gumx changed on disk"), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    private static FileChangeReactionLogic BuildReloadSut(
        IDialogService dialogService,
        IUnsavedChangesTracker tracker,
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out string tempDir,
        out GumProjectSave project) =>
        BuildReloadSut(dialogService, tracker, out guiCommandsMock, out pluginManagerMock, out _, out tempDir, out project);

    private static FileChangeReactionLogic BuildReloadSut(
        IDialogService dialogService,
        IUnsavedChangesTracker tracker,
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IFileCommands> fileCommandsMock,
        out string tempDir,
        out GumProjectSave project,
        IOutputManager? outputManager = null)
    {
        FileChangeReactionLogic sut = BuildSut(
            out guiCommandsMock,
            out fileCommandsMock,
            out pluginManagerMock,
            out Mock<IProjectState> projectStateMock,
            out _,
            out _,
            dialogService,
            tracker,
            outputManager);
        tempDir = Path.Combine(Path.GetTempPath(), "GumUnsavedReloadTest_" + Guid.NewGuid().ToString("N"));
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(new FilePath(tempDir + Path.DirectorySeparatorChar));
        project = new GumProjectSave { FullFileName = Path.Combine(tempDir, "Project.gumx") };
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        ObjectFinder.Self.GumProjectSave = project;
        return sut;
    }

    [Theory]
    [InlineData("Textures/Photo.jpg")]
    [InlineData("Textures/Photo.jpeg")]
    public void ReactToFileChanged_ShouldRefreshWireframe_WhenJpegReferencedBySelectedElementChanges(string relativeFile)
    {
        FileChangeReactionLogic sut = BuildSut(
            out _,
            out _,
            out _,
            out _,
            out Mock<ISelectedState> selectedStateMock,
            out Mock<IWireframeObjectManager> wireframeObjectManagerMock);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumx" };
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        InstanceSave spriteInstance = new InstanceSave { Name = "MySprite", BaseType = "Sprite", ParentContainer = screen };
        screen.Instances.Add(spriteInstance);
        defaultState.Variables.Add(new VariableSave
        {
            Name = "MySprite.SourceFile",
            Type = "string",
            Value = relativeFile,
            IsFile = true,
            SetsValue = true,
        });
        project.Screens.Add(screen);

        ObjectFinder.Self.GumProjectSave = project;
        selectedStateMock.Setup(s => s.SelectedElement).Returns(screen);
        try
        {
            sut.ReactToFileChanged(new FilePath(@"C:\proj\" + relativeFile));

            wireframeObjectManagerMock.Verify(w => w.RefreshAll(true, true), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldRefreshVariables_WhenAnimationChainFileReferencedBySelectedElementChanges()
    {
        // Issue #4485: an external .achx/.achj edit (add/rename a chain) must refresh the
        // Variables tab, not just the wireframe - otherwise the animation-chain-name dropdown
        // keeps showing stale chain names until the instance is deselected and reselected.
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IFileCommands> fileCommandsMock,
            out Mock<IPluginManager> pluginManagerMock,
            out Mock<IProjectState> projectStateMock,
            out Mock<ISelectedState> selectedStateMock,
            out Mock<IWireframeObjectManager> wireframeObjectManagerMock);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumx" };
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        InstanceSave spriteInstance = new InstanceSave { Name = "MySprite", BaseType = "Sprite", ParentContainer = screen };
        screen.Instances.Add(spriteInstance);
        defaultState.Variables.Add(new VariableSave
        {
            Name = "MySprite.AnimationChains",
            Type = "string",
            Value = "Animations/Idle.achx",
            IsFile = true,
            SetsValue = true,
        });
        project.Screens.Add(screen);

        ObjectFinder.Self.GumProjectSave = project;
        selectedStateMock.Setup(s => s.SelectedElement).Returns(screen);
        try
        {
            FilePath changedFile = new FilePath(@"C:\proj\Animations\Idle.achx");

            sut.ReactToFileChanged(changedFile);

            wireframeObjectManagerMock.Verify(w => w.RefreshAll(true, true), Times.Once);
            guiCommandsMock.Verify(g => g.RefreshVariables(true), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadProject_WhenJsonProjectFileChangesAndMatchesCurrentProject()
    {
        FileChangeReactionLogic sut = BuildSut(
            out _,
            out Mock<IFileCommands> fileCommandsMock,
            out _,
            out Mock<IProjectState> projectStateMock);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumj" };
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);

        FilePath changedFile = new FilePath(@"C:\proj\Project.gumj");

        sut.ReactToFileChanged(changedFile);

        fileCommandsMock.Verify(f => f.LoadProjectAsync(changedFile.FullPath), Times.Once);
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadBehavior_WhenJsonBehaviorFileChanges()
    {
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out _,
            out _,
            out Mock<IProjectState> projectStateMock);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumj" };
        Gum.DataTypes.Behaviors.BehaviorSave behavior = new() { Name = "ButtonBehavior" };
        project.Behaviors.Add(behavior);
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);

        FilePath changedFile = new FilePath(@"C:\proj\Behaviors\ButtonBehavior.behj");

        sut.ReactToFileChanged(changedFile);

        guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
    }

    [Fact]
    public void ReactToFileChanged_ShouldReloadBehavior_WhenTheProjectAlsoHasANamelessBehavior()
    {
        FileChangeReactionLogic sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out _,
            out _,
            out Mock<IProjectState> projectStateMock);

        GumProjectSave project = new GumProjectSave { FullFileName = @"C:\proj\Project.gumj" };
        project.Behaviors.Add(new Gum.DataTypes.Behaviors.BehaviorSave { Name = null! });
        project.Behaviors.Add(new Gum.DataTypes.Behaviors.BehaviorSave { Name = "ButtonBehavior" });
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);

        FilePath changedFile = new FilePath(@"C:\proj\Behaviors\ButtonBehavior.behj");

        sut.ReactToFileChanged(changedFile);

        guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
    }

    [Fact]
    public void FlagElementForDeletedFile_ShouldSetIsSourceFileMissing_WhenDeletedFileMapsToLoadedElement()
    {
        // Repro #3367: an element's source file is deleted on disk while the tool is running.
        // The element must be flagged (red "!" / GUM0004) but NOT reloaded/removed — the in-memory
        // copy stays authoritative.
        GumProjectSave project = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            FilePath projectDirectory = new FilePath(@"C:\proj\");
            FilePath deletedFile = new FilePath(@"C:\proj\Components\MyButton.gucx");

            ElementSave? flagged = FileChangeReactionLogic.FlagElementForDeletedFile(deletedFile, projectDirectory);

            flagged.ShouldBe(component);
            component.IsSourceFileMissing.ShouldBeTrue();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void FlagElementForDeletedFile_ShouldReturnNull_WhenDeletedFileMapsToNoLoadedElement()
    {
        GumProjectSave project = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "MyButton" };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            FilePath projectDirectory = new FilePath(@"C:\proj\");
            FilePath deletedFile = new FilePath(@"C:\proj\Components\Unrelated.gucx");

            ElementSave? flagged = FileChangeReactionLogic.FlagElementForDeletedFile(deletedFile, projectDirectory);

            flagged.ShouldBeNull();
            component.IsSourceFileMissing.ShouldBeFalse();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void IsReappearanceOfMissingSourceElement_ShouldReturnTrue_WhenFileMapsToFlaggedElement()
    {
        // #3367 clear-on-restore: a previously-deleted element file is restored on disk (a Created
        // event). The watcher uses this to process that lone Created so the element reloads and the
        // red "!" / GUM0004 clears.
        GumProjectSave project = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "MyButton", IsSourceFileMissing = true };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            FilePath projectDirectory = new FilePath(@"C:\proj\");
            FilePath restoredFile = new FilePath(@"C:\proj\Components\MyButton.gucx");

            bool result = FileChangeReactionLogic.IsReappearanceOfMissingSourceElement(restoredFile, projectDirectory);

            result.ShouldBeTrue();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void IsReappearanceOfMissingSourceElement_ShouldReturnFalse_WhenElementIsNotFlagged()
    {
        // A normal Created event (e.g. a save) for an element that isn't flagged missing must stay
        // on the suppressed path - otherwise normal saves would double-reload.
        GumProjectSave project = new GumProjectSave();
        ComponentSave component = new ComponentSave { Name = "MyButton", IsSourceFileMissing = false };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            FilePath projectDirectory = new FilePath(@"C:\proj\");
            FilePath createdFile = new FilePath(@"C:\proj\Components\MyButton.gucx");

            bool result = FileChangeReactionLogic.IsReappearanceOfMissingSourceElement(createdFile, projectDirectory);

            result.ShouldBeFalse();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void IsLocalizationFile_ReturnsFalse_WhenChangedFileIsUnrelated()
    {
        List<FilePath> baseFiles = new List<FilePath>
        {
            new FilePath(@"C:\project\Strings.resx"),
            new FilePath(@"C:\project\Buttons.resx"),
        };
        FilePath unrelated = new FilePath(@"C:\project\SomeScreen.gusx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(unrelated, baseFiles).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFile_ReturnsFalse_WhenLocalizationFilesListIsEmpty()
    {
        List<FilePath> baseFiles = new List<FilePath>();
        FilePath changed = new FilePath(@"C:\project\Strings.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(changed, baseFiles).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFile_ReturnsTrue_WhenChangedFileIsSatelliteOfAnyBaseResx()
    {
        List<FilePath> baseFiles = new List<FilePath>
        {
            new FilePath(@"C:\project\Strings.resx"),
            new FilePath(@"C:\project\Buttons.resx"),
            new FilePath(@"C:\project\Errors.resx"),
        };
        FilePath satelliteOfButtons = new FilePath(@"C:\project\Buttons.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(satelliteOfButtons, baseFiles).ShouldBeTrue();
    }

    [Fact]
    public void IsLocalizationFile_ReturnsTrue_WhenChangedFileMatchesOneOfMultipleBasePaths()
    {
        List<FilePath> baseFiles = new List<FilePath>
        {
            new FilePath(@"C:\project\Strings.resx"),
            new FilePath(@"C:\project\Buttons.resx"),
        };
        FilePath changed = new FilePath(@"C:\project\Buttons.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(changed, baseFiles).ShouldBeTrue();
    }

    [Fact]
    public void IsLocalizationFile_ReturnsTrue_WhenSingleEntryList_MatchesPreviousBehavior()
    {
        List<FilePath> baseFiles = new List<FilePath>
        {
            new FilePath(@"C:\project\Strings.resx"),
        };
        FilePath satellite = new FilePath(@"C:\project\Strings.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(satellite, baseFiles).ShouldBeTrue();

        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(baseFile, baseFiles).ShouldBeTrue();

        FilePath unrelated = new FilePath(@"C:\project\Other.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(unrelated, baseFiles).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnFalse_WhenCsvHasNoSatellites()
    {
        FilePath baseFile = new FilePath(@"C:\project\Localization.csv");
        FilePath sibling = new FilePath(@"C:\project\Localization.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(sibling, baseFile).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnFalse_WhenResxNameDoesNotMatchBase()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FilePath unrelated = new FilePath(@"C:\project\OtherStrings.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(unrelated, baseFile).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnFalse_WhenSatelliteIsInDifferentDirectory()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FilePath satellite = new FilePath(@"C:\other\Strings.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(satellite, baseFile).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnFalse_WhenUnrelatedFileChanges()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FilePath unrelated = new FilePath(@"C:\project\SomeScreen.gusx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(unrelated, baseFile).ShouldBeFalse();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnTrue_WhenFileIsAnySatellite()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FilePath satellite = new FilePath(@"C:\project\Strings.zh-Hans.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(satellite, baseFile).ShouldBeTrue();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnTrue_WhenFileIsBaseLocalizationCsv()
    {
        FilePath baseFile = new FilePath(@"C:\project\Localization.csv");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(baseFile, baseFile).ShouldBeTrue();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnTrue_WhenFileIsBaseLocalizationFile()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(baseFile, baseFile).ShouldBeTrue();
    }

    [Fact]
    public void IsLocalizationFileThatShouldTriggerReload_ShouldReturnTrue_WhenFileIsSatelliteResx()
    {
        FilePath baseFile = new FilePath(@"C:\project\Strings.resx");
        FilePath satellite = new FilePath(@"C:\project\Strings.es.resx");
        FileChangeReactionLogic.IsLocalizationFileThatShouldTriggerReload(satellite, baseFile).ShouldBeTrue();
    }

    /// <summary>
    /// A project with components <paramref name="componentNames"/>, each shown on the canvas by an instance, so a
    /// reload of any of them rebuilds the canvas.
    /// </summary>
    private static FileChangeReactionLogic BuildShownComponentsSut(
        string[] componentNames,
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IFileCommands> fileCommandsMock,
        out Mock<IWireframeObjectManager> wireframeObjectManagerMock,
        out Mock<IOutputManager> outputMock,
        out string tempDir,
        out GumProjectSave project)
    {
        outputMock = new Mock<IOutputManager>();
        FileChangeReactionLogic sut = BuildSut(
            out guiCommandsMock, out fileCommandsMock, out pluginManagerMock,
            out Mock<IProjectState> projectStateMock, out _, out wireframeObjectManagerMock,
            new Mock<IDialogService>().Object, new UnsavedChangesTracker(), outputMock.Object);
        tempDir = Path.Combine(Path.GetTempPath(), "GumBatchReloadTest_" + Guid.NewGuid().ToString("N"));
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(new FilePath(tempDir + Path.DirectorySeparatorChar));
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        project = new GumProjectSave { FullFileName = Path.Combine(tempDir, "Project.gumx") };
        List<GraphicalUiElement> shown = new List<GraphicalUiElement>();
        foreach (string name in componentNames)
        {
            project.Components.Add(new ComponentSave { Name = name });
            shown.Add(new GraphicalUiElement { Tag = new InstanceSave { Name = name + "Instance", BaseType = name } });
        }
        wireframeObjectManagerMock.Setup(w => w.AllIpsos).Returns(shown);
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        ObjectFinder.Self.GumProjectSave = project;
        return sut;
    }

    private static FilePath ComponentFile(string tempDir, string name) =>
        new FilePath(Path.Combine(tempDir, "Components", name + ".gucx"));

    [Fact]
    public void ReactToFileChanged_RefreshesTheTreeAndCanvasOnce_WhenOneShownElementReloads()
    {
        FileChangeReactionLogic sut = BuildShownComponentsSut(new[] { "A" },
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock, out _,
            out Mock<IWireframeObjectManager> wireframeMock, out Mock<IOutputManager> outputMock,
            out string tempDir, out _);
        try
        {
            sut.ReactToFileChanged(ComponentFile(tempDir, "A"));

            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            wireframeMock.Verify(w => w.RefreshAll(true, true), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Once);
            outputMock.Verify(o => o.AddOutput("Reloaded A: Components/A.gucx changed on disk"), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_RefreshesTheTreeAndCanvasOnce_WhenManyShownElementsReloadInOneBatch()
    {
        // #8445: a CLI edit rewrote ~180 files and each reload refreshed the tree and canvas, freezing the tool.
        string[] names = { "A", "B", "C", "D" };
        FileChangeReactionLogic sut = BuildShownComponentsSut(names,
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock, out _,
            out Mock<IWireframeObjectManager> wireframeMock, out _, out string tempDir, out _);
        try
        {
            using (sut.DeferDependentUpdates())
            {
                foreach (string name in names)
                {
                    sut.ReactToFileChanged(ComponentFile(tempDir, name));
                }
            }

            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Once);
            wireframeMock.Verify(w => w.RefreshAll(true, true), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Exactly(names.Length));
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_PrintsOneSummaryLine_WhenManyElementsReloadInOneBatch()
    {
        string[] names = Enumerable.Range(0, 12).Select(i => "C" + i).ToArray();
        FileChangeReactionLogic sut = BuildShownComponentsSut(names,
            out _, out _, out _, out _, out Mock<IOutputManager> outputMock, out string tempDir, out _);
        try
        {
            using (sut.DeferDependentUpdates())
            {
                foreach (string name in names)
                {
                    sut.ReactToFileChanged(ComponentFile(tempDir, name));
                }
            }

            outputMock.Verify(o => o.AddOutput(
                "Reloaded 12 files changed on disk: Components/C0.gucx, Components/C1.gucx, Components/C2.gucx and 9 more"),
                Times.Once);
            outputMock.Verify(o => o.AddOutput(It.IsAny<string>()), Times.Once);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ReactToFileChanged_ReloadsOnlyTheProject_WhenTheBatchHoldsTheProjectFile()
    {
        // The project reload replaces every element, so reloading them one by one as well is wasted work.
        FileChangeReactionLogic sut = BuildShownComponentsSut(new[] { "A", "B" },
            out Mock<IGuiCommands> guiCommandsMock, out Mock<IPluginManager> pluginManagerMock,
            out Mock<IFileCommands> fileCommandsMock, out Mock<IWireframeObjectManager> wireframeMock, out _,
            out string tempDir, out GumProjectSave project);
        try
        {
            using (sut.DeferDependentUpdates())
            {
                sut.ReactToFileChanged(new FilePath(project.FullFileName!));
                sut.ReactToFileChanged(ComponentFile(tempDir, "A"));
                sut.ReactToFileChanged(ComponentFile(tempDir, "B"));
            }

            fileCommandsMock.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Never);
            guiCommandsMock.Verify(g => g.RefreshElementTreeView(), Times.Never);
            wireframeMock.Verify(w => w.RefreshAll(It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }
}
