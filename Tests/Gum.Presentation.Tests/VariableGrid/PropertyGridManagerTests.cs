using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Localization;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Reflection;
using Gum.Services;
using Gum.ToolStates;
using Moq;
using Moq.AutoMock;
using Shouldly;
using WpfDataUi;
using WpfDataUi.DataTypes;
using WpfDataUi.EventArguments;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>
/// The Variables tab behavior that <see cref="PropertyGridManager"/> owns for both heads: the
/// filter box, Ctrl+E focus, and the behavior-variable selection.
/// </summary>
public class PropertyGridManagerTests : BaseTestClass
{
    private readonly AutoMocker _mocker;
    private readonly FakeTabView _view;
    private readonly Mock<IPluginTab> _tab;

    public PropertyGridManagerTests()
    {
        _mocker = new AutoMocker();
        _mocker.Use(new LocalizationService());
        _mocker.Use(new TypeManager());
        _view = new FakeTabView();
        _tab = new Mock<IPluginTab>();
        _mocker.GetMock<IVariableGridHead>()
            .Setup(head => head.CreateVariablesTabView(It.IsAny<MainControlViewModel>()))
            .Returns(_view);
        _mocker.GetMock<ITabManager>()
            .Setup(tabs => tabs.AddControl(_view, "Variables", TabLocation.CenterBottom))
            .Returns(_tab.Object);
    }

    private sealed class FakeGrid : IDataUiGrid
    {
        private readonly DataUiGridModel _model = new DataUiGridModel();

        public DataUiGridModel Model => _model;
        public object? Instance { get => _model.Instance; set => _model.Instance = value; }
        public bool IsEnabled { get; set; } = true;
        public BulkObservableCollection<MemberCategory> Categories => _model.Categories;

        public event Action<string, PropertyChangedArgs>? PropertyChange
        {
            add => _model.PropertyChange += value;
            remove => _model.PropertyChange -= value;
        }

        public void SetCategories(IList<MemberCategory> newCategories) => _model.SetCategories(newCategories);
        public IReadOnlyList<string> SetMultipleCategoryLists(List<List<MemberCategory>> lists) => _model.SetMultipleCategoryLists(lists);
        public void ApplyMemberFilter(Func<InstanceMember, bool>? isMatch) => _model.ApplyMemberFilter(isMatch);
        public InstanceMember? GetInstanceMember(string memberName) => _model.GetInstanceMember(memberName);
        public void InsertSpacesInCamelCaseMemberNames() => _model.InsertSpacesInCamelCaseMemberNames();
        public void Refresh() => _model.SimulateValueChangedOnAllMembers();
    }

    private sealed class FakeTabView : IVariablesTabView
    {
        public object Control => this;
        public FakeGrid Variables { get; } = new FakeGrid();
        public IDataUiGrid VariablesGrid => Variables;
        public IDataUiGrid BehaviorGrid { get; } = new FakeGrid();
        public int FocusCount { get; private set; }
        public event EventHandler? AddVariableClicked;
        public event EventHandler? SelectedBehaviorVariableChanged;

        public void FocusVariableFilter() => FocusCount++;

        public void FocusVariableRow(Func<InstanceMember?> findMember) { }

        public void RaiseAddVariableClicked() => AddVariableClicked?.Invoke(this, EventArgs.Empty);
        public void RaiseSelectedBehaviorVariableChanged() => SelectedBehaviorVariableChanged?.Invoke(this, EventArgs.Empty);
    }

    private static MemberCategory CategoryWith(string name, params string[] memberNames)
    {
        MemberCategory category = new MemberCategory(name);
        foreach (string memberName in memberNames)
        {
            category.Members.Add(new InstanceMember(memberName, new object()));
        }
        return category;
    }

    [Fact]
    public void FocusVariableFilter_ShowsAndSelectsTheTab_ThenFocusesTheView()
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();

        sut.FocusVariableFilter();

