using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Moq.AutoMock;
using Shouldly;

namespace Gum.Presentation.Tests.Logic;

/// <summary>Two categories of the element have a state named "Active", and the second one is selected (#9540).</summary>
public class CopyPasteSameNamedStateTests : BaseTestClass
{
    private readonly ComponentSave _component;
    private readonly StateSave _sizeActive;
    private readonly StateSave _lookActive;
    private readonly AutoMocker _mocker;

    public CopyPasteSameNamedStateTests()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        _component = new ComponentSave { Name = "Card" };
        _component.States.Add(new StateSave { Name = "Default", ParentContainer = _component });
        InstanceSave icon = new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = _component };
        _component.Instances.Add(icon);
        _sizeActive = AddState("Size");
        _lookActive = AddState("Look");
        _lookActive.Variables.Add(new VariableSave { Name = "Icon.Height", Type = "float", Value = 44f, SetsValue = true });
        ObjectFinder.Self.GumProjectSave.Components.Add(_component);

        _mocker = new AutoMocker();
        Mock<ISelectedState> selectedState = _mocker.GetMock<ISelectedState>();
        selectedState.CallBase = true;
        selectedState.Setup(x => x.SelectedElement).Returns(_component);
        selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave> { icon });
        selectedState.Setup(x => x.SelectedInstance).Returns(icon);
        selectedState.Setup(x => x.SelectedStateSave).Returns(_lookActive);
        selectedState.Setup(x => x.SelectedStateCategorySave).Returns(_component.Categories.Single(item => item.Name == "Look"));
        // A mocked manager would refuse every paste as circular.
        _mocker.Use<ICircularReferenceManager>(new CircularReferenceManager(ObjectFinder.Self));
        _mocker.Use(new System.Lazy<IElementTreeRoots>(() => _mocker.GetMock<IElementTreeRoots>().Object));
    }

    [Fact]
    public void Paste_PutsTheCopiedStatesValuesInTheStateOfTheSameCategory()
    {
        CopyPasteLogic copyPasteLogic = _mocker.CreateInstance<CopyPasteLogic>();

        copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
        copyPasteLogic.OnPaste(CopyType.InstanceOrElement);

        string pasted = _component.Instances.Last().Name;
        pasted.ShouldNotBe("Icon");
        _lookActive.GetValue(pasted + ".Height").ShouldBe(44f);
        _sizeActive.Variables.ShouldBeEmpty();
    }

    [Fact]
    public void GetTopLevelElementStack_HoldsTheSelectedState()
    {
        ISelectedState selectedState = _mocker.GetMock<ISelectedState>().Object;

        List<ElementWithState> stack = selectedState.GetTopLevelElementStack();

        stack.Single().StateSave.ShouldBeSameAs(_lookActive);
    }

    private StateSave AddState(string categoryName)
    {
        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        StateSave state = new StateSave { Name = "Active", ParentContainer = _component };
        category.States.Add(state);
        _component.Categories.Add(category);
        return state;
    }
}
