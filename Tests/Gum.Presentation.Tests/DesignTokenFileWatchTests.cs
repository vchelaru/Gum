using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// A design token file the project lists is watched, even outside the project folder, and a change to it re-applies the
/// token rows that read it (#8975).
/// </summary>
public class DesignTokenFileWatchTests : BaseTestClass
{
    private readonly string _root;
    private readonly string _projectDirectory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly ScreenSave _screen;
    private readonly Mock<IProjectState> _projectState = new();

    private const string Tokens = """{ "spacing": { "$type": "dimension", "$value": { "value": 16, "unit": "px" } } }""";

    public DesignTokenFileWatchTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "Gum8975Watch_" + Guid.NewGuid().ToString("N"));
        _projectDirectory = Path.Combine(_root, "Game") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(_projectDirectory);
        Directory.CreateDirectory(Path.Combine(_root, "Shared"));
        _tokenPath = Path.Combine(_root, "Shared", "Brand.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);

        _project = new GumProjectSave { Version = GumProjectSave.NativeVersion, FullFileName = _projectDirectory + "Project.gumx" };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "../Shared/Brand.tokens.json" });
        _screen = new ScreenSave { Name = "MainScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = _screen };
        state.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 5f, SetsValue = true });
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Box.VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:spacing}" }
        });
        _screen.States.Add(state);
        _screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = _screen });
        _project.Screens.Add(_screen);
        ObjectFinder.Self.GumProjectSave = _project;

        _projectState.Setup(p => p.GumProjectSave).Returns(_project);
        _projectState.Setup(p => p.ProjectDirectory).Returns(_projectDirectory);

        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try { Directory.Delete(_root, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    private ComponentSave AddComponent(string name, bool withTokenRow)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        if (withTokenRow)
        {
            component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Container", ParentContainer = component });
            state.Variables.Add(new VariableSave { Name = "Label.Width", Type = "float", Value = 5f, SetsValue = true });
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Label.VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:spacing}" }
            });
        }
        _project.Components.Add(component);
        return component;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReactToFileChanged_ListedTokenFile_ReappliesEveryElementAsOneUndoStep(bool selectedElementHasTokenRow)
    {
        ComponentSave card = AddComponent("Card", withTokenRow: true);
        ComponentSave selected = selectedElementHasTokenRow ? card : AddComponent("Idle", withTokenRow: false);
        DesignTokenReapplier.Reapply(_project);
        (FileChangeReactionLogic sut, UndoManager undo, Mock<IFileCommands> fileCommands) = CreateSut(selected);

        File.WriteAllText(_tokenPath, Tokens.Replace("16", "40"));
        sut.IsRelevantToProject(new FilePath(_tokenPath)).ShouldBeTrue();
        sut.IsRelevantToProject(new FilePath(Path.Combine(_root, "Shared", "Other.tokens.json"))).ShouldBeFalse();
        sut.ReactToFileChanged(new FilePath(_tokenPath));

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(40f);
        card.DefaultState.GetValue("Label.Width").ShouldBe(40f);
        fileCommands.Verify(f => f.TryAutoSaveElement(_screen), Times.AtLeastOnce);

        undo.PerformUndo();

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(16f);
        card.DefaultState.GetValue("Label.Width").ShouldBe(16f);
        undo.CanUndo().ShouldBeFalse("the re-bake is one step");

        undo.PerformRedo();

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(40f);
        card.DefaultState.GetValue("Label.Width").ShouldBe(40f);
    }

    // An element with no token row that reads one through an element path follows the re-bake, saved and in the same
    // undo step, whether or not it is the selected element.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReactToFileChanged_ReaderOfATokenRowInAnotherElement_FollowsInTheSameUndoStep(bool readerIsSelected)
    {
        ComponentSave card = AddComponent("Card", withTokenRow: true);
        ComponentSave reader = AddComponent("Reader", withTokenRow: false);
        reader.Instances.Add(new InstanceSave { Name = "Bar", BaseType = "Container", ParentContainer = reader });
        reader.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Bar.VariableReferences", Type = "string", Value = new List<string> { "Height = Components/Card.Label.Width" }
        });
        DesignTokenReapplier.Reapply(_project);
        reader.ApplyVariableReferences(reader.DefaultState);
        reader.DefaultState.GetValue("Bar.Height").ShouldBe(16f);
        (FileChangeReactionLogic sut, UndoManager undo, Mock<IFileCommands> fileCommands) =
            CreateSut(readerIsSelected ? reader : card);

        File.WriteAllText(_tokenPath, Tokens.Replace("16", "40"));
        sut.ReactToFileChanged(new FilePath(_tokenPath));

        reader.DefaultState.GetValue("Bar.Height").ShouldBe(40f);
        fileCommands.Verify(f => f.TryAutoSaveElement(reader), Times.AtLeastOnce);

        undo.PerformUndo();

        card.DefaultState.GetValue("Label.Width").ShouldBe(16f);
        reader.DefaultState.GetValue("Bar.Height").ShouldBe(16f);
        undo.CanUndo().ShouldBeFalse("the re-bake and the readers it moved are one step");

        undo.PerformRedo();

        reader.DefaultState.GetValue("Bar.Height").ShouldBe(40f);
    }

    // The canvas reads token values the rows do not hold (a BBCode tag such as [Color={Brand:color}]), so a token file
    // change rebuilds it even when no row's value changed (#6672).
    [Fact]
    public void ReactToFileChanged_TokenFileChangeThatMovesNoRow_RebuildsTheCanvas()
    {
        ComponentSave selected = AddComponent("Card", withTokenRow: true);
        DesignTokenReapplier.Reapply(_project);
        Mock<IWireframeObjectManager> wireframe = new();
        (FileChangeReactionLogic sut, _, _) = CreateSut(selected, wireframe);

        File.WriteAllText(_tokenPath, """
            { "spacing": { "$type": "dimension", "$value": { "value": 16, "unit": "px" } },
              "color": { "$type": "color", "$value": "#112233" } }
            """);
        sut.ReactToFileChanged(new FilePath(_tokenPath));

        selected.DefaultState.GetValue("Label.Width").ShouldBe(16f);
        wireframe.Verify(w => w.RefreshAll(true, It.IsAny<bool>()), Times.Once);
    }

    private (FileChangeReactionLogic Sut, UndoManager Undo, Mock<IFileCommands> FileCommands) CreateSut(
        ComponentSave selected, Mock<IWireframeObjectManager>? wireframe = null)
    {
        Mock<ISelectedState> selectedState = new();
        selectedState.Setup(x => x.SelectedElement).Returns(selected);
        selectedState.Setup(x => x.SelectedComponent).Returns(selected);
        selectedState.Setup(x => x.SelectedStateSave).Returns(selected.DefaultState);
        Mock<IReferenceFinderProjectProvider> projectProvider = new();
        projectProvider.Setup(x => x.GumProjectSave).Returns(_project);
        Mock<IFileCommands> fileCommands = new();
        UndoManager undo = new UndoManager(selectedState.Object, new Mock<IUndoRenameLogic>().Object, new Mock<IGuiCommands>().Object,
            fileCommands.Object, new Mock<CommunityToolkit.Mvvm.Messaging.IMessenger>().Object, new Mock<IUndoPluginNotifier>().Object,
            new Mock<IAnimationUndoProvider>().Object, projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        undo.HandleProjectLoaded(_project);
        undo.RecordState();
        FileChangeReactionLogic sut = new FileChangeReactionLogic(
            selectedState.Object,
            new Mock<IWireframeCommands>().Object,
            new Mock<IGuiCommands>().Object,
            fileCommands.Object,
            new Mock<IOutputManager>().Object,
            (wireframe ?? new Mock<IWireframeObjectManager>()).Object,
            _projectState.Object,
            new Mock<IStandardElementsManagerGumTool>().Object,
            new Mock<IPluginManager>().Object,
            new Mock<IDialogService>().Object,
            new UnsavedChangesTracker(),
            new Mock<IVariableReferenceLogic>().Object,
            undo);
        return (sut, undo, fileCommands);
    }

    [Fact]
    public void RefreshRootDirectory_TokenFileOutsideTheProjectFolder_WatchesItsFolder()
    {
        Mock<IFileWatchManager> fileWatchManager = new();
        Mock<IProjectManager> projectManager = new();
        projectManager.Setup(p => p.GumProjectSave).Returns(_project);
        FileWatchLogic sut = new FileWatchLogic(fileWatchManager.Object, Mock.Of<IGuiCommands>(), _projectState.Object,
            projectManager.Object, new SynchronousDispatcher());

        sut.RefreshRootDirectory();

        FilePath sharedFolder = new FilePath(Path.Combine(_root, "Shared") + Path.DirectorySeparatorChar);
        fileWatchManager.Verify(f => f.EnableWithDirectories(It.Is<HashSet<FilePath>>(set => set.Contains(sharedFolder))), Times.Once);
    }

    private sealed class SynchronousDispatcher : IDispatcher
    {
        public void Invoke(Action action) => action();
        public void Post(Action action) => action();
    }
}
