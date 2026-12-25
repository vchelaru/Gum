using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Moq;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests.VariableGrid;

public class VariableReferenceLinkLogicTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<ISetVariableLogic> _setVariableLogic = new();
    private readonly VariableReferenceLinkLogic _sut;
    private readonly ComponentSave _button;
    private readonly InstanceSave _leader;
    private readonly ComponentSave _styles;
    private readonly InstanceSave _primary;

    public VariableReferenceLinkLogicTests()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);

        _button = new ComponentSave { Name = "Button" };
        _leader = new InstanceSave { Name = "Leader", BaseType = "Container", ParentContainer = _button };
        _button.Instances.Add(_leader);

        _styles = new ComponentSave { Name = "Styles" };
        _primary = new InstanceSave { Name = "Primary", BaseType = "Container", ParentContainer = _styles };
        _styles.Instances.Add(_primary);

        project.Components.Add(_button);
        project.Components.Add(_styles);
        ObjectFinder.Self.GumProjectSave = project;

        _sut = new VariableReferenceLinkLogic(_selectedState.Object, ObjectFinder.Self, _setVariableLogic.Object);
    }

    [Fact]
    public void GetLink_ShouldSelectInstance_WhenPathNamesSiblingInstance()
    {
        DetailTextLink? link = _sut.GetLink("Leader.X", _button);

        link.ShouldNotBeNull();
        link.Text.ShouldBe("Leader.X");
        link.Navigate();

        _selectedState.VerifySet(state => state.SelectedInstance = _leader);
    }

    [Fact]
    public void GetLink_ShouldSelectOwner_WhenPathIsBareVariable()
    {
        DetailTextLink? link = _sut.GetLink("Width", _button);

        link.ShouldNotBeNull();
        link.Navigate();

        _selectedState.VerifySet(state => state.SelectedElement = _button);
    }

    [Fact]
    public void GetLink_ShouldSelectInstanceInOtherElement_WhenPathIsQualifiedByElement()
    {
        DetailTextLink? link = _sut.GetLink("Components/Styles.Primary.FillRed", _button);

        link.ShouldNotBeNull();
        link.Navigate();

        _selectedState.VerifySet(state => state.SelectedElement = _styles);
        _selectedState.VerifySet(state => state.SelectedInstance = _primary);
    }

    [Theory]
    [InlineData("my-card")]
    [InlineData("My Card")]
    [InlineData("2nd")]
    public void GetLink_ShouldSelectTheElement_WhenItsNameIsNoIdentifier(string name)
    {
        ComponentSave card = new ComponentSave { Name = name };
        ObjectFinder.Self.GumProjectSave!.Components.Add(card);

        DetailTextLink? link = _sut.GetLink($"Components/{name}.X", _button);

        link.ShouldNotBeNull();
        link.Text.ShouldBe($"Components/{name}.X");
        link.Navigate();
        _selectedState.VerifySet(state => state.SelectedElement = card);
    }

    [Fact]
    public void GetLink_ShouldFocusTheVariableRow_WhenTheElementIsInASubfolder()
    {
        ComponentSave nested = new ComponentSave { Name = "Hazard/Styles" };
        InstanceSave accent = new InstanceSave { Name = "Accent", BaseType = "Container", ParentContainer = nested };
        nested.Instances.Add(accent);
        ObjectFinder.Self.GumProjectSave!.Components.Add(nested);
        List<string> focused = new List<string>();
        VariableReferenceLinkLogic sut = new VariableReferenceLinkLogic(_selectedState.Object, ObjectFinder.Self, _setVariableLogic.Object, focused.Add);

        DetailTextLink? link = sut.GetLink("Components/Hazard/Styles.Accent.FillRed", _button);

        link.ShouldNotBeNull();
        link.Navigate();
        _selectedState.VerifySet(state => state.SelectedElement = nested);
        _selectedState.VerifySet(state => state.SelectedInstance = accent);
        focused.ShouldBe(new[] { "Accent.FillRed" });
    }

    [Fact]
    public void GetCategoryLinks_ShouldSelectEachCategorysState_AndFocusTheRow()
    {
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = _button };
        StateSaveCategory looks = new StateSaveCategory { Name = "Looks" };
        StateSave dim = new StateSave { Name = "Dim", ParentContainer = _button };
        List<string> focused = new List<string>();
        VariableReferenceLinkLogic sut = new VariableReferenceLinkLogic(_selectedState.Object, ObjectFinder.Self, _setVariableLogic.Object, focused.Add);

        // The description mentions Size too; the links sit on the "Set by" line.
        string detailText = "Size of the box.\nSet by Size, Looks";
        IReadOnlyList<DetailTextLink>? links = sut.GetCategoryLinks(
            new[] { new CategorySetting(size, big), new CategorySetting(looks, dim) }, "Leader.Width", detailText);

        links.ShouldNotBeNull().Select(link => link.Text).ShouldBe(new[] { "Size", "Looks" });
        links.Select(link => link.Start).ShouldBe(new int?[] { 24, 30 });
        links[1].Navigate();
        _selectedState.VerifySet(state => state.SelectedStateSave = dim);
        focused.ShouldBe(new[] { "Leader.Width" });
        sut.GetCategoryLinks(Array.Empty<CategorySetting>(), "Leader.Width", detailText).ShouldBeNull();
        sut.GetCategoryLinks(new[] { new CategorySetting(size, big) }, "Leader.Width", "Size of the box.").ShouldBeNull();
    }

    [Theory]
    [InlineData("Width + 10")]
    [InlineData("Leader.Width * 2")]
    [InlineData("@Height")]
    [InlineData("global::Localization.CurrentLanguage")]
    [InlineData("Missing.X")]
    [InlineData("42")]
    public void GetLink_ShouldReturnNull_WhenRightSideIsNotAPathToSomethingThatExists(string rightSide)
    {
        _sut.GetLink(rightSide, _button).ShouldBeNull();
    }

    private StateSave StateWithReferences(string listName, params string[] lines)
    {
        StateSave state = new StateSave { Name = "Default", ParentContainer = _button };
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.AddRange(lines);
        state.VariableLists.Add(list);
        return state;
    }

    [Fact]
    public void GetUnlinkAction_ShouldCommentOutOnlyTheMatchingLine_WhenInvoked()
    {
        StateSave state = StateWithReferences("Leader.VariableReferences", "X = Other.X", "Y = Other.Y");

        DetailTextLink? action = _sut.GetUnlinkAction("X", _leader, _button, state);

        action.ShouldNotBeNull();
        action.IconName.ShouldBe("Delete");
        action.Navigate();
        List<string> lines = ((VariableListSave<string>)state.VariableLists[0]).Value;
        lines.ShouldBe(new[] { "//X = Other.X", "Y = Other.Y" });
        _setVariableLogic.Verify(logic => logic.PropertyValueChanged(
            "VariableReferences",
            It.Is<object?>(old => ((List<string>)old!)[0] == "X = Other.X"),
            _leader, state, true, true, true, true), Times.Once);
    }

    [Fact]
    public void GetUnlinkAction_ShouldCommentOutTheCollapsedLine_WhenRowIsOneChannelOfAComposite()
    {
        InstanceSave tinted = new InstanceSave { Name = "Tinted", BaseType = "NineSlice", ParentContainer = _button };
        _button.Instances.Add(tinted);
        StateSave state = StateWithReferences("Tinted.VariableReferences", "Color = Leader.FillColor");

        DetailTextLink? action = _sut.GetUnlinkAction("Red", tinted, _button, state);

        action.ShouldNotBeNull();
        action.Navigate();
        ((VariableListSave<string>)state.VariableLists[0]).Value.ShouldBe(new[] { "//Color = Leader.FillColor" });
    }

    [Fact]
    public void GetUnlinkAction_ShouldReturnNull_WhenNoUncommentedLineAssignsTheVariable()
    {
        StateSave state = StateWithReferences("Leader.VariableReferences", "//X = Other.X", "Y = Other.Y");

        _sut.GetUnlinkAction("X", _leader, _button, state).ShouldBeNull();
    }

    [Fact]
    public void GetUnlinkAction_ShouldReturnNull_WhenStateHasNoListOfItsOwn()
    {
        StateSave state = new StateSave { Name = "Default", ParentContainer = _button };

        _sut.GetUnlinkAction("X", _leader, _button, state).ShouldBeNull();
    }
}
