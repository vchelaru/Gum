using Gum.ProjectServices.Editing;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.PropertyGridHelpers.Converters;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Globalization;

namespace Gum.Presentation.Tests;

public class ElementCommandsTests : BaseTestClass
{
    private readonly ElementCommands _sut;

    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IGuiCommands> _guiCommands;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IVariableInCategoryPropagationLogic> _variableInCategoryPropagationLogic;
    private readonly Mock<IWireframeObjectManager> _wireframeObjectManager;
    private readonly Mock<IPluginManager> _pluginManager;
    private readonly Mock<IProjectManager> _projectManager;
    private readonly Mock<IProjectState> _projectState;

    private ObjectFinder ObjectFinder => ObjectFinder.Self;

    public ElementCommandsTests()
    {
        _selectedState = new Mock<ISelectedState>();
        _guiCommands = new Mock<IGuiCommands>();
        _fileCommands = new Mock<IFileCommands>();
        _variableInCategoryPropagationLogic = new Mock<IVariableInCategoryPropagationLogic>();
        _wireframeObjectManager = new Mock<IWireframeObjectManager>();
        _pluginManager = new Mock<IPluginManager>();
        _projectManager = new Mock<IProjectManager>();
        _projectState = new Mock<IProjectState>();

        _sut = new ElementCommands(
            _selectedState.Object,
            _guiCommands.Object,
            _fileCommands.Object,
            _variableInCategoryPropagationLogic.Object,
            _wireframeObjectManager.Object,
            _pluginManager.Object,
            _projectManager.Object,
            _projectState.Object,
            new Gum.ProjectServices.Editing.InstanceCreationLogic(),
            new Gum.ProjectServices.Editing.StateCreationLogic(),
            new Gum.ProjectServices.Editing.ExposedNameSync(), new Gum.ProjectServices.Editing.CategoryVariablePropagator(),
            new Gum.ProjectServices.Editing.VariableReferenceCascade());
    }

    [Fact]
    public void AddCategory_ShouldAddCategoryStateVariable_WithAvailableStatesConverter()
    {
        ComponentSave component = new();
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        StateSaveCategory category = _sut.AddCategory(component, "MyCategory");

        VariableSave? stateVariable = component.DefaultState.Variables
            .FirstOrDefault(item => item.Name == "MyCategoryState");

        stateVariable.ShouldNotBeNull();
        stateVariable.CustomTypeConverter.ShouldBeOfType<AvailableStatesConverter>();
        ((AvailableStatesConverter)stateVariable.CustomTypeConverter).CategoryName.ShouldBe("MyCategory");
    }

