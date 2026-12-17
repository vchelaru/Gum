using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.ProjectServices.Editing;
using Gum.PropertyGridHelpers;
using Gum.Services;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.ViewModels;
using Moq;
using Moq.AutoMock;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Presentation.Tests.Logic;

/// <summary>
/// Pasting a state and duplicating one from the state tree's right-click menu, through a real
/// <see cref="CopyPasteLogic"/>, <see cref="StateTreeRightClickViewModel"/> and <see cref="ElementCommands"/>.
/// The two gestures make the same copy, so they share one routine (#9310).
/// </summary>
public class StatePasteAndDuplicateTests : BaseTestClass
{
    private readonly AutoMocker _mocker = new AutoMocker();
    private readonly CopyPasteLogic _copyPasteLogic;
    private readonly StateTreeRightClickViewModel _rightClick;
    private readonly Mock<ISelectedState> _selectedState;
    private StateSave? _lastSelectedState;

    public StatePasteAndDuplicateTests()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();

        _selectedState = _mocker.GetMock<ISelectedState>();
        _selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        _selectedState.SetupSet(x => x.SelectedStateSave = It.IsAny<StateSave>())
            .Callback<StateSave>(state => _lastSelectedState = state);

        _mocker.Use(new Lazy<IElementTreeRoots>(() => _mocker.GetMock<IElementTreeRoots>().Object));
        _mocker.Use<ICircularReferenceManager>(new CircularReferenceManager(ObjectFinder.Self));
        _mocker.Use<IStateCreationLogic>(new StateCreationLogic());
        _mocker.Use<IInstanceCreationLogic>(new InstanceCreationLogic());
        _mocker.Use<ICategoryVariablePropagator>(new CategoryVariablePropagator());
        _mocker.Use<IVariableInCategoryPropagationLogic>(_mocker.CreateInstance<VariableInCategoryPropagationLogic>());
        _mocker.Use<IElementCommands>(_mocker.CreateInstance<ElementCommands>());

