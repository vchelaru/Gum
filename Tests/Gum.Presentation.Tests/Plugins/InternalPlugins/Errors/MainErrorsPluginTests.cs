using CommunityToolkit.Mvvm.Messaging;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Messages;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Gum.Services;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Plugins.InternalPlugins.Errors;

/// <summary>
/// The Errors tab re-checks the selected element whenever a variable is set. The check walks the
/// element's file references and hits the disk, so it must only run for a committed value - not on
/// every tick of a drag (issue #4946).
/// </summary>
public class MainErrorsPluginTests : BaseTestClass
{
    private readonly Mock<IErrorChecker> _errorChecker = new();
    private readonly Mock<IProjectState> _projectState = new();
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<Gum.Logic.FileWatch.IFileWatchManager> _fileWatchManager = new();
    private readonly IMessenger _messenger = new WeakReferenceMessenger();
    private readonly GumProjectSave _project;
    private readonly ScreenSave _screen;
    private readonly MainErrorsPlugin _plugin;
    private readonly List<Action> _posted = new();
    private AllErrorsViewModel _viewModel = null!;

    public MainErrorsPluginTests()
    {
        _fileWatchManager.Setup(f => f.IsRelevantToProject(It.IsAny<ToolsUtilities.FilePath>())).Returns(true);
        _project = new GumProjectSave();
        _screen = new ScreenSave { Name = "MyScreen" };
        _project.Screens.Add(_screen);
        _projectState.Setup(p => p.GumProjectSave).Returns(_project);
        _errorChecker.Setup(c => c.GetErrorsFor(It.IsAny<ElementSave>(), It.IsAny<GumProjectSave>()))
            .Returns(new ErrorViewModel[0]);

        Mock<ITabManager> tabManager = new();
        tabManager.Setup(t => t.AddControl(It.IsAny<object>(), "Errors", It.IsAny<TabLocation>()))
            .Callback<object, string, TabLocation>((content, _, _) => _viewModel = (AllErrorsViewModel)content)
            .Returns(Mock.Of<IPluginTab>());
        _errorChecker.Setup(c => c.GetProjectErrors(It.IsAny<GumProjectSave>()))
            .Returns(new ErrorViewModel[0]);
        Mock<IDispatcher> dispatcher = new();
        dispatcher.Setup(d => d.Post(It.IsAny<Action>())).Callback<Action>(_posted.Add);

        _plugin = new MainErrorsPlugin(
            _errorChecker.Object,
            _messenger,
            _selectedState.Object,
            Mock.Of<IClipboardService>(),
            Mock.Of<IFileSystemRevealService>(),
            _projectState.Object,
            dispatcher.Object,
            _fileWatchManager.Object)
        {
            TabManager = tabManager.Object,
        };
        _plugin.StartUp();
    }

    [Fact]
    public void VariableSet_IntermediateCommit_DoesNotCheckForErrors()
    {
        _plugin.CallVariableSet(_screen, null, "Red", 0, isFullCommit: false);

        _errorChecker.Verify(
            c => c.GetErrorsFor(It.IsAny<ElementSave>(), It.IsAny<GumProjectSave>()),
            Times.Never);
    }

