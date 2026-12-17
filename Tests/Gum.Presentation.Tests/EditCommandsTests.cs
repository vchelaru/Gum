using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Moq.AutoMock;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

public class EditCommandsTests : BaseTestClass
{
    private readonly AutoMocker _mocker;
    private readonly EditCommands _editCommands;
    private readonly Mock<IDialogService> _dialogService;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IProjectManager> _projectManager;
    private readonly Mock<IReferenceFinder> _referenceFinder;
    private readonly GumProjectSave _gumProject;

    public EditCommandsTests()
    {
        _mocker = new AutoMocker();

        _dialogService = _mocker.GetMock<IDialogService>();
        _fileCommands = _mocker.GetMock<IFileCommands>();
        _projectManager = _mocker.GetMock<IProjectManager>();
        _referenceFinder = _mocker.GetMock<IReferenceFinder>();

        _gumProject = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = _gumProject;
        _projectManager.Setup(m => m.GumProjectSave).Returns(_gumProject);

        // Default: GetFullPathXmlFile returns a non-existent path so no file deletion occurs
        _fileCommands
            .Setup(f => f.GetFullPathXmlFile(It.IsAny<BehaviorSave>()))
            .Returns(new FilePath("C:/nonexistent/test.behx"));

        // Default: no element references to the behavior
        _referenceFinder
            .Setup(r => r.GetReferencesToBehavior(It.IsAny<BehaviorSave>(), It.IsAny<string>()))
            .Returns(new BehaviorReferences());

        _mocker.Use<Gum.ProjectServices.Editing.IStateRemovalLogic>(new Gum.ProjectServices.Editing.StateRemovalLogic(
            _referenceFinder.Object, new Gum.ProjectServices.Editing.ObjectFinderProjectProvider()));
        _editCommands = _mocker.CreateInstance<EditCommands>();
    }

    [Theory]
    [InlineData(nameof(EditCommands.ShowAddScreenDialog), "adding a screen")]
    [InlineData(nameof(EditCommands.ShowAddComponentDialog), "adding a component")]
    [InlineData(nameof(EditCommands.ShowAddFolderDialog), "adding a folder")]
    [InlineData(nameof(EditCommands.AddBehavior), "adding a behavior")]
    public void AddActions_ShowSaveFirstMessageInsteadOfPrompting_WhenProjectIsUnsaved(string methodName, string action)
    {
        _mocker.GetMock<IProjectState>().Setup(p => p.NeedsToSaveProject).Returns(true);

        typeof(EditCommands).GetMethod(methodName)!.Invoke(_editCommands, null);

        _dialogService.Verify(d => d.ShowMessage($"You must first save the project before {action}", null, null), Times.Once);
        _dialogService.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddComponentAndBehavior_ShowMessageInsteadOfPrompting_WhenProjectDisablesThem()
    {
        _mocker.GetMock<IProjectState>().Setup(p => p.NeedsToSaveProject).Returns(false);
        _mocker.GetMock<IProjectRestrictions>().Setup(r => r.AreComponentsDisabled).Returns(true);
        _mocker.GetMock<IProjectRestrictions>().Setup(r => r.AreBehaviorsDisabled).Returns(true);

        _editCommands.ShowAddComponentDialog();
        _editCommands.AddBehavior();

        _dialogService.Verify(d => d.ShowMessage(It.IsAny<string>(), null, null), Times.Exactly(2));
        _dialogService.Verify(d => d.Show(
            It.IsAny<Action<Gum.Dialogs.AddComponentDialogViewModel>?>(),
            out It.Ref<Gum.Dialogs.AddComponentDialogViewModel>.IsAny), Times.Never);
    }

    [Fact]
    public void ShowAddScreenDialog_ShowsDialog_WhenProjectIsSaved()
    {
        _mocker.GetMock<IProjectState>().Setup(p => p.NeedsToSaveProject).Returns(false);

        _editCommands.ShowAddScreenDialog();

        _dialogService.Verify(d => d.Show(
            It.IsAny<Action<Gum.Dialogs.AddScreenDialogViewModel>?>(),
            out It.Ref<Gum.Dialogs.AddScreenDialogViewModel>.IsAny), Times.Once);
    }

    [Fact]
    public void AskToRenameBehavior_UpdatesElementBehaviorReferences()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        _gumProject.Behaviors.Add(behavior);
        _gumProject.BehaviorReferences.Add(new BehaviorReference { Name = "MyBehavior" });

        var component = new ComponentSave { Name = "MyButton" };
        var behaviorRef = new ElementBehaviorReference { BehaviorName = "MyBehavior" };
        component.Behaviors.Add(behaviorRef);
        _gumProject.Components.Add(component);

        var refs = new BehaviorReferences();
        refs.ElementsWithBehaviorReference.Add((component, behaviorRef));
        _referenceFinder
            .Setup(r => r.GetReferencesToBehavior(behavior, "MyBehavior"))
            .Returns(refs);

        _dialogService
            .Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Returns("MyBehaviorRenamed");

        _editCommands.AskToRenameBehavior(behavior);

        behaviorRef.BehaviorName.ShouldBe("MyBehaviorRenamed");
    }

