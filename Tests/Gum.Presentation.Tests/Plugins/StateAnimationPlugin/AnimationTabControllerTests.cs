using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Shouldly;
using StateAnimationPlugin;
using StateAnimationPlugin.Managers;
using StateAnimationPlugin.ViewModels;

namespace Gum.Presentation.Tests.Plugins.StateAnimationPlugin;

/// <summary>
/// The controller behind the Animations tab, over the view model it swaps in per selected element.
/// </summary>
public class AnimationTabControllerTests
{
    [Fact]
    public void HandleVariableSet_IntermediateTick_WaitsForTheFullCommitToRefreshPreviewStates()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedElement).Returns(button);
        AnimationTabController controller = CreateController(selectedState.Object);
        controller.CreateInitialViewModel();

        controller.HandleVariableSet(button, save2: null, arg3: "X", arg4: 0f, isFullCommit: false);

        selectedState.VerifyGet(state => state.SelectedStateSave, Times.Never);

        controller.HandleVariableSet(button, save2: null, arg3: "X", arg4: 0f, isFullCommit: true);

        selectedState.VerifyGet(state => state.SelectedStateSave, Times.Once);
    }

    [Fact]
    public void RefreshViewModel_ForAnotherElement_StopsTheReplacedViewModelsPlayback()
    {
        // Each element gets its own view model with its own timer; a replaced one that kept
        // playing would tick forever with nothing on screen to stop it.
        ComponentSave button = new ComponentSave { Name = "Button" };
        ComponentSave other = new ComponentSave { Name = "Other" };
        ElementSave? selected = button;
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedElement).Returns(() => selected);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/project/Project.gumx" });
        Dictionary<ElementSave, Mock<IUiTimer>> timers = new Dictionary<ElementSave, Mock<IUiTimer>>();
        Mock<IAnimationCollectionViewModelManager> collectionManager = new Mock<IAnimationCollectionViewModelManager>();
        collectionManager.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(AnimationSaveResult.Saved);
        collectionManager.Setup(manager => manager.GetAnimationCollectionViewModel(It.IsAny<ElementSave?>()))
            .Returns((ElementSave? element) =>
            {
                Mock<IUiTimer> timer = new Mock<IUiTimer>();
                timers[element!] = timer;
                ElementAnimationsViewModel viewModel = CreateViewModel(selectedState.Object, timer.Object);
                viewModel.Element = element!;
                return viewModel;
            });
        AnimationTabController controller = new AnimationTabController(
            selectedState.Object,
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            projectState.Object,
            collectionManager.Object,
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>()));
        controller.CreateInitialViewModel();
        controller.RefreshViewModel();
        ElementAnimationsViewModel buttonTab = controller.ViewModel!;
        AnimationViewModel walk = new AnimationViewModel(selectedState.Object, Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        buttonTab.Animations.Add(walk);
        buttonTab.SelectedAnimation = walk;
        buttonTab.IsPlaying = true;

        selected = other;
        controller.RefreshViewModel();

        controller.ViewModel.ShouldNotBeSameAs(buttonTab);
        buttonTab.IsPlaying.ShouldBeFalse();
        timers[button].Verify(timer => timer.Stop(), Times.Once);
    }

    [Fact]
    public void HandleInstanceDelete_DropsKeyframesPlayingTheInstancesAnimations_AndSaves()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        InstanceSave label = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = button };
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedElement).Returns(button);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/project/Project.gumx" });
        ElementAnimationsViewModel buttonTab = CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>());
        buttonTab.Element = button;
        AnimationViewModel show = new AnimationViewModel(selectedState.Object, Mock.Of<IWireframeObjectManager>()) { Name = "Show" };
        show.Keyframes.Add(new AnimatedKeyframeViewModel { AnimationName = "Label.FadeIn", Time = 0 });
        show.Keyframes.Add(new AnimatedKeyframeViewModel { AnimationName = "Labeled.FadeIn", Time = 1 });
        show.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Hidden", Time = 2 });
        buttonTab.Animations.Add(show);
        Mock<IAnimationCollectionViewModelManager> collectionManager = new Mock<IAnimationCollectionViewModelManager>();
        collectionManager.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(AnimationSaveResult.Saved);
        collectionManager.Setup(manager => manager.GetAnimationCollectionViewModel(button)).Returns(buttonTab);
        AnimationTabController controller = new AnimationTabController(
            selectedState.Object,
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            projectState.Object,
            collectionManager.Object,
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>()));

        controller.RefreshViewModel();

        controller.RemoveKeyframesPlaying(button, "Label");

        show.Keyframes.Select(keyframe => keyframe.AnimationName ?? keyframe.StateName)
            .ShouldBe(new[] { "Labeled.FadeIn", "Hidden" });
        collectionManager.Verify(manager => manager.Save(buttonTab), Times.AtLeastOnce);
    }

    [Fact]
    public void RefreshViewModel_ValidatingKeyframes_DoesNotSaveTheAnimationsOrRequestAnErrorRecheck()
    {
        // Selecting an element re-validates its keyframes, which flips the derived HasBrokenKeyframe
        // flag. That is display state, not an edit: saving the .ganx and re-running the whole error
        // check once per animation made selecting a screen with animations take seconds (#7592).
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default" });
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedElement).Returns(button);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(new GumProjectSave { FullFileName = "/project/Project.gumx" });
        ElementAnimationsViewModel buttonTab = CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>());
        buttonTab.Element = button;
        AnimationViewModel show = new AnimationViewModel(selectedState.Object, Mock.Of<IWireframeObjectManager>()) { Name = "Show" };
        show.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Default", Time = 0 });
        buttonTab.Animations.Add(show);
        Mock<IAnimationCollectionViewModelManager> collectionManager = new Mock<IAnimationCollectionViewModelManager>();
        collectionManager.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(AnimationSaveResult.Saved);
        collectionManager.Setup(manager => manager.GetAnimationCollectionViewModel(button)).Returns(buttonTab);
        AnimationTabController controller = new AnimationTabController(
            selectedState.Object,
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            projectState.Object,
            collectionManager.Object,
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>()));
        int dataSavedCount = 0;
        controller.DataSaved += () => dataSavedCount++;

        controller.RefreshViewModel();

        show.Keyframes.Single().HasValidState.ShouldBeTrue();
        collectionManager.Verify(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>()), Times.Never);
        dataSavedCount.ShouldBe(0);
    }

    /// <summary>
    /// A property that only drives how the tab looks is not an edit: it must never save the .ganx, take an undo
    /// step or request an error check, or every selection would do all three per animation (#7592, #7591).
    /// </summary>
    [Theory]
    [InlineData(typeof(AnimationViewModel), nameof(AnimationViewModel.HasBrokenKeyframe))]
    [InlineData(typeof(AnimationViewModel), nameof(AnimationViewModel.CategoryColorName))]
    [InlineData(typeof(AnimationViewModel), nameof(AnimationViewModel.Length))]
    [InlineData(typeof(AnimationViewModel), nameof(AnimationViewModel.SelectedKeyframe))]
    [InlineData(typeof(AnimatedKeyframeViewModel), nameof(AnimatedKeyframeViewModel.CategoryColorName))]
    [InlineData(typeof(AnimatedKeyframeViewModel), nameof(AnimatedKeyframeViewModel.HasValidState))]
    [InlineData(typeof(AnimatedKeyframeViewModel), nameof(AnimatedKeyframeViewModel.IsTimelineVisualHovered))]
    public void HandleDataChange_ADisplayOnlyProperty_NeverSavesOrRequestsACheck(Type senderType, string propertyName)
    {
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        Mock<IAnimationCollectionViewModelManager> collectionManager = new Mock<IAnimationCollectionViewModelManager>();
        collectionManager.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(AnimationSaveResult.Saved);
        AnimationTabController controller = new AnimationTabController(
            selectedState.Object,
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IProjectState>(),
            collectionManager.Object,
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(selectedState.Object, Mock.Of<IUiTimer>()));
        controller.CreateInitialViewModel();
        object sender = senderType == typeof(AnimationViewModel)
            ? new AnimationViewModel(selectedState.Object, Mock.Of<IWireframeObjectManager>())
            : new AnimatedKeyframeViewModel();
        int dataSavedCount = 0;
        controller.DataSaved += () => dataSavedCount++;

        controller.HandleDataChange(sender, new System.ComponentModel.PropertyChangedEventArgs(propertyName));

        collectionManager.Verify(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>()), Times.Never);
        dataSavedCount.ShouldBe(0);
    }

    [Fact]
    public void RemoveKeyframesPlaying_ElementNotInTheTab_DropsItsKeyframesFromItsFile()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        ElementAnimationsSave animations = new ElementAnimationsSave();
        AnimationSave show = new AnimationSave { Name = "Show" };
        show.Animations.Add(new AnimationReferenceSave { Name = "Label.FadeIn" });
        show.Animations.Add(new AnimationReferenceSave { Name = "Caption.FadeIn" });
        animations.Animations.Add(show);
        Mock<IAnimationCollectionViewModelManager> collectionManager = new Mock<IAnimationCollectionViewModelManager>();
        collectionManager.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(AnimationSaveResult.Saved);
        collectionManager.Setup(manager => manager.GetElementAnimationsSave(button)).Returns(animations);
        AnimationTabController controller = new AnimationTabController(
            Mock.Of<ISelectedState>(),
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IProjectState>(),
            collectionManager.Object,
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(Mock.Of<ISelectedState>(), Mock.Of<IUiTimer>()));

        controller.RemoveKeyframesPlaying(button, "Label");

        collectionManager.Verify(manager => manager.SaveElementAnimations(button,
            It.Is<ElementAnimationsSave>(save => save.Animations.Single().Animations.Single().Name == "Caption.FadeIn"), true), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToggleLoop_RedrawsThePreviewOnlyWhileOneIsShown(bool isPreviewShown)
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedElement).Returns(button);
        selectedState.SetupProperty(state => state.CustomCurrentStateSave);
        AnimationTabController controller = CreateController(selectedState.Object);
        controller.CreateInitialViewModel();
        AnimationViewModel walk = new AnimationViewModel(selectedState.Object, Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        controller.ViewModel!.Animations.Add(walk);
        controller.ViewModel.SelectedAnimation = walk;
        StateSave? shown = isPreviewShown ? new StateSave() : null;
        selectedState.Object.CustomCurrentStateSave = shown;
        walk.PropertyChanged += controller.HandleDataChange;

        walk.ToggleLoop();

        if (isPreviewShown)
        {
            selectedState.Object.CustomCurrentStateSave.ShouldNotBeNull();
            selectedState.Object.CustomCurrentStateSave.ShouldNotBeSameAs(shown);
        }
        else
        {
            selectedState.Object.CustomCurrentStateSave.ShouldBeNull();
        }
    }

    private static AnimationTabController CreateController(ISelectedState selectedState) =>
        new AnimationTabController(
            selectedState,
            Mock.Of<IUndoManager>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IProjectState>(),
            Mock.Of<IAnimationCollectionViewModelManager>(),
            Mock.Of<IRenameManager>(),
            Mock.Of<IDuplicateService>(),
            Mock.Of<IAnimationFilePathService>(),
            () => CreateViewModel(selectedState, Mock.Of<IUiTimer>()));

    private static ElementAnimationsViewModel CreateViewModel(ISelectedState selectedState, IUiTimer timer) =>
        new ElementAnimationsViewModel(
            Mock.Of<INameVerifier>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IAnimationCollectionViewModelManager>(),
            Mock.Of<IRenameManager>(),
            selectedState,
            Mock.Of<IWireframeObjectManager>(),
            Mock.Of<IOutputManager>(),
            Mock.Of<IAnimationFilePathService>(),
            Mock.Of<Gum.Undo.IUndoManager>(),
            timer);
}
