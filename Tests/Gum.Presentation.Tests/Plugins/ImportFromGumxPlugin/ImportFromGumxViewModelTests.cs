using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using ImportFromGumxPlugin.Services;
using ImportFromGumxPlugin.ViewModels;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin;

/// <summary>
/// Tests for ImportFromGumxViewModel's leaf-inclusion bookkeeping. Specifically,
/// regression coverage for issue #2642 — user clicks on Behavior/Standard checkboxes
/// were being wiped on the next dispatcher tick because RecomputeTransitiveDependencies
/// rebuilt those groups purely from the dependency resolver.
/// </summary>
public class ImportFromGumxViewModelTests
{
    private readonly ImportFromGumxViewModel _sut;

    private readonly FakeDialogService _dialogService;
    private readonly FakeProjectState _projectState;

    public ImportFromGumxViewModelTests()
    {
        GumxSourceService sourceService = new GumxSourceService();
        GumxDependencyResolver resolver = new GumxDependencyResolver();
        _projectState = new FakeProjectState();
        ImportVersionGate versionGate = new ImportVersionGate();
        GumxImportService importService = new GumxImportService(
            new FakeImportLogic(), _projectState, new FakeFileCommands(), sourceService, versionGate,
            Moq.Mock.Of<Gum.Managers.IProjectManager>(), new Moq.Mock<Gum.Logic.FileWatch.IFileWatchIgnoreList>().Object);

        _dialogService = new FakeDialogService();
        _sut = new ImportFromGumxViewModel(
            sourceService, resolver, importService, _projectState, _dialogService, new SynchronousDispatcher(),
            versionGate);
    }

    [Fact]
    public async Task BrowseCommand_ShowsOpenDialogAcceptingBothXmlAndJsonSourceProjects()
    {
        // Local .gumj sources already import correctly (GumxSourceService.LoadProjectAsync just
        // calls GumProjectSave.Load) - the Browse picker just needs to let the user select one
        // (issue #4182).
        _dialogService.OpenFileStub = _ => null;

        await _sut.BrowseCommand.ExecuteAsync(null);

        _dialogService.LastOpenFileOptions.ShouldNotBeNull();
        _dialogService.LastOpenFileOptions!.Filter.ShouldContain("*.gumx");
        _dialogService.LastOpenFileOptions!.Filter.ShouldContain("*.gumj");
    }

