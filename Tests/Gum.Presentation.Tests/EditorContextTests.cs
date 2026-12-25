using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Services;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pinning tests for EditorContext.DoEndOfSettingValuesLogic(): the PluginManager notification
/// used to be a self-located Locator.GetRequiredService&lt;IPluginManager&gt;() call, which made this
/// path untestable (no test registers a Locator provider). It is now constructor-injected.
/// </summary>
public class EditorContextTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DoEndOfSettingValuesLogic_ShouldNotifyPluginManager_OnlyWhenVariableListChanged(bool movePoint)
    {
        // Arrange
        ScreenSave selectedElement = new ScreenSave();

        StateSave stateSave = new StateSave();
        VariableListSave<Vector2> pointsVariableList = new VariableListSave<Vector2> { Name = "Points" };
        pointsVariableList.Value.Add(new Vector2(0, 0));
        stateSave.VariableLists.Add(pointsVariableList);

        Mock<ISelectedState> mockSelectedState = new Mock<ISelectedState>();
        mockSelectedState.Setup(x => x.SelectedElement).Returns(selectedElement);
        mockSelectedState.Setup(x => x.SelectedStateSave).Returns(stateSave);
        mockSelectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());

        Mock<IWireframeObjectManager> mockWireframeObjectManager = new Mock<IWireframeObjectManager>();
        mockWireframeObjectManager.Setup(x => x.GetRepresentation(selectedElement)).Returns(new GraphicalUiElement());

        Mock<IPluginManager> mockPluginManager = new Mock<IPluginManager>();

        EditorContext context = CreateContext(mockSelectedState, mockWireframeObjectManager, mockPluginManager, new Mock<IFileCommands>());

        // Snapshot the "before drag" state so DoEndOfSettingValuesLogic has something to diff against.
        context.GrabbedState.HandlePush();
        if (movePoint)
        {
            pointsVariableList.Value[0] = new Vector2(5, 5);
        }

        // Act
        context.DoEndOfSettingValuesLogic();

        // Assert
        mockPluginManager.Verify(
            x => x.VariableSet(selectedElement, null, "Points", It.IsAny<object>(), true),
            movePoint ? Times.Once() : Times.Never());
    }

    [Fact]
    public void DoEndOfSettingValuesLogic_ListTheSaveAddedToCompleteTheCategory_IsNotAnnouncedAsChanged()
    {
        ScreenSave selectedElement = new ScreenSave();
        StateSave stateSave = new StateSave();
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(x => x.SelectedElement).Returns(selectedElement);
        selectedState.Setup(x => x.SelectedStateSave).Returns(stateSave);
        selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        Mock<IWireframeObjectManager> wireframeObjectManager = new Mock<IWireframeObjectManager>();
        wireframeObjectManager.Setup(x => x.GetRepresentation(selectedElement)).Returns(new GraphicalUiElement());
        Mock<IPluginManager> pluginManager = new Mock<IPluginManager>();
        VariableListSave<Vector2> filled = new VariableListSave<Vector2> { Name = "Points" };
        filled.Value.Add(new Vector2(3, 3));
        Mock<IFileCommands> fileCommands = new Mock<IFileCommands>();
        fileCommands.Setup(x => x.TryAutoSaveElement(selectedElement)).Callback(() => stateSave.VariableLists.Add(filled));
        EditorContext context = CreateContext(selectedState, wireframeObjectManager, pluginManager, fileCommands);
        context.GrabbedState.HandlePush();

        context.DoEndOfSettingValuesLogic();

        stateSave.VariableLists.ShouldBe(new VariableListSave[] { filled });
        pluginManager.Verify(
            x => x.VariableSet(selectedElement, null, "Points", It.IsAny<object>(), true), Times.Never());
    }

    [Fact]
    public void DoEndOfSettingValuesLogic_InACategoryState_ReactsOnThatState()
    {
        ComponentSave card = new ComponentSave { Name = "Card" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = card };
        wide.SetValue("X", 30f, "float");
        StateSaveCategory sizes = new StateSaveCategory { Name = "Sizes" };
        sizes.States.Add(wide);
        card.Categories.Add(sizes);
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(x => x.SelectedElement).Returns(card);
        selectedState.Setup(x => x.SelectedStateSave).Returns(wide);
        selectedState.Setup(x => x.SelectedStateCategorySave).Returns(sizes);
        selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        Mock<IWireframeObjectManager> wireframeObjectManager = new Mock<IWireframeObjectManager>();
        wireframeObjectManager.Setup(x => x.GetRepresentation(card)).Returns(new GraphicalUiElement());
        Mock<ISetVariableLogic> setVariableLogic = new Mock<ISetVariableLogic>();
        EditorContext context = CreateContext(selectedState, wireframeObjectManager, new Mock<IPluginManager>(), new Mock<IFileCommands>(),
            setVariableLogic.Object);
        context.GrabbedState.HandlePush();
        wide.SetValue("X", 65f, "float");

        context.DoEndOfSettingValuesLogic();

        setVariableLogic.Verify(x => x.ReactToChangedVariables(card, wide,
            It.Is<StateSave>(before => Equals(before.GetValue("X"), 30f)), true), Times.Once);
    }

    private static EditorContext CreateContext(Mock<ISelectedState> selectedState, Mock<IWireframeObjectManager> wireframeObjectManager,
        Mock<IPluginManager> pluginManager, Mock<IFileCommands> fileCommands, ISetVariableLogic? setVariableLogic = null)
    {
        return new EditorContext(
            selectedState.Object,
            Mock.Of<ISelectionManager>(),
            Mock.Of<IElementCommands>(),
            Mock.Of<IGuiCommands>(),
            fileCommands.Object,
            setVariableLogic ?? Mock.Of<ISetVariableLogic>(),
            Mock.Of<IUndoManager>(),
            Mock.Of<IVariableInCategoryPropagationLogic>(),
            Mock.Of<IHotkeyManager>(),
            wireframeObjectManager.Object,
            Mock.Of<IUiSettingsService>(),
            new Layer(),
            System.Drawing.Color.White,
            System.Drawing.Color.White,
            new Camera(),
            Mock.Of<IGumCursorState>(),
            pluginManager.Object,
            new CanvasDisplayScale());
    }
}
