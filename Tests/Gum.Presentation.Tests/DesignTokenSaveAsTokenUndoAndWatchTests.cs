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
using System.Linq;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// Save as Token (#9016) with the real undo manager, ignore list and file watcher: one undo step, and the tool's own
/// write is not reloaded as an outside edit.
/// </summary>
public class DesignTokenSaveAsTokenUndoAndWatchTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _button;
    private readonly Mock<IProjectState> _projectState = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly FileWatchIgnoreList _ignoreList = new();
    private readonly UndoManager _undo;
    private readonly DesignTokenPicker _picker;

    private const string BrandJson = """{ "color": { "primary": { "$type": "color", "$value": "#3366ff" } } }""";

    public DesignTokenSaveAsTokenUndoAndWatchTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9016Watch_" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(_directory);
        _project = new GumProjectSave { Version = GumProjectSave.NativeVersion, FullFileName = _directory + "Project.gumx" };
        _button = new ComponentSave { Name = "Button", BaseType = "Container" };
        _button.States.Add(new StateSave { Name = "Default", ParentContainer = _button });
        _button.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = _button });
        foreach ((string channel, int value) in new[] { ("Red", 34), ("Green", 85), ("Blue", 255), ("Alpha", 255) })
        {
            _button.DefaultState!.SetValue("Label." + channel, value, "int");
        }
        _project.Components.Add(_button);
        ObjectFinder.Self.GumProjectSave = _project;
        _projectState.Setup(p => p.GumProjectSave).Returns(_project);
        _projectState.Setup(p => p.ProjectDirectory).Returns(_directory);
        GumExpressionService.Initialize();
        DesignTokenResolution.Install();

        Mock<ISelectedState> selectedState = new();
        selectedState.Setup(x => x.SelectedElement).Returns(_button);
        selectedState.Setup(x => x.SelectedComponent).Returns(_button);
        selectedState.Setup(x => x.SelectedStateSave).Returns(_button.DefaultState!);
        Mock<IReferenceFinderProjectProvider> projectProvider = new();
        projectProvider.Setup(x => x.GumProjectSave).Returns(_project);
        _undo = new UndoManager(selectedState.Object, new Mock<IUndoRenameLogic>().Object, new Mock<IGuiCommands>().Object,
            _fileCommands.Object, new Mock<CommunityToolkit.Mvvm.Messaging.IMessenger>().Object, new Mock<IUndoPluginNotifier>().Object,
            new Mock<IAnimationUndoProvider>().Object, projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        _undo.HandleProjectLoaded(_project);
        _undo.RecordState();

        Mock<IDialogService> dialog = new();
        dialog.Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("accent");
        _picker = new DesignTokenPicker(_projectState.Object, Mock.Of<ISetVariableLogic>(), _fileCommands.Object, Mock.Of<IFileSystemRevealService>(),
            _undo, Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>), dialog.Object,
            new Gum.Plugins.InternalPlugins.DesignTokens.DesignTokenWriter(_projectState.Object, _fileCommands.Object, Mock.Of<IGuiCommands>(), Mock.Of<Gum.Wireframe.IWireframeObjectManager>(), _undo, _ignoreList, Mock.Of<IOutputManager>()),
            Mock.Of<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab>());
        _selectedState = selectedState;
    }

    private readonly Mock<ISelectedState> _selectedState;
    private FileWatchManager? _watch;

    public override void Dispose()
    {
        _watch?.Disable();
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try { Directory.Delete(_directory, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    private string BrandPath => Path.Combine(_directory, "Brand.tokens.json");
    private string DesignPath => Path.Combine(_directory, "Design.tokens.json");

    private DesignTokenRow ColorRow() =>
        new DesignTokenRow("Color", new[] { "color" }, _button, _button.Instances[0], _button.DefaultState!);

    private List<string> Lines() =>
        (_button.DefaultState!.VariableLists.FirstOrDefault(list => list.Name == "Label.VariableReferences") as VariableListSave<string>)?.Value
        ?? new List<string>();

    [Fact]
    public void SaveAsToken_IntoANewFile_IsOneUndoStep_ForBindingTokenAndGumxEntry()
    {
        _picker.SaveAsToken(ColorRow());

        Lines().ShouldBe(new[] { "Color = {Design:colors.accent}" });
        File.Exists(DesignPath).ShouldBeTrue();
        _project.DesignTokenFiles.Single().Alias.ShouldBe("Design");

        _undo.PerformUndo();

        Lines().ShouldBeEmpty();
        File.Exists(DesignPath).ShouldBeFalse();
        _project.DesignTokenFiles.ShouldBeEmpty();
        _undo.CanUndo().ShouldBeFalse("the file write, the .gumx entry and the binding are one step");

        _undo.PerformRedo();

        Lines().ShouldBe(new[] { "Color = {Design:colors.accent}" });
        File.ReadAllText(DesignPath).ShouldContain("accent");
        _project.DesignTokenFiles.Single().Alias.ShouldBe("Design");
    }

    [Fact]
    public void SaveAsToken_OwnWrite_IsNotReloadedByTheWatcher_ButAnOutsideEditIs()
    {
        File.WriteAllText(BrandPath, BrandJson);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        FileWatchManager watch = CreateWatch();

        _picker.SaveAsToken(ColorRow());
        int generation = DesignTokenResolution.Generation;
        watch.HandleFileSystemChange(null, Changed(BrandPath));
        FlushWhenSettled(watch);

        DesignTokenResolution.Generation.ShouldBe(generation, "the tool's own write must not run the token file reaction");
        _undo.PerformUndo();
        _undo.CanUndo().ShouldBeFalse("the watcher recorded no second step");
        File.ReadAllText(BrandPath).ShouldBe(BrandJson);

        // Control: the same path reacts to an edit made outside Gum.
        generation = DesignTokenResolution.Generation;
        File.WriteAllText(BrandPath, BrandJson.Replace("3366ff", "112233"));
        watch.HandleFileSystemChange(null, Changed(BrandPath));
        FlushWhenSettled(watch);
        DesignTokenResolution.Generation.ShouldBeGreaterThan(generation);
    }

    private FileWatchManager CreateWatch()
    {
        FileChangeReactionLogic reaction = new FileChangeReactionLogic(
            _selectedState.Object,
            new Mock<IWireframeCommands>().Object,
            new Mock<IGuiCommands>().Object,
            _fileCommands.Object,
            new Mock<IOutputManager>().Object,
            new Mock<IWireframeObjectManager>().Object,
            _projectState.Object,
            new Mock<IStandardElementsManagerGumTool>().Object,
            new Mock<IPluginManager>().Object,
            new Mock<IDialogService>().Object,
            new UnsavedChangesTracker(),
            new Mock<IVariableReferenceLogic>().Object,
            _undo);
        Mock<IProjectManager> projectManager = new();
        projectManager.Setup(p => p.GumProjectSave).Returns(_project);
        _watch = new FileWatchManager(new Mock<IGuiCommands>().Object, projectManager.Object, reaction, _ignoreList,
            new SynchronousDispatcher(), new FileSystemWatcherFactory());
        _watch.EnableWithDirectories(new HashSet<FilePath> { new FilePath(_directory) });
        return _watch;
    }

    private static void FlushWhenSettled(FileWatchManager watch)
    {
        while (watch.TimeToNextFlush.TotalMilliseconds > 0) System.Threading.Thread.Sleep(20);
        watch.Flush();
    }

    private static FileSystemEventArgs Changed(string fullPath) =>
        new(WatcherChangeTypes.Changed, Path.GetDirectoryName(fullPath)!, Path.GetFileName(fullPath));

    private sealed class SynchronousDispatcher : IDispatcher
    {
        public void Invoke(Action action) => action();
        public void Post(Action action) => action();
    }
}
