using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Moq.AutoMock;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Gum.Presentation.Tests.Logic;

/// <summary>
/// The tool's Create Component with "replace" checked, run through the shared
/// <see cref="ComponentExtractionLogic"/> and <see cref="MovedInstanceReferenceDropLogic"/> that gumcli's
/// extractToComponent also uses.
/// </summary>
public class CopyPasteLogicCreateComponentTests : BaseTestClass
{
    [Fact]
    public void CreateComponentFromInstance_WithReplace_RemovesThroughDeleteLogic_SelectsTheReplacement_AndReportsDrops()
    {
        AutoMocker mocker = new AutoMocker();
        GumProjectSave project = new GumProjectSave();
        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        StateSave screenDefault = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenDefault);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;
        InstanceSave myButton = new InstanceSave { Name = "MyButton", BaseType = "Container", ParentContainer = screen };
        InstanceSave childText = new InstanceSave { Name = "ChildText", BaseType = "Text", ParentContainer = screen };
        InstanceSave caption = new InstanceSave { Name = "Caption", BaseType = "Text", ParentContainer = screen };
        screen.Instances.AddRange(new[] { myButton, childText, caption });
        screenDefault.SetValue("ChildText.Parent", "MyButton", "string");
        screenDefault.SetValue("MyButton.X", 50f, "float");
        screenDefault.SetValue("Caption.X", 5f, "float");
        VariableListSave<string> captionReferences = new VariableListSave<string> { Name = "Caption.VariableReferences", Type = "string" };
        captionReferences.ValueAsIList.Add("X = ChildText.X");
        screenDefault.VariableLists.Add(captionReferences);
        VariableListSave<string> childReferences = new VariableListSave<string> { Name = "ChildText.VariableReferences", Type = "string" };
        childReferences.ValueAsIList.Add("Height = MyButton.Width");
        screenDefault.VariableLists.Add(childReferences);

        mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(project);
        mocker.Use<IReferenceFinder>(mocker.CreateInstance<ReferenceFinder>());
        mocker.Use<IMovedInstanceReferenceDropLogic>(mocker.CreateInstance<MovedInstanceReferenceDropLogic>());
        mocker.Use<IMovedInstanceReferenceDropper>(mocker.CreateInstance<MovedInstanceReferenceDropper>());
        mocker.Use<IComponentExtractionLogic>(new ComponentExtractionLogic(new ElementCreationLogic(), new InheritanceSync()));
        List<string> removed = new List<string>();
        InstanceRemovalLogic removal = new InstanceRemovalLogic(mocker.Get<IReferenceFinder>(), new VariableOverrideRemover());
        mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.RemoveInstance(It.IsAny<InstanceSave>(), It.IsAny<ElementSave>()))
            .Callback((InstanceSave instance, ElementSave element) =>
            {
                removed.Add(instance.Name);
                removal.RemoveInstance(instance, element);
            });
        mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.RemoveReplacedInstance(It.IsAny<InstanceSave>(), It.IsAny<ElementSave>()))
            .Callback((InstanceSave instance, ElementSave element) =>
            {
                removed.Add(instance.Name);
                removal.RemoveReplacedInstance(instance, element);
            });
        string output = "";
        mocker.GetMock<IOutputManager>().Setup(x => x.AddOutput(It.IsAny<string>())).Callback((string text) => output += text);
        CopyPasteLogic logic = mocker.CreateInstance<CopyPasteLogic>();

        ComponentSave component = logic.CreateComponentFromInstance(myButton, "ButtonComponent", replaceWithInstance: true);

        component.Instances.Select(item => item.Name).ShouldBe(new[] { "ChildText" });
        mocker.GetMock<ICopyPasteProjectCommands>().Verify(x => x.AddComponent(component), Times.Once);
        mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Once);
        removed.ShouldBe(new[] { "ChildText", "MyButton" });
        screen.Instances.Select(item => item.Name).ShouldBe(new[] { "MyButton", "Caption" });
        InstanceSave replacement = screen.Instances[0];
        replacement.BaseType.ShouldBe("ButtonComponent");
        screenDefault.GetValue("MyButton.X").ShouldBe(50f);
        screenDefault.VariableLists.ShouldBeEmpty();
        screenDefault.GetValue("Caption.X").ShouldBe(5f);
        mocker.GetMock<ISelectedState>().VerifySet(x => x.SelectedInstance = replacement);
        output.ShouldContain("X = ChildText.X");
        output.ShouldContain("ChildText.VariableReferences line \"Height = MyButton.Width\"");
    }

    [Fact]
    public void CreateComponentFromInstance_WithReplace_OneUndoRestoresTheSubtreeAndItsExposures()
    {
        AutoMocker mocker = new AutoMocker();
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave cardDefault = new StateSave { Name = "Default", ParentContainer = card };
        card.States.Add(cardDefault);
        project.Components.Add(card);
        project.ComponentReferences.Add(new ElementReference { Name = "Card", ElementType = ElementType.Component });
        InstanceSave header = new InstanceSave { Name = "Header", BaseType = "Container", ParentContainer = card };
        card.Instances.Add(header);
        card.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = card });
        cardDefault.SetValue("Title.Parent", "Header", "string");
        cardDefault.SetValue("Header.X", 10f, "float");
        cardDefault.Variables.Add(new VariableSave
        {
            Name = "Title.Text", Type = "string", Value = "Hi", SetsValue = true, ExposedAsName = "TitleText"
        });

        mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(project);
        mocker.Use<IReferenceFinder>(mocker.CreateInstance<ReferenceFinder>());
        mocker.Use<IMovedInstanceReferenceDropLogic>(mocker.CreateInstance<MovedInstanceReferenceDropLogic>());
        mocker.Use<Gum.ProjectServices.Editing.ICategoryVariablePropagator>(new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        UndoManager undoManager = mocker.CreateInstance<UndoManager>();
        mocker.Use<IUndoManager>(undoManager);
        mocker.Use<IMovedInstanceReferenceDropper>(mocker.CreateInstance<MovedInstanceReferenceDropper>());
        mocker.Use<IComponentExtractionLogic>(new ComponentExtractionLogic(new ElementCreationLogic(), new InheritanceSync()));
        InstanceRemovalLogic removal = new InstanceRemovalLogic(mocker.Get<IReferenceFinder>(), new VariableOverrideRemover());
        mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.RemoveInstance(It.IsAny<InstanceSave>(), It.IsAny<ElementSave>()))
            .Callback((InstanceSave instance, ElementSave element) => removal.RemoveInstance(instance, element));
        mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.RemoveReplacedInstance(It.IsAny<InstanceSave>(), It.IsAny<ElementSave>()))
            .Callback((InstanceSave instance, ElementSave element) => removal.RemoveReplacedInstance(instance, element));
        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState.Setup(x => x.SelectedElement).Returns(card);
        selectedState.Setup(x => x.SelectedStateContainer).Returns(card);
        selectedState.Setup(x => x.SelectedComponent).Returns(card);
        selectedState.Setup(x => x.SelectedStateSave).Returns(cardDefault);
        undoManager.RecordState();
        CopyPasteLogic logic = mocker.CreateInstance<CopyPasteLogic>();

        logic.CreateComponentFromInstance(header, "HeaderComponent", replaceWithInstance: true);
        cardDefault.GetVariableSave("Header.TitleText").ShouldNotBeNull();
        undoManager.PerformUndo();

        card.Instances.Select(item => item.Name + ":" + item.BaseType).ShouldBe(new[] { "Header:Container", "Title:Text" });
        cardDefault.GetVariableSave("Title.Text").ShouldNotBeNull().ExposedAsName.ShouldBe("TitleText");
        cardDefault.GetValue("Title.Parent").ShouldBe("Header");
        cardDefault.GetVariableSave("Header.TitleText").ShouldBeNull();
    }
}
