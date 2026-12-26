using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid.ViewModels;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Commands;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class AddVariableViewModelTests : BaseTestClass
{
    private readonly Mock<IUndoManager> _undoManager;
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IGuiCommands> _guiCommands;
    private readonly Mock<IElementCommands> _elementCommands;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<INameVerifier> _nameVerifier;
    private readonly Mock<IPluginManager> _pluginManager;
    private readonly Mock<Gum.ProjectServices.Editing.ICustomVariableTypeChanger> _typeChanger = new();
    private readonly AddVariableViewModel _viewModel;
    private readonly ComponentSave _component;

    public AddVariableViewModelTests()
    {
        _component = new ComponentSave();
        _component.Name = "TestComponent";
        _component.States.Add(new StateSave { Name = "Default", ParentContainer = _component });

        _undoManager = new Mock<IUndoManager>();
        _selectedState = new Mock<ISelectedState>();
        _guiCommands = new Mock<IGuiCommands>();
        _elementCommands = new Mock<IElementCommands>();
        _fileCommands = new Mock<IFileCommands>();
        _nameVerifier = new Mock<INameVerifier>();
        _pluginManager = new Mock<IPluginManager>();

        _selectedState.Setup(x => x.SelectedElement).Returns(_component);
        _selectedState.Setup(x => x.SelectedBehavior).Returns((BehaviorSave?)null);

        string? whyNotValid = null;
        _nameVerifier
            .Setup(x => x.IsVariableNameValid(It.IsAny<string>(), It.IsAny<ElementSave>(), It.IsAny<VariableSave>(), out whyNotValid))
            .Returns(true);

        _viewModel = new AddVariableViewModel(
            _guiCommands.Object,
            _undoManager.Object,
            _elementCommands.Object,
            _fileCommands.Object,
            _nameVerifier.Object,
            _selectedState.Object,
            _pluginManager.Object,
            new Mock<IRenameLogic>().Object,
            new Gum.ProjectServices.Editing.CustomVariableLogic(new Gum.ProjectServices.Editing.StateVariableSorter()),
            _typeChanger.Object);

        GumProjectSave gumProject = new GumProjectSave();
        gumProject.Components.Add(_component);
        ObjectFinder.Self.GumProjectSave = gumProject;
    }

    [Fact]
    public void RenameCustomVariable_ShouldRequestUndoLock()
    {
        VariableSave customVariable = new VariableSave
        {
            Name = "OldVar",
            Type = "float",
            IsCustomVariable = true,
            Value = 0f
        };
        _component.DefaultState.Variables.Add(customVariable);

        _viewModel.Variable = customVariable;
        _viewModel.Element = _component;
        _viewModel.EnteredName = "NewVar";
        _viewModel.SelectedItem = "float";
        _viewModel.VariableChangeResponse = new VariableChangeResponse();

        _viewModel.OnAffirmative();

        _undoManager.Verify(x => x.RequestLock(), Times.Once);
    }

    [Fact]
    public void RenameCustomVariable_ShouldUpdateInstanceVariableNames()
    {
        VariableSave customVariable = new VariableSave
        {
            Name = "OldVar",
            Type = "float",
            IsCustomVariable = true,
            Value = 0f
        };
        _component.DefaultState.Variables.Add(customVariable);

        ScreenSave screen = new ScreenSave();
        screen.Name = "TestScreen";
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });

        InstanceSave instance = new InstanceSave
        {
            Name = "myComp",
            BaseType = "TestComponent",
            ParentContainer = screen
        };
        screen.Instances.Add(instance);
        screen.DefaultState.SetValue("myComp.OldVar", 5f, "float");

        ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);

        _viewModel.Variable = customVariable;
        _viewModel.Element = _component;
        _viewModel.EnteredName = "NewVar";
        _viewModel.SelectedItem = "float";
        _viewModel.VariableChangeResponse = new VariableChangeResponse();

        _viewModel.OnAffirmative();

        screen.DefaultState.GetVariableSave("myComp.NewVar").ShouldNotBeNull();
        screen.DefaultState.GetVariableSave("myComp.OldVar").ShouldBeNull();
    }

    [Fact]
    public void ChangingABehaviorVariablesType_ConvertsItsValue()
    {
        VariableSave required = new VariableSave { Name = "Score", Type = "int", Value = 5 };
        BehaviorSave behavior = new BehaviorSave { Name = "Scoring" };
        behavior.RequiredVariables.Variables.Add(required);
        _selectedState.Setup(x => x.SelectedBehavior).Returns(behavior);
        _viewModel.Variable = required;
        _viewModel.EnteredName = "Score";
        _viewModel.SelectedItem = "float";

        _viewModel.OnAffirmative();

        required.Type.ShouldBe("float");
        required.Value.ShouldBe(5f);
    }

    // A line can use a name the variable is exposed again under, which leaves the type list enabled.
    [Fact]
    public void ChangingTheTypeOfAVariableAReferenceUses_IsRefused()
    {
        VariableSave variable = new VariableSave { Name = "Score", Type = "int", Value = 5, IsCustomVariable = true };
        _component.DefaultState!.Variables.Add(variable);
        _typeChanger.Setup(x => x.GetWhyCannotChangeType(_component, variable)).Returns("It is used by a line");
        _viewModel.Variable = variable;
        _viewModel.Element = _component;
        _viewModel.EnteredName = "Points";
        _viewModel.SelectedItem = "int";
        _viewModel.ErrorMessage.ShouldBeNull();

        _viewModel.SelectedItem = "float";

        _viewModel.ErrorMessage.ShouldBe("It is used by a line");
        _viewModel.CanExecuteAffirmative().ShouldBeFalse();
    }

    [Fact]
    public void EnteringInvalidName_ShouldSetErrorMessageAndDisableAffirmative_WithoutShowingDialog()
    {
        string? whyNotValid = "The variable name Dupe is already used";
        _nameVerifier
            .Setup(x => x.IsVariableNameValid("Dupe", It.IsAny<ElementSave>(), It.IsAny<VariableSave>(), out whyNotValid))
            .Returns(false);

        _viewModel.EnteredName = "Dupe";

        _viewModel.ErrorMessage.ShouldBe("The variable name Dupe is already used");
        _viewModel.CanExecuteAffirmative().ShouldBeFalse();
    }

    [Fact]
    public void OnAffirmativeWithInvalidName_ShouldNotAddVariable()
    {
        string? whyNotValid = "The variable name Dupe is already used";
        _nameVerifier
            .Setup(x => x.IsVariableNameValid("Dupe", It.IsAny<ElementSave>(), It.IsAny<VariableSave>(), out whyNotValid))
            .Returns(false);

        _viewModel.Variable = null;
        _viewModel.Element = _component;
        _viewModel.EnteredName = "Dupe";
        _viewModel.SelectedItem = "float";

        _viewModel.OnAffirmative();

        _component.DefaultState.Variables.ShouldNotContain(v => v.Name == "Dupe");
    }
}