        _tab.Verify(tab => tab.Show(), Times.Once);
        _tab.VerifySet(tab => tab.IsSelected = true, Times.Once);
        _view.FocusCount.ShouldBe(1);
    }

    [Fact]
    public void HandleVariableSet_IntermediateTickInACategoryState_WaitsForTheFullCommitToRebuildTheGrid()
    {
        // Rebuilding mid-drag destroys the row being dragged, which breaks its mouse capture.
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedStateCategorySave).Returns(new StateSaveCategory { Name = "ButtonCategory" });
        selectedState.SetupGet(state => state.SelectedStateSave).Returns(new StateSave { Name = "Highlighted" });
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        MemberCategory position = CategoryWith("Position", "X");
        _view.Variables.SetCategories(new List<MemberCategory> { position });

        sut.HandleVariableSet(new ComponentSave(), instance: null, strippedName: "X", oldValue: 0f, isFullCommit: false);

        _view.Variables.Categories.ShouldBe(new[] { position });

        sut.HandleVariableSet(new ComponentSave(), instance: null, strippedName: "X", oldValue: 0f, isFullCommit: true);

        _view.Variables.Categories.ShouldNotContain(position);
    }

    [Fact]
    public void RefreshEntireGrid_AfterSelectingANonComponent_ClearsTheMissingBehaviorVariableError()
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "IsEnabled", Type = "bool" });
        GumProjectSave project = new GumProjectSave();
        project.Behaviors.Add(behavior);
        ComponentSave component = new ComponentSave { Name = "Button" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(project);
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedElement).Returns(component);
        sut.RefreshEntireGrid(force: true);
        sut.VariableViewModel.HasErrors.ShouldBeTrue();

        selectedState.SetupGet(state => state.SelectedElement).Returns(new ScreenSave { Name = "MainScreen" });
        sut.RefreshEntireGrid(force: true);

        sut.VariableViewModel.HasErrors.ShouldBeFalse();
    }

    // #9510: loading gives the component's variable its declared type; the behavior keeps the type it requires.
    [Theory]
    [InlineData("PositionUnitType", false)]
    [InlineData("float", true)]
    public void RefreshEntireGrid_BehaviorRequiringGeneralUnits_ReportsOnlyAnotherKindOfVariable(string type, bool hasErrors)
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "PanelUnits", Type = "GeneralUnitType" });
        GumProjectSave project = new GumProjectSave();
        project.Behaviors.Add(behavior);
        ComponentSave component = new ComponentSave { Name = "Button" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Panel.YUnits", ExposedAsName = "PanelUnits", Type = type });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(project);
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedElement).Returns(component);

        sut.RefreshEntireGrid(force: true);

        sut.VariableViewModel.HasErrors.ShouldBe(hasErrors);
    }

    // The Errors tab finds a required variable on a base component, so the Variables tab must too.
    [Theory]
    [InlineData("PositionUnitType", false)]
    [InlineData("float", true)]
    public void RefreshEntireGrid_RequiredVariableOnTheBaseComponent_AgreesWithTheErrorsTab(string type, bool hasErrors)
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "PanelUnits", Type = "GeneralUnitType" });
        GumProjectSave project = new GumProjectSave();
        project.Behaviors.Add(behavior);
        ComponentSave baseComponent = new ComponentSave { Name = "BaseButton" };
        baseComponent.States.Add(new StateSave { Name = "Default", ParentContainer = baseComponent });
        baseComponent.DefaultState!.Variables.Add(new VariableSave { Name = "PanelUnits", Type = type, IsCustomVariable = true });
        ComponentSave component = new ComponentSave { Name = "Button", BaseType = "BaseButton" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        project.Components.Add(baseComponent);
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(project);
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedElement).Returns(component);

        sut.RefreshEntireGrid(force: true);

        bool isInErrorsTab = new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(component, project)
            .Any(error => error.Code == "GUM0033");
        isInErrorsTab.ShouldBe(hasErrors);
        sut.VariableViewModel.HasErrors.ShouldBe(hasErrors);
    }

    [Fact]
    public void RefreshEntireGrid_SelectedBehavior_MakeDefaultOnTheDefaultImplementationRowClearsTheValue()
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable", DefaultImplementation = "Button" };
        GumProjectSave project = new GumProjectSave();
        project.Behaviors.Add(behavior);
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(project);
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedBehavior).Returns(behavior);
        sut.RefreshEntireGrid(force: true);
        InstanceMember? row = _view.BehaviorGrid.GetInstanceMember(nameof(BehaviorSave.DefaultImplementation));
        row.ShouldNotBeNull();

        row.IsDefault = true;

        behavior.DefaultImplementation.ShouldBeNull();
    }

    [Fact]
    public void RefreshEntireGrid_SelectedState_ShowsOnlyTheBuiltCategories_WithNoReflectedRowsInBetween()
    {
        // Reflecting StateSave's own properties into rows that SetCategories replaces at once cost
        // tens of milliseconds per state click.
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        ComponentSave component = new ComponentSave { Name = "Button" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(defaultState);
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(new GumProjectSave());
        _mocker.GetMock<ICompositeMemberRegistry>().SetupGet(registry => registry.Descriptors)
            .Returns(new List<CompositeMemberDescriptor>());
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedElement).Returns(component);
        selectedState.SetupGet(state => state.SelectedStateSave).Returns(defaultState);
        List<MemberCategory> shownCategories = new List<MemberCategory>();
        _view.Variables.Categories.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                shownCategories.AddRange(_view.Variables.Categories);
            }
            else if (e.NewItems != null)
            {
                shownCategories.AddRange(e.NewItems.Cast<MemberCategory>());
            }
        };

        sut.RefreshEntireGrid(force: true);

        _view.Variables.Instance.ShouldBe(defaultState);
        shownCategories.ShouldNotBeEmpty();
        shownCategories.ShouldAllBe(category => _view.Variables.Categories.Contains(category));
    }

    [Fact]
    public void RefreshEntireGrid_SameTargetWithANewStateSaveObject_KeepsTheExistingRows()
    {
        // The same-target path matches the state by name, so the grid can be handed a different
        // StateSave object for what it already shows; the rows are re-pointed, not rebuilt.
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        ComponentSave component = new ComponentSave { Name = "Button" };
        StateSave firstState = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(firstState);
        _mocker.GetMock<IProjectState>().SetupGet(state => state.GumProjectSave).Returns(new GumProjectSave());
        _mocker.GetMock<ICompositeMemberRegistry>().SetupGet(registry => registry.Descriptors)
            .Returns(new List<CompositeMemberDescriptor>());
        _mocker.GetMock<IStateEditingIndicatorService>()
            .Setup(service => service.GetInfo())
            .Returns(new StateEditingIndicatorInfo(HasStateInformation: false, StateInformation: null, StateBackground: default));
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(state => state.SelectedInstances).Returns(new List<InstanceSave>());
        selectedState.SetupGet(state => state.SelectedElement).Returns(component);
        selectedState.SetupGet(state => state.SelectedStateSave).Returns(firstState);
        sut.RefreshEntireGrid(force: true);
        List<InstanceMember> rowsBefore = _view.Variables.Categories.SelectMany(category => category.Members).ToList();
        StateSave secondState = new StateSave { Name = "Default", ParentContainer = component };
        component.States[0] = secondState;
        selectedState.SetupGet(state => state.SelectedStateSave).Returns(secondState);

        sut.RefreshEntireGrid(force: true);

        rowsBefore.ShouldNotBeEmpty();
        _view.Variables.Instance.ShouldBe(secondState);
        _view.Variables.Categories.SelectMany(category => category.Members).ToList().ShouldBe(rowsBefore);
    }

    [Fact]
    public void SelectedBehaviorVariable_CanBeSetBeforeTheViewExists()
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        VariableSave variable = new VariableSave { Name = "IsEnabled", Type = "bool" };

        sut.SelectedBehaviorVariable = variable;

        sut.VariableViewModel.SelectedBehaviorVariable.ShouldBe(variable);
    }

    [Fact]
    public void VariableFilterText_NarrowsTheVariablesGrid_AndClearingRestoresIt()
    {
        PropertyGridManager sut = _mocker.CreateInstance<PropertyGridManager>();
        sut.InitializeEarly();
        MemberCategory position = CategoryWith("FilterPosition", "X", "Y", "XUnits");
        _view.Variables.SetCategories(new List<MemberCategory> { position });

        sut.VariableViewModel.VariableFilterText = "x";

        position.Members.Select(m => m.Name).ShouldBe(new[] { "X", "XUnits" });

        sut.VariableViewModel.VariableFilterText = "";

        position.Members.Select(m => m.Name).ShouldBe(new[] { "X", "Y", "XUnits" });
    }
}