    [Fact]
    public void RecomputeTransitiveDependencies_BehaviorCheckedByUser_RemainsExplicit()
    {
        GumProjectSave source = new GumProjectSave();
        source.Behaviors.Add(new BehaviorSave { Name = "MyBehavior" });

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel behaviorLeaf = FindLeaf("MyBehavior", ElementItemType.Behavior);

        behaviorLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();

        behaviorLeaf.InclusionState.ShouldBe(InclusionState.Explicit);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_StandardCheckedByUser_RemainsExplicit()
    {
        GumProjectSave source = new GumProjectSave();
        source.StandardElements.Add(new StandardElementSave
        {
            Name = "Text",
            States = new List<StateSave> { new StateSave { Name = "Default", Variables = new List<VariableSave>() } }
        });

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel standardLeaf = FindLeaf("Text", ElementItemType.Standard);

        standardLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();

        standardLeaf.InclusionState.ShouldBe(InclusionState.Explicit);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_BehaviorUncheckedByUser_RemainsNotIncluded()
    {
        GumProjectSave source = new GumProjectSave();
        source.Behaviors.Add(new BehaviorSave { Name = "MyBehavior" });

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel behaviorLeaf = FindLeaf("MyBehavior", ElementItemType.Behavior);

        behaviorLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();
        behaviorLeaf.InclusionState = InclusionState.NotIncluded;
        _sut.RecomputeTransitiveDependencies();

        behaviorLeaf.InclusionState.ShouldBe(InclusionState.NotIncluded);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_ComponentRequiresBehavior_BehaviorIsAutoChecked()
    {
        // Component depends on behavior via ElementBehaviorReference.BehaviorName
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        ComponentSave component = new ComponentSave
        {
            Name = "Button",
            Behaviors = new List<ElementBehaviorReference>
            {
                new ElementBehaviorReference { BehaviorName = "Clickable" }
            }
        };

        GumProjectSave source = new GumProjectSave();
        source.Behaviors.Add(behavior);
        source.Components.Add(component);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel componentLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel behaviorLeaf = FindLeaf("Clickable", ElementItemType.Behavior);

        componentLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();

        behaviorLeaf.InclusionState.ShouldBe(InclusionState.Explicit);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_AutoCheckedBehaviorThenComponentUnchecked_BehaviorUnchecks()
    {
        // Verifies auto-add does NOT pollute the user-explicit set:
        // when the selecting component goes away, the behavior should follow.
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        ComponentSave component = new ComponentSave
        {
            Name = "Button",
            Behaviors = new List<ElementBehaviorReference>
            {
                new ElementBehaviorReference { BehaviorName = "Clickable" }
            }
        };

        GumProjectSave source = new GumProjectSave();
        source.Behaviors.Add(behavior);
        source.Components.Add(component);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel componentLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel behaviorLeaf = FindLeaf("Clickable", ElementItemType.Behavior);

        componentLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();
        behaviorLeaf.InclusionState.ShouldBe(InclusionState.Explicit); // sanity

        componentLeaf.InclusionState = InclusionState.NotIncluded;
        _sut.RecomputeTransitiveDependencies();

        behaviorLeaf.InclusionState.ShouldBe(InclusionState.NotIncluded);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_UserPickedBehaviorPlusAutoRequired_BothPersist()
    {
        // User explicitly picks BehaviorA; component requires BehaviorB.
        // After the component is unchecked, BehaviorA stays (user-explicit)
        // and BehaviorB drops (was only auto-added).
        BehaviorSave behaviorA = new BehaviorSave { Name = "BehaviorA" };
        BehaviorSave behaviorB = new BehaviorSave { Name = "BehaviorB" };
        ComponentSave component = new ComponentSave
        {
            Name = "Button",
            Behaviors = new List<ElementBehaviorReference>
            {
                new ElementBehaviorReference { BehaviorName = "BehaviorB" }
            }
        };

        GumProjectSave source = new GumProjectSave();
        source.Behaviors.Add(behaviorA);
        source.Behaviors.Add(behaviorB);
        source.Components.Add(component);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel componentLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel behaviorALeaf = FindLeaf("BehaviorA", ElementItemType.Behavior);
        ImportTreeNodeViewModel behaviorBLeaf = FindLeaf("BehaviorB", ElementItemType.Behavior);

        behaviorALeaf.InclusionState = InclusionState.Explicit;
        componentLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();
        behaviorALeaf.InclusionState.ShouldBe(InclusionState.Explicit);
        behaviorBLeaf.InclusionState.ShouldBe(InclusionState.Explicit);

        componentLeaf.InclusionState = InclusionState.NotIncluded;
        _sut.RecomputeTransitiveDependencies();

        behaviorALeaf.InclusionState.ShouldBe(InclusionState.Explicit);
        behaviorBLeaf.InclusionState.ShouldBe(InclusionState.NotIncluded);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_PopulateItems_ClearsUserExplicitTracking()
    {
        GumProjectSave first = new GumProjectSave();
        first.Behaviors.Add(new BehaviorSave { Name = "First" });

        _sut.InitializeFromProjectForTesting(first);
        ImportTreeNodeViewModel firstLeaf = FindLeaf("First", ElementItemType.Behavior);
        firstLeaf.InclusionState = InclusionState.Explicit;

        // Reload with a different project — user-explicit set should reset
        GumProjectSave second = new GumProjectSave();
        second.Behaviors.Add(new BehaviorSave { Name = "Second" });
        _sut.InitializeFromProjectForTesting(second);

        ImportTreeNodeViewModel secondLeaf = FindLeaf("Second", ElementItemType.Behavior);
        _sut.RecomputeTransitiveDependencies();

        secondLeaf.InclusionState.ShouldBe(InclusionState.NotIncluded);
    }

    // ── standard diff rows (#2779) ────────────────────────────────────────

    [Fact]
    public void RecomputeTransitiveDependencies_DifferingStandard_PopulatesDiffRows()
    {
        // Source Text standard has an extra category; destination Text does not.
        // A component referencing Text should cause the standard to flag as differing,
        // and the corresponding tree node should expose diff rows.
        StandardElementSave sourceText = new StandardElementSave { Name = "Text" };
        sourceText.Categories.Add(new StateSaveCategory { Name = "TextColor" });
        sourceText.States.Add(new StateSave { Name = "Default" });

        StandardElementSave destText = new StandardElementSave { Name = "Text" };
        destText.States.Add(new StateSave { Name = "Default" });

        ComponentSave button = new ComponentSave { Name = "Button" };
        button.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text" });

        GumProjectSave source = new GumProjectSave();
        source.Components.Add(button);
        source.StandardElements.Add(sourceText);

        _projectState.GumProjectSave.StandardElements.Add(destText);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel buttonLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel textStandardLeaf = FindLeaf("Text", ElementItemType.Standard);

        buttonLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();

        textStandardLeaf.HasStandardDiffRows.ShouldBeTrue();
        textStandardLeaf.StandardDiffRows!.ShouldContain(r => r.Kind == "Category added" && r.Summary == "TextColor");
    }

    [Fact]
    public void RecomputeTransitiveDependencies_DifferingStandardUncheckedByUser_IsCheckedAgain()
    {
        // #5340: a differing Standard that a selected component uses is always imported with it.
        // The view disables its check box, and even an uncheck that gets through does not stick.
        StandardElementSave sourceText = new StandardElementSave { Name = "Text" };
        sourceText.Categories.Add(new StateSaveCategory { Name = "TextColor" });
        sourceText.States.Add(new StateSave { Name = "Default" });

        StandardElementSave destText = new StandardElementSave { Name = "Text" };
        destText.States.Add(new StateSave { Name = "Default" });

        ComponentSave button = new ComponentSave { Name = "Button" };
        button.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text" });

        GumProjectSave source = new GumProjectSave();
        source.Components.Add(button);
        source.StandardElements.Add(sourceText);
        _projectState.GumProjectSave.StandardElements.Add(destText);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel buttonLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel textStandardLeaf = FindLeaf("Text", ElementItemType.Standard);

        buttonLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();
        textStandardLeaf.InclusionState.ShouldBe(InclusionState.Explicit);

        textStandardLeaf.InclusionState = InclusionState.NotIncluded;
        _sut.RecomputeTransitiveDependencies();

        textStandardLeaf.InclusionState.ShouldBe(InclusionState.Explicit);
    }

    [Fact]
    public void RecomputeTransitiveDependencies_DifferingStandardUsedBySelectedComponent_IsLockedWithReason()
    {
        // A differing Standard a selected component uses is always imported (#5340); the row
        // says so instead of silently re-checking itself, and frees up once nothing needs it.
        StandardElementSave sourceText = new StandardElementSave { Name = "Text" };
        sourceText.Categories.Add(new StateSaveCategory { Name = "TextColor" });
        sourceText.States.Add(new StateSave { Name = "Default" });

        StandardElementSave destText = new StandardElementSave { Name = "Text" };
        destText.States.Add(new StateSave { Name = "Default" });

        ComponentSave button = new ComponentSave { Name = "Button" };
        button.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text" });

        GumProjectSave source = new GumProjectSave();
        source.Components.Add(button);
        source.StandardElements.Add(sourceText);
        _projectState.GumProjectSave.StandardElements.Add(destText);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel buttonLeaf = FindLeaf("Button", ElementItemType.Component);
        ImportTreeNodeViewModel textStandardLeaf = FindLeaf("Text", ElementItemType.Standard);
        textStandardLeaf.IsCheckable.ShouldBeTrue();

        buttonLeaf.InclusionState = InclusionState.Explicit;
        _sut.RecomputeTransitiveDependencies();

        textStandardLeaf.IsCheckable.ShouldBeFalse();
        textStandardLeaf.RequiredReason.ShouldNotBeNull();
        textStandardLeaf.RequiredReason.ShouldContain("Used by Button");

        buttonLeaf.InclusionState = InclusionState.NotIncluded;
        _sut.RecomputeTransitiveDependencies();

        textStandardLeaf.IsCheckable.ShouldBeTrue();
        textStandardLeaf.RequiredReason.ShouldBeNull();
    }

    [Fact]
    public void RecomputeTransitiveDependencies_StandardMatchingDestination_HasNoDiffRows()
    {
        // Identical source and destination standard — nothing to diff, no expander.
        StandardElementSave sourceText = new StandardElementSave { Name = "Text" };
        sourceText.States.Add(new StateSave { Name = "Default" });

        StandardElementSave destText = new StandardElementSave { Name = "Text" };
        destText.States.Add(new StateSave { Name = "Default" });

        GumProjectSave source = new GumProjectSave();
        source.StandardElements.Add(sourceText);
        _projectState.GumProjectSave.StandardElements.Add(destText);

        _sut.InitializeFromProjectForTesting(source);
        ImportTreeNodeViewModel textStandardLeaf = FindLeaf("Text", ElementItemType.Standard);

        _sut.RecomputeTransitiveDependencies();

        textStandardLeaf.HasStandardDiffRows.ShouldBeFalse();
        textStandardLeaf.StandardDiffRows.ShouldBeNull();
    }

    // ── browse command (#3263) ────────────────────────────────────────────

    [Fact]
    public async Task BrowseCommand_Cancelled_LeavesSourcePathUnchangedAndDoesNotLoad()
    {
        _dialogService.OpenFileStub = _ => null;

        await _sut.BrowseCommand.ExecuteAsync(null);

        _dialogService.OpenFileCallCount.ShouldBe(1);
        _sut.SourcePath.ShouldBeEmpty();
        _sut.ErrorMessage.ShouldBeNull();
        _sut.IsPreviewLoaded.ShouldBeFalse();
    }

    [Fact]
    public async Task BrowseCommand_FileChosen_SetsSourcePathAndAttemptsLoad()
    {
        // A path the user "picks" that is guaranteed not to exist, so the chained load
        // deterministically fails (no real .gumx required).
        string chosenPath = Path.Combine(
            Path.GetTempPath(), "GumImportBrowseTest_" + Guid.NewGuid().ToString("N") + ".gumx");
        _dialogService.OpenFileStub = _ => new List<string> { chosenPath };

        await _sut.BrowseCommand.ExecuteAsync(null);

        _dialogService.OpenFileCallCount.ShouldBe(1);
        _dialogService.LastOpenFileOptions.ShouldNotBeNull();
        _dialogService.LastOpenFileOptions!.Title.ShouldBe("Open Gum Project");
        _dialogService.LastOpenFileOptions.Filter.ShouldContain("*.gumx");

        _sut.SourcePath.ShouldBe(chosenPath);
        // The browse flow chains into LoadPreviewCommand; the chosen file does not exist,
        // so the load surfaces an error — proof the load was attempted, not skipped.
        _sut.ErrorMessage.ShouldNotBeNullOrEmpty();
    }

    // ── version gate (#5977) ──────────────────────────────────────────────

    [Theory]
    [InlineData(5, 3, true)]
    [InlineData(3, 3, false)]
    [InlineData(3, 5, false)]
    public async Task LoadPreview_RefusesSourceNewerThanDestination_BeforeShowingItems(
        int sourceVersion, int destinationVersion, bool shouldRefuse)
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportVersionGate_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            GumProjectSave source = new GumProjectSave { Version = sourceVersion };
            source.Behaviors.Add(new BehaviorSave { Name = "MyBehavior" });
            string sourcePath = Path.Combine(sourceDir, "Source.gumx");
            source.Save(sourcePath, saveElements: true);
            _projectState.GumProjectSave.Version = destinationVersion;
            _sut.SourcePath = sourcePath;

            await _sut.LoadPreviewCommand.ExecuteAsync(null);

            _sut.IsPreviewLoaded.ShouldBe(!shouldRefuse);
            if (shouldRefuse)
            {
                _sut.ErrorMessage.ShouldNotBeNull().ShouldContain("upgrading-file-gumx-version");
                _sut.RootNodes.ShouldBeEmpty();
            }
            else
            {
                _sut.ErrorMessage.ShouldBeNull();
            }
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    [Fact]
    public void OnAffirmative_ShowsTheVersionRejection_WhenTheServiceRefusesTheImport()
    {
        // The destination can change version between loading the preview and clicking Import.
        GumProjectSave source = new GumProjectSave { Version = 5 };
        source.Behaviors.Add(new BehaviorSave { Name = "MyBehavior" });
        _sut.InitializeFromProjectForTesting(source);
        FindLeaf("MyBehavior", ElementItemType.Behavior).InclusionState = InclusionState.Explicit;
        _projectState.GumProjectSave.Version = 3;

        _sut.OnAffirmative();

        _sut.ErrorMessage.ShouldNotBeNull().ShouldContain("upgrading-file-gumx-version");
    }

    // ── fixed source (Add Forms "Pick what to import") ────────────────────

    private static string WriteSourceProject(string directory)
    {
        GumProjectSave source = new GumProjectSave { Version = 3 };
        source.BehaviorReferences.Add(new BehaviorReference { Name = "ButtonBehavior" });
        source.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });
        source.StandardElementReferences.Add(new ElementReference { Name = "Text", ElementType = ElementType.Standard });
        source.StandardElements.Add(new StandardElementSave
        {
            Name = "Text",
            States = new List<StateSave> { new StateSave { Name = "Default", Variables = new List<VariableSave>() } }
        });
        string path = Path.Combine(directory, "GumProject.gumx");
        source.Save(path, saveElements: true);
        return path;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseFixedSourceAsync_LoadsThePreviewWithoutASubfolder_AndShowsStandardsOnlyWhenAsked(bool includeStandards)
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportFixed_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProject(sourceDir);
            _projectState.GumProjectSave.Version = 5;

            await _sut.UseFixedSourceAsync(new FixedImportSource(path, "Add Forms: Neon", includeStandards, BeforeImport: null));

            _sut.IsPreviewLoaded.ShouldBeTrue();
            _sut.IsSourceEditable.ShouldBeFalse();
            _sut.Title.ShouldBe("Add Forms: Neon");
            _sut.DestinationSubfolder.ShouldBe("");
            _sut.RootNodes.Any(n => n.DisplayName == "Behaviors").ShouldBeTrue();
            _sut.RootNodes.Any(n => n.DisplayName == "Standards").ShouldBe(includeStandards);
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    private static string WriteSourceProjectWithElements(string directory)
    {
        GumProjectSave source = new GumProjectSave { Version = 3 };
        foreach (string name in new[] { "Fresh", "Changed", "Same" })
        {
            source.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
            source.Components.Add(new ComponentSave { Name = name });
        }
        source.ScreenReferences.Add(new ElementReference { Name = "Demo", ElementType = ElementType.Screen });
        source.Screens.Add(new ScreenSave { Name = "Demo" });
        source.BehaviorReferences.Add(new BehaviorReference { Name = "ButtonBehavior" });
        source.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });
        string path = Path.Combine(directory, "GumProject.gumx");
        source.Save(path, saveElements: true);
        return path;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseFixedSourceAsync_MarksItemsTheProjectHas_AndChecksOnlyTheNewOnes(bool preselectScreens)
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportFixed_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProjectWithElements(sourceDir);
            _projectState.GumProjectSave.Version = 5;
            RecordingImportService importService = new RecordingImportService
            {
                Status = new ImportDestinationStatus(
                    new HashSet<ImportItemKey> { new ImportItemKey(ElementItemType.Component, "Changed") },
                    new HashSet<ImportItemKey> { new ImportItemKey(ElementItemType.Component, "Same") }),
            };
            ImportFromGumxViewModel viewModel = new ImportFromGumxViewModel(
                new GumxSourceService(), new GumxDependencyResolver(), importService, _projectState,
                _dialogService, new SynchronousDispatcher(), new ImportVersionGate());

            await viewModel.UseFixedSourceAsync(new FixedImportSource(
                path, "Add Forms: Neon", IncludeStandards: false, BeforeImport: null, PreselectScreens: preselectScreens));

            ImportTreeNodeViewModel Leaf(string name, ElementItemType type) =>
                FindLeaf(viewModel, name, type);
            Leaf("Fresh", ElementItemType.Component).IsChecked.ShouldBe(true);
            Leaf("Fresh", ElementItemType.Component).StatusNote.ShouldBeNull();
            Leaf("Changed", ElementItemType.Component).IsChecked.ShouldBe(false);
            Leaf("Changed", ElementItemType.Component).StatusNote.ShouldNotBeNull().ShouldContain("differs");
            Leaf("Same", ElementItemType.Component).IsChecked.ShouldBe(false);
            Leaf("Same", ElementItemType.Component).StatusNote.ShouldNotBeNull().ShouldContain("already in your project");
            Leaf("ButtonBehavior", ElementItemType.Behavior).IsChecked.ShouldBe(true);
            Leaf("Demo", ElementItemType.Screen).IsChecked.ShouldBe(preselectScreens);
            viewModel.StatusHint.ShouldNotBeNull().ShouldContain("differs");
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    [Fact]
    public async Task UseFixedSourceAsync_HasNoHint_WhenNothingDiffers()
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportFixed_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProjectWithElements(sourceDir);
            _projectState.GumProjectSave.Version = 5;
            ImportFromGumxViewModel viewModel = new ImportFromGumxViewModel(
                new GumxSourceService(), new GumxDependencyResolver(), new RecordingImportService(), _projectState,
                _dialogService, new SynchronousDispatcher(), new ImportVersionGate());

            await viewModel.UseFixedSourceAsync(new FixedImportSource(path, "Add Forms: Neon", false, null));

            viewModel.StatusHint.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    private static ImportTreeNodeViewModel FindLeaf(ImportFromGumxViewModel viewModel, string fullName, ElementItemType elementType)
    {
        foreach (ImportTreeNodeViewModel root in viewModel.RootNodes)
        {
            ImportTreeNodeViewModel? found = FindLeafRecursive(root, fullName, elementType);
            if (found != null) { return found; }
        }
        throw new InvalidOperationException($"Leaf not found: {fullName} ({elementType})");
    }

    [Fact]
    public async Task OnAffirmative_PassesTheFixedSourcesHookToTheImportAndMarksTheImportDone()
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportFixed_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProject(sourceDir);
            _projectState.GumProjectSave.Version = 5;
            RecordingImportService importService = new RecordingImportService();
            ImportFromGumxViewModel viewModel = new ImportFromGumxViewModel(
                new GumxSourceService(), new GumxDependencyResolver(), importService, _projectState,
                _dialogService, new SynchronousDispatcher(), new ImportVersionGate());
            Action hook = () => { };
            await viewModel.UseFixedSourceAsync(new FixedImportSource(path, "Add Forms: Neon", false, hook));
            viewModel.RootNodes.First(n => n.DisplayName == "Behaviors").Children[0].InclusionState = InclusionState.Explicit;

            viewModel.WasImported.ShouldBeFalse();
            viewModel.OnAffirmative();

            importService.LastBeforeImport.ShouldBeSameAs(hook);
            viewModel.WasImported.ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    [Fact]
    public async Task OnAffirmative_ListsAtMostFiveSkippedItems_WhenManyWereSkipped()
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportCap_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProject(sourceDir);
            _projectState.GumProjectSave.Version = 5;
            RecordingImportService importService = new RecordingImportService();
            for (int i = 0; i < 30; i++)
            {
                importService.Result.AddSkipped("Item" + i, "texture missing");
            }
            ImportFromGumxViewModel viewModel = new ImportFromGumxViewModel(
                new GumxSourceService(), new GumxDependencyResolver(), importService, _projectState,
                _dialogService, new SynchronousDispatcher(), new ImportVersionGate());
            await viewModel.UseFixedSourceAsync(new FixedImportSource(path, "Add Forms: Neon", false, () => { }));
            viewModel.RootNodes.First(n => n.DisplayName == "Behaviors").Children[0].InclusionState = InclusionState.Explicit;

            viewModel.OnAffirmative();

            string[] lines = viewModel.WarningMessage!.Split('\n');
            lines.Length.ShouldBe(7);
            lines[0].ShouldBe("30 item(s) were not imported:");
            lines[1].ShouldBe("Item0: texture missing");
            lines[6].ShouldBe("(and 25 more)");
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    [Fact]
    public async Task OnAffirmative_WhenTheUserKeepsTheirUnsavedChanges_StaysOpenWithWhatWasPicked()
    {
        string sourceDir = Path.Combine(Path.GetTempPath(), "GumImportCanceled_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        try
        {
            string path = WriteSourceProject(sourceDir);
            _projectState.GumProjectSave.Version = 5;
            RecordingImportService importService = new RecordingImportService { Result = new ImportResult { WasCanceled = true } };
            ImportFromGumxViewModel viewModel = new ImportFromGumxViewModel(
                new GumxSourceService(), new GumxDependencyResolver(), importService, _projectState,
                _dialogService, new SynchronousDispatcher(), new ImportVersionGate());
            await viewModel.UseFixedSourceAsync(new FixedImportSource(path, "Add Forms: Neon", false, () => { }));
            ImportTreeNodeViewModel behavior = viewModel.RootNodes.First(n => n.DisplayName == "Behaviors").Children[0];
            behavior.InclusionState = InclusionState.Explicit;
            bool isClosed = false;
            viewModel.RequestClose += (_, _) => isClosed = true;

            viewModel.OnAffirmative();

            isClosed.ShouldBeFalse();
            viewModel.WasImported.ShouldBeFalse();
            behavior.InclusionState.ShouldBe(InclusionState.Explicit);
            viewModel.CanExecuteAffirmative().ShouldBeTrue("Import can be pressed again");

            importService.Result = new ImportResult();
            viewModel.OnAffirmative();

            viewModel.WasImported.ShouldBeTrue();
            isClosed.ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    // ── conflict-resolution dialog (#2644) ────────────────────────────────

    [Fact]
    public void PromptConflictResolution_OffersSkipAndOverwriteAndAllowsCancel()
    {
        ConflictResolution? captured = null;
        _dialogService.ChoiceDialogStub = vm =>
        {
            // Validate the options surfaced to the user — Skip and Overwrite, plus a Cancel path.
            vm.OptionValues.Count.ShouldBe(2);
            vm.OptionValues.ShouldContain("Skip Existing");
            vm.OptionValues.ShouldContain("Overwrite All");
            vm.CanCancel.ShouldBeTrue();
            // Don't pick anything → SelectedValue is left as the default first option ("Skip Existing").
            // To simulate "Cancel", clear the selection.
            vm.SelectedValue = null;
        };

        captured = _sut.PromptConflictResolution(new[] { "Behaviors/Clickable", "Components/Button" });

        _dialogService.ShowChoiceCallCount.ShouldBe(1);
        captured.ShouldBeNull();
    }

    [Fact]
    public void PromptConflictResolution_UserPicksSkip_ReturnsSkip()
    {
        _dialogService.ChoiceDialogStub = vm => vm.SelectedValue = "Skip Existing";

        ConflictResolution? result = _sut.PromptConflictResolution(new[] { "Behaviors/Clickable" });

        result.ShouldBe(ConflictResolution.Skip);
    }

    [Fact]
    public void PromptConflictResolution_UserPicksOverwrite_ReturnsOverwrite()
    {
        _dialogService.ChoiceDialogStub = vm => vm.SelectedValue = "Overwrite All";

        ConflictResolution? result = _sut.PromptConflictResolution(new[] { "Components/Button" });

        result.ShouldBe(ConflictResolution.Overwrite);
    }

    private ImportTreeNodeViewModel FindLeaf(string fullName, ElementItemType elementType)
    {
        foreach (ImportTreeNodeViewModel root in _sut.RootNodes)
        {
            ImportTreeNodeViewModel? found = FindLeafRecursive(root, fullName, elementType);
            if (found != null) { return found; }
        }
        throw new InvalidOperationException($"Leaf not found: {fullName} ({elementType})");
    }

    private static ImportTreeNodeViewModel? FindLeafRecursive(
        ImportTreeNodeViewModel node, string fullName, ElementItemType elementType)
    {
        if (node.IsLeaf && node.ElementType == elementType && node.FullName == fullName)
        {
            return node;
        }
        foreach (ImportTreeNodeViewModel child in node.Children)
        {
            ImportTreeNodeViewModel? hit = FindLeafRecursive(child, fullName, elementType);
            if (hit != null) { return hit; }
        }
        return null;
    }

    // ── fakes ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs posted/invoked work immediately instead of marshalling to a real UI thread. The
    /// dependency-recompute pass this drives is idempotent and pull-based, so running it eagerly
    /// on every checkbox toggle (rather than the real dispatcher's deferred/coalesced timing)
    /// still converges to the same final state the tests assert on.
    /// </summary>
    private class SynchronousDispatcher : IDispatcher
    {
        public void Invoke(Action action) => action();
        public void Post(Action action) => action();
    }

    /// <summary>
    /// Records the last <see cref="Show{T}(Action{T}?, out T)"/> invocation. The IDialogService
    /// extension <c>ShowChoices&lt;T&gt;</c> resolves a <see cref="ChoiceDialogViewModel"/> via this
    /// method, so capturing here is enough to verify the conflict-resolution flow.
    /// </summary>
    private class FakeDialogService : IDialogService
    {
        public Action<ChoiceDialogViewModel>? ChoiceDialogStub { get; set; }
        public ChoiceDialogViewModel? LastChoiceDialog { get; private set; }
        public int ShowChoiceCallCount { get; private set; }

        public Func<OpenFileDialogOptions?, List<string>?>? OpenFileStub { get; set; }
        public OpenFileDialogOptions? LastOpenFileOptions { get; private set; }
        public int OpenFileCallCount { get; private set; }

        public MessageDialogResult ShowMessage(string message, string? title = null, MessageDialogStyle? style = null)
            => MessageDialogResult.Canceled;
        public bool Show<T>(T dialogViewModel) where T : DialogViewModel => false;
        public bool Show<T>(Action<T>? initializer, out T viewModel) where T : DialogViewModel
        {
            // Hand-roll a ChoiceDialogViewModel since the test bypasses DI.
            if (typeof(T) == typeof(ChoiceDialogViewModel))
            {
                ChoiceDialogViewModel choice = new ChoiceDialogViewModel();
                initializer?.Invoke((T)(object)choice);
                ChoiceDialogStub?.Invoke(choice);
                LastChoiceDialog = choice;
                ShowChoiceCallCount++;
                viewModel = (T)(object)choice;
                return false;
            }
            viewModel = null!;
            return false;
        }
        public string? GetUserString(string message, string? title = null, GetUserStringOptions? options = null) => null;
        public List<string>? OpenFile(OpenFileDialogOptions? options = null)
        {
            LastOpenFileOptions = options;
            OpenFileCallCount++;
            return OpenFileStub?.Invoke(options);
        }
        public string? SaveFile(SaveFileDialogOptions? options = null) => null;
        public string? OpenFolder(OpenFolderDialogOptions? options = null) => null;
    }

    private class RecordingImportService : IGumxImportService
    {
        public Action? LastBeforeImport { get; private set; }

        public ImportDestinationStatus Status { get; set; } = ImportDestinationStatus.None;

        public ImportResult Result { get; set; } = new ImportResult();

        public ImportDestinationStatus GetDestinationStatus(GumProjectSave source, string destinationSubfolder) => Status;

        public Task<ImportResult> ImportAsync(
            ImportSelections selections,
            GumProjectSave source,
            string sourceBase,
            string destinationSubfolder,
            ConflictResolution conflictResolution = ConflictResolution.Cancel,
            Action? beforeImport = null,
            bool replaceStandardAnimations = true)
        {
            LastBeforeImport = beforeImport;
            return Task.FromResult(Result);
        }
    }

    private class FakeImportLogic : IImportLogic
    {
        public ComponentSave? ImportComponent(FilePath filePath, string? desiredDirectory = null, bool saveProject = true)
            => new ComponentSave();
        public ComponentSave? ImportComponent(ComponentSave component, bool saveProject = true)
            => component;
        public ScreenSave? ImportScreen(FilePath filePath, string? desiredDirectory = null, bool saveProject = true)
            => new ScreenSave();
        public ScreenSave? ImportScreen(ScreenSave screen, bool saveProject = true)
            => screen;
        public BehaviorSave ImportBehavior(FilePath filePath, string? desiredDirectory = null, bool saveProject = false)
            => new BehaviorSave();
    }

    private class FakeProjectState : IProjectState
    {
        public FakeProjectState()
        {
            GumProjectSave = new GumProjectSave();
        }

        public GumProjectSave GumProjectSave { get; }
        public bool EffectiveUseStandardsPalette => true;
        public byte OutlineColorR => 255;
        public byte OutlineColorG => 255;
        public byte OutlineColorB => 255;
        public string? ProjectDirectory => null;
        public FilePath ComponentFilePath => new FilePath(string.Empty);
        public FilePath ScreenFilePath => new FilePath(string.Empty);
        public FilePath BehaviorFilePath => new FilePath(string.Empty);
        public bool NeedsToSaveProject => false;
    }

    private class FakeFileCommands : IFileCommands
    {
#pragma warning disable CS0067 // event unused — only here to satisfy the interface contract for these tests
        public event Action? LocalizationLoaded;
#pragma warning restore CS0067
        public FilePath? ProjectDirectory => null;
        public bool TryAutoSaveProject(bool forceSaveContainedElements = false) => false;
        public Task ReloadSavedProjectAsync() => Task.CompletedTask;
        public Task LoadProjectAsync(string fileName) => Task.CompletedTask;
        public void DeleteDirectory(FilePath filePath) { }
        public void ClearDirectoryContents(FilePath filePath) { }
        public void MoveToRecycleBin(FilePath filePath) { }
        public void MoveToRecycleBin(IReadOnlyList<FilePath> filePaths) { }
        public System.IDisposable RecordRecyclesForUndo() => new Gum.Undo.UndoLock(() => { });
        public System.IDisposable CollectRecycles(System.Collections.Generic.ICollection<Gum.Undo.ProjectUndoChange> recycled, System.Func<ToolsUtilities.FilePath, bool> leaveInPlace) => new Gum.Undo.UndoLock(() => { });
        public string[] GetFiles(string path) => Array.Empty<string>();
        public string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => Array.Empty<string>();
        public string ReadAllText(string path) => string.Empty;
        public void MoveDirectory(string source, string destination) { }
        public void SaveEmbeddedResource(Assembly assembly, string resourceName, string targetFileName) { }
        public void TryAutoSaveCurrentObject() { }
        public void TryAutoSaveCurrentElement() { }
        public void TryAutoSaveElement(ElementSave elementSave) { }
        public IDisposable BeginAutoSaveBatch() => throw new NotImplementedException();
        public void TryAutoSaveBehavior(BehaviorSave behavior) { }
        public void TryAutoSaveObject(object objectToSave) { }
        public Task NewProjectAsync() => Task.CompletedTask;
        public Task CloseProjectAsync() => Task.CompletedTask;
        public void ForceSaveProject(bool forceSaveContainedElements = false) { }
        public void SaveAll() { }
        public bool ConfirmDiscardUnsavedChanges() => true;
        public bool SaveUnsavedChangesBefore(string actionName) => true;
        public void ForceSaveElement(ElementSave element) { }
        public FilePath GetFullFileName(ElementSave element) => new FilePath(string.Empty);
        public void LoadLocalizationFile() { }
        public FilePath GetFullPathXmlFile(BehaviorSave behaviorSave) => new FilePath(string.Empty);
        public FilePath? GetFullPathXmlFile(ElementSave element, string elementName) => new FilePath(string.Empty);
        public void SaveGeneralSettings() { }
        public void SaveIfDiffers(FilePath filePath, string contents) { }
    }
}
