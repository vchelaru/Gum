using Gum.ProjectServices.Editing;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using GumRuntime;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Wireframe;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Presentation.Tests;

public class VariableReferenceLogicTests : BaseTestClass
{
    private readonly Mock<IGuiCommands> _guiCommandsMock;
    private readonly Mock<IDialogService> _dialogServiceMock;
    private readonly Mock<IDispatcher> _dispatcherMock;
    private readonly Mock<IWireframeObjectManager> _wireframeObjectManagerMock;
    private readonly VariableReferenceLogic _sut;

    public VariableReferenceLogicTests()
    {
        _guiCommandsMock = new Mock<IGuiCommands>();
        _dialogServiceMock = new Mock<IDialogService>();
        _dispatcherMock = new Mock<IDispatcher>();
        _wireframeObjectManagerMock = new Mock<IWireframeObjectManager>();
        _sut = new VariableReferenceLogic(
            _guiCommandsMock.Object,
            new Mock<IWireframeCommands>().Object,
            _dialogServiceMock.Object,
            new Mock<IFileCommands>().Object,
            new VariableReferenceValidator(), new VariableReferenceCascade(),
            _dispatcherMock.Object,
            _wireframeObjectManagerMock.Object);
    }

    #region GetAssignmentSyntax

    [Fact]
    public void GetAssignmentSyntax_EmptyString_ReturnsNull()
    {
        var result = _sut.GetAssignmentSyntax("");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetAssignmentSyntax_NumericLiteralAssignment_ReturnsAssignment()
    {
        var result = _sut.GetAssignmentSyntax("Width=100");

        result.ShouldNotBeNull();
        result.Left.ToString().ShouldBe("Width");
    }

    [Fact]
    public void GetAssignmentSyntax_PlainIdentifier_ReturnsNull()
    {
        var result = _sut.GetAssignmentSyntax("hello");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetAssignmentSyntax_SimpleVariableAssignment_ReturnsLeftAndRight()
    {
        var result = _sut.GetAssignmentSyntax("X=Y");

        result.ShouldNotBeNull();
        result.Left.ToString().ShouldBe("X");
        result.Right.ToString().ShouldBe("Y");
    }

    [Fact]
    public void GetAssignmentSyntax_SlashSyntaxRightSide_ReturnsAssignment()
    {
        // Gum uses slash syntax like "Components/Button.Width"; ConvertToCSharpSyntax converts it to valid C#
        var result = _sut.GetAssignmentSyntax("Width=Components/Button.Width");

        result.ShouldNotBeNull();
    }

    #endregion

    #region ReactIfChangedMemberIsVariableReference

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_ColorAssignment_StaysCollapsed()
    {
        // "Background.Color" has no explicit left side, so AddImpliedLeftSide runs first,
        // converting it to "Color = Background.Color" - but composite expansion no longer runs
        // at authoring time, so the line stays collapsed on disk. Expansion happens at apply
        // time instead (GumRuntime.ElementSaveExtensions.ApplyVariableReferences).
        (StateSave defaultState, VariableListSave<string> varList) =
            BuildOwnerWithChannelsAndReference("Background.Color", "Red", "Green", "Blue");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("Color = Background.Color");
    }

    [Theory]
    [InlineData("//X = Leader.X")]
    [InlineData("// note about the row")]
    [InlineData("  //Leader.X")]
    public void ReactIfChangedMemberIsVariableReference_CommentedLine_IsLeftUntouched(string line)
    {
        // A commented line must never be expanded as shorthand ("Leader.X" -> "X = Leader.X"), or
        // commenting a reference out would turn it into a broken assignment.
        (StateSave defaultState, VariableListSave<string> varList) =
            BuildOwnerWithChannelsAndReference(line, "Red", "Green", "Blue");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.ShouldBe(new[] { line });
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_FillColorAssignment_StaysCollapsed()
    {
        (StateSave defaultState, VariableListSave<string> varList) =
            BuildOwnerWithChannelsAndReference("FillColor = Background.FillColor", "FillRed", "FillGreen", "FillBlue");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("FillColor = Background.FillColor");
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_NonCompositeColorName_IsNotExpanded()
    {
        // "BackgroundColor" contains the "Color" token but the owner has no Background* channels, so it is not
        // a real composite; it must be left intact for normal validation rather than mangled into
        // BackgroundRed/Green/Blue.
        (StateSave defaultState, VariableListSave<string> varList) = BuildOwnerWithChannelsAndReference(
            "BackgroundColor = OtherInstance.BackgroundColor", "Red", "Green", "Blue");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("BackgroundColor = OtherInstance.BackgroundColor");
    }

    // A typed row sets only its owner's variables: naming another instance on the left is refused (commented out,
    // with the form to use), never retargeted at the element's own variable (#8882).
    [Theory]
    [InlineData("Box.X = Src.X")]
    [InlineData("Box.Color = Src.Color")]
    public void ReactIfChangedMemberIsVariableReference_NewRowNamingAnotherInstanceOnTheLeft_IsCommentedWithTheFormToUse(string line)
    {
        (StateSave defaultState, VariableListSave<string> varList) = BuildComponentWithBoxAndSource(line);
        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>())).Callback<Action>(action => postedAction = action);

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.ShouldBe(new[] { "//" + line });
        postedAction.ShouldNotBeNull();
        postedAction!.Invoke();
        _dialogServiceMock.Verify(x => x.ShowMessage(It.Is<string>(message => message.Contains("Box")),
            It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    // Stored data is tolerated: a row already in the list with another instance on its left side is left as written
    // when a different row is typed, and validating the list does not comment it out.
    [Fact]
    public void VariableReferenceEdit_StoredRowNamingAnotherInstanceOnTheLeft_IsKeptWhenAnotherRowIsTyped()
    {
        (StateSave defaultState, VariableListSave<string> varList) = BuildComponentWithBoxAndSource("Box.X = Src.X");
        varList.Value.Add("Y = Src.Y");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: new List<string> { "Box.X = Src.X" });
        _sut.DoVariableReferenceReaction((ElementSave)defaultState.ParentContainer!, leftSideInstance: null,
            "VariableReferences", defaultState, "VariableReferences", trySave: false);

        varList.Value.ShouldBe(new[] { "Box.X = Src.X", "Y = Src.Y" });
        _dispatcherMock.Verify(x => x.Post(It.IsAny<Action>()), Times.Never);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_StrokeColorAssignment_StaysCollapsed()
    {
        (StateSave defaultState, VariableListSave<string> varList) =
            BuildOwnerWithChannelsAndReference("Background.StrokeColor", "StrokeRed", "StrokeGreen", "StrokeBlue");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("StrokeColor = Background.StrokeColor");
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_SuffixedColorAssignment_StaysCollapsed()
    {
        // Gradient channels carry a numeric suffix (e.g. Color2 -> Red2/Green2/Blue2).
        (StateSave defaultState, VariableListSave<string> varList) =
            BuildOwnerWithChannelsAndReference("Background.Color2", "Red2", "Green2", "Blue2");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("Color2 = Background.Color2");
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_ImpliedLeftSide_InfersLeftFromRightSide()
    {
        // "Instance.Variable" with no equals sign should infer "Variable = Instance.Variable"
        StateSave stateSave = BuildStateWithVariableReferences("VariableReferences", "Background.Width");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, stateSave, changedMember: "VariableReferences", oldValue: null);

        var varList = (List<string>)stateSave.GetVariableListSave("VariableReferences").ValueAsIList;
        varList[0].ShouldBe("Width = Background.Width");
    }

    [Theory]
    [InlineData("X = gum-logo-reverse-256.X", "X = gum-logo-reverse-256.X")]
    [InlineData("gum-logo-reverse-256.X", "X = gum-logo-reverse-256.X")]
    [InlineData("X = gum-logo-reverse-256.X + Y", "X = gum-logo-reverse-256.X + Y")]
    public void ReactIfChangedMemberIsVariableReference_InstanceReferencesOtherInstanceWithHyphenatedName_LeavesNameIntact(
        string line, string expected)
    {
        ComponentSave element = new() { Name = "MyComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);
        InstanceSave owner = new() { Name = "gum-logo-reverse-257", BaseType = "Container", ParentContainer = element };
        InstanceSave other = new() { Name = "gum-logo-reverse-256", BaseType = "Container", ParentContainer = element };
        element.Instances.Add(owner);
        element.Instances.Add(other);

        VariableListSave<string> varList = new() { Type = "string", Name = "gum-logo-reverse-257.VariableReferences" };
        varList.Value.Add(line);
        defaultState.VariableLists.Add(varList);

        GumProjectSave project = new();
        project.Components.Add(element);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.ReactIfChangedMemberIsVariableReference(
            owner, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value[0].ShouldBe(expected);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_ListChangedFromNull_RefreshesVariables()
    {
        StateSave stateSave = BuildStateWithVariableReferences("VariableReferences", "X=Y");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, stateSave, changedMember: "VariableReferences", oldValue: null);

        _guiCommandsMock.Verify(x => x.RefreshVariables(It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_ListUnchanged_DoesNotRefreshVariables()
    {
        var oldValue = new List<string> { "X=Y" };
        StateSave stateSave = BuildStateWithVariableReferences("VariableReferences", "X=Y");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, stateSave, changedMember: "VariableReferences", oldValue: oldValue);

        _guiCommandsMock.Verify(x => x.RefreshVariables(It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_NonVariableReferencesMember_DoesNotRefreshVariables()
    {
        StateSave stateSave = new StateSave();

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, stateSave, changedMember: "Width", oldValue: null);

        _guiCommandsMock.Verify(x => x.RefreshVariables(It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_QualifiedLeftSide_StripsLeftSideDotPrefix()
    {
        // A left side like "Instance.Width" should be stripped to just "Width"
        StateSave stateSave = BuildStateWithVariableReferences("VariableReferences", "Instance.Width=OtherInstance.Width");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance: null, stateSave, changedMember: "VariableReferences", oldValue: null);

        var varList = (List<string>)stateSave.GetVariableListSave("VariableReferences")!.ValueAsIList;
        varList[0].ShouldBe("Width=OtherInstance.Width");
    }

    // The owner's own name on the left is dropped: the instance's name on its row, the element's name or "this" on
    // the element's row. Only another instance's name is refused (see NewRowNamingAnotherInstanceOnTheLeft).
    [Theory]
    [InlineData("Box", "Box.X = Src.X")]
    [InlineData("Box", "Hud.X = Src.X")]
    [InlineData(null, "Hud.X = Src.X")]
    [InlineData(null, "this.X = Src.X")]
    public void ReactIfChangedMemberIsVariableReference_OwnersOwnNameOnTheLeft_IsStripped(string? ownerName, string line)
    {
        (StateSave defaultState, VariableListSave<string> varList) = BuildComponentWithBoxAndSource(line);
        InstanceSave? owner = null;
        if (ownerName != null)
        {
            owner = defaultState.ParentContainer!.GetInstance(ownerName);
            varList.Name = ownerName + ".VariableReferences";
        }

        _sut.ReactIfChangedMemberIsVariableReference(owner, defaultState, changedMember: "VariableReferences", oldValue: null);

        varList.Value.ShouldBe(new[] { "X=Src.X" });
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_WithInstance_LeavesBareRightSideNamesAsTyped()
    {
        // A bare name always means the containing component or screen. The grid does not rewrite it to the
        // instance; "@Name" or "Instance.Name" is how a row names the instance.
        var instance = new InstanceSave { Name = "myInstance" };
        StateSave stateSave = BuildStateWithVariableReferences(
            "myInstance.VariableReferences", "Width=Sin(WaveValue) + Max(Width, 1)");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance, stateSave, changedMember: "VariableReferences", oldValue: null);

        var varList = (List<string>)stateSave.GetVariableListSave("myInstance.VariableReferences")!.ValueAsIList;
        varList[0].ShouldBe("Width=Sin(WaveValue) + Max(Width, 1)");
    }

    #endregion

    #region DoVariableReferenceReaction

    [Fact]
    public void DoVariableReferenceReaction_InvalidLine_CommentsImmediatelyButDefersFailureDialog()
    {
        // Repro for issue #566: an invalid VariableReferences line is committed by focus loss
        // when the user clicks a different instance. The failure dialog used to be shown
        // synchronously inside the reaction, which pumps the WPF message loop in the middle of
        // the commit; that interleaves the pending selection change and leaves the variable grid
        // painted for the previously-selected instance. The line must still be commented out
        // synchronously (data stays consistent), but the dialog must be deferred via the
        // dispatcher so the commit and selection change settle first.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        // "X" does not exist on the screen, so validation fails for this line.
        ScreenSave screen = BuildScreenWithVariableReference(
            line: "X = Y",
            out StateSave defaultState,
            out VariableListSave<string> varList);
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        // Commented synchronously so the data model is consistent regardless of the dialog.
        varList.Value[0].ShouldStartWith("//");

        // The dialog is deferred, not shown inline during the reaction.
        _dispatcherMock.Verify(x => x.Post(It.IsAny<Action>()), Times.Once);
        _dialogServiceMock.Verify(
            x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()),
            Times.Never);

        // Once the deferred action runs (after selection settles), the dialog is shown and the
        // grid is refreshed against the now-current selection.
        postedAction.ShouldNotBeNull();
        postedAction!.Invoke();
        _dialogServiceMock.Verify(
            x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()),
            Times.Once);
        _guiCommandsMock.Verify(x => x.RefreshVariables(true), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DoVariableReferenceReaction_ReportsTheCommitKindForEveryReferencingElement(bool isFullCommit)
    {
        // Editing a style color reapplies references on every element that references it, and each
        // changed value notifies plugins. Dragging a style color therefore multiplies the plugin
        // cascade by the number of referencing elements, so those notifications have to carry the
        // commit kind too, not just the edited element's own (issue #4946).
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave colors = new ComponentSave { Name = "Styles/Colors" };
        StateSave colorsDefaultState = new StateSave { Name = "Default", ParentContainer = colors };
        colorsDefaultState.Variables.Add(new VariableSave { Name = "Red", SetsValue = true, Value = 12, Type = "int" });
        colors.States.Add(colorsDefaultState);
        project.Components.Add(colors);

        ComponentSave button = new ComponentSave { Name = "Button" };
        StateSave buttonDefaultState = new StateSave { Name = "Default", ParentContainer = button };
        buttonDefaultState.Variables.Add(new VariableSave { Name = "Red", SetsValue = true, Value = 0, Type = "int" });
        VariableListSave<string> buttonReferences = new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string"
        };
        buttonReferences.Value.Add("Red = Components/Styles/Colors.Red");
        buttonDefaultState.VariableLists.Add(buttonReferences);
        button.States.Add(buttonDefaultState);
        project.Components.Add(button);

        List<(ElementSave Element, bool IsFullCommit)> notifications = new List<(ElementSave, bool)>();
        ElementSaveExtensions.VariableChangedThroughReference = (element, _, _, _, commitKind) =>
            notifications.Add((element, commitKind));
        try
        {
            _sut.DoVariableReferenceReaction(
                parentElement: colors,
                leftSideInstance: null,
                unqualifiedMember: "Red",
                stateSave: colorsDefaultState,
                qualifiedName: "Red",
                trySave: false,
                isFullCommit: isFullCommit);
        }
        finally
        {
            ElementSaveExtensions.VariableChangedThroughReference = null!;
        }

        if (isFullCommit)
        {
            notifications.ShouldContain((button, isFullCommit));
        }
        else
        {
            // A tick of a drag runs no cascade; the full commit that ends it does (#6888).
            notifications.ShouldBeEmpty();
        }
    }

    [Fact]
    public void DoVariableReferenceReaction_InstanceVariableSet_PropagatesDeepReference()
    {
        // Scenario: ComponentA exposes Width and has a childInstance whose Width is driven by
        // "Width = Components/ComponentA.Width". When myCompA.Width is changed in a screen,
        // the reaction should propagate the new value to myCompA.childInstance.Width.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave componentA = new ComponentSave { Name = "ComponentA" };
        StateSave componentADefaultState = new StateSave { Name = "Default", ParentContainer = componentA };
        componentADefaultState.Variables.Add(new VariableSave
        {
            Name = "Width",
            SetsValue = true,
            Value = 0f,
            Type = "float"
        });
        componentA.States.Add(componentADefaultState);

        InstanceSave childInstance = new InstanceSave
        {
            Name = "childInstance",
            BaseType = "Container",
            ParentContainer = componentA
        };
        componentA.Instances.Add(childInstance);

        VariableListSave<string> childVariableReferences = new VariableListSave<string>
        {
            Name = "childInstance.VariableReferences",
            Type = "string"
        };
        childVariableReferences.Value.Add("Width = Components/ComponentA.Width");
        componentADefaultState.VariableLists.Add(childVariableReferences);

        project.Components.Add(componentA);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave screenDefaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screenDefaultState.Variables.Add(new VariableSave
        {
            Name = "myCompA.Width",
            SetsValue = true,
            Value = 100f,
            Type = "float"
        });
        screen.States.Add(screenDefaultState);

        InstanceSave myCompA = new InstanceSave
        {
            Name = "myCompA",
            BaseType = "ComponentA",
            ParentContainer = screen
        };
        screen.Instances.Add(myCompA);

        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: myCompA,
            unqualifiedMember: "Width",
            stateSave: screenDefaultState,
            qualifiedName: "myCompA.Width",
            trySave: false);

        screen.DefaultState.GetValue("myCompA.childInstance.Width").ShouldBe(100f);
    }

    [Theory]
    [InlineData("gum-logo-reverse-257", "gum-logo-reverse-256")]
    [InlineData("logoB", "logoA")]
    public void DoVariableReferenceReaction_InstanceReferencesOtherInstance_AppliesValue(string ownerName, string otherName)
    {
        // Full authoring flow for a pasted "X = <other>.X": qualify the line, then validate and apply.
        ComponentSave element = new() { Name = "MyComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);
        InstanceSave owner = new() { Name = ownerName, BaseType = "Container", ParentContainer = element };
        InstanceSave other = new() { Name = otherName, BaseType = "Container", ParentContainer = element };
        element.Instances.Add(owner);
        element.Instances.Add(other);
        defaultState.Variables.Add(new VariableSave { Name = otherName + ".X", Value = 42f, Type = "float", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = ownerName + ".X", Value = 0f, Type = "float", SetsValue = true });

        VariableListSave<string> varList = new() { Type = "string", Name = ownerName + ".VariableReferences" };
        varList.Value.Add($"X = {otherName}.X");
        defaultState.VariableLists.Add(varList);

        // The Container standard declares X so the left side resolves via GetRootVariable.
        StandardElementSave containerStandard = new() { Name = "Container" };
        StateSave containerDefault = new() { Name = "Default", ParentContainer = containerStandard };
        containerDefault.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 0f, SetsValue = true });
        containerStandard.States.Add(containerDefault);

        GumProjectSave project = new();
        project.StandardElements.Add(containerStandard);
        project.Components.Add(element);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.ReactIfChangedMemberIsVariableReference(
            owner, defaultState, changedMember: "VariableReferences", oldValue: null);
        _sut.DoVariableReferenceReaction(
            parentElement: element,
            leftSideInstance: owner,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: ownerName + ".VariableReferences",
            trySave: false);

        varList.Value[0].ShouldNotStartWith("//");
        defaultState.GetValue(ownerName + ".X").ShouldBe(42f);
    }

    [Theory]
    [InlineData("Thickness", true)]
    [InlineData(null, false)]
    public void DoVariableReferenceReaction_ShaderParameterOnLeftSide_IsAcceptedOnlyWhenSaved(string? marker, bool accepted)
    {
        // The parameter is declared by no type: only the container's saved, marked entry defines it (#7010).
        ComponentSave element = new() { Name = "MyComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);
        InstanceSave icon = new() { Name = "Icon", BaseType = "Container", ParentContainer = element };
        element.Instances.Add(icon);
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Icon.Outline_Thickness", Type = "float", SetsValue = false, ShaderParameter = marker
        });

        VariableListSave<string> varList = new() { Type = "string", Name = "Icon.VariableReferences" };
        varList.Value.Add("Outline_Thickness = 3");
        defaultState.VariableLists.Add(varList);

        GumProjectSave project = new();
        project.StandardElements.Add(new StandardElementSave { Name = "Container", States = { new StateSave { Name = "Default" } } });
        project.Components.Add(element);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.DoVariableReferenceReaction(
            parentElement: element,
            leftSideInstance: icon,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "Icon.VariableReferences",
            trySave: false);

        varList.Value[0].StartsWith("//").ShouldBe(!accepted);
    }

    [Fact]
    public void DoVariableReferenceReaction_ShaderParameterOfBaseInstance_IsAcceptedWhenDerivedElementSavedIt()
    {
        ComponentSave baseElement = new() { Name = "BaseComp" };
        baseElement.States.Add(new StateSave { Name = "Default", ParentContainer = baseElement });
        InstanceSave icon = new() { Name = "Icon", BaseType = "Container", ParentContainer = baseElement };
        baseElement.Instances.Add(icon);

        ComponentSave derived = new() { Name = "DerivedComp", BaseType = "BaseComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = derived };
        derived.States.Add(defaultState);
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Icon.Outline_Thickness", Type = "float", SetsValue = false, ShaderParameter = "Thickness"
        });
        VariableListSave<string> varList = new() { Type = "string", Name = "Icon.VariableReferences" };
        varList.Value.Add("Outline_Thickness = 3");
        defaultState.VariableLists.Add(varList);

        GumProjectSave project = new();
        project.StandardElements.Add(new StandardElementSave { Name = "Container", States = { new StateSave { Name = "Default" } } });
        project.Components.Add(baseElement);
        project.Components.Add(derived);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.DoVariableReferenceReaction(
            parentElement: derived,
            leftSideInstance: icon,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "Icon.VariableReferences",
            trySave: false);

        varList.Value[0].StartsWith("//").ShouldBeFalse();
    }

    private (ComponentSave element, StateSave state, InstanceSave icon) BuildShadedIconWithPixelSize(params string[] referenceLines)
    {
        GumExpressionService.Initialize();
        ComponentSave element = new() { Name = "MyComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);
        InstanceSave icon = new() { Name = "Icon", BaseType = "Container", ParentContainer = element };
        InstanceSave sprite = new() { Name = "Sprite", BaseType = "Container", ParentContainer = element };
        element.Instances.Add(icon);
        element.Instances.Add(sprite);

        defaultState.Variables.Add(new VariableSave { Name = "PixelSize", Type = "float", Value = 4f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Sprite.Width", Type = "float", Value = 0f, SetsValue = true });
        foreach (string name in new[] { "Outline_Thickness", "Outline_Tint__X", "Outline_Tint__Y" })
        {
            string marker = name == "Outline_Thickness" ? "Thickness" : "Tint#" + (name.EndsWith("X") ? "0/2" : "1/2");
            defaultState.Variables.Add(new VariableSave
            {
                Name = "Icon." + name, Type = "float", SetsValue = false, ShaderParameter = marker
            });
        }

        VariableListSave<string> iconRefs = new() { Type = "string", Name = "Icon.VariableReferences" };
        VariableListSave<string> spriteRefs = new() { Type = "string", Name = "Sprite.VariableReferences" };
        foreach (string line in referenceLines)
        {
            (line.StartsWith("Width") ? spriteRefs : iconRefs).Value.Add(line);
        }
        defaultState.VariableLists.Add(iconRefs);
        defaultState.VariableLists.Add(spriteRefs);

        StandardElementSave containerStandard = new() { Name = "Container" };
        StateSave containerDefault = new() { Name = "Default", ParentContainer = containerStandard };
        containerDefault.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 0f, SetsValue = true });
        containerStandard.States.Add(containerDefault);

        GumProjectSave project = new();
        project.StandardElements.Add(containerStandard);
        project.Components.Add(element);
        ObjectFinder.Self.GumProjectSave = project;
        return (element, defaultState, icon);
    }

    [Fact]
    public void DoVariableReferenceReaction_ShaderParameterOnLeftSide_WritesTheFollowedValueAndKeepsTheMarker()
    {
        (ComponentSave element, StateSave state, InstanceSave icon) = BuildShadedIconWithPixelSize("Outline_Thickness = PixelSize");

        _sut.DoVariableReferenceReaction(element, icon, "VariableReferences", state, "Icon.VariableReferences", trySave: false);

        VariableSave written = state.Variables.Single(v => v.Name == "Icon.Outline_Thickness");
        written.Value.ShouldBe(4f);
        written.ShaderParameter.ShouldBe("Thickness");
    }

    [Fact]
    public void DoVariableReferenceReaction_OneComponentVariable_DrivesAnOrdinaryVariableAndAShaderParameter()
    {
        // The #7010 example: PixelSize drives the Sprite's size and the container's shader parameter.
        (ComponentSave element, StateSave state, InstanceSave icon) = BuildShadedIconWithPixelSize(
            "Outline_Thickness = PixelSize", "Width = PixelSize");

        _sut.DoVariableReferenceReaction(element, icon, "VariableReferences", state, "Icon.VariableReferences", trySave: false);

        state.GetValue("Sprite.Width").ShouldBe(4f);
        state.GetValue("Icon.Outline_Thickness").ShouldBe(4f);
    }

    [Fact]
    public void DoVariableReferenceReaction_ShaderVectorComponentsOnLeftSide_EachWriteTheirOwnComponent()
    {
        (ComponentSave element, StateSave state, InstanceSave icon) = BuildShadedIconWithPixelSize(
            "Outline_Tint__X = PixelSize", "Outline_Tint__Y = PixelSize * 2");

        _sut.DoVariableReferenceReaction(element, icon, "VariableReferences", state, "Icon.VariableReferences", trySave: false);

        state.GetValue("Icon.Outline_Tint__X").ShouldBe(4f);
        state.GetValue("Icon.Outline_Tint__Y").ShouldBe(8f);
    }

    [Fact]
    public void DoVariableReferenceReaction_ShaderParameterOnLeftSide_FollowsTheSourceWhenItChanges()
    {
        (ComponentSave element, StateSave state, InstanceSave icon) = BuildShadedIconWithPixelSize("Outline_Thickness = PixelSize");
        _sut.DoVariableReferenceReaction(element, icon, "VariableReferences", state, "Icon.VariableReferences", trySave: false);

        state.SetValue("PixelSize", 11f, null, "float");
        _sut.DoVariableReferenceReaction(element, null, "PixelSize", state, "PixelSize", trySave: false);

        state.GetValue("Icon.Outline_Thickness").ShouldBe(11f);
    }

    [Fact]
    public void ReactIfChangedMemberIsVariableReference_AtPrefixOnInstanceRow_IsNotQualifiedWithInstanceName()
    {
        // "@Index" means "the instance that owns this row", so it must stay verbatim to survive duplication.
        var instance = new InstanceSave { Name = "myInstance" };
        StateSave stateSave = BuildStateWithVariableReferences("myInstance.VariableReferences", "Width=@Index * 10");

        _sut.ReactIfChangedMemberIsVariableReference(
            instance, stateSave, changedMember: "VariableReferences", oldValue: null);

        var varList = (List<string>)stateSave.GetVariableListSave("myInstance.VariableReferences").ValueAsIList;
        varList[0].ShouldContain("@Index");
        varList[0].ShouldNotContain("myInstance.");
    }

    [Fact]
    public void DoVariableReferenceReaction_AtPrefixOnInstanceRow_ResolvesAgainstEachOwningInstance()
    {
        GumExpressionService.Initialize();

        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        project.Screens.Add(screen);

        ComponentSave itemComponent = new ComponentSave { Name = "ItemComp" };
        StateSave itemState = new StateSave { Name = "Default", ParentContainer = itemComponent };
        itemState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        itemComponent.States.Add(itemState);
        project.Components.Add(itemComponent);

        foreach ((string name, float index) in new[] { ("Item1", 3f), ("Item2", 5f) })
        {
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = "ItemComp", ParentContainer = screen });
            defaultState.Variables.Add(new VariableSave { Name = name + ".Width", SetsValue = true, Value = 0f, Type = "float" });
            defaultState.Variables.Add(new VariableSave { Name = name + ".Index", SetsValue = true, Value = index, Type = "float" });

            // The identical row text on both instances, as a copy/paste would leave it.
            VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = name + ".VariableReferences" };
            varList.Value.Add("Width = @Index * 10");
            defaultState.VariableLists.Add(varList);
        }

        foreach (InstanceSave instance in screen.Instances)
        {
            _sut.DoVariableReferenceReaction(
                parentElement: screen,
                leftSideInstance: instance,
                unqualifiedMember: "VariableReferences",
                stateSave: defaultState,
                qualifiedName: instance.Name + ".VariableReferences",
                trySave: false);
        }

        defaultState.GetVariableListSave("Item1.VariableReferences")!.ValueAsIList[0].ShouldBe("Width = @Index * 10");
        defaultState.GetValue("Item1.Width").ShouldBe(30f);
        defaultState.GetValue("Item2.Width").ShouldBe(50f);
    }

    [Fact]
    public void DoVariableReferenceReaction_AtPrefixOnInstanceWithHyphenatedName_AcceptsLineAndResolves()
    {
        GumExpressionService.Initialize();

        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        project.Screens.Add(screen);
        ComponentSave itemComponent = new ComponentSave { Name = "ItemComp" };
        StateSave itemState = new StateSave { Name = "Default", ParentContainer = itemComponent };
        itemState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        itemComponent.States.Add(itemState);
        project.Components.Add(itemComponent);

        screen.Instances.Add(new InstanceSave { Name = "gum-logo-256", BaseType = "ItemComp", ParentContainer = screen });
        defaultState.Variables.Add(new VariableSave { Name = "gum-logo-256.Width", SetsValue = true, Value = 0f, Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "gum-logo-256.Index", SetsValue = true, Value = 3f, Type = "float" });
        VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = "gum-logo-256.VariableReferences" };
        varList.Value.Add("Width = @Index * 10");
        defaultState.VariableLists.Add(varList);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: screen.Instances[0],
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "gum-logo-256.VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("Width = @Index * 10");
        defaultState.GetValue("gum-logo-256.Width").ShouldBe(30f);
    }

    [Fact]
    public void DoVariableReferenceReaction_AtPrefixOnElementRow_ResolvesAgainstTheElement()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "Height", SetsValue = true, Value = 40f, Type = "float" });
        screen.States.Add(defaultState);
        project.Screens.Add(screen);

        VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varList.Value.Add("Width = @Height");
        defaultState.VariableLists.Add(varList);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("Width = @Height");
        defaultState.GetValue("Width").ShouldBe(40f);
    }

    [Fact]
    public void DoVariableReferenceReaction_NotOperatorOnBoolean_InvertsValue()
    {
        // "Visible = !OtherInstance.Visible" should invert the boolean.
        // Currently fails because:
        //   1. EvaluatedSyntax doesn't handle PrefixUnaryExpressionSyntax -> validation
        //      comments out the line
        //   2. GetRightSideValue passes the raw "!OtherInstance.Visible" string to
        //      RecursiveVariableFinder which returns null
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        defaultState.Variables.Add(new VariableSave { Name = "Visible", SetsValue = true, Value = true, Type = "bool" });
        defaultState.Variables.Add(new VariableSave { Name = "OtherInstance.Visible", SetsValue = true, Value = true, Type = "bool" });
        screen.States.Add(defaultState);
        project.Screens.Add(screen);

        VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varList.Value.Add("Visible = !OtherInstance.Visible");
        defaultState.VariableLists.Add(varList);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("Visible = !OtherInstance.Visible"); // not commented out
        defaultState.GetValue("Visible").ShouldBe(false);
    }

    [Fact]
    public void DoVariableReferenceReaction_RightSideReferencesOwnAbsoluteWidth_ResolvesFromWireframeRepresentation()
    {
        // AbsoluteWidth only exists on a live, already-laid-out GraphicalUiElement - it can't be
        // derived from authored StateSave data - so this locks in that the tool's apply path looks
        // up the currently-rendered wireframe representation and threads it through so the
        // evaluator can resolve it, rather than leaving it unresolved.
        GumExpressionService.Initialize();
        GraphicalUiElement.CanvasWidth = 800f;

        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "Width = AbsoluteWidth",
            out StateSave defaultState,
            out _);
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        project.Screens.Add(screen);

        // A bare GraphicalUiElement has no ContainedObject, so its IPSO Width getter falls back to
        // the static CanvasWidth - that's a real (if minimal) live layout value, not authored data,
        // which is exactly what distinguishes this from a normal state lookup.
        _wireframeObjectManagerMock.Setup(w => w.GetRepresentation(screen)).Returns(new GraphicalUiElement());

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        defaultState.GetValue("Width").ShouldBe(800f);
    }

    [Fact]
    public void DoVariableReferenceReaction_RightSideReadsCanvasHeight_BakesTheCanvasValue()
    {
        GumExpressionService.Initialize();
        float oldCanvasHeight = GraphicalUiElement.CanvasHeight;
        GraphicalUiElement.CanvasHeight = 600f;
        try
        {
            GumProjectSave project = new GumProjectSave();
            ObjectFinder.Self.GumProjectSave = project;
            ScreenSave screen = BuildScreenWithVariableReference(
                line: "Height = GraphicalUiElement.CanvasHeight - 50",
                out StateSave defaultState,
                out VariableListSave<string> varList);
            defaultState.Variables.Add(new VariableSave { Name = "Height", SetsValue = true, Value = 0f, Type = "float" });
            project.Screens.Add(screen);

            _sut.DoVariableReferenceReaction(
                parentElement: screen,
                leftSideInstance: null,
                unqualifiedMember: "VariableReferences",
                stateSave: defaultState,
                qualifiedName: "VariableReferences",
                trySave: false);

            varList.Value[0].ShouldNotStartWith("//");
            defaultState.GetValue("Height").ShouldBe(550f);
        }
        finally
        {
            GraphicalUiElement.CanvasHeight = oldCanvasHeight;
        }
    }

    [Theory]
    [InlineData("Index = 5")]
    [InlineData("AbsoluteWidth = 5")]
    public void DoVariableReferenceReaction_AssigningLiveLayoutName_CommentsLineAndExplainsWhy(string line)
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(line, out StateSave defaultState, out VariableListSave<string> varList);
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);
        string? shownMessage = null;
        _dialogServiceMock.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => shownMessage = message);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);
        postedAction!.Invoke();

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("computed from the layout");
    }

    [Fact]
    public void DoVariableReferenceReaction_AssigningAuthoredIndexVariable_AcceptsLine()
    {
        // A component can define its own variable named Index; only the layout-computed one is read-only.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference("Index = 5", out StateSave defaultState, out VariableListSave<string> varList);
        defaultState.Variables.Add(new VariableSave { Name = "Index", SetsValue = true, Value = 0f, Type = "float", IsCustomVariable = true });
        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("Index = 5");
        defaultState.GetValue("Index").ShouldBe(5f);
    }

    [Fact]
    public void DoVariableReferenceReaction_IndexOfUnknownInstance_NamesThePath()
    {
        // Item1 is not an instance of the screen, so the missing instance is named rather than the layout.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference("Width = Item1.Index", out StateSave defaultState, out VariableListSave<string> varList);

        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);
        string? shownMessage = null;
        _dialogServiceMock.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => shownMessage = message);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);
        postedAction!.Invoke();

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("The right side reads \"Item1.Index\", which \"TestScreen\" does not have.");
    }

    [Theory]
    [InlineData("Width = Item1.AbsoluteWidth")]
    [InlineData("Width = Item1.AbsoluteRight")]
    public void DoVariableReferenceReaction_AbsoluteValueOfExistingInstanceWithNothingDisplayed_ExplainsItComesFromTheLayout(string line)
    {
        // Item1 exists, so the names resolve; with nothing displayed there is no live layout to read from.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave itemType = new ComponentSave { Name = "ItemType" };
        itemType.States.Add(new StateSave { Name = "Default", ParentContainer = itemType });
        project.Components.Add(itemType);
        ScreenSave screen = BuildScreenWithVariableReference(line, out StateSave defaultState, out VariableListSave<string> varList);
        screen.Instances.Add(new InstanceSave { Name = "Item1", BaseType = "ItemType", ParentContainer = screen });
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);
        string? shownMessage = null;
        _dialogServiceMock.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => shownMessage = message);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);
        postedAction!.Invoke();

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("computed from the layout");
    }
    [Theory]
    [InlineData("Width = 5 / 0")]
    [InlineData("Width = 5.0 / 0")]
    [InlineData("Width = 5 / Zero")]
    [InlineData("Width = 5 / ZeroInt")]
    [InlineData("Width = 5 % 0")]
    [InlineData("Width = 5 % Zero")]
    [InlineData("Width = 5 / (Zero - Zero)")]
    [InlineData("Width = 5 + 3 / Zero")]
    public void DoVariableReferenceReaction_DividingByZero_CommentsLineAndSaysDivisionByZero(string line)
    {
        string? shownMessage = ReactToLineAndGetShownMessage(line, out VariableListSave<string> varList);

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("divides by zero");
    }

    [Theory]
    [InlineData("Width = (ZeroInt - 1) + 3000000000")]
    [InlineData("Width = 79228162514264337593543950335m + 1")]
    public void DoVariableReferenceReaction_ResultOutOfRange_CommentsLineAndSaysOutOfRange(string line)
    {
        string? shownMessage = ReactToLineAndGetShownMessage(line, out VariableListSave<string> varList);

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("gives a number that is out of range");
    }

    [Theory]
    [InlineData("Width = 5 / 2")]
    [InlineData("Width = 5 % 2")]
    [InlineData("Width = 5 / (Zero + 1)")]
    public void DoVariableReferenceReaction_DividingByNonZero_KeepsLine(string line)
    {
        string? shownMessage = ReactToLineAndGetShownMessage(line, out VariableListSave<string> varList);

        varList.Value[0].ShouldBe(line);
        shownMessage.ShouldBeNull();
    }

    [Fact]
    public void DoVariableReferenceReaction_UnknownNameOnRightSide_NamesTheName()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = 5 / Missing", out _);

        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("The right side reads \"Missing\", which \"TestScreen\" does not have.");
    }

    [Fact]
    public void DoVariableReferenceReaction_UnknownInstanceOnRightSide_NamesTheQualifiedPath()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = Zero + Ghost.Text", out _);

        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("The right side reads \"Ghost.Text\", which \"TestScreen\" does not have.");
        shownMessage.ShouldNotContain("cannot be evaluated");
    }

    [Fact]
    public void DoVariableReferenceReaction_SeveralUnknownNames_NamesTheFirstInReadingOrder()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = Zero + First + Second", out _);

        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("\"First\"");
        shownMessage.ShouldNotContain("\"Second\"");
    }

    [Fact]
    public void DoVariableReferenceReaction_UnknownElementOnRightSide_NamesTheElement()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = Components/Nope.Width", out _);

        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("The right side reads from \"Components/Nope\", which the project does not have.");
    }

    [Fact]
    public void DoVariableReferenceReaction_MissingVariableOnRightSide_NamesTheVariableNotDivideByZero()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = 5 / Missing", out VariableListSave<string> varList);

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("\"Missing\"");
        shownMessage.ShouldNotContain("divides by zero");
    }

    [Fact]
    public void DoVariableReferenceReaction_GuardedDivisorWithOtherFailure_NamesTheMissingVariable()
    {
        string? shownMessage = ReactToLineAndGetShownMessage("Width = (Zero > 0 ? 5 / Zero : 1) + Missing", out VariableListSave<string> varList);

        varList.Value[0].ShouldStartWith("//");
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("\"Missing\"");
        shownMessage.ShouldNotContain("divides by zero");
    }

    private string? ReactToLineAndGetShownMessage(string line, out VariableListSave<string> varList)
    {
        GumExpressionService.Initialize();
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(line, out StateSave defaultState, out varList);
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "Zero", SetsValue = true, Value = 0f, Type = "float", IsCustomVariable = true });
        defaultState.Variables.Add(new VariableSave { Name = "ZeroInt", SetsValue = true, Value = 0, Type = "int", IsCustomVariable = true });
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);
        string? shownMessage = null;
        _dialogServiceMock.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => shownMessage = message);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);
        postedAction?.Invoke();

        return shownMessage;
    }

    [Fact]
    public void DoVariableReferenceReaction_FunctionCallOnRightSide_EvaluatesAndKeepsLine()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "Width = 100 * Cos(Angle)",
            out StateSave defaultState,
            out VariableListSave<string> varList);
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "Angle", SetsValue = true, Value = 0f, Type = "float" });
        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("Width = 100 * Cos(Angle)");
        defaultState.GetValue("Width").ShouldBe(100f);
    }

    [Fact]
    public void DoVariableReferenceReaction_UnknownFunction_CommentsLineAndNamesTheFunction()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "Width = Foo(Angle)",
            out StateSave defaultState,
            out VariableListSave<string> varList);
        defaultState.Variables.Add(new VariableSave { Name = "Width", SetsValue = true, Value = 0f, Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "Angle", SetsValue = true, Value = 0f, Type = "float" });
        project.Screens.Add(screen);

        Action? postedAction = null;
        _dispatcherMock.Setup(x => x.Post(It.IsAny<Action>()))
            .Callback<Action>(action => postedAction = action);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldStartWith("//");
        postedAction.ShouldNotBeNull();
        postedAction!.Invoke();
        _dialogServiceMock.Verify(
            x => x.ShowMessage(
                It.Is<string>(message => message.Contains("Unknown function 'Foo'")),
                It.IsAny<string?>(),
                It.IsAny<MessageDialogStyle?>()),
            Times.Once);
    }

    #endregion

    #region CategoryStateLeftSide

    [Fact]
    public void DoVariableReferenceReaction_CategoryStateLiteralAssignment_AcceptsLine()
    {
        // "ButtonCategoryState = \"Disabled\"" is a synthetic category-state LHS that the
        // runtime routes through GraphicalUiElement.SetProperty. Validation should accept
        // it when "Disabled" exists in ButtonCategory.
        ComponentSave button = BuildButtonComponentWithCategory("ButtonCategory", "Enabled", "Disabled");
        ScreenSave screen = BuildScreenWithVariableReference(
            line: "ButtonCategoryState = \"Disabled\"",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        ScreenInheritsFromButton(screen, button);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("ButtonCategoryState = \"Disabled\"");
    }

    [Fact]
    public void DoVariableReferenceReaction_CategoryStateNonexistentLiteral_CommentsLine()
    {
        // Literal RHS that does not name a real state in the category should be rejected.
        ComponentSave button = BuildButtonComponentWithCategory("ButtonCategory", "Enabled", "Disabled");
        ScreenSave screen = BuildScreenWithVariableReference(
            line: "ButtonCategoryState = \"NonexistentState\"",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        ScreenInheritsFromButton(screen, button);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldStartWith("//");
    }

    [Fact]
    public void DoVariableReferenceReaction_CategoryStateNonexistentCategory_CommentsLine()
    {
        // No <CategoryName> matching "MissingCategory" exists anywhere in the chain.
        ComponentSave button = BuildButtonComponentWithCategory("ButtonCategory", "Enabled");
        ScreenSave screen = BuildScreenWithVariableReference(
            line: "MissingCategoryState = \"Foo\"",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        ScreenInheritsFromButton(screen, button);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldStartWith("//");
    }

    [Fact]
    public void DoVariableReferenceReaction_CategoryStateTernaryRhs_AcceptsLineLeniently()
    {
        // Non-literal RHS: a ternary that resolves to a string should be accepted even
        // though we cannot statically verify the resulting state name.
        ComponentSave button = BuildButtonComponentWithCategory("ButtonCategory", "Enabled", "Disabled");
        ScreenSave screen = BuildScreenWithVariableReference(
            line: "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        defaultState.Variables.Add(new VariableSave
        {
            Name = "IsEnabled",
            Value = true,
            Type = "bool",
            SetsValue = true
        });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        ScreenInheritsFromButton(screen, button);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"");
    }

    [Fact]
    public void DoVariableReferenceReaction_InheritedCategoryState_AcceptsLine()
    {
        // The matching category lives on the base component, not directly on the
        // current element; FindCategoryForStateLeftSide must walk the inheritance chain.
        ComponentSave baseButton = BuildButtonComponentWithCategory("ButtonCategory", "Enabled", "Disabled");
        baseButton.Name = "BaseButton";

        ComponentSave derivedButton = new ComponentSave { Name = "DerivedButton", BaseType = "BaseButton" };
        StateSave derivedDefault = new StateSave { Name = "Default", ParentContainer = derivedButton };
        derivedButton.States.Add(derivedDefault);

        VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varList.Value.Add("ButtonCategoryState = \"Disabled\"");
        derivedDefault.VariableLists.Add(varList);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(baseButton);
        project.Components.Add(derivedButton);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.DoVariableReferenceReaction(
            parentElement: derivedButton,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: derivedDefault,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("ButtonCategoryState = \"Disabled\"");
    }

    [Fact]
    public void DoVariableReferenceReaction_CollapsedColorReference_AcceptsLineAndAppliesAllChannels()
    {
        // "Color = Source.Color" is not a real StateSave variable on either side, so validation
        // must special-case it rather than reporting "Could not find variable [Color]". The line
        // stays collapsed on disk; Red/Green/Blue are materialized via the same apply-time
        // expansion GumRuntime.ElementSaveExtensions.ApplyVariableReferences performs.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "Color = Source.Color",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        defaultState.Variables.Add(new VariableSave { Name = "Red", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Green", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Blue", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.Red", Value = 10, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.Green", Value = 20, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.Blue", Value = 30, Type = "int", SetsValue = true });

        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("Color = Source.Color");
        defaultState.GetValue("Red").ShouldBe(10);
        defaultState.GetValue("Green").ShouldBe(20);
        defaultState.GetValue("Blue").ShouldBe(30);
    }

    [Fact]
    public void DoVariableReferenceReaction_CrossNamedCompositeReference_AcceptsLineAndAppliesChannelsPositionally()
    {
        // "DropshadowColor = Source.FillColor" - different composite names on each side that both
        // resolve to the same Color descriptor - channels must pair positionally
        // (DropshadowRed = Source.FillRed, etc.) rather than requiring identical composite names.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "DropshadowColor = Source.FillColor",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        defaultState.Variables.Add(new VariableSave { Name = "DropshadowRed", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "DropshadowGreen", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "DropshadowBlue", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.FillRed", Value = 10, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.FillGreen", Value = 20, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.FillBlue", Value = 30, Type = "int", SetsValue = true });

        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value.Count.ShouldBe(1);
        varList.Value[0].ShouldBe("DropshadowColor = Source.FillColor");
        defaultState.GetValue("DropshadowRed").ShouldBe(10);
        defaultState.GetValue("DropshadowGreen").ShouldBe(20);
        defaultState.GetValue("DropshadowBlue").ShouldBe(30);
    }

    [Fact]
    public void DoVariableReferenceReaction_CompositeLeftSideWithNonCompositeRightSide_CommentsLine()
    {
        // "DropshadowColor" is a genuine composite (owner declares DropshadowRed/Green/Blue), but the
        // right side's trailing member ("Width") isn't a Color composite at all - must not be mangled
        // into a bogus expansion. Since "DropshadowColor" is never a real scalar, the line then fails
        // ordinary validation and gets commented out.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = BuildScreenWithVariableReference(
            line: "DropshadowColor = Source.Width",
            out StateSave defaultState,
            out VariableListSave<string> varList);

        defaultState.Variables.Add(new VariableSave { Name = "DropshadowRed", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "DropshadowGreen", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "DropshadowBlue", Value = 0, Type = "int", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Source.Width", Value = 100f, Type = "float", SetsValue = true });

        project.Screens.Add(screen);

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: null,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "VariableReferences",
            trySave: false);

        varList.Value[0].ShouldStartWith("//");
    }

    [Fact]
    public void DoVariableReferenceReaction_InstanceCategoryStateReadingAFormsProperty_TheBehaviorLineWins()
    {
        // The row reads the slider's Minimum (a behavior default of 0) and gives Disabled, but the button's
        // behavior line derives Enabled from IsEnabled at its default, so the instance's Forms value wins
        // and the stored category state is removed.
        GumExpressionService.Initialize();
        BehaviorSave buttonBehavior = new BehaviorSave { Name = "ButtonBehavior" };
        buttonBehavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        buttonBehavior.ToolOnlyVariableReferences.Add("ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"");
        BehaviorSave sliderBehavior = new BehaviorSave { Name = "SliderBehavior" };
        sliderBehavior.FormsProperties.Add(new VariableSave { Type = "double", Name = "Minimum", Value = 0.0 });

        ComponentSave button = BuildButtonComponentWithCategory("ButtonCategory", "Enabled", "Disabled");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        ComponentSave slider = new ComponentSave { Name = "Slider" };
        slider.States.Add(new StateSave { Name = "Default", ParentContainer = slider });
        slider.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SliderBehavior" });

        ScreenSave screen = new ScreenSave { Name = "Game" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        InstanceSave play = new InstanceSave { Name = "Play", BaseType = "Button", ParentContainer = screen };
        screen.Instances.Add(new InstanceSave { Name = "Volume", BaseType = "Slider", ParentContainer = screen });
        screen.Instances.Add(play);
        VariableListSave<string> varList = new VariableListSave<string> { Type = "string", Name = "Play.VariableReferences" };
        varList.Value.Add("ButtonCategoryState = Volume.Minimum < 0 ? \"Enabled\" : \"Disabled\"");
        defaultState.VariableLists.Add(varList);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Components.Add(slider);
        project.Screens.Add(screen);
        project.Behaviors.Add(buttonBehavior);
        project.Behaviors.Add(sliderBehavior);
        ObjectFinder.Self.GumProjectSave = project;

        _sut.DoVariableReferenceReaction(
            parentElement: screen,
            leftSideInstance: play,
            unqualifiedMember: "VariableReferences",
            stateSave: defaultState,
            qualifiedName: "Play.VariableReferences",
            trySave: false);

        varList.Value[0].ShouldBe("ButtonCategoryState = Volume.Minimum < 0 ? \"Enabled\" : \"Disabled\"");
        defaultState.GetVariableSave("Play.ButtonCategoryState").ShouldBeNull();
    }

    #endregion

    #region Helpers

    private static ComponentSave BuildButtonComponentWithCategory(string categoryName, params string[] stateNames)
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(defaultState);

        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        foreach (string stateName in stateNames)
        {
            category.States.Add(new StateSave { Name = stateName, ParentContainer = button });
        }
        button.Categories.Add(category);

        return button;
    }

    [Theory]
    [InlineData("Width = 10", false)]
    [InlineData("Width = Item0.Width", false)]
    [InlineData("Width = @Index * 10", true)]
    public void ReapplySiblingDependentReferences_OnlyTouchesTheWireframeWhenARowUsesIndex(string line, bool expectsRefresh)
    {
        ScreenSave screen = BuildScreenWithVariableReference(line, out _, out _);

        _sut.ReapplySiblingDependentReferences(screen);

        _wireframeObjectManagerMock.Verify(w => w.RefreshAll(true, It.IsAny<bool>()),
            expectsRefresh ? Times.AtLeastOnce() : Times.Never());
    }

    [Fact]
    public void BeginSiblingBatch_ReappliesAnElementOnceWhenTheOutermostScopeEnds()
    {
        ScreenSave screen = BuildScreenWithVariableReference("Width = @Index * 10", out _, out _);
        _sut.ReapplySiblingDependentReferences(screen);
        int refreshesOfOnePass = _wireframeObjectManagerMock.Invocations.Count(call => call.Method.Name == "RefreshAll");
        _wireframeObjectManagerMock.Invocations.Clear();

        using (_sut.BeginSiblingBatch())
        {
            using (_sut.BeginSiblingBatch())
            {
                _sut.ReapplySiblingDependentReferences(screen);
            }
            _sut.ReapplySiblingDependentReferences(screen);
            _wireframeObjectManagerMock.Invocations.ShouldNotContain(call => call.Method.Name == "RefreshAll");
        }

        _wireframeObjectManagerMock.Invocations.Count(call => call.Method.Name == "RefreshAll").ShouldBe(refreshesOfOnePass);
    }

    private static ScreenSave BuildScreenWithVariableReference(string line, out StateSave defaultState, out VariableListSave<string> varList)
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        varList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varList.Value.Add(line);
        defaultState.VariableLists.Add(varList);

        return screen;
    }

    private static void ScreenInheritsFromButton(ScreenSave screen, ComponentSave button)
    {
        // Make the screen carry the category by base inheritance via instances:
        // simplest setup is to set BaseType so FindCategoryForStateLeftSide walks
        // GetBaseElements. Screens cannot set BaseType to a Component normally, so we
        // attach the category directly on the screen element when no inheritance applies.
        screen.Categories.Add(new StateSaveCategory
        {
            Name = button.Categories[0].Name,
            States = new List<StateSave>(button.Categories[0].States)
        });
    }

    private static StateSave BuildStateWithVariableReferences(string listName, string item)
    {
        var stateSave = new StateSave();
        var varList = new VariableListSave<string> { Type = "string", Name = listName };
        varList.Value.Add(item);
        stateSave.VariableLists.Add(varList);
        return stateSave;
    }

    /// <summary>
    /// Builds a component (registered in a fresh project on <see cref="ObjectFinder"/>) whose default state
    /// declares the given channel variables and carries a single VariableReferences line. Composite expansion
    /// only fires when the reference owner actually has the composite's channels, so the channels must exist
    /// for the expansion under test to run.
    /// </summary>
    private static (StateSave defaultState, VariableListSave<string> varList) BuildOwnerWithChannelsAndReference(
        string referenceLine, params string[] channelNames)
    {
        ComponentSave element = new() { Name = "MyComp" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);

        foreach (string channelName in channelNames)
        {
            defaultState.Variables.Add(new VariableSave
            {
                Name = channelName,
                Value = 0,
                Type = "int",
                SetsValue = true
            });
        }

        VariableListSave<string> varList = new() { Type = "string", Name = "VariableReferences" };
        varList.Value.Add(referenceLine);
        defaultState.VariableLists.Add(varList);

        GumProjectSave project = new();
        project.Components.Add(element);
        ObjectFinder.Self.GumProjectSave = project;

        return (defaultState, varList);
    }

    // Component "Hud" with ColoredRectangle instances Box and Src and one VariableReferences row on the component.
    private static (StateSave defaultState, VariableListSave<string> varList) BuildComponentWithBoxAndSource(string referenceLine)
    {
        GumProjectSave project = new();
        StandardElementSave rectangle = new() { Name = "ColoredRectangle" };
        StateSave rectangleState = new() { Name = "Default", ParentContainer = rectangle };
        foreach (string name in new[] { "X", "Y", "Red", "Green", "Blue" })
        {
            rectangleState.Variables.Add(new VariableSave { Name = name, Type = name.Length == 1 ? "float" : "int", Value = name.Length == 1 ? 0f : 255, SetsValue = true });
        }
        rectangle.States.Add(rectangleState);
        project.StandardElements.Add(rectangle);

        ComponentSave hud = new() { Name = "Hud", BaseType = "ColoredRectangle" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = hud };
        hud.States.Add(defaultState);
        foreach (string instanceName in new[] { "Box", "Src" })
        {
            hud.Instances.Add(new InstanceSave { Name = instanceName, BaseType = "ColoredRectangle", ParentContainer = hud });
        }
        VariableListSave<string> varList = new() { Type = "string", Name = "VariableReferences" };
        varList.Value.Add(referenceLine);
        defaultState.VariableLists.Add(varList);
        project.Components.Add(hud);
        ObjectFinder.Self.GumProjectSave = project;

        return (defaultState, varList);
    }

    #endregion
}