    [Fact]
    public void AskToRenameBehavior_UpdatesProjectBehaviorReference()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        _gumProject.Behaviors.Add(behavior);
        var projectRef = new BehaviorReference { Name = "MyBehavior" };
        _gumProject.BehaviorReferences.Add(projectRef);

        _dialogService
            .Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Returns("MyBehaviorRenamed");

        _editCommands.AskToRenameBehavior(behavior);

        projectRef.Name.ShouldBe("MyBehaviorRenamed");
        behavior.Name.ShouldBe("MyBehaviorRenamed");
    }

    [Fact]
    public void AskToDeleteState_ShouldQuoteTheStateNameInTheConfirmation()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSave hover = new StateSave { Name = "Hover", ParentContainer = component };
        StateSaveCategory category = new StateSaveCategory { Name = "Interaction" };
        category.States.Add(hover);
        component.Categories.Add(category);

        _mocker.GetMock<Gum.Plugins.IPluginManager>()
            .Setup(p => p.GetDeleteStateResponse(hover, component))
            .Returns(new Gum.Responses.DeleteResponse { ShouldDelete = true });
        _referenceFinder
            .Setup(r => r.GetReferencesToState(hover, "Hover", component, category))
            .Returns(new StateReferences());
        string? shown = null;
        _dialogService
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => shown = message)
            .Returns(MessageDialogResult.Negative);

        _editCommands.AskToDeleteState(hover, component);

        shown.ShouldBe("Are you sure you want to delete the state \"Hover\"?");
    }

    [Fact]
    public void AskToRenameState_PassesValidatorThatUsesNameVerifier()
    {
        // Rename state must validate as the user types, like Rename Behavior/Rename Instance --
        // see https://github.com/vchelaru/Gum/issues/4889
        var component = new ComponentSave { Name = "MyComponent" };
        var stateSave = new StateSave { Name = "OldState", ParentContainer = component };
        component.States.Add(stateSave);

        _mocker.GetMock<ISelectedState>().Setup(s => s.SelectedStateSave).Returns(stateSave);
        _mocker.GetMock<IRenameLogic>()
            .Setup(r => r.GetChangesForRenamedState(stateSave, stateSave.Name, component, null))
            .Returns(new StateReferences());

        GetUserStringOptions capturedOptions = null;
        _dialogService
            .Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Callback<string, string, GetUserStringOptions>((_, _, options) => capturedOptions = options)
            .Returns((string)null);

        string whyNotValid = "bad name";
        _mocker.GetMock<INameVerifier>()
            .Setup(v => v.IsStateNameValid("Invalid@Name", null, stateSave, out whyNotValid))
            .Returns(false);

        _editCommands.AskToRenameState(stateSave, component);

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Validator.ShouldNotBeNull();
        capturedOptions.Validator!("Invalid@Name").ShouldBe("bad name");
    }
}