    [Fact]
    public void AddBehaviorTo_ShouldReferenceTheBehaviorAndAddItsCategoryWithTheToolsExtras()
    {
        BehaviorSave behavior = new() { Name = "ButtonBehavior" };
        StateSaveCategory behaviorCategory = new() { Name = "ButtonCategory" };
        behaviorCategory.States.Add(new StateSave { Name = "Enabled" });
        behavior.Categories.Add(behaviorCategory);
        GumProjectSave project = new();
        project.Behaviors.Add(behavior);
        _projectManager.SetupGet(x => x.GumProjectSave).Returns(project);
        ComponentSave component = new() { Name = "MyButton" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        _sut.AddBehaviorTo("ButtonBehavior", component);

        component.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "ButtonBehavior" });
        StateSaveCategory category = component.Categories.ShouldHaveSingleItem();
        category.States.Select(item => item.Name).ShouldBe(new[] { "Enabled" });
        VariableSave stateVariable = component.GetDefaultStateOrThrow().Variables.Single(item => item.Name == "ButtonCategoryState");
        stateVariable.CustomTypeConverter.ShouldBeOfType<AvailableStatesConverter>();
        _pluginManager.Verify(x => x.CategoryAdd(category), Times.Once);
        _pluginManager.Verify(x => x.BehaviorReferencesChanged(component), Times.Once);
        _fileCommands.Verify(x => x.TryAutoSaveElement(component), Times.Once);
    }

    [Fact]
    public void MoveSelectedObjectsBy_ComponentWithOnlyACategorySelected_DoesNotThrow()
    {
        // Selecting a category in the States tab leaves no state selected.
        ComponentSave component = new() { Name = "MyComponent" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.DefaultState.SetValue("X", 10f);
        _selectedState.SetupGet(x => x.SelectedComponent).Returns(component);
        _selectedState.SetupGet(x => x.SelectedElement).Returns(component);
        _selectedState.SetupGet(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        _selectedState.SetupGet(x => x.SelectedStateCategorySave).Returns(new StateSaveCategory { Name = "MyCategory" });
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns((StateSave?)null);

        _sut.MoveSelectedObjectsBy(1, 0);

        component.DefaultState.GetValue("X").ShouldBe(10f);
    }

    [Fact]
    public void AddState_WithDesiredIndex_InsertsAtThatIndex()
    {
        // Duplicate State passes the index right after the original.
        ComponentSave component = new() { Name = "MyComponent" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new() { Name = "MyCategory" };
        category.States.Add(new StateSave { Name = "First" });
        category.States.Add(new StateSave { Name = "Second" });
        component.Categories.Add(category);

        _sut.AddState(component, category, new StateSave { Name = "FirstCopy" }, desiredIndex: 1);

        category.States.Select(item => item.Name).ShouldBe(new[] { "First", "FirstCopy", "Second" });
    }

    [Fact]
    public void AddInstance_AddsInstanceToProject()
    {
        ComponentSave component = new();

        _sut.AddInstance(component, "NewInstanceName", "Sprite");

        component.Instances.Count.ShouldBe(1);
        component.Instances[0].Name.ShouldBe("NewInstanceName");
        component.Instances[0].BaseType.ShouldBe("Sprite");
    }

    [Fact]
    public void AddInstance_WithParent_ParentIsSetBeforeTheTreeAndCanvasRefresh()
    {
        ComponentSave component = new();
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        List<object?> parentsSeenByRefresh = new List<object?>();
        _guiCommands.Setup(x => x.RefreshElementTreeView(component))
            .Callback(() => parentsSeenByRefresh.Add(component.DefaultState.GetValue("Child.Parent")));
        _wireframeObjectManager.Setup(x => x.RefreshAll(true, It.IsAny<bool>()))
            .Callback(() => parentsSeenByRefresh.Add(component.DefaultState.GetValue("Child.Parent")));

        _sut.AddInstance(component, "Child", "Sprite", parentName: "Holder");

        parentsSeenByRefresh.ShouldBe(new object?[] { "Holder", "Holder" });
    }

    [Fact]
    public void AddInstance_ShouldNotifyPlugins()
    {
        ComponentSave component = new();
        _sut.AddInstance(component, "NewInstanceName", "Sprite");
        _pluginManager.Verify(
            x => x.InstanceAdd(
                It.IsAny<ElementSave>(),
                It.Is<InstanceSave>(i => i.Name == "NewInstanceName" && i.BaseType == "Sprite")),
            Times.Once);
    }

    [Fact]
    public void GetUniqueNameForNewInstance_ShouldReturnDefaultName()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.GumProjectSave = project;

        StandardElementSave text = new()
        {
            Name = "Text"
        };
        ObjectFinder.GumProjectSave.StandardElements.Add(text);

        ComponentSave component = new();

        // act
        string name = _sut.GetUniqueNameForNewInstance(text, component);

        // assert
        name.ShouldBe("TextInstance");
    }

    [Fact]
    public void GetUniqueNameForNewInstance_ShouldIncrement_OnMatchingName()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.GumProjectSave = project;

        StandardElementSave text = new()
        {
            Name = "Text"
        };
        ObjectFinder.GumProjectSave.StandardElements.Add(text);

        ComponentSave component = new();
        component.Instances.Add(new InstanceSave
        {
            Name = "TextInstance"
        });

        // act
        string name = _sut.GetUniqueNameForNewInstance(text, component);

        // assert
        name.ShouldBe("TextInstance1");
    }

    #region ModifyVariable

    [Fact]
    public void ModifyVariable_ReferenceReadsAbsoluteRightOfDraggedInstance_MaterializesLiveResolvedValueIntoStateSave()
    {
        // Repro for a live-drag bug: while dragging Source, a sibling's "X = Source.AbsoluteRight"
        // reference must track Source's live position - not the position from before this drag
        // tick started. ModifyVariable is called on every drag tick (ElementCommands.MoveSelectedObjectsBy),
        // so its ElementSave-overload ApplyVariableReferences call must resolve against a live root
        // that already reflects Source's just-applied position, or the materialized value goes stale
        // and later gets overwritten back to the pre-drag value when the wireframe next refreshes
        // from the (never-updated) StateSave scalar.
        GumExpressionService.Initialize();

        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(defaultState);

        InstanceSave sourceInstance = new InstanceSave { Name = "Source", BaseType = "Container", ParentContainer = component };
        InstanceSave targetInstance = new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = component };
        component.Instances.Add(sourceInstance);
        component.Instances.Add(targetInstance);

        StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
        containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(containerStandard);
        project.Components.Add(component);
        ObjectFinder.GumProjectSave = project;

        defaultState.Variables.Add(new VariableSave { Name = "Source.X", Value = 0f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.XUnits", Value = PositionUnitType.PixelsFromLeft, Type = "PositionUnitType", SetsValue = true });
        // The existing scalar the reference will overwrite - also what gives ApplyVariableReferencesOnSpecificOwner
        // the left-side type ("float") it needs to cast the resolved AbsoluteRight value to.
        defaultState.Variables.Add(new VariableSave { Name = "Target.X", Value = 0f, Type = "float", SetsValue = true });

        VariableListSave<string> targetRefs = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        targetRefs.Value.Add("X = Source.AbsoluteRight");
        defaultState.VariableLists.Add(targetRefs);

        GraphicalUiElement rootGue = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement sourceGue = new GraphicalUiElement(new InvisibleRenderable()) { Name = "Source", Width = 40f };
        sourceGue.Parent = rootGue;

        _selectedState.SetupGet(x => x.SelectedElement).Returns(component);
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
        _selectedState.SetupGet(x => x.CustomCurrentStateSave).Returns((StateSave)null);

        _wireframeObjectManager.Setup(x => x.GetRepresentation(sourceInstance, null)).Returns(sourceGue);
        _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(rootGue);

        // Drag Source 100px to the right.
        _sut.ModifyVariable("X", 100f, sourceInstance);

        // AbsoluteRight = AbsoluteX (100, the just-applied drag position) + Width (40) = 140.
        // A stale/unresolved reference would leave Target.X unset (null) or resolved against
        // Source's pre-drag X (0 + 40 = 40).
        defaultState.GetValue("Target.X").ShouldBe(140f);
    }

    // Reader was opened once, then edited elsewhere: the row names an instance with a dash only while that instance exists.
    [Theory]
    [InlineData("X = Components/Holder.X-Box.X", "Holder", "X-Box", false, 90f)]
    [InlineData("X = my-box.X", "Reader", "my-box", true, 10f)]
    public void ModifyVariable_InstanceNamedInARowAddedOrRemovedSinceTheRowWasRead_UpdatesTheRow(string line, string elementName,
        string instanceName, bool isAdded, float expected)
    {
        GumExpressionService.Initialize();
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.GumProjectSave = project;
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        project.StandardElements.Add(container);
        ComponentSave reader = AddComponent("Reader");
        ComponentSave holder = AddComponent("Holder");
        holder.DefaultState.Variables.Add(new VariableSave { Name = "X", Value = 100f, Type = "float", SetsValue = true });
        InstanceSave box = new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = reader };
        reader.Instances.Add(box);
        reader.DefaultState.Variables.Add(new VariableSave { Name = "X", Value = 0f, Type = "float", SetsValue = true });
        reader.DefaultState.Variables.Add(new VariableSave { Name = "Box.X", Value = 0f, Type = "float", SetsValue = true });
        reader.DefaultState.VariableLists.Add(
            new VariableListSave<string> { Type = "string", Name = "VariableReferences", Value = { line } });
        ElementSave edited = ObjectFinder.GetElementSave(elementName)!;
        InstanceSave dashed = new InstanceSave { Name = instanceName, BaseType = "Container", ParentContainer = edited };
        if (!isAdded)
        {
            edited.Instances.Add(dashed);
        }
        VariableReferenceGraph.GetFor(reader);
        if (isAdded)
        {
            edited.Instances.Add(dashed);
            reader.DefaultState.Variables.Add(new VariableSave { Name = instanceName + ".X", Value = 0f, Type = "float", SetsValue = true });
        }
        else
        {
            edited.Instances.Remove(dashed);
        }
        InstanceSave dragged = isAdded ? dashed : box;
        GraphicalUiElement root = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement draggedGue = new GraphicalUiElement(new InvisibleRenderable()) { Name = dragged.Name, Parent = root };
        _selectedState.SetupGet(x => x.SelectedElement).Returns(reader);
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns(reader.DefaultState);
        _wireframeObjectManager.Setup(x => x.GetRepresentation(dragged, null)).Returns(draggedGue);
        _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(root);

        _sut.ModifyVariable("X", 10f, dragged);

        reader.DefaultState.GetValue("X").ShouldBe(expected);

        ComponentSave AddComponent(string name)
        {
            ComponentSave component = new ComponentSave { Name = name };
            component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
            project.Components.Add(component);
            return component;
        }
    }

    [Fact]
    public void ModifyVariable_WidthUnitsAbsoluteMultipliedByFontScale_ShouldDividePixelDeltaByGlobalFontScale()
    {
        // Rendered pixel width = raw Width * GlobalFontScale (GraphicalUiElement.UpdateDimensions's
        // AbsoluteMultipliedByFontScale case), so a raw 1:1 pixel-delta-to-Width mapping (correct for
        // plain Absolute) over-scales the drag by GlobalFontScale - reported as resize "multiplying
        // the cursor movement" when Font Scale != 1.
        float originalFontScale = GraphicalUiElement.GlobalFontScale;
        try
        {
            GraphicalUiElement.GlobalFontScale = 4f;

            ScreenSave screen = new ScreenSave { Name = "FontScaleScreen" };
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
            screen.States.Add(defaultState);

            InstanceSave instance = new InstanceSave { Name = "RectangleInstance", BaseType = "Container", ParentContainer = screen };
            screen.Instances.Add(instance);

            StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
            containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });

            GumProjectSave project = new GumProjectSave();
            project.StandardElements.Add(containerStandard);
            project.Screens.Add(screen);
            ObjectFinder.GumProjectSave = project;

            defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.Width", Value = 50f, Type = "float", SetsValue = true });
            defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.WidthUnits", Value = DimensionUnitType.AbsoluteMultipliedByFontScale, Type = "DimensionUnitType", SetsValue = true });

            GraphicalUiElement rootGue = new GraphicalUiElement(new InvisibleRenderable());
            GraphicalUiElement gue = new GraphicalUiElement(new InvisibleRenderable())
                { Name = "RectangleInstance", Width = 50f, WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale, Tag = instance };
            gue.Parent = rootGue;

            _selectedState.SetupGet(x => x.SelectedElement).Returns(screen);
            _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
            _selectedState.SetupGet(x => x.CustomCurrentStateSave).Returns((StateSave)null);

            _wireframeObjectManager.Setup(x => x.GetRepresentation(instance, null)).Returns(gue);
            _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(rootGue);

            // Dragging by 20 real pixels should change the raw stored Width by 20/4=5 (not 20).
            float result = _sut.ModifyVariable("Width", 20f, instance);

            result.ShouldBe(55f, tolerance: 0.0001f);
        }
        finally
        {
            GraphicalUiElement.GlobalFontScale = originalFontScale;
        }
    }

    [Fact]
    public void ModifyVariable_ElementWithWidthUnitsAbsoluteMultipliedByFontScale_ShouldDividePixelDeltaByGlobalFontScale()
    {
        float originalFontScale = GraphicalUiElement.GlobalFontScale;
        try
        {
            GraphicalUiElement.GlobalFontScale = 4f;

            ComponentSave component = new ComponentSave { Name = "FontScaleComponent", BaseType = "Container" };
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
            component.States.Add(defaultState);
            defaultState.Variables.Add(new VariableSave { Name = "Width", Value = 50f, Type = "float", SetsValue = true });
            defaultState.Variables.Add(new VariableSave { Name = "WidthUnits", Value = DimensionUnitType.AbsoluteMultipliedByFontScale, Type = "DimensionUnitType", SetsValue = true });

            GumProjectSave project = new GumProjectSave();
            project.Components.Add(component);
            ObjectFinder.GumProjectSave = project;

            GraphicalUiElement gue = new GraphicalUiElement(new InvisibleRenderable())
                { Width = 50f, WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale, Tag = component };

            _selectedState.SetupGet(x => x.SelectedElement).Returns(component);
            _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
            _wireframeObjectManager.Setup(x => x.GetRepresentation(component)).Returns(gue);
            _wireframeObjectManager.Setup(x => x.GetSelectedRepresentation()).Returns(gue);
            _projectManager.SetupGet(x => x.GumProjectSave).Returns(project);

            float result = _sut.ModifyVariable("Width", 20f, component);

            result.ShouldBe(55f, tolerance: 0.0001f);
        }
        finally
        {
            GraphicalUiElement.GlobalFontScale = originalFontScale;
        }
    }

    [Fact]
    public void ModifyVariable_DragThenReleaseOnRectScreenScenario_TracksCorrectlyThroughoutWithNoReversion()
    {
        // Reproduces the real RectScreen.gusx repro reported by the user: RectangleInstance1 has
        // "X = RectangleInstance.AbsoluteRight". Drags RectangleInstance across several ticks (like
        // real mouse-move deltas), then replicates EditorContext.DoEndOfSettingValuesLogic's release
        // commit loop (iterate stateSave.Variables in file order, SetVariableLogic.PropertyValueChanged
        // -> VariableReferenceLogic.DoVariableReferenceReaction for each variable that changed since
        // the drag started). Asserts every step tracks correctly and release never reverts the value -
        // pins the ElementCommands.ModifyVariable fix at the data/logic layer. (The on-load flicker
        // the user still saw after this fix was a separate root cause - Absolute* references resolving
        // against stale, pre-layout geometry during suspended wireframe construction - fixed in
        // WireframeObjectManager.RefreshAll and pinned by WireframeObjectManagerVariableReferenceTests.)
        GumExpressionService.Initialize();

        ScreenSave screen = new ScreenSave { Name = "RectScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave rectInstance = new InstanceSave { Name = "RectangleInstance", BaseType = "Rectangle", ParentContainer = screen };
        InstanceSave rectInstance1 = new InstanceSave { Name = "RectangleInstance1", BaseType = "Rectangle", ParentContainer = screen };
        screen.Instances.Add(rectInstance);
        screen.Instances.Add(rectInstance1);

        StandardElementSave rectangleStandard = new StandardElementSave { Name = "Rectangle" };
        rectangleStandard.States.Add(new StateSave { Name = "Default", ParentContainer = rectangleStandard });

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(rectangleStandard);
        project.Screens.Add(screen);
        ObjectFinder.GumProjectSave = project;

        // Matches RectScreen.gusx exactly (file order: RectangleInstance's vars, then RectangleInstance1's).
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.Height", Value = 154f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.Width", Value = 225f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.X", Value = 394f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance.Y", Value = 139f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance1.Height", Value = 154f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance1.Width", Value = 225f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance1.X", Value = 619f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "RectangleInstance1.Y", Value = 314f, Type = "float", SetsValue = true });

        VariableListSave<string> refs = new VariableListSave<string> { Type = "string", Name = "RectangleInstance1.VariableReferences" };
        refs.Value.Add("X=RectangleInstance.AbsoluteRight");
        defaultState.VariableLists.Add(refs);

        GraphicalUiElement rootGue = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement rectGue = new GraphicalUiElement(new InvisibleRenderable()) { Name = "RectangleInstance", X = 394f, Width = 225f, Tag = rectInstance };
        GraphicalUiElement rectGue1 = new GraphicalUiElement(new InvisibleRenderable()) { Name = "RectangleInstance1", X = 619f, Width = 225f, Tag = rectInstance1 };
        rectGue.Parent = rootGue;
        rectGue1.Parent = rootGue;

        _selectedState.SetupGet(x => x.SelectedElement).Returns(screen);
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
        _selectedState.SetupGet(x => x.CustomCurrentStateSave).Returns((StateSave)null);

        _wireframeObjectManager.Setup(x => x.GetRepresentation(rectInstance, null)).Returns(rectGue);
        _wireframeObjectManager.Setup(x => x.GetRepresentation(screen)).Returns(rootGue);
        _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(rootGue);

        defaultState.GetValue("RectangleInstance1.X").ShouldBe(619f, "before drag");

        // Pre-drag snapshot, matching what EditorContext.GrabbedState.StateSave would hold.
        float preDragRectX = 394f;
        float preDragRect1X = 619f;

        // Simulate 3 mouse-move ticks of +10px each (real drags fire ModifyVariable every tick).
        // AbsoluteRight = X + Width(225), so it must track 619 -> 629 -> 639 -> 649 exactly.
        float[] expectedAfterEachTick = { 629f, 639f, 649f };
        for (int tick = 1; tick <= 3; tick++)
        {
            _sut.ModifyVariable("X", 10f, rectInstance);

            defaultState.GetValue("RectangleInstance1.X").ShouldBe(expectedAfterEachTick[tick - 1], $"state after drag tick {tick}");
            rectGue1.X.ShouldBe(expectedAfterEachTick[tick - 1], $"live GUE after drag tick {tick}");
        }

        // Simulate EditorContext.DoEndOfSettingValuesLogic's release commit loop: iterate
        // stateSave.Variables in order, and for each one that changed since the drag started,
        // fire the same reaction SetVariableLogic.PropertyValueChanged would (DoVariableReferenceReaction).
        var wireframeCommandsMock = new Mock<IWireframeCommands>();
        var dialogServiceMock = new Mock<IDialogService>();
        var fileCommandsMock = new Mock<IFileCommands>();
        var dispatcherMock = new Mock<IDispatcher>();
        var variableReferenceLogic = new VariableReferenceLogic(
            _guiCommands.Object, wireframeCommandsMock.Object, dialogServiceMock.Object,
            fileCommandsMock.Object, new VariableReferenceValidator(), new VariableReferenceCascade(), dispatcherMock.Object, _wireframeObjectManager.Object);

        foreach (var possiblyChangedVariable in defaultState.Variables.ToList())
        {
            object oldValue = possiblyChangedVariable.Name switch
            {
                "RectangleInstance.X" => preDragRectX,
                "RectangleInstance1.X" => preDragRect1X,
                _ => defaultState.GetValue(possiblyChangedVariable.Name)
            };
            var newValue = defaultState.GetValue(possiblyChangedVariable.Name);
            if (Equals(oldValue, newValue)) continue;

            var instance = screen.GetInstance(possiblyChangedVariable.SourceObject);
            variableReferenceLogic.DoVariableReferenceReaction(screen, instance,
                possiblyChangedVariable.GetRootName(), defaultState, possiblyChangedVariable.Name, trySave: false);

            // Release must never revert the drag's resolved value.
            defaultState.GetValue("RectangleInstance1.X").ShouldBe(649f, $"after release commit of {possiblyChangedVariable.Name}");
        }
    }

    [Fact]
    public void ModifyVariable_WidthUnitsRatio_ShouldRedistributeComplementaryChangeToRatioSibling()
    {
        // #4395 follow-up: dragging a Ratio-typed Width/Height handle used to apply the raw pixel
        // delta 1:1 to the Ratio number, which (since a Ratio value's rendered pixel size depends on
        // every Ratio sibling's value, not just its own) made the drag snap to extreme sizes instead
        // of tracking the cursor. 100px-wide container, two Ratio=1 children (50px each) - shrinking
        // FirstItem by 1px should grow SecondItem by 1px in response.
        ScreenSave screen = new ScreenSave { Name = "RatioScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave firstInstance = new InstanceSave { Name = "FirstItem", BaseType = "Container", ParentContainer = screen };
        InstanceSave secondInstance = new InstanceSave { Name = "SecondItem", BaseType = "Container", ParentContainer = screen };
        screen.Instances.Add(firstInstance);
        screen.Instances.Add(secondInstance);

        StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
        containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(containerStandard);
        project.Screens.Add(screen);
        ObjectFinder.GumProjectSave = project;

        defaultState.Variables.Add(new VariableSave { Name = "FirstItem.Width", Value = 1f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "FirstItem.WidthUnits", Value = DimensionUnitType.Ratio, Type = "DimensionUnitType", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "SecondItem.Width", Value = 1f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "SecondItem.WidthUnits", Value = DimensionUnitType.Ratio, Type = "DimensionUnitType", SetsValue = true });

        GraphicalUiElement rootGue = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement firstGue = new GraphicalUiElement(new InvisibleRenderable())
            { Name = "FirstItem", Width = 1f, WidthUnits = DimensionUnitType.Ratio, Tag = firstInstance };
        GraphicalUiElement secondGue = new GraphicalUiElement(new InvisibleRenderable())
            { Name = "SecondItem", Width = 1f, WidthUnits = DimensionUnitType.Ratio, Tag = secondInstance };
        firstGue.Parent = rootGue;
        secondGue.Parent = rootGue;
        // Sets the rendered pixel size directly, bypassing the real Ratio layout pass (which would
        // need a full parent-driven children-layout run) - both start at 50px in a 100px container.
        ((IPositionedSizedObject)firstGue).Width = 50f;
        ((IPositionedSizedObject)secondGue).Width = 50f;

        _selectedState.SetupGet(x => x.SelectedElement).Returns(screen);
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
        _selectedState.SetupGet(x => x.CustomCurrentStateSave).Returns((StateSave)null);

        _wireframeObjectManager.Setup(x => x.GetRepresentation(firstInstance, null)).Returns(firstGue);
        _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(rootGue);

        float result = _sut.ModifyVariable("Width", -1f, firstInstance);

        result.ShouldBe(0.98f, tolerance: 0.0001f);
        ((float)defaultState.GetValue("FirstItem.Width")).ShouldBe(0.98f, tolerance: 0.0001f);
        ((float)defaultState.GetValue("SecondItem.Width")).ShouldBe(1.02f, tolerance: 0.0001f);
        firstGue.Width.ShouldBe(0.98f, tolerance: 0.0001f);
        secondGue.Width.ShouldBe(1.02f, tolerance: 0.0001f);
    }

    [Fact]
    public void ModifyVariable_WidthUnitsRatio_WithNoRatioSiblings_ShouldLeaveRatioValueUnchanged()
    {
        // A sole Ratio-typed child always fills all available space regardless of its Ratio value,
        // so there's nothing to redistribute to - the drag can't produce a visible size change, and
        // the stored Ratio value is left as-is rather than growing unboundedly with every drag tick.
        ScreenSave screen = new ScreenSave { Name = "RatioScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave firstInstance = new InstanceSave { Name = "FirstItem", BaseType = "Container", ParentContainer = screen };
        screen.Instances.Add(firstInstance);

        StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
        containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(containerStandard);
        project.Screens.Add(screen);
        ObjectFinder.GumProjectSave = project;

        defaultState.Variables.Add(new VariableSave { Name = "FirstItem.Width", Value = 1f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "FirstItem.WidthUnits", Value = DimensionUnitType.Ratio, Type = "DimensionUnitType", SetsValue = true });

        GraphicalUiElement rootGue = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement firstGue = new GraphicalUiElement(new InvisibleRenderable())
            { Name = "FirstItem", Width = 1f, WidthUnits = DimensionUnitType.Ratio, Tag = firstInstance };
        firstGue.Parent = rootGue;
        ((IPositionedSizedObject)firstGue).Width = 100f;

        _selectedState.SetupGet(x => x.SelectedElement).Returns(screen);
        _selectedState.SetupGet(x => x.SelectedStateSave).Returns(defaultState);
        _selectedState.SetupGet(x => x.CustomCurrentStateSave).Returns((StateSave)null);

        _wireframeObjectManager.Setup(x => x.GetRepresentation(firstInstance, null)).Returns(firstGue);
        _wireframeObjectManager.SetupGet(x => x.RootGue).Returns(rootGue);

        float result = _sut.ModifyVariable("Width", -1f, firstInstance);

        result.ShouldBe(1f);
        ((float)defaultState.GetValue("FirstItem.Width")).ShouldBe(1f);
        firstGue.Width.ShouldBe(1f);
    }

    #endregion

    [Fact]
    public void GetUniqueNameForNewInstance_WithBehaviorSave_ShouldReturnDefaultName()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.GumProjectSave = project;

        StandardElementSave text = new()
        {
            Name = "Text"
        };
        ObjectFinder.GumProjectSave.StandardElements.Add(text);

        BehaviorSave behavior = new();

        // act
        string name = _sut.GetUniqueNameForNewInstance(text, behavior);

        // assert
        name.ShouldBe("TextInstance");
    }

    [Fact]
    public void GetUniqueNameForNewInstance_WithBehaviorSave_ShouldIncrement_OnMatchingName()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.GumProjectSave = project;

        StandardElementSave text = new()
        {
            Name = "Text"
        };
        ObjectFinder.GumProjectSave.StandardElements.Add(text);

        BehaviorSave behavior = new();
        behavior.RequiredInstances.Add(new BehaviorInstanceSave
        {
            Name = "TextInstance"
        });

        // act
        string name = _sut.GetUniqueNameForNewInstance(text, behavior);

        // assert
        name.ShouldBe("TextInstance1");
    }

    // SortVariables runs on every project save. Czech collation sorts "ch" after "h", so a
    // CurrentCulture sort writes a different variable order on a cs-CZ machine (#5207).
    [Fact]
    public void SortVariables_OrdersTheSame_UnderADifferentCulture()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("cs-CZ");
            ComponentSave component = new() { Name = "MyComponent" };
            StateSave defaultState = new() { Name = "Default", ParentContainer = component };
            defaultState.Variables.Add(new VariableSave { Name = "HealthBar.X", Type = "float", Value = 1f });
            defaultState.Variables.Add(new VariableSave { Name = "CheckBox.X", Type = "float", Value = 2f });
            component.States.Add(defaultState);

            _sut.SortVariables(component);

            defaultState.Variables.Select(item => item.Name).ShouldBe(new[] { "CheckBox.X", "HealthBar.X" });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