    /// <summary>
    /// The tree's "!" indicator doesn't check on these notifications itself; it shows the result of
    /// this check (issue #4950).
    /// </summary>
    [Theory]
    [InlineData("VariableSet")]
    [InlineData("InstanceAdd")]
    [InlineData("InstanceDelete")]
    [InlineData("ElementReloaded")]
    [InlineData("VariableRemovedFromCategory")]
    [InlineData("BehaviorReferencesChanged")]
    [InlineData("RequestErrorRefreshMessage")]
    [InlineData("AfterUndo")]
    public void ANotificationTheTreeIndicatorReliesOn_ChecksTheElementOnce(string notification)
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);
        InstanceSave instance = new InstanceSave { Name = "Child", BaseType = "Sprite", ParentContainer = _screen };

        switch (notification)
        {
            case "VariableSet":
                _plugin.CallVariableSet(_screen, null, "Red", 0, isFullCommit: true);
                break;
            case "InstanceAdd":
                _plugin.CallInstanceAdd(_screen, instance);
                break;
            case "InstanceDelete":
                _plugin.CallInstanceDelete(_screen, instance);
                break;
            case "ElementReloaded":
                _plugin.CallElementReloaded(_screen);
                break;
            case "VariableRemovedFromCategory":
                _plugin.CallVariableRemovedFromCategory("Red", new StateSaveCategory { Name = "Category" });
                break;
            case "BehaviorReferencesChanged":
                _plugin.CallBehaviorReferencesChanged(_screen);
                break;
            case "AfterUndo":
                _plugin.CallAfterUndo();
                break;
            case "RequestErrorRefreshMessage":
                _messenger.Send(new RequestErrorRefreshMessage());
                break;
        }

        _errorChecker.Verify(c => c.GetErrorsFor(_screen, _project), Times.Once);
    }

    /// <summary>
    /// A Styles edit reaches each referencing element once per reference line. The referencing
    /// element is checked once, after the commit, and the tab keeps listing the selected element's
    /// rows (#5541).
    /// </summary>
    [Fact]
    public void VariableSetThroughReference_OnAnElementThatIsNotSelected_ChecksItOnceAndKeepsTheSelectedElementsRows()
    {
        ComponentSave referencing = new ComponentSave { Name = "Referencing" };
        ErrorViewModel selectedError = new ErrorViewModel { Message = "selected" };
        ErrorViewModel referencingError = new ErrorViewModel { Message = "referencing" };
        _errorChecker.Setup(c => c.GetErrorsFor(_screen, _project)).Returns(new[] { selectedError });
        _errorChecker.Setup(c => c.GetErrorsFor(referencing, _project)).Returns(new[] { referencingError });
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);
        _plugin.CallElementSelected(_screen);

        _plugin.CallVariableSetThroughReference(referencing, null, "Red", 0, isFullCommit: true);
        _plugin.CallVariableSetThroughReference(referencing, null, "Green", 0, isFullCommit: true);
        foreach (Action posted in _posted.ToArray())
        {
            posted();
        }

        _errorChecker.Verify(c => c.GetErrorsFor(referencing, _project), Times.Once);
        _viewModel.Errors.ShouldBe(new[] { selectedError });
    }

    /// <summary>
    /// A multi-select edit re-applies references, firing a through-reference change on the selected element.
    /// The check covers the whole element, so it runs once when the batch completes (#7509).
    /// </summary>
    [Fact]
    public void VariableSetThroughReference_OnTheSelectedElementDuringABatch_ChecksOnceWhenTheBatchCompletes()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);
        _plugin.IsVariableSetBatchOpen = true;

        for (int i = 0; i < 5; i++)
        {
            _plugin.CallVariableSet(_screen, null, "Width", 0, isFullCommit: true);
            _plugin.CallVariableSetThroughReference(_screen, null, "Total", 0, isFullCommit: true);
        }
        _errorChecker.Verify(c => c.GetErrorsFor(_screen, _project), Times.Never);

        _plugin.IsVariableSetBatchOpen = false;
        _plugin.CallVariableSetBatchCompleted(_screen);

        _errorChecker.Verify(c => c.GetErrorsFor(_screen, _project), Times.Once);
    }

    [Fact]
    public void VariableSetBatchCompleted_ForAnElementThatIsNotSelected_KeepsTheSelectedElementsRows()
    {
        ComponentSave other = new ComponentSave { Name = "Other" };
        ErrorViewModel selectedError = new ErrorViewModel { Message = "selected" };
        _errorChecker.Setup(c => c.GetErrorsFor(_screen, _project)).Returns(new[] { selectedError });
        _errorChecker.Setup(c => c.GetErrorsFor(other, _project)).Returns(new[] { new ErrorViewModel { Message = "other" } });
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);

        _plugin.CallVariableSetBatchCompleted(_screen);
        _plugin.CallVariableSetBatchCompleted(other);
        foreach (Action posted in _posted.ToArray())
        {
            posted();
        }

        _errorChecker.Verify(c => c.GetErrorsFor(other, _project), Times.Once);
        _viewModel.Errors.ShouldBe(new[] { selectedError });
    }

    /// <summary>
    /// A plain VariableSet (undo, a hotkey, a command) on an element that isn't selected checks that
    /// element right away, as it always has; only reference-propagated changes are deferred.
    /// </summary>
    [Fact]
    public void VariableSet_OnAnElementThatIsNotSelected_ChecksItRightAway()
    {
        ComponentSave other = new ComponentSave { Name = "Other" };
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);

        _plugin.CallVariableSet(other, null, "Red", 0, isFullCommit: true);

        _posted.ShouldBeEmpty();
        _errorChecker.Verify(c => c.GetErrorsFor(other, _project), Times.Once);
    }

    /// <summary>
    /// Project-level rows (#5262) come from a pass over the whole project: it runs once per burst of
    /// load, save and file-change notifications, and a selection change reuses its result.
    /// </summary>
    [Fact]
    public void ProjectErrors_RunOncePerBurst_AndStayListedAcrossSelectionChanges()
    {
        ErrorViewModel projectError = new ErrorViewModel { Code = "GUM0008", Message = "Strings.csv" };
        _errorChecker.Setup(c => c.GetProjectErrors(_project)).Returns(new[] { projectError });

        _plugin.CallProjectLoad(_project);
        _plugin.CallProjectSave(_project);
        _plugin.CallReactToFileChanged(new ToolsUtilities.FilePath("C:/Game/strings.csv"));
        _posted.ShouldHaveSingleItem().Invoke();
        _plugin.CallElementSelected(_screen);
        _plugin.CallElementSelected(null);

        _errorChecker.Verify(c => c.GetProjectErrors(_project), Times.Once);
        _viewModel.Errors.ShouldBe(new[] { projectError });

        _plugin.CallReactToFileChanged(new ToolsUtilities.FilePath("C:/Game/strings.csv"));
        _posted.Count.ShouldBe(2, "a notification after the pass ran queues another");
    }

    /// <summary>
    /// An element edit, even one that changes a font or .achx reference, doesn't queue a project
    /// pass: the pass walks the whole project on the UI thread, and the rare row such an edit adds or
    /// clears waits for the next save, file change or load (#5271).
    /// </summary>
    [Theory]
    [InlineData("VariableSet")]
    [InlineData("InstanceAdd")]
    [InlineData("InstanceDelete")]
    [InlineData("ElementReloaded")]
    public void AnElementEdit_DoesNotQueueAProjectPass(string notification)
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(_screen);
        InstanceSave instance = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = _screen };

        switch (notification)
        {
            case "VariableSet":
                _plugin.CallVariableSet(_screen, instance, "Label.Font", "Arial", isFullCommit: true);
                break;
            case "InstanceAdd":
                _plugin.CallInstanceAdd(_screen, instance);
                break;
            case "InstanceDelete":
                _plugin.CallInstanceDelete(_screen, instance);
                break;
            case "ElementReloaded":
                _plugin.CallElementReloaded(_screen);
                break;
        }

        _posted.ShouldBeEmpty();
        _errorChecker.Verify(c => c.GetProjectErrors(It.IsAny<GumProjectSave>()), Times.Never);
    }

    /// <summary>GUM0054 is reported only for a behavior some component has (#9469).</summary>
    [Fact]
    public void BehaviorReferencesChanged_QueuesTheProjectPass()
    {
        _plugin.CallBehaviorReferencesChanged(_screen);

        _posted.ShouldHaveSingleItem();
    }

    [Fact]
    public void ReactToFileChanged_QueuesTheProjectPass_WhenTheFileIsRelevantToTheProject()
    {
        _plugin.CallReactToFileChanged(new ToolsUtilities.FilePath("C:/Proj/Textures/Hero.png"));

        _posted.ShouldHaveSingleItem();
    }

    [Fact]
    public void ReactToFileChanged_DoesNotQueueTheProjectPass_WhenNothingInTheProjectCanBeAffected()
    {
        // The tool writes gum_events.json itself; a pass for it walks the whole project for nothing.
        _fileWatchManager.Setup(f => f.IsRelevantToProject(It.IsAny<ToolsUtilities.FilePath>())).Returns(false);

        _plugin.CallReactToFileChanged(new ToolsUtilities.FilePath("C:/Proj/EventExport/gum_events.json"));

        _posted.ShouldBeEmpty();
    }

    [Fact]
    public void ProjectLoad_DropsThePreviousProjectsRows_BeforeItsPassRuns()
    {
        _errorChecker.Setup(c => c.GetProjectErrors(_project))
            .Returns(new[] { new ErrorViewModel { Code = "GUM0008", Message = "old project" } });
        _plugin.CallProjectLoad(_project);
        _posted.Single().Invoke();

        _plugin.CallProjectLoad(_project);

        _viewModel.Errors.ShouldBeEmpty("right after the load");
        _plugin.CallElementSelected(_screen);
        _viewModel.Errors.ShouldBeEmpty("with an element selected");
    }

    /// <summary>
    /// Plugin rows (the orphaned code files, GUM0005) are project-wide: they list whatever is
    /// selected, including nothing, and never count toward the selected element's tree "!" (#5272).
    /// </summary>
    [Fact]
    public void PluginErrors_AreListedWithNothingSelected_AndLeftOutOfTheElementsCheck()
    {
        PluginBase orphanPlugin = new Mock<PluginBase>().Object;
        ErrorViewModel orphanRow = new ErrorViewModel { Code = "GUM0005", Message = "Orphaned generated code file", OwnerPlugin = orphanPlugin };
        Mock<IPluginManager> pluginManager = new();
        pluginManager.Setup(m => m.FillWithErrors(It.IsAny<List<ErrorViewModel>>(), It.IsAny<object?>()))
            .Callback<List<ErrorViewModel>, object?>((list, _) => list.Add(orphanRow));
        Mock<IHeadlessErrorChecker> headlessErrorChecker = new();
        headlessErrorChecker.Setup(c => c.GetErrorsFor(It.IsAny<ElementSave>(), It.IsAny<GumProjectSave>()))
            .Returns(new ErrorResult[0]);
        headlessErrorChecker.Setup(c => c.GetProjectErrors(It.IsAny<GumProjectSave>()))
            .Returns(new ErrorResult[0]);
        ErrorChecker errorChecker = new ErrorChecker(headlessErrorChecker.Object, pluginManager.Object,
            new ErrorDocsRegistry(), Mock.Of<IFileSystemRevealService>(),
            Mock.Of<Gum.Plugins.InternalPlugins.VariableGrid.IVariableReferenceConflictFixer>(),
            Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>());
        List<ErrorViewModel[]> elementChecks = new();
        errorChecker.ErrorsChecked += (_, errors) => elementChecks.Add(errors);
        AllErrorsViewModel viewModel = null!;
        Mock<ITabManager> tabManager = new();
        tabManager.Setup(t => t.AddControl(It.IsAny<object>(), "Errors", It.IsAny<TabLocation>()))
            .Callback<object, string, TabLocation>((content, _, _) => viewModel = (AllErrorsViewModel)content)
            .Returns(Mock.Of<IPluginTab>());
        IMessenger messenger = new WeakReferenceMessenger();
        MainErrorsPlugin plugin = new MainErrorsPlugin(errorChecker, messenger, _selectedState.Object,
            Mock.Of<IClipboardService>(), Mock.Of<IFileSystemRevealService>(), _projectState.Object,
            Mock.Of<IDispatcher>(), _fileWatchManager.Object)
        {
            TabManager = tabManager.Object,
        };
        plugin.StartUp();

        messenger.Send(new RequestErrorRefreshMessage { RequestingPlugin = orphanPlugin });
        viewModel.Errors.ShouldBe(new[] { orphanRow });

        plugin.CallElementSelected(null);
        viewModel.Errors.ShouldBe(new[] { orphanRow });

        plugin.CallElementSelected(_screen);
        viewModel.Errors.ShouldBe(new[] { orphanRow });
        elementChecks.ShouldHaveSingleItem().ShouldBeEmpty();
    }

    // A fix that changes a stored file reference asks for the project rows too; every other request leaves
    // them alone, since that pass walks the whole project.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void RequestErrorRefreshMessage_QueuesTheProjectPass_OnlyWhenItIncludesTheProject(bool includesProject, int expectedPasses)
    {
        List<Action> posted = new();
        Mock<IDispatcher> dispatcher = new();
        dispatcher.Setup(d => d.Post(It.IsAny<Action>())).Callback<Action>(posted.Add);
        IMessenger messenger = new WeakReferenceMessenger();
        MainErrorsPlugin plugin = new MainErrorsPlugin(_errorChecker.Object, messenger,
            _selectedState.Object, Mock.Of<IClipboardService>(), Mock.Of<IFileSystemRevealService>(),
            _projectState.Object, dispatcher.Object, _fileWatchManager.Object)
        {
            TabManager = Mock.Of<ITabManager>(),
        };
        plugin.StartUp();

        messenger.Send(new RequestErrorRefreshMessage { IncludesProject = includesProject });

        posted.Count.ShouldBe(expectedPasses);
    }

    // After a load the project pass waits for the project's fonts to be collected, so it doesn't spend
    // the collection in one long block of its own.
    [Fact]
    public void ProjectLoad_QueuesTheProjectPassBehindTheFontCollection()
    {
        List<Action> afterWarmUp = new();
        Mock<IProjectFontWarmUp> warmUp = new();
        warmUp.Setup(w => w.PostAfterWarmUp(It.IsAny<Action>())).Callback<Action>(afterWarmUp.Add);
        MainErrorsPlugin plugin = new MainErrorsPlugin(_errorChecker.Object, new WeakReferenceMessenger(),
            _selectedState.Object, Mock.Of<IClipboardService>(), Mock.Of<IFileSystemRevealService>(),
            _projectState.Object, Mock.Of<IDispatcher>(), _fileWatchManager.Object, warmUp.Object)
        {
            TabManager = Mock.Of<ITabManager>(),
        };
        plugin.StartUp();

        plugin.CallProjectLoad(_project);
        _errorChecker.Verify(c => c.GetProjectErrors(It.IsAny<GumProjectSave>()), Times.Never);
        afterWarmUp.ShouldHaveSingleItem()();

        _errorChecker.Verify(c => c.GetProjectErrors(_project), Times.Once);
    }

    // With a change version the project pass reads the project in slices and checks the disk elsewhere.
    [Fact]
    public void ProjectLoad_ChecksTheProjectInTheBackground_WhenGivenAChangeVersion()
    {
        // The worker thread posts its result too.
        System.Collections.Concurrent.ConcurrentQueue<Action> posted = new();
        Mock<IDispatcher> dispatcher = new();
        dispatcher.Setup(d => d.Post(It.IsAny<Action>())).Callback<Action>(posted.Enqueue);
        _errorChecker.Setup(c => c.BeginProjectErrors(_project))
            .Returns(new HeadlessErrorChecker(new Mock<ITypeResolver>().Object).BeginProjectErrors(_project));
        MainErrorsPlugin plugin = new MainErrorsPlugin(_errorChecker.Object, new WeakReferenceMessenger(),
            _selectedState.Object, Mock.Of<IClipboardService>(), Mock.Of<IFileSystemRevealService>(),
            _projectState.Object, dispatcher.Object, _fileWatchManager.Object, changeVersion: new ProjectChangeVersion())
        {
            TabManager = Mock.Of<ITabManager>(),
        };
        plugin.StartUp();

        plugin.CallProjectLoad(_project);
        while (posted.TryDequeue(out Action? next))
        {
            next();
        }

        _errorChecker.Verify(c => c.BeginProjectErrors(_project), Times.Once);
        _errorChecker.Verify(c => c.GetProjectErrors(It.IsAny<GumProjectSave>()), Times.Never);
    }
}