        _copyPasteLogic = _mocker.CreateInstance<CopyPasteLogic>();
        _mocker.Use<ICopyPasteLogic>(_copyPasteLogic);
        _rightClick = _mocker.CreateInstance<StateTreeRightClickViewModel>();
    }

    private static StateSave State(string name, ElementSave? parent, float width)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = parent! };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = width, SetsValue = true });
        return state;
    }

    private void Select(IStateContainer container, StateSaveCategory category, StateSave state)
    {
        _selectedState.Setup(x => x.SelectedStateContainer).Returns(container);
        _selectedState.Setup(x => x.SelectedElement).Returns(container as ElementSave);
        _selectedState.Setup(x => x.SelectedStateCategorySave).Returns(category);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(state);
    }

    private void ClickDuplicate(StateSave state) =>
        _rightClick.GetMenuItems().Single(item => item.Text == $"Duplicate \"{state.Name}\"").Action!();

    private static ComponentSave Component(string name, out StateSaveCategory category, params StateSave[] states)
    {
        ComponentSave component = new ComponentSave { Name = name };
        // A pasted state may set only variables its target element has.
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 0f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 0f, SetsValue = true });
        component.States.Add(defaultState);
        category = new StateSaveCategory { Name = "Look" };
        foreach (StateSave state in states)
        {
            state.ParentContainer = component;
            category.States.Add(state);
        }
        component.Categories.Add(category);
        return component;
    }

    [Fact]
    public void Duplicate_InsertsANumberedCopyRightAfterTheSource_SelectsIt_UnderOneUndoLock()
    {
        StateSave one = State("1", null, 10);
        StateSave last = State("Last", null, 30);
        ComponentSave component = Component("Button", out StateSaveCategory category, one, last);
        Select(component, category, one);

        ClickDuplicate(one);

        category.States.Select(item => item.Name).ShouldBe(new[] { "1", "2", "Last" });
        StateSave copy = category.States[1];
        copy.ShouldNotBeSameAs(one);
        copy.ParentContainer.ShouldBe(component);
        copy.GetValue("Width").ShouldBe(10f);
        _lastSelectedState.ShouldBe(copy);
        _mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Once);
        _mocker.GetMock<IPluginManager>().Verify(x => x.StateAdd(copy), Times.Once);
    }

    [Fact]
    public void Duplicate_InABehavior_AddsTheCopyWithNoParentElement()
    {
        StateSave pressed = State("Pressed", null, 10);
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        category.States.Add(pressed);
        behavior.Categories.Add(category);
        Select(behavior, category, pressed);

        ClickDuplicate(pressed);

        category.States.Select(item => item.Name).ShouldBe(new[] { "Pressed", "Pressed1" });
        category.States[1].ParentContainer.ShouldBeNull();
        _lastSelectedState.ShouldBe(category.States[1]);
    }

    [Fact]
    public void Paste_IntoAnotherElement_AddsAtTheEnd_StripsDefaultOnlyVariables_SelectsIt_UnderOneUndoLock()
    {
        StateSave source = State("Hover", null, 10);
        source.Variables.Add(new VariableSave
        {
            Name = "Height", Type = "float", Value = 3f, SetsValue = true, CanOnlyBeSetInDefaultState = true,
        });
        ComponentSave from = Component("From", out StateSaveCategory fromCategory, source);
        StateSave first = State("A", null, 1);
        StateSave second = State("B", null, 2);
        ComponentSave to = Component("To", out StateSaveCategory toCategory, first, second);
        // The target category must already know every variable the pasted state sets.
        second.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 4f, SetsValue = true });
        Select(from, fromCategory, source);
        _copyPasteLogic.OnCopy(CopyType.State);
        Select(to, toCategory, first);

        _copyPasteLogic.OnPaste(CopyType.State);

        toCategory.States.Select(item => item.Name).ShouldBe(new[] { "A", "B", "Hover" });
        StateSave pasted = toCategory.States[2];
        pasted.ParentContainer.ShouldBe(to);
        pasted.GetValue("Width").ShouldBe(10f);
        pasted.Variables.Any(item => item.CanOnlyBeSetInDefaultState).ShouldBeFalse();
        fromCategory.States.Single().Variables.Count.ShouldBe(2, "the source keeps its variables");
        _lastSelectedState.ShouldBe(pasted);
        _mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Once);
    }

    [Fact]
    public void Paste_FillsInVariablesTheTargetCategorySets_AtTheirDefault_AndKeepsItsOwnValues()
    {
        StateSave source = State("Hover", null, 10);
        ComponentSave from = Component("From", out StateSaveCategory fromCategory, source);
        StateSave first = State("A", null, 1);
        first.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 4f, SetsValue = true });
        ComponentSave to = Component("To", out StateSaveCategory toCategory, first);
        to.DefaultState.GetVariableSave("Height")!.Value = 7f;
        Select(from, fromCategory, source);
        _copyPasteLogic.OnCopy(CopyType.State);
        Select(to, toCategory, first);

        _copyPasteLogic.OnPaste(CopyType.State);

        StateSave pasted = toCategory.States.Single(item => item.Name == "Hover");
        pasted.GetValue("Height").ShouldBe(7f, "a variable the category sets is added at the element's default");
        pasted.GetValue("Width").ShouldBe(10f, "the pasted state's own value is kept");
    }

    [Theory]
    [InlineData("1", "2")]
    [InlineData("Pressed", "Pressed1")]
    public void Paste_IntoTheSourceCategory_NamesTheCopyLikeDuplicateDoes(string sourceName, string expectedName)
    {
        StateSave source = State(sourceName, null, 10);
        ComponentSave component = Component("Button", out StateSaveCategory category, source);
        Select(component, category, source);
        _copyPasteLogic.OnCopy(CopyType.State);

        _copyPasteLogic.OnPaste(CopyType.State);

        category.States.Select(item => item.Name).ShouldBe(new[] { sourceName, expectedName });
    }

    [Fact]
    public void PasteAndDuplicate_OfTheSameState_MakeTheSameCopy()
    {
        StateSave pastedSource = State("1", null, 10);
        pastedSource.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 5f, SetsValue = true });
        ComponentSave pasteComponent = Component("Pasted", out StateSaveCategory pasteCategory, pastedSource);
        StateSave duplicatedSource = State("1", null, 10);
        duplicatedSource.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 5f, SetsValue = true });
        ComponentSave duplicateComponent = Component("Duplicated", out StateSaveCategory duplicateCategory, duplicatedSource);

        Select(pasteComponent, pasteCategory, pastedSource);
        _copyPasteLogic.OnCopy(CopyType.State);
        _copyPasteLogic.OnPaste(CopyType.State);
        Select(duplicateComponent, duplicateCategory, duplicatedSource);
        ClickDuplicate(duplicatedSource);

        StateSave pasted = pasteCategory.States[1];
        StateSave duplicated = duplicateCategory.States[1];
        pasted.Name.ShouldBe(duplicated.Name);
        pasted.Variables.Select(item => (item.Name, item.Value)).ShouldBe(
            duplicated.Variables.Select(item => (item.Name, item.Value)));
        _mocker.GetMock<IPluginManager>().Verify(x => x.StateAdd(pasted), Times.Once);
    }
}
