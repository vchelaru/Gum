using Gum.Bundle;
using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using GumRuntime;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using ToolsUtilities;

namespace Gum.ProjectServices.Tests;

public class HeadlessErrorCheckerTests : BaseTestClass
{
    private readonly HeadlessErrorChecker _sut;
    private readonly Mock<ITypeResolver> _mockTypeResolver;

    public HeadlessErrorCheckerTests()
    {
        _mockTypeResolver = new Mock<ITypeResolver>();
        _sut = new HeadlessErrorChecker(_mockTypeResolver.Object);
    }

    #region GetAllErrors

    [Fact]
    public void GetAllErrors_ShouldCheckAllElementTypes()
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen", BaseType = "NonExistent" };
        ComponentSave component = new ComponentSave { Name = "TestComponent", BaseType = "AlsoNonExistent" };
        Project.Screens.Add(screen);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

        errors.Count.ShouldBeGreaterThanOrEqualTo(2);
        errors.ShouldContain(e => e.ElementName == "TestScreen");
        errors.ShouldContain(e => e.ElementName == "TestComponent");
    }

    [Fact]
    public void GetAllErrors_ShouldNotModifyProjectCollectionsWhenCheckingExternalFiles()
    {
        Project.FullFileName = Path.Combine(Path.GetTempPath(), "HeadlessErrorChecker", "Project.gumx");
        Project.Screens.Add(new ScreenSave { Name = "MainMenu" });

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetAllErrors_ShouldReturnError_WhenComponentInstanceHasInvalidBaseType()
    {
        ComponentSave component = new ComponentSave { Name = "BrokenComponent", BaseType = "Container" };
        component.Instances.Add(new InstanceSave { Name = "BadChild", BaseType = "NonExistentType" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.ElementName.ShouldBe("BrokenComponent");
        error.Message.ShouldContain("NonExistentType");
        error.Severity.ShouldBe(ErrorSeverity.Error);
    }

    [Fact]
    public void GetAllErrors_ShouldReturnError_WhenScreenInstanceHasInvalidBaseType()
    {
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        screen.Instances.Add(new InstanceSave { Name = "BadChild", BaseType = "NonExistentType" });
        Project.Screens.Add(screen);

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.ElementName.ShouldBe("MainMenu");
        error.Severity.ShouldBe(ErrorSeverity.Error);
    }

    [Fact]
    public void GetAllErrors_ShouldReturnEmpty_WhenProjectHasNoElements()
    {
        GumProjectSave emptyProject = new GumProjectSave();

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(emptyProject);

        errors.Count.ShouldBe(0);
    }

    #endregion

    #region Behavior Errors

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenBehaviorExistsAndIsSatisfied()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "IToggle" };
        Project.Behaviors.Add(behavior);

        ComponentSave component = new ComponentSave { Name = "ToggleButton" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "IToggle" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(0);
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenBehaviorInstanceIsMissing()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "IToggle" };
        behavior.RequiredInstances.Add(new BehaviorInstanceSave { Name = "ToggleSprite", BaseType = "Sprite" });
        Project.Behaviors.Add(behavior);

        ComponentSave component = new ComponentSave { Name = "ToggleButton" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "IToggle" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("ToggleSprite");
        errors[0].Message.ShouldContain("IToggle");
        errors[0].ElementName.ShouldBe("ToggleButton");
        errors[0].Code.ShouldBe("GUM0001");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenBehaviorReferenceIsMissing()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "NonExistentBehavior" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentBehavior");
        errors[0].ElementName.ShouldBe("TestComponent");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenBehaviorVariableHasWrongType()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "IToggle" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "IsToggled", Type = "bool" });
        Project.Behaviors.Add(behavior);

        ComponentSave component = new ComponentSave { Name = "ToggleButton" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "IToggle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "IsToggled", Type = "string" });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("wrong type");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenBehaviorVariableIsMissing()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "IToggle" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "IsToggled", Type = "bool" });
        Project.Behaviors.Add(behavior);

        ComponentSave component = new ComponentSave { Name = "ToggleButton" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "IToggle" });
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("IsToggled");
        errors[0].Message.ShouldContain("doesn't exist");
    }

    #endregion

    #region Element BaseType Errors

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenBaseTypeExists()
    {
        ComponentSave baseComponent = new ComponentSave { Name = "BaseButton" };
        ComponentSave derived = new ComponentSave { Name = "FancyButton", BaseType = "BaseButton" };
        Project.Components.Add(baseComponent);
        Project.Components.Add(derived);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(derived, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenBaseTypeIsStandardElement()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenElementHasNoBaseType()
    {
        ScreenSave screen = new ScreenSave { Name = "MainMenu" };
        Project.Screens.Add(screen);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(screen, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenComponentHasInvalidBaseType()
    {
        ComponentSave component = new ComponentSave { Name = "DerivedComponent", BaseType = "NonExistentBase" };
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentBase");
        errors[0].ElementName.ShouldBe("DerivedComponent");
    }

    #endregion

    #region Instance BaseType Errors

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenInstanceHasValidBaseType()
    {
        ComponentSave component = new ComponentSave { Name = "Label" };
        component.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = "Text" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenInstanceHasInvalidBaseType()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Instances.Add(new InstanceSave { Name = "BadInstance", BaseType = "NonExistentType" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentType");
        errors[0].ElementName.ShouldBe("TestComponent");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportMultipleErrors_WhenMultipleInstancesAreInvalid()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Instances.Add(new InstanceSave { Name = "Bad1", BaseType = "Missing1" });
        component.Instances.Add(new InstanceSave { Name = "Bad2", BaseType = "Missing2" });
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(2);
    }

    #endregion

    #region Parent Errors

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenParentReferenceIsValid()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Instances.Add(new InstanceSave { Name = "ParentContainer", BaseType = "Container" });
        component.Instances.Add(new InstanceSave { Name = "ChildSprite", BaseType = "Container" });

        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "ChildSprite.Parent",
            Value = "ParentContainer",
            Type = "string"
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenParentReferenceIsInvalid()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Instances.Add(new InstanceSave { Name = "ChildSprite", BaseType = "Sprite" });

        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "ChildSprite.Parent",
            Value = "NonExistentParent",
            Type = "string"
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentParent");
        errors[0].Message.ShouldContain("does not exist");
    }

    #endregion

    #region Invalid Variable Type Errors

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenVariableTypeIsKnown()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "Width", Type = "float" });
        defaultState.Variables.Add(new VariableSave { Name = "IsVisible", Type = "bool" });
        defaultState.Variables.Add(new VariableSave { Name = "Label", Type = "string" });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenVariableTypeIsResolvedByTypeResolver()
    {
        _mockTypeResolver.Setup(r => r.GetTypeFromString("HorizontalAlignment"))
            .Returns(typeof(int)); // just needs to return non-null

        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "HAlign", Type = "HorizontalAlignment" });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportError_WhenVariableTypeIsStateCategory()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Categories.Add(new StateSaveCategory { Name = "ButtonMode" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "ButtonModeState", Type = "ButtonModeState" });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldWarn_WhenVariableNameMissingStateSuffix()
    {
        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Categories.Add(new StateSaveCategory { Name = "ButtonMode" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        // Name is "ButtonMode" but should be "ButtonModeState"
        defaultState.Variables.Add(new VariableSave { Name = "ButtonMode", Type = "ButtonMode" });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Count.ShouldBe(1);
        errors[0].Severity.ShouldBe(ErrorSeverity.Warning);
        errors[0].Message.ShouldContain("State suffix");
    }

    #endregion

    #region ACHX Origin Errors

    [Fact]
    public void GetErrorsFor_ShouldNotWarn_WhenAchxHasNoOffsets()
    {
        string achxPath = WriteTempAchx(includeOffset: false);
        try
        {
            ComponentSave component = BuildComponentWithSpriteUsingSourceFile(
                achxPath,
                xOrigin: HorizontalAlignment.Left,
                yOrigin: VerticalAlignment.Top);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.ShouldBeEmpty();
        }
        finally
        {
            File.Delete(achxPath);
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotWarn_WhenAchxHasOffsetsAndOriginIsCenter()
    {
        string achxPath = WriteTempAchx(includeOffset: true);
        try
        {
            ComponentSave component = BuildComponentWithSpriteUsingSourceFile(
                achxPath,
                xOrigin: HorizontalAlignment.Center,
                yOrigin: VerticalAlignment.Center);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.ShouldBeEmpty();
        }
        finally
        {
            File.Delete(achxPath);
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotWarn_WhenSourceFileIsNotAchx()
    {
        ComponentSave component = BuildComponentWithSpriteUsingSourceFile(
            "image.png",
            xOrigin: HorizontalAlignment.Left,
            yOrigin: VerticalAlignment.Top);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldWarn_WhenAchxHasOffsetsAndOriginNotCenter()
    {
        string achxPath = WriteTempAchx(includeOffset: true);
        try
        {
            ComponentSave component = BuildComponentWithSpriteUsingSourceFile(
                achxPath,
                xOrigin: HorizontalAlignment.Left,
                yOrigin: VerticalAlignment.Top);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            ErrorResult warning = errors.ShouldHaveSingleItem();
            warning.Severity.ShouldBe(ErrorSeverity.Warning);
            warning.Message.ShouldContain("Center");
            warning.Message.ShouldContain("AnimatedSprite");
        }
        finally
        {
            File.Delete(achxPath);
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldWarn_WhenAchjHasOffsetsAndOriginNotCenter()
    {
        // .achj counterpart of the .achx test above (#4476) — the origin-offset check must
        // recognize the JSON dialect too, not just XML.
        string achjPath = WriteTempAchj(includeOffset: true);
        try
        {
            ComponentSave component = BuildComponentWithSpriteUsingSourceFile(
                achjPath,
                xOrigin: HorizontalAlignment.Left,
                yOrigin: VerticalAlignment.Top);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            ErrorResult warning = errors.ShouldHaveSingleItem();
            warning.Severity.ShouldBe(ErrorSeverity.Warning);
            warning.Message.ShouldContain("Center");
            warning.Message.ShouldContain("AnimatedSprite");
        }
        finally
        {
            File.Delete(achjPath);
        }
    }

    private ComponentSave BuildComponentWithSpriteUsingSourceFile(
        string sourceFile,
        HorizontalAlignment xOrigin,
        VerticalAlignment yOrigin)
    {
        ComponentSave component = new ComponentSave { Name = "AnimatedThing" };
        component.Instances.Add(new InstanceSave { Name = "AnimatedSprite", BaseType = "Sprite" });

        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "AnimatedSprite.SourceFile",
            Value = sourceFile,
            Type = "string",
        });
        defaultState.Variables.Add(new VariableSave
        {
            Name = "AnimatedSprite.XOrigin",
            Value = xOrigin,
            Type = nameof(HorizontalAlignment),
        });
        defaultState.Variables.Add(new VariableSave
        {
            Name = "AnimatedSprite.YOrigin",
            Value = yOrigin,
            Type = nameof(VerticalAlignment),
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);
        return component;
    }

    private static string WriteTempAchx(bool includeOffset)
    {
        AnimationChainListSave achx = new AnimationChainListSave();
        AnimationChainSave chain = new AnimationChainSave { Name = "Chain1" };
        AnimationFrameSave frame = new AnimationFrameSave
        {
            TextureName = "tex.png",
            FrameLength = 0.1f,
        };
        if (includeOffset)
        {
            frame.RelativeY = -3f;
        }
        chain.Frames.Add(frame);
        achx.AnimationChains.Add(chain);

        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".achx");
        FileManager.XmlSerialize(achx, path);
        return path;
    }

    private static string WriteTempAchj(bool includeOffset)
    {
        string relativeY = includeOffset ? "\"relativeY\": -3," : string.Empty;
        string json = $$"""
        {
          "animationChains": [
            {
              "name": "Chain1",
              "frames": [
                { "textureName": "tex.png", "frameLength": 0.1, {{relativeY}} "leftCoordinate": 0 }
              ]
            }
          ]
        }
        """;

        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".achj");
        File.WriteAllText(path, json);
        return path;
    }

    #endregion

    #region Additional Error Sources

    [Fact]
    public void GetErrorsFor_ShouldIncludeAdditionalErrorSourceErrors()
    {
        Mock<IAdditionalErrorSource> mockSource = new Mock<IAdditionalErrorSource>();
        mockSource.Setup(s => s.GetErrors(It.IsAny<ElementSave>(), It.IsAny<GumProjectSave>()))
            .Returns(new[] { new ErrorResult { ElementName = "Test", Message = "Plugin error" } });

        HeadlessErrorChecker sut = new HeadlessErrorChecker(
            _mockTypeResolver.Object,
            new[] { mockSource.Object });

        ScreenSave screen = new ScreenSave { Name = "Test" };
        Project.Screens.Add(screen);

        IReadOnlyList<ErrorResult> errors = sut.GetErrorsFor(screen, Project);

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldBe("Plugin error");
    }

    #endregion

    #region GUM0002 — VariableReference value disagrees with explicit set

    [Fact]
    public void GetErrorsFor_ShouldPassLeftTypeToCustomEvaluateExpression_SoTypeAwareEvaluatorsResolve()
    {
        // Repro for the bug seen in the live Gum tool: GumExpressionService's
        // EvaluateExpression returns null when desiredType is null (CastTo(null)
        // returns false). The check must pass the LHS type so the Roslyn-based
        // evaluator can resolve cross-element / literal RHSes.
        bool sawNonNullDesiredType = false;
        ElementSaveExtensions.CustomEvaluateExpression = (state, expr, desiredType, liveRoot) =>
        {
            if (desiredType == null)
            {
                return null;
            }
            sawNonNullDesiredType = true;
            return 100f;
        };
        try
        {
            ComponentSave component = new ComponentSave { Name = "TypeAware", BaseType = "Container" };
            StateSave state = new StateSave { Name = "Default", ParentContainer = component };
            component.States.Add(state);
            state.Variables.Add(new VariableSave
            {
                Name = "X",
                Type = "float",
                Value = 14f,
                SetsValue = true
            });

            VariableListSave<string> refs = new VariableListSave<string>
            {
                Name = "VariableReferences",
                Type = "string"
            };
            refs.Value.Add("X = SomeOther.X");
            state.VariableLists.Add(refs);

            Project.Components.Add(component);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            sawNonNullDesiredType.ShouldBeTrue(
                "because the evaluator must receive the LHS type so type-coercion can succeed.");
            errors.ShouldContain(e => e.Code == "GUM0002",
                customMessage: "and the resulting non-null evaluated value must reach the conflict check.");
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = null;
        }
    }


    [Fact]
    public void GetErrorsFor_ShouldReportGum0002_WhenLocalVariableReferenceDisagreesWithMaterializedScalar()
    {
        // A state has BOTH a VariableReferences row that resolves X=100 AND an
        // explicit scalar X=14. The two values conflict, so which one applies depends
        // on where it is read — the author probably didn't realize.
        ComponentSave component = new ComponentSave { Name = "BadComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);

        state.Variables.Add(new VariableSave
        {
            Name = "SourceX",
            Type = "float",
            Value = 100f,
            SetsValue = true
        });
        state.Variables.Add(new VariableSave
        {
            Name = "X",
            Type = "float",
            Value = 14f,
            SetsValue = true
        });

        VariableListSave<string> refs = new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string"
        };
        refs.Value.Add("X = SourceX");
        state.VariableLists.Add(refs);

        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0002");
        error.ElementName.ShouldBe("BadComponent");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.Message.ShouldContain("X");
    }

    [Fact]
    public void GetErrorsFor_ShouldNotClaimExplicitValueWins_WhenReportingGum0002()
    {
        ComponentSave component = new ComponentSave { Name = "WordingComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "SourceX", Type = "float", Value = 100f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 14f, SetsValue = true });
        VariableListSave<string> refs = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        refs.Value.Add("X = SourceX");
        state.VariableLists.Add(refs);
        Project.Components.Add(component);

        string message = _sut.GetErrorsFor(component, Project).ShouldHaveSingleItem().Message;

        message.ShouldContain("The two values conflict");
        message.ShouldNotContain("will win");
    }

    [Fact]
    public void GetErrorsFor_ShouldDescribeStaleValue_WhenLocalReferenceDisagreesWithScalar()
    {
        ComponentSave component = new ComponentSave { Name = "ConflictComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "SourceX", Type = "float", Value = 100f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 14f, SetsValue = true });
        VariableListSave<string> refs = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        refs.Value.Add("X = SourceX");
        state.VariableLists.Add(refs);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        VariableReferenceConflict conflict = errors.ShouldHaveSingleItem().ReferenceConflict.ShouldNotBeNull();
        conflict.Element.ShouldBe(component);
        conflict.State.ShouldBe(state);
        conflict.VariableName.ShouldBe("X");
        conflict.InstanceName.ShouldBeNull();
        conflict.OldValue.ShouldBe(14f);
        conflict.NewValue.ShouldBe(100f);
        conflict.ReferenceLine.ShouldBe("X = SourceX");
    }

    [Fact]
    public void GetErrorsFor_ShouldDescribeStaleValue_WhenInheritedCategorizedReferenceDisagreesWithLocalScalar()
    {
        ComponentSave label = new ComponentSave { Name = "LabelForConflict", BaseType = "Container" };
        label.States.Add(new StateSave { Name = "Default", ParentContainer = label });
        StateSaveCategory textCategory = new StateSaveCategory { Name = "TextCategory" };
        StateSave titleState = new StateSave { Name = "Title", ParentContainer = label };
        titleState.Variables.Add(new VariableSave { Name = "SourceFontSize", Type = "float", Value = 100f, SetsValue = true });
        VariableListSave<string> titleRefs = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        titleRefs.Value.Add("FontSize = SourceFontSize");
        titleState.VariableLists.Add(titleRefs);
        textCategory.States.Add(titleState);
        label.Categories.Add(textCategory);
        Project.Components.Add(label);

        ComponentSave button = new ComponentSave { Name = "ButtonForConflict", BaseType = "Container" };
        StateSave buttonDefault = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(buttonDefault);
        button.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = "LabelForConflict", ParentContainer = button });
        buttonDefault.Variables.Add(new VariableSave
        {
            Name = "TextInstance.TextCategoryState", Type = "TextCategory", Value = "Title", SetsValue = true
        });
        buttonDefault.Variables.Add(new VariableSave
        {
            Name = "TextInstance.FontSize", Type = "float", Value = 14f, SetsValue = true
        });
        Project.Components.Add(button);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(button, Project);

        VariableReferenceConflict conflict = errors.ShouldHaveSingleItem().ReferenceConflict.ShouldNotBeNull();
        conflict.State.ShouldBe(buttonDefault);
        conflict.VariableName.ShouldBe("TextInstance.FontSize");
        conflict.InstanceName.ShouldBe("TextInstance");
        conflict.OldValue.ShouldBe(14f);
        conflict.NewValue.ShouldBe(100f);
        conflict.ReferenceLine.ShouldBeNull();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0002_WhenCollapsedColorReferenceChannelDisagreesWithMaterializedScalar()
    {
        // "Color = Source.Color" is a collapsed composite reference - Red/Green/Blue are the real
        // channels. An explicit Red=14 that disagrees with the reference's evaluated Red (100)
        // must still be flagged, even though "Color" itself is never a materialized scalar to
        // compare directly against.
        ComponentSave component = new ComponentSave { Name = "BadColorComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Source", BaseType = "ColoredRectangle", ParentContainer = component });

        state.Variables.Add(new VariableSave { Name = "Source.Red", Type = "int", Value = 100, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Source.Green", Type = "int", Value = 20, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Source.Blue", Type = "int", Value = 30, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Red", Type = "int", Value = 14, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Green", Type = "int", Value = 20, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Blue", Type = "int", Value = 30, SetsValue = true });

        VariableListSave<string> refs = new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string"
        };
        refs.Value.Add("Color = Source.Color");
        state.VariableLists.Add(refs);

        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0002");
        error.ElementName.ShouldBe("BadColorComponent");
        error.Message.ShouldContain("Red");
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0002_WhenScalarMatchesEvaluatedReference()
    {
        // Regression guard: when the materialized scalar matches the evaluated
        // right side, the state is consistent — no warning.
        ComponentSave component = new ComponentSave { Name = "GoodComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);

        state.Variables.Add(new VariableSave
        {
            Name = "SourceX",
            Type = "float",
            Value = 100f,
            SetsValue = true
        });
        state.Variables.Add(new VariableSave
        {
            Name = "X",
            Type = "float",
            Value = 100f,
            SetsValue = true
        });

        VariableListSave<string> refs = new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string"
        };
        refs.Value.Add("X = SourceX");
        state.VariableLists.Add(refs);

        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(e => e.Code == "GUM0002");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0002_WhenInheritedCategorizedStateReferenceDisagreesWithLocalScalar()
    {
        // The UpgradeButton repro:
        // - Label (base) defines TextCategory.Title with TextInstance.VariableReferences
        //   that resolves FontSize to 100 (via SourceFontSize on the same state).
        //   (We use a variable-to-variable RHS so RecursiveVariableFinder can evaluate
        //   without GumExpressionService wired.)
        // - UpgradeButton derives, has an instance "TextInstance" that's DefinedByBase,
        //   and sets BOTH TextInstance.TextCategoryState = "Title" (which implies
        //   FontSize = 100 via the categorized state's reference) AND a local
        //   TextInstance.FontSize = 14 that conflicts.
        ComponentSave label = new ComponentSave { Name = "LabelForGum0002", BaseType = "Container" };
        StateSave labelDefault = new StateSave { Name = "Default", ParentContainer = label };
        label.States.Add(labelDefault);

        StateSaveCategory textCategory = new StateSaveCategory { Name = "TextCategory" };
        StateSave titleState = new StateSave { Name = "Title", ParentContainer = label };
        titleState.Variables.Add(new VariableSave
        {
            Name = "SourceFontSize",
            Type = "float",
            Value = 100f,
            SetsValue = true
        });
        VariableListSave<string> titleRefs = new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string"
        };
        titleRefs.Value.Add("FontSize = SourceFontSize");
        titleState.VariableLists.Add(titleRefs);
        textCategory.States.Add(titleState);
        label.Categories.Add(textCategory);

        Project.Components.Add(label);

        ComponentSave button = new ComponentSave { Name = "UpgradeButtonForGum0002", BaseType = "Container" };
        StateSave buttonDefault = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(buttonDefault);

        InstanceSave textInstance = new InstanceSave
        {
            Name = "TextInstance",
            BaseType = "LabelForGum0002",
            ParentContainer = button
        };
        button.Instances.Add(textInstance);

        // Activate the Title categorized state on the instance.
        buttonDefault.Variables.Add(new VariableSave
        {
            Name = "TextInstance.TextCategoryState",
            Type = "TextCategory",
            Value = "Title",
            SetsValue = true
        });
        // Local explicit override that conflicts with what the active state would imply.
        buttonDefault.Variables.Add(new VariableSave
        {
            Name = "TextInstance.FontSize",
            Type = "float",
            Value = 14f,
            SetsValue = true
        });

        Project.Components.Add(button);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(button, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0002");
        error.ElementName.ShouldBe("UpgradeButtonForGum0002");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.Message.ShouldContain("TextInstance.FontSize");
    }

    [Theory]
    [InlineData("TextCategoryState", true)]
    [InlineData("OtherCategoryState", false)]
    public void GetErrorsFor_ReadsTheReferencesOfTheSelectedCategory_WhenTwoCategoriesShareAStateName(string selector, bool isConflict)
    {
        // Only TextCategory's Title has a reference row that disagrees with the local FontSize.
        ComponentSave label = new ComponentSave { Name = "LabelSharedStateName", BaseType = "Container" };
        label.States.Add(new StateSave { Name = "Default", ParentContainer = label });
        StateSaveCategory otherCategory = new StateSaveCategory { Name = "OtherCategory" };
        otherCategory.States.Add(new StateSave { Name = "Title", ParentContainer = label });
        StateSaveCategory textCategory = new StateSaveCategory { Name = "TextCategory" };
        StateSave title = new StateSave { Name = "Title", ParentContainer = label };
        title.Variables.Add(new VariableSave { Name = "SourceFontSize", Type = "float", Value = 100f, SetsValue = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("FontSize = SourceFontSize");
        title.VariableLists.Add(references);
        textCategory.States.Add(title);
        // The category that is not selected comes first.
        label.Categories.AddRange(isConflict ? new[] { otherCategory, textCategory } : new[] { textCategory, otherCategory });
        Project.Components.Add(label);

        ComponentSave button = new ComponentSave { Name = "ButtonSharedStateName", BaseType = "Container" };
        StateSave buttonDefault = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(buttonDefault);
        button.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = label.Name, ParentContainer = button });
        buttonDefault.Variables.Add(new VariableSave { Name = "TextInstance." + selector, Type = "string", Value = "Title", SetsValue = true });
        buttonDefault.Variables.Add(new VariableSave { Name = "TextInstance.FontSize", Type = "float", Value = 14f, SetsValue = true });
        Project.Components.Add(button);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(button, Project);

        errors.Any(error => error.Code == "GUM0002").ShouldBe(isConflict);
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0002_WhenLocalReferencesRowShadowsInheritedCategorizedRefs()
    {
        // User-reported false positive: Screen has LabelInstance1 with a local
        // VariableReferences row that intentionally excludes FontSize (the user
        // wants the explicit local FontSize=44 to apply). The instance also has
        // TextCategoryState=Title set, and Title's refs row includes FontSize.
        // Per GetVariableListRecursive's local-wins lookup, the local refs row
        // entirely shadows the categorized state's refs — so Title's FontSize
        // ref never fires at apply time. GUM0002 must NOT flag this as a
        // conflict; the user's intent is for the local scalar to win.
        ComponentSave label = new() { Name = "LabelForShadow", BaseType = "Container" };
        StateSave labelDefault = new() { Name = "Default", ParentContainer = label };
        label.States.Add(labelDefault);
        StateSaveCategory textCategory = new() { Name = "TextCategory" };
        StateSave titleState = new() { Name = "Title", ParentContainer = label };
        titleState.Variables.Add(new VariableSave
        {
            Name = "SourceFontSize",
            Type = "int",
            Value = 28,
            SetsValue = true
        });
        VariableListSave<string> titleRefs = new()
        {
            Name = "VariableReferences",
            Type = "string"
        };
        titleRefs.ValueAsIList.Add("FontSize = SourceFontSize");
        titleState.VariableLists.Add(titleRefs);
        textCategory.States.Add(titleState);
        label.Categories.Add(textCategory);
        Project.Components.Add(label);

        ScreenSave screen = new() { Name = "ScreenForShadow" };
        StateSave screenDefault = new() { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenDefault);
        InstanceSave instance = new()
        {
            Name = "LabelInstance1",
            BaseType = "LabelForShadow",
            ParentContainer = screen
        };
        screen.Instances.Add(instance);

        // Local explicit override the user authored.
        screenDefault.Variables.Add(new VariableSave
        {
            Name = "LabelInstance1.FontSize",
            Type = "int",
            Value = 44,
            SetsValue = true
        });
        // Categorized state assignment that, by itself, would point at Title's refs.
        screenDefault.Variables.Add(new VariableSave
        {
            Name = "LabelInstance1.TextCategoryState",
            Type = "TextCategory",
            Value = "Title",
            SetsValue = true
        });
        // The user edited the local refs row to exclude FontSize on purpose — they
        // want the explicit local FontSize to win without ref interference.
        VariableListSave<string> localRefs = new()
        {
            Name = "LabelInstance1.VariableReferences",
            Type = "string"
        };
        localRefs.ValueAsIList.Add("Red = SourceRed");
        screenDefault.VariableLists.Add(localRefs);
        Project.Screens.Add(screen);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(screen, Project);

        errors.ShouldNotContain(
            e => e.Code == "GUM0002" && e.Message.Contains("FontSize"),
            customMessage: "the local LabelInstance1.VariableReferences row shadows Title's refs entirely; " +
                "Title's FontSize ref is never going to fire, so flagging it as a conflict is a false positive.");
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0002_WhenInheritedCategorizedRowSetsAnInnerInstanceVariable()
    {
        // Title's row sets TextInstance.FontSize inside the label, not the label's own FontSize.
        ComponentSave button = BuildButtonWithLabelWhoseTitleSetsInnerFontSize("OuterFontSizeButton");
        button.DefaultState.Variables.Add(new VariableSave
        {
            Name = "LabelInstance.FontSize", Type = "float", Value = 14f, SetsValue = true
        });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(button, Project);

        errors.ShouldNotContain(e => e.Code == "GUM0002");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0002_WhenInheritedCategorizedRowDisagreesWithInnerInstanceScalar()
    {
        ComponentSave button = BuildButtonWithLabelWhoseTitleSetsInnerFontSize("InnerFontSizeButton");
        button.DefaultState.Variables.Add(new VariableSave
        {
            Name = "LabelInstance.TextInstance.FontSize", Type = "float", Value = 14f, SetsValue = true
        });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(button, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0002");
        error.Message.ShouldContain("LabelInstance.TextInstance.FontSize");
    }

    private ComponentSave BuildButtonWithLabelWhoseTitleSetsInnerFontSize(string buttonName)
    {
        ComponentSave label = new() { Name = buttonName + "Label", BaseType = "Container" };
        label.States.Add(new StateSave { Name = "Default", ParentContainer = label });
        label.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = "Container", ParentContainer = label });
        StateSaveCategory textCategory = new() { Name = "TextCategory" };
        StateSave titleState = new() { Name = "Title", ParentContainer = label };
        titleState.Variables.Add(new VariableSave { Name = "SourceFontSize", Type = "float", Value = 100f, SetsValue = true });
        VariableListSave<string> innerRefs = new() { Name = "TextInstance.VariableReferences", Type = "string" };
        innerRefs.ValueAsIList.Add("FontSize = SourceFontSize");
        titleState.VariableLists.Add(innerRefs);
        textCategory.States.Add(titleState);
        label.Categories.Add(textCategory);
        Project.Components.Add(label);

        ComponentSave button = new() { Name = buttonName, BaseType = "Container" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        button.Instances.Add(new InstanceSave { Name = "LabelInstance", BaseType = label.Name, ParentContainer = button });
        button.DefaultState.Variables.Add(new VariableSave
        {
            Name = "LabelInstance.TextCategoryState", Type = "TextCategory", Value = "Title", SetsValue = true
        });
        Project.Components.Add(button);
        return button;
    }

    #endregion

    #region GUM0003 — Category state sets its own category's selector

    [Fact]
    public void GetErrorsFor_ShouldReportGum0003_WhenCategoryStateSetsItsOwnCategorySelector()
    {
        // Repro #3055: a behavior tool-only reference materialized TextBoxCategoryState into
        // a TextBoxCategory state, so the state selects a state within its own category - a
        // circular reference that re-drives the category when the state is applied, clobbering
        // its authored values. This is never valid and must be surfaced.
        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        StateSaveCategory textBoxCategory = new StateSaveCategory { Name = "TextBoxCategory" };
        StateSave focusedState = new StateSave { Name = "Focused", ParentContainer = component };
        focusedState.Variables.Add(new VariableSave
        {
            Name = "TextBoxCategoryState",
            Type = "TextBoxCategory",
            Value = "Enabled",
            SetsValue = true
        });
        textBoxCategory.States.Add(focusedState);
        component.Categories.Add(textBoxCategory);

        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0003");
        error.ElementName.ShouldBe("Controls/TextBox");
        error.Message.ShouldContain("TextBoxCategory");
        error.Message.ShouldContain("Focused");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0003_WhenCategoryStateSetsChildCategorySelector()
    {
        // The normal cascade: a TextBoxCategory state setting a *child* instance's category
        // selector (Border.ColorCategoryState) is the intended mechanism and must not be flagged.
        // It is distinguished by having a SourceObject (the child), unlike the element's own selector.
        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        StateSaveCategory textBoxCategory = new StateSaveCategory { Name = "TextBoxCategory" };
        StateSave focusedState = new StateSave { Name = "Focused", ParentContainer = component };
        focusedState.Variables.Add(new VariableSave
        {
            Name = "Border.ColorCategoryState",
            Type = "ColorCategory",
            Value = "Primary",
            SetsValue = true
        });
        textBoxCategory.States.Add(focusedState);
        component.Categories.Add(textBoxCategory);

        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(e => e.Code == "GUM0003");
    }

    #endregion

    #region GUM0004 — Missing source file

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0004_WhenElementSourceFileExists()
    {
        // A normally-loaded element has IsSourceFileMissing == false (the flag is only
        // set by ElementReference.ToElementSave when the .gucx/.gusx/.gutx isn't on disk).
        ComponentSave component = new ComponentSave { Name = "RealComponent", BaseType = "Container" };
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(e => e.Code == "GUM0004");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0004_WhenElementSourceFileIsMissing()
    {
        // Repro #3309: when an element's backing file is missing on disk, the tree shows a
        // red "!" (driven by IsSourceFileMissing) but the Errors tab stays empty because
        // missing-source was never surfaced as an ErrorResult. Surface it so the user can
        // see why the element is flagged and where the file was expected.
        ComponentSave component = new ComponentSave { Name = "GhostComponent" };
        component.IsSourceFileMissing = true;
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0004");
        error.ElementName.ShouldBe("GhostComponent");
        error.Severity.ShouldBe(ErrorSeverity.Error);
        error.Message.ShouldContain("GhostComponent");
        error.Message.ShouldContain("Components");
        error.Message.ShouldContain(".gucx");
    }

    #endregion

    #region GUM0006 — Missing referenced external file

    [Fact]
    public void GetErrorsFor_ShouldReportGum0006_WhenInstanceSourceFileIsMissing()
    {
        // Issue #4493: an instance's SourceFile (texture, .achx, etc.) pointing at a file that
        // isn't on disk was never checked anywhere in the interactive Errors tab / tree "!" - only
        // GumProjectDependencyWalker's gumcli-pack path caught it. Reuse that same walker (scoped
        // to a single element) so this isn't a second, divergent implementation.
        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            Project.FullFileName = Path.Combine(tempDirectory, "Project.gumx");

            ComponentSave component = new ComponentSave { Name = "BrokenSpriteHolder" };
            component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
            defaultState.Variables.Add(new VariableSave
            {
                Name = "MySprite.SourceFile",
                Value = "Textures/DoesNotExist.png",
                Type = "string",
                IsFile = true,
            });
            component.States.Add(defaultState);
            Project.Components.Add(component);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            ErrorResult error = errors.ShouldHaveSingleItem();
            error.Code.ShouldBe("GUM0006");
            error.ElementName.ShouldBe("BrokenSpriteHolder");
            error.Severity.ShouldBe(ErrorSeverity.Warning);
            error.Message.ShouldContain("MySprite");
            error.Message.ShouldContain("Textures/DoesNotExist.png");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0006_WhenInstanceSourceFileExists()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            Project.FullFileName = Path.Combine(tempDirectory, "Project.gumx");

            string texturesDirectory = Path.Combine(tempDirectory, "Textures");
            Directory.CreateDirectory(texturesDirectory);
            File.WriteAllText(Path.Combine(texturesDirectory, "Exists.png"), string.Empty);

            ComponentSave component = new ComponentSave { Name = "GoodSpriteHolder" };
            component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
            defaultState.Variables.Add(new VariableSave
            {
                Name = "MySprite.SourceFile",
                Value = "Textures/Exists.png",
                Type = "string",
                IsFile = true,
            });
            component.States.Add(defaultState);
            Project.Components.Add(component);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.ShouldNotContain(e => e.Code == "GUM0006");
            errors.ShouldNotContain(e => e.Code == "GUM0008");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    #endregion

    #region GUM0008 — Referenced file name differs from the file on disk only by case

    [Fact]
    public void GetErrorsFor_ShouldReportGum0008InsteadOfGum0006_WhenInstanceSourceFileDiffersOnlyByCase()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            Project.FullFileName = Path.Combine(tempDirectory, "Project.gumx");
            Directory.CreateDirectory(Path.Combine(tempDirectory, "Textures"));
            File.WriteAllText(Path.Combine(tempDirectory, "Textures", "hero.png"), string.Empty);

            ComponentSave component = new ComponentSave { Name = "HeroHolder" };
            component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
            defaultState.Variables.Add(new VariableSave
            {
                Name = "MySprite.SourceFile",
                Value = "Textures/Hero.png",
                Type = "string",
                IsFile = true,
            });
            component.States.Add(defaultState);
            Project.Components.Add(component);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.Count.ShouldBe(1, string.Join(" | ", errors.Select(e => e.Code + ": " + e.Message)));
            ErrorResult error = errors[0];
            error.Code.ShouldBe("GUM0008");
            error.ElementName.ShouldBe("HeroHolder");
            error.Message.ShouldContain("Textures/Hero.png");
            error.Message.ShouldContain("Textures/hero.png");
            // A warning where this file system still resolves the reference, an error where it does not.
            bool loadsHere = File.Exists(Path.Combine(tempDirectory, "Textures", "Hero.png"));
            error.Severity.ShouldBe(loadsHere ? ErrorSeverity.Warning : ErrorSeverity.Error);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0008InsteadOfGum0004_WhenElementFileDiffersOnlyByCase()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            Project.FullFileName = Path.Combine(tempDirectory, "Project.gumx");
            Directory.CreateDirectory(Path.Combine(tempDirectory, "Components"));
            File.WriteAllText(Path.Combine(tempDirectory, "Components", "button.gucx"), string.Empty);

            // The loader flags the file missing only where the file system is case-sensitive.
            bool loadsHere = File.Exists(Path.Combine(tempDirectory, "Components", "Button.gucx"));
            ComponentSave component = new ComponentSave { Name = "Button", IsSourceFileMissing = !loadsHere };
            Project.Components.Add(component);

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            ErrorResult error = errors.ShouldHaveSingleItem();
            error.Code.ShouldBe("GUM0008");
            error.Message.ShouldContain("Components/Button.gucx");
            error.Message.ShouldContain("Components/button.gucx");
            error.Severity.ShouldBe(loadsHere ? ErrorSeverity.Warning : ErrorSeverity.Error);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void GetErrorsFor_ReusesDirectoryListingsAcrossCalls_WhileTheDirectoryIsUnchanged()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"));
        string texturesDirectory = Path.Combine(tempDirectory, "Textures");
        Directory.CreateDirectory(texturesDirectory);
        try
        {
            Project.FullFileName = Path.Combine(tempDirectory, "Project.gumx");
            ComponentSave component = new ComponentSave { Name = "HeroHolder" };
            component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
            StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
            defaultState.Variables.Add(new VariableSave
            {
                Name = "MySprite.SourceFile",
                Value = "Textures/Hero.png",
                Type = "string",
                IsFile = true,
            });
            component.States.Add(defaultState);
            Project.Components.Add(component);
            DateTime unchangedSince = DateTime.UtcNow.AddMinutes(-1);
            Directory.SetLastWriteTimeUtc(texturesDirectory, unchangedSince);
            _sut.GetErrorsFor(component, Project);

            // A file added without the directory's last-write time moving is invisible to a
            // listing kept from the first call, so no case mismatch is reported.
            File.WriteAllText(Path.Combine(texturesDirectory, "hero.png"), string.Empty);
            Directory.SetLastWriteTimeUtc(texturesDirectory, unchangedSince);
            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.ShouldNotContain(e => e.Code == "GUM0008");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldReportGum0008_WhenAchxFrameTextureDiffersOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Anim/hero.png");
            AnimationChainListSave achx = new AnimationChainListSave();
            AnimationChainSave chain = new AnimationChainSave { Name = "Walk" };
            // Resolved against the .achx's own folder (FileRelativeTextures defaults to true).
            chain.Frames.Add(new AnimationFrameSave { TextureName = "Hero.png", FrameLength = 0.1f });
            achx.AnimationChains.Add(chain);
            FileManager.XmlSerialize(achx, Path.Combine(projectDirectory, "Anim", "walk.achx"));
            AddComponentWithSpriteSourceFile("HeroHolder", "Anim/walk.achx");

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.Message.ShouldContain("\"Anim/Hero.png\"");
            error.Message.ShouldContain("\"Anim/hero.png\"");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Theory]
    [InlineData(null, "Behaviors/buttonbehavior.behx", "Behaviors/ButtonBehavior.behx")]
    [InlineData("../Shared/ButtonBehavior.behx", "../Shared/buttonbehavior.behx", "../Shared/ButtonBehavior.behx")]
    public void GetAllErrors_ShouldReportGum0008_WhenBehaviorFileDiffersOnlyByCase(
        string? sourcePath, string onDiskPath, string referencedPath)
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, onDiskPath);
            Project.BehaviorReferences.Add(new BehaviorReference { Name = "ButtonBehavior", SourcePath = sourcePath });

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.Message.ShouldContain($"\"{referencedPath}\"");
            error.Message.ShouldContain($"\"{onDiskPath}\"");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldReportGum0008_WhenElementAnimationFileDiffersOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Components/buttonAnimations.ganx");
            Project.Components.Add(new ComponentSave { Name = "Button" });

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.Message.ShouldContain("\"Components/ButtonAnimations.ganx\"");
            error.Message.ShouldContain("\"Components/buttonAnimations.ganx\"");
            // The runtime names the animations after the file on disk and matches element names
            // exactly, so they never attach, even where the file opens.
            error.Severity.ShouldBe(ErrorSeverity.Error);
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetProjectErrors_ShouldNameTheElementAndInstance_WhenAnAchxFrameTextureDiffersOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "ui_sheet.png");
            AnimationChainListSave achx = new AnimationChainListSave();
            AnimationChainSave chain = new AnimationChainSave { Name = "Walk" };
            chain.Frames.Add(new AnimationFrameSave { TextureName = "UI_Sheet.png", FrameLength = 0.1f });
            achx.AnimationChains.Add(chain);
            FileManager.XmlSerialize(achx, Path.Combine(projectDirectory, "walk.achx"));
            AddComponentWithSpriteSourceFile("HeroHolder", "walk.achx");

            ErrorResult error = _sut.GetProjectErrors(Project).Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();

            error.ElementName.ShouldBe("HeroHolder");
            error.Message.ShouldContain("walk.achx");
            error.Message.ShouldContain("HeroHolder.MySprite");
            error.Message.ShouldContain("\"UI_Sheet.png\"");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetProjectErrors_ShouldNameTheSinglePixelTextureSetting_WhenItsFileDiffersOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "ui_sheet.png");
            Project.SinglePixelTextureFile = "UI_Sheet.png";

            ErrorResult error = _sut.GetProjectErrors(Project).Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();

            error.Message.ShouldContain("single pixel texture");
            error.Message.ShouldNotStartWith("The project references");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetProjectErrors_ShouldNameTheBehaviorAndTheLocalizationList_WhenTheirFilesDifferOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Behaviors/buttonbehavior.behx");
            Project.BehaviorReferences.Add(new BehaviorReference { Name = "ButtonBehavior" });
            WriteEmptyFile(projectDirectory, "Localization/strings.csv");
            Project.LocalizationFiles.Add("Localization/Strings.csv");

            IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project).Where(e => e.Code == "GUM0008").ToList();

            errors.Count.ShouldBe(2);
            errors.ShouldContain(e => e.ElementName == "ButtonBehavior" && e.Message.Contains("ButtonBehavior"));
            errors.ShouldContain(e => e.Message.Contains("localization"));
            errors.ShouldNotContain(e => e.Message.StartsWith("The project references"));
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldReportGum0008_WhenLocalizationFileDiffersOnlyByCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Localization/strings.csv");
            Project.LocalizationFiles.Add("Localization/Strings.csv");

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.Message.ShouldContain("\"Localization/Strings.csv\"");
            error.Message.ShouldContain("\"Localization/strings.csv\"");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldReportGum0008OncePerElement_WhenTheProjectPassFindsTheSamePath()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Textures/hero.png");
            AddComponentWithSpriteSourceFile("HeroHolder", "Textures/Hero.png");

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.ElementName.ShouldBe("HeroHolder");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldNotReportGum0008_WhenOnlyTheProjectFileIsOpenedUnderADifferentCase()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Project.gumx");
            Project.FullFileName = Path.Combine(projectDirectory, "project.gumx");

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            errors.ShouldNotContain(e => e.Code == "GUM0008");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetProjectErrors_ShouldReportOnlyTheRowsNoElementOwns()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Textures/hero.png");
            AddComponentWithSpriteSourceFile("HeroHolder", "Textures/Hero.png");
            WriteEmptyFile(projectDirectory, "Localization/strings.csv");
            Project.LocalizationFiles.Add("Localization/Strings.csv");

            IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

            ErrorResult error = errors.ShouldHaveSingleItem();
            error.Code.ShouldBe("GUM0008");
            error.Message.ShouldContain("\"Localization/Strings.csv\"");
            error.FilePath.ShouldBe(Path.Combine(projectDirectory, "Localization/strings.csv"));
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    // The tool reads the project in steps on the UI thread and runs Check on a worker thread.
    [Fact]
    public void BeginProjectErrors_ShouldReportWhatGetProjectErrorsReports()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Textures/hero.png");
            AddComponentWithSpriteSourceFile("HeroHolder", "Textures/Hero.png");
            WriteEmptyFile(projectDirectory, "Localization/strings.csv");
            Project.LocalizationFiles.Add("Localization/Strings.csv");
            Project.BehaviorReferences.Add(new BehaviorReference { Name = "IGone" });
            Project.Behaviors.Add(new BehaviorSave { Name = "IGone", IsSourceFileMissing = true });
            Project.Components.Add(new ComponentSave { Name = "NoBase" });
            IReadOnlyList<ErrorResult> expected = _sut.GetProjectErrors(Project);

            IReadOnlyList<ErrorResult> errors = RunPrepared(_sut.BeginProjectErrors(Project));

            expected.Select(error => error.Code).ShouldBe(new[] { "GUM0008", "GUM0015", "GUM0031" });
            errors.Select(error => (error.Code, error.ElementName, error.Message, error.Severity, error.FilePath))
                .ShouldBe(expected.Select(error => (error.Code, error.ElementName, error.Message, error.Severity, error.FilePath)));
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    // An edit after the project was read belongs to the next check; the tool throws this one away.
    [Fact]
    public void BeginProjectErrors_ShouldReportTheProjectAsItWasRead_WhenItChangesBeforeTheCheck()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Localization/strings.csv");
            Project.LocalizationFiles.Add("Localization/Strings.csv");
            Project.BehaviorReferences.Add(new BehaviorReference { Name = "IGone" });
            Project.Behaviors.Add(new BehaviorSave { Name = "IGone", IsSourceFileMissing = true });
            ProjectErrorCheck check = _sut.BeginProjectErrors(Project);
            while (!check.IsPrepared)
            {
                check.PrepareNext();
            }

            Project.LocalizationFiles.Clear();
            Project.BehaviorReferences.Clear();
            Project.Behaviors.Clear();
            IReadOnlyList<ErrorResult> errors = check.Check();

            errors.Select(error => error.Code).ShouldBe(new[] { "GUM0008", "GUM0031" });
            _sut.GetProjectErrors(Project).ShouldBeEmpty();
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void BeginProjectErrors_ShouldRefuseToCheck_BeforeItHasReadTheProject()
    {
        ProjectErrorCheck check = _sut.BeginProjectErrors(Project);

        Should.Throw<InvalidOperationException>(() => check.Check());
    }

    private static IReadOnlyList<ErrorResult> RunPrepared(ProjectErrorCheck check)
    {
        while (!check.IsPrepared)
        {
            check.PrepareNext();
        }
        return System.Threading.Tasks.Task.Run(check.Check).GetAwaiter().GetResult();
    }

    [Fact]
    public void GetAllErrors_ShouldReportGum0008ForAFontFile_OnTheElementThatUsesIt()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Fonts/icons.ttf");
            AddComponentWithTextFont("Label", "Fonts/Icons.ttf");

            IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

            ErrorResult error = errors.Where(e => e.Code == "GUM0008").ShouldHaveSingleItem();
            error.ElementName.ShouldBe("Label");
            error.Message.ShouldContain("\"Fonts/icons.ttf\"");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetAllErrors_ShouldSeeAFontChangedSinceTheLastCheck()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Fonts/icons.ttf");
            ComponentSave label = AddComponentWithTextFont("Label", "Fonts/Icons.ttf");
            _sut.GetAllErrors(Project).ShouldContain(e => e.Code == "GUM0008");

            label.DefaultState!.SetValue("MyText.Font", "Fonts/icons.ttf", "string");

            _sut.GetAllErrors(Project).ShouldNotContain(e => e.Code == "GUM0008");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Fact]
    public void GetProjectErrors_ShouldNotReportAFontFileAnElementUses()
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            WriteEmptyFile(projectDirectory, "Fonts/icons.ttf");
            AddComponentWithTextFont("Label", "Fonts/Icons.ttf");
            AddComponentWithTextFont("Title", "Fonts/Icons.ttf");

            IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

            errors.ShouldNotContain(e => e.Code == "GUM0008");
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ProjectWideChecks_ShouldCollectEachElementsFontsOnce(bool allErrors)
    {
        string projectDirectory = CreateTempProjectDirectory();
        try
        {
            AddComponentWithTextFont("Label", "Fonts/Icons.ttf");
            AddComponentWithTextFont("Title", "Arial");
            RecordingFontReferenceCacheSource caches = new RecordingFontReferenceCacheSource();
            HeadlessErrorChecker checker = new HeadlessErrorChecker(_mockTypeResolver.Object,
                Array.Empty<IAdditionalErrorSource>(), orphanCodeFileProvider: null, caches);

            if (allErrors)
            {
                checker.GetAllErrors(Project);
            }
            else
            {
                checker.GetProjectErrors(Project);
            }

            caches.Started.ShouldHaveSingleItem().CollectionCount.ShouldBe(Project.AllElements.Count());
        }
        finally
        {
            DeleteTempProjectDirectory(projectDirectory);
        }
    }

    // A new cache per request, kept so a test can see how many a check asked for and what each collected.
    private sealed class RecordingFontReferenceCacheSource : IFontReferenceCacheSource
    {
        public List<FontReferenceCache> Started { get; } = new List<FontReferenceCache>();

        public FontReferenceCache For(GumProjectSave project)
        {
            FontReferenceCache cache = new FontReferenceCache();
            Started.Add(cache);
            return cache;
        }
    }

    // Returns <temp>/<guid>/Project and points the project at Project.gumx inside it.
    private string CreateTempProjectDirectory()
    {
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumErrorChecker_" + Guid.NewGuid().ToString("N"), "Project");
        Directory.CreateDirectory(projectDirectory);
        Project.FullFileName = Path.Combine(projectDirectory, "Project.gumx");
        return projectDirectory;
    }

    // Deletes the temp parent too, which also holds a linked file placed beside the project folder.
    private static void DeleteTempProjectDirectory(string projectDirectory) =>
        Directory.Delete(Path.GetDirectoryName(projectDirectory)!, recursive: true);

    private static void WriteEmptyFile(string projectDirectory, string relativePath)
    {
        string fullPath = Path.GetFullPath(Path.Combine(projectDirectory, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, string.Empty);
    }

    private void AddComponentWithSpriteSourceFile(string componentName, string sourceFile)
    {
        ComponentSave component = new ComponentSave { Name = componentName, BaseType = "Container" };
        component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "MySprite.SourceFile",
            Value = sourceFile,
            Type = "string",
            IsFile = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);
    }

    #endregion

    #region GUM0010 / GUM0011 — Font range entries that match no font or hold an invalid range

    [Fact]
    public void GetProjectErrors_ShouldWarnAboutAFontRangeEntry_WhenNoTextUsesThatFont()
    {
        AddComponentWithTextFont("Label", "Fonts/Icons.ttf");
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts/Icon.ttf", Ranges = "57344-57400" });

        IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0010");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.Message.ShouldContain("\"Fonts/Icon.ttf\"");
    }

    [Theory]
    [InlineData("Fonts/Icons.ttf", "Fonts/Icons.ttf")]
    [InlineData("Fonts/Icons.ttf", "Fonts\\Icons.ttf")]
    [InlineData("Arial", "arial")]
    public void GetProjectErrors_ShouldNotWarn_WhenAFontRangeEntryMatchesAFontATextUses(string fontUsed, string entryFamily)
    {
        AddComponentWithTextFont("Label", fontUsed);
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = entryFamily, Ranges = "57344-57400" });

        IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public void GetProjectErrors_ShouldWarnAboutAnInvalidRange_OnAFamilyEntry()
    {
        AddComponentWithTextFont("Label", "Arial");
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Arial", Ranges = "50-40" });

        IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0011");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.Message.ShouldContain("\"Arial\"");
        error.Message.ShouldContain("\"50-40\"");
    }

    [Fact]
    public void GetProjectErrors_ShouldWarnAboutAnInvalidRange_OnTheProjectWideEntry()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126, 160-255";

        IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0011");
        error.Message.ShouldContain("\"32-126, 160-255\"");
    }

    [Fact]
    public void GetProjectErrors_ShouldReportBothProblems_WhenAnEntryMatchesNoFontAndHasAnInvalidRange()
    {
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Ghost", Ranges = "abc" });

        IReadOnlyList<ErrorResult> errors = _sut.GetProjectErrors(Project);

        errors.Select(e => e.Code).OrderBy(code => code).ShouldBe(new[] { "GUM0010", "GUM0011" });
    }

    [Fact]
    public void GetAllErrors_ShouldIncludeTheFontRangeEntryWarnings()
    {
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Ghost", Ranges = "57344-57400" });

        IReadOnlyList<ErrorResult> errors = _sut.GetAllErrors(Project);

        errors.ShouldContain(e => e.Code == "GUM0010");
    }

    #region GUM0012 — Literal Text value has characters outside its font's ranges

    [Fact]
    public void GetErrorsFor_ShouldWarn_WhenALiteralTextHasCharactersOutsideItsFontRanges()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126,160-255";
        ComponentSave component = AddComponentWithTextFont("PriceLabel", "Arial");
        // 'é' (233) is in range; '€' (8364) and 'Ω' (937) are not.
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "Café €5 Ω€", Type = "string", SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0012");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("PriceLabel");
        error.Message.ShouldContain("MyText");
        error.Message.ShouldContain("Arial");
        error.Message.ShouldContain("U+20AC");
        error.Message.ShouldContain("8364,937");
        error.Message.ShouldNotContain("U+00E9");
    }

    [Fact]
    public void GetErrorsFor_ShouldWarnFromACategoryState_UsingTheDefaultStateFont()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126";
        ComponentSave component = AddComponentWithTextFont("Banner", "Arial");
        StateSaveCategory category = new StateSaveCategory { Name = "Language" };
        StateSave french = new StateSave { Name = "French", ParentContainer = component };
        french.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "Été", Type = "string", SetsValue = true });
        category.States.Add(french);
        component.Categories.Add(category);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0012");
        error.Message.ShouldContain("201,233");
    }

    [Theory]
    [InlineData("Arial", "Line one\nline two\tend")]
    [InlineData("Arial", "Price: 5€")]
    public void GetErrorsFor_ShouldNotWarn_WhenEveryCharacterIsInRangeOrIsLayout(string font, string text)
    {
        Project.FontRangeEntries.Single().Ranges = "32-126";
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = font, Ranges = "32-126,8364" });
        ComponentSave component = AddComponentWithTextFont("Label", font);
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = text, Type = "string", SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("32-126", "Price [Glyph=0x20AC]5", true)]
    [InlineData("32-126", "Price [Glyph=8364]5", true)]
    [InlineData("32-126,8364", "Price [Glyph=0x20AC]5", false)]
    [InlineData("32-126", "Price [Glyph=65]5 [Glyph=abc]", false)]
    public void GetErrorsFor_ShouldCheckTheCharacterOfAGlyphTag_AgainstTheFontRanges(string ranges, string text, bool shouldWarn)
    {
        Project.FontRangeEntries.Single().Ranges = ranges;
        ComponentSave component = AddComponentWithTextFont("Label", "Arial");
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = text, Type = "string", SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        if (shouldWarn)
        {
            ErrorResult error = errors.ShouldHaveSingleItem();
            error.Code.ShouldBe("GUM0012");
            error.Message.ShouldContain("U+20AC");
        }
        else
        {
            errors.ShouldBeEmpty();
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotWarn_ForAPrebakedFntCustomFont()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126";
        ComponentSave component = AddComponentWithTextFont("Label", "Arial");
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.UseCustomFont", Value = true, Type = "bool", SetsValue = true });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.CustomFontFile", Value = "Fonts/Baked.fnt", Type = "string", SetsValue = true });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "€", Type = "string", SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(e => e.Code == "GUM0012");
    }

    [Fact]
    public void GetErrorsFor_ShouldWarnOncePerText_WhenSeveralStatesHaveCharactersOutsideRange()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126";
        ComponentSave component = AddComponentWithTextFont("Banner", "Arial");
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "€", Type = "string", SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Language" };
        StateSave greek = new StateSave { Name = "Greek", ParentContainer = component };
        greek.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "Ω€", Type = "string", SetsValue = true });
        StateSave english = new StateSave { Name = "English", ParentContainer = component };
        english.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "Hi", Type = "string", SetsValue = true });
        category.States.Add(greek);
        category.States.Add(english);
        component.Categories.Add(category);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0012");
        error.Message.ShouldContain("8364,937");
    }

    #endregion

    private ComponentSave AddComponentWithTextFont(string componentName, string font)
    {
        ComponentSave component = new ComponentSave { Name = componentName, BaseType = "Container" };
        component.Instances.Add(new InstanceSave { Name = "MyText", BaseType = "Text" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "MyText.Font", Value = font, Type = "string", SetsValue = true, IsFont = true });
        defaultState.Variables.Add(new VariableSave { Name = "MyText.FontSize", Value = 18, Type = "int", SetsValue = true });
        component.States.Add(defaultState);
        Project.Components.Add(component);
        return component;
    }

    #endregion

    #region GUM0007 — Enum variable value is not defined

    [Theory]
    [InlineData(14)]
    [InlineData(14L)]
    [InlineData((DimensionUnitType)14)]
    public void GetErrorsFor_ShouldReportGum0007_WhenEnumVariableValueIsNotDefined(object value)
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("DimensionUnitType"))
            .Returns(typeof(DimensionUnitType));

        ComponentSave component = new ComponentSave { Name = "BrokenButton" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Background.WidthUnits",
            Value = value,
            Type = "DimensionUnitType",
            SetsValue = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.Single(item => item.Code == "GUM0007");
        error.ElementName.ShouldBe("BrokenButton");
        error.Severity.ShouldBe(ErrorSeverity.Error);
        error.Message.ShouldContain("Background.WidthUnits");
        error.Message.ShouldContain("Default");
        error.Message.ShouldContain("14");
        error.Message.ShouldContain("DimensionUnitType");
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0007_WhenEnumVariableValueIsDefined()
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("DimensionUnitType"))
            .Returns(typeof(DimensionUnitType));

        ComponentSave component = new ComponentSave { Name = "GoodButton" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Background.WidthUnits",
            Value = DimensionUnitType.RelativeToParent,
            Type = "DimensionUnitType",
            SetsValue = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(item => item.Code == "GUM0007");
    }

    /// <summary>
    /// A non-enum variable whose value happens to be an int must not be measured against
    /// <see cref="Enum.IsDefined"/>, or every numeric variable in the project reports an error.
    /// </summary>
    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0007_WhenVariableTypeIsNotAnEnum()
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("int"))
            .Returns(typeof(int));

        ComponentSave component = new ComponentSave { Name = "Counter" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Background.SomeCount",
            Value = 14,
            Type = "int",
            SetsValue = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(item => item.Code == "GUM0007");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0007_WhenNullableEnumVariableValueIsNotDefined()
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("DimensionUnitType?"))
            .Returns(typeof(DimensionUnitType?));

        ComponentSave component = new ComponentSave { Name = "NullableButton" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Background.WidthUnits",
            Value = 14,
            Type = "DimensionUnitType?",
            SetsValue = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.Single(item => item.Code == "GUM0007");
        error.Message.ShouldContain("DimensionUnitType");
    }

    /// <summary>
    /// A combination of flags is a legitimate value that names no single member, so
    /// <see cref="Enum.IsDefined"/> rejects it. Flags enums are skipped rather than reported.
    /// </summary>
    [Flags]
    private enum TestFlags
    {
        None = 0,
        First = 1,
        Second = 2,
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0007_WhenEnumIsFlagsAndValueIsACombination()
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("TestFlags"))
            .Returns(typeof(TestFlags));

        ComponentSave component = new ComponentSave { Name = "FlaggedComponent" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "Background.SomeFlags",
            Value = TestFlags.First | TestFlags.Second,
            Type = "TestFlags",
            SetsValue = true,
        });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldNotContain(item => item.Code == "GUM0007");
    }

    #endregion

    #region GUM0013 — Circular variable reference

    private ComponentSave AddComponentWithRowsOnInstances(string name, params (string Instance, string Line)[] rows)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        foreach ((string instance, string line) in rows)
        {
            if (component.GetInstance(instance) == null)
            {
                component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
            }
            VariableListSave<string> references = new VariableListSave<string>
            {
                Name = instance + ".VariableReferences",
                Type = "string"
            };
            references.Value.Add(line);
            state.VariableLists.Add(references);
        }
        Project.Components.Add(component);
        return component;
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0013NamingTheLoop_WhenTwoRowsReadEachOther()
    {
        ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = B.Width + 1"), ("B", "Width = A.Width + 1"));

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem();
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("Panel");
        error.Message.ShouldContain("Circular variable reference: Panel.A.Width -> Panel.B.Width -> Panel.A.Width");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0013_WhenALoopGoesThroughAnExposedName()
    {
        ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = BWidth + 1"), ("B", "Width = A.Width + 1"));
        component.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "B.Width",
            Type = "float",
            Value = 10f,
            SetsValue = true,
            ExposedAsName = "BWidth"
        });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem()
            .Message.ShouldContain("Circular variable reference: Panel.A.Width -> Panel.B.Width -> Panel.A.Width");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0013_WhenARowReadsItsOwnResult()
    {
        ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = A.Width + 1"));

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem()
            .Message.ShouldContain("Circular variable reference: Panel.A.Width -> Panel.A.Width");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0013OnEveryElementHoldingARow_WhenRowsLoopAcrossTwoElements()
    {
        ComponentSave panel = AddComponentWithRowsOnInstances("Panel", ("A", "Width = Components/Other.B.Width + 1"));
        ComponentSave other = AddComponentWithRowsOnInstances("Other", ("B", "Width = Components/Panel.A.Width + 1"));

        foreach (ComponentSave holder in new[] { panel, other })
        {
            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(holder, Project);

            ErrorResult error = errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem();
            error.ElementName.ShouldBe(holder.Name);
            error.Message.ShouldContain("Components/Panel.A.Width");
            error.Message.ShouldContain("Components/Other.B.Width");
        }
        _sut.GetAllErrors(Project).Count(item => item.Code == "GUM0013").ShouldBe(2);
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0013_WhenALoopMixesRowsOfTheSameElementAndAnotherElement()
    {
        ComponentSave panel = AddComponentWithRowsOnInstances("Panel",
            ("A", "Width = Components/Other.B.Width + 1"), ("C", "Width = A.Width + 1"));
        AddComponentWithRowsOnInstances("Other", ("B", "Width = Components/Panel.C.Width + 1"));

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(panel, Project);

        errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem()
            .Message.ShouldContain("Components/Other.B.Width");
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0013_WhenRowsChainAcrossElementsWithoutLooping()
    {
        ComponentSave panel = AddComponentWithRowsOnInstances("Panel", ("A", "Width = Components/Other.B.Width + 1"));
        ComponentSave other = AddComponentWithRowsOnInstances("Other", ("B", "Width = 5"));

        _sut.GetErrorsFor(panel, Project).Where(item => item.Code == "GUM0013").ShouldBeEmpty();
        _sut.GetErrorsFor(other, Project).Where(item => item.Code == "GUM0013").ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0002_WhenTheRowsAreInALoop()
    {
        // The stored 10 differs from what A = B + 1 would give, but a row in a loop sets nothing.
        ElementSaveExtensions.CustomEvaluateExpression = (state, expr, desiredType, liveRoot) => 11f;
        try
        {
            ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = B.Width + 1"), ("B", "Width = A.Width + 1"));
            component.DefaultState!.Variables.Add(new VariableSave { Name = "A.Width", Type = "float", Value = 10f, SetsValue = true });
            component.DefaultState.Variables.Add(new VariableSave { Name = "B.Width", Type = "float", Value = 10f, SetsValue = true });

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

            errors.Where(item => item.Code == "GUM0002").ShouldBeEmpty();
            errors.Where(item => item.Code == "GUM0013").ShouldHaveSingleItem();
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = null;
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0002_WhenTheRowsLoopAcrossTwoElements()
    {
        ElementSaveExtensions.CustomEvaluateExpression = (state, expr, desiredType, liveRoot) => 11f;
        try
        {
            ComponentSave panel = AddComponentWithRowsOnInstances("Panel", ("A", "Width = Components/Other.B.Width + 1"));
            ComponentSave other = AddComponentWithRowsOnInstances("Other", ("B", "Width = Components/Panel.A.Width + 1"));
            panel.DefaultState!.Variables.Add(new VariableSave { Name = "A.Width", Type = "float", Value = 10f, SetsValue = true });
            other.DefaultState!.Variables.Add(new VariableSave { Name = "B.Width", Type = "float", Value = 10f, SetsValue = true });

            _sut.GetErrorsFor(panel, Project).Where(item => item.Code == "GUM0002").ShouldBeEmpty();
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = null;
        }
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0013_WhenRowsFormAChain()
    {
        ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = B.Width + 1"), ("B", "Width = C.Width + 1"));

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0013").ShouldBeEmpty();
    }

    #endregion

    #region GUM0009 — Variable reference reads from something the project does not have

    [Theory]
    [InlineData("Color = Components/Styles.Primary.FillColor", "Components/Styles")]
    [InlineData("X = Screens/Menus/Main.Width", "Screens/Menus/Main")]
    [InlineData("Width = Standards/Oval.Width + 10", "Standards/Oval")]
    public void GetErrorsFor_ShouldReportGum0009_WhenReferenceNamesElementProjectDoesNotHave(string line, string missingElement)
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, line);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("Label");
        error.Message.ShouldContain(line);
        error.Message.ShouldContain(missingElement);
    }

    [Theory]
    [InlineData("Color = Components/Styles.Primary.Nope", "Primary.Nope")]
    [InlineData("Color = Components/Styles.Secondary.Color", "Secondary.Color")]
    [InlineData("Width = Ghost.Width", "Ghost.Width")]
    [InlineData("Visible = Missing", "Missing")]
    public void GetErrorsFor_ShouldReportGum0009_WhenReferenceNamesVariableOrInstanceElementDoesNotHave(string line, string missingPath)
    {
        AddStylesComponent("Styles", colorInstanceName: "Primary");
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, line);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain(missingPath);
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenEveryReferenceResolves()
    {
        ComponentSave styles = AddStylesComponent("Styles", colorInstanceName: "Primary");
        styles.DefaultState!.Variables.Add(new VariableSave { Name = "Primary.Width", ExposedAsName = "PrimaryWidth", Type = "float", Value = 5f, SetsValue = true });
        styles.Categories.Add(new StateSaveCategory { Name = "Theme" });
        styles.DefaultState!.Variables.Add(new VariableSave { Name = "Spacing", Type = "float", Value = 4f, SetsValue = true, IsCustomVariable = true });
        ComponentSave derivedStyles = new ComponentSave { Name = "Folder/DerivedStyles", BaseType = "Styles" };
        derivedStyles.States.Add(new StateSave { Name = "Default", ParentContainer = derivedStyles });
        Project.Components.Add(derivedStyles);

        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "Background",
            "Color = Components/Styles.Primary.Color",
            "Width = Components/Styles.PrimaryWidth * 2",
            "Height = Components/Folder/DerivedStyles.Primary.Height + Components/Styles.Spacing",
            "Visible = Background.Visible && !false && Components/Styles.ThemeState == \"Dark\"",
            "Text = \"Width: Ghost.Width \" + Background.Width",
            "X = Background.Width > 1.5 ? AbsoluteWidth : 0",
            "Y = global::Localization.CurrentLanguage",
            "//Width = Ghost.Width");
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceCallsMathFunction()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "Background",
            "Height = 50 + Sin(@X/180)",
            "Width = Max(Background.Width, 5) + Clamp(Background.Height, 0, 10)");
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenMathFunctionArgumentIsMissing()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null,
            "Height = Sin(Ghost.Width)");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldHaveSingleItem().Message.ShouldContain("Ghost.Width");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenInstanceScopedReferenceNamesMissingElement()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "Background", "Color = Components/Styles.Primary.FillColor");
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain("Background.VariableReferences");
    }

    [Theory]
    [InlineData("Container")]
    [InlineData("Text")]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenOwnerPrefixNamesVariableOfOwningInstance(string baseType)
    {
        // A screen has no base type, so Height only resolves through the instance.
        ScreenSave screen = AddScreenWithReferences("RefScreen", sourceObject: "Item1", "Width = @Height", "Height = @Width * 2");
        screen.Instances.Add(new InstanceSave { Name = "Item1", BaseType = baseType, ParentContainer = screen });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(screen, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenOwnerPrefixIsUsedOnElementLevelRow()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, "Width = @Height");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenOwnerPrefixIsUsedOnInstanceWithHyphenatedName()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "gum-logo-256", "Width = @Height", "Height = @Index * 40");
        component.Instances.Add(new InstanceSave { Name = "gum-logo-256", BaseType = "Container", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceReadsComputedIndex()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "Item1",
            "Height = @Index % 8 == 0 ? 40 : 15", "Width = Item2.Index");
        component.Instances.Add(new InstanceSave { Name = "Item1", BaseType = "Container", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Item2", BaseType = "Container", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportAnything_WhenReferenceReadsCanvasSize()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null,
            "MaxHeight = GraphicalUiElement.CanvasHeight - 50", "Width = GraphicalUiElement.CanvasWidth");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Select(item => item.Code + " " + item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenIndexIsReadFromMissingInstance()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, "Width = Ghost.Index");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain("Ghost.Index");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenOwnerPrefixNamesVariableOwningInstanceDoesNotHave()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: "Item1", "Width = @Nope");
        component.Instances.Add(new InstanceSave { Name = "Item1", BaseType = "Container", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain("Item1.Nope");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009AsMissingElement_WhenReferencedElementFileIsMissing()
    {
        // A project that still lists an element whose file is gone loads a placeholder for it.
        ComponentSave styles = AddStylesComponent("Styles", colorInstanceName: "Primary");
        styles.IsSourceFileMissing = true;
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, "Color = Components/Styles.Primary.Color");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldHaveSingleItem().Message.ShouldContain("from \"Components/Styles\", which the project does not have");
    }

    private ComponentSave AddLabelReadingShaderParameter(string line, string? marker, bool saved = true, string? exposedAs = null)
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, line);
        component.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = component });
        if (saved)
        {
            component.DefaultState!.Variables.Add(new VariableSave
            {
                Name = "Icon.Outline_Thickness",
                Type = "float",
                SetsValue = false,
                ShaderParameter = marker,
                ExposedAsName = exposedAs
            });
        }
        return component;
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceReadsSavedShaderParameter()
    {
        ComponentSave component = AddLabelReadingShaderParameter("Width = Icon.Outline_Thickness * 2", marker: "Thickness");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceReadsSavedShaderParameterOfElementBase()
    {
        // The derived element overrides a parameter of an instance its base owns.
        ComponentSave baseLabel = AddLabelReadingShaderParameter("Width = 1", marker: "Thickness");
        baseLabel.Name = "BaseLabel";
        ComponentSave reader = AddComponentWithReferences("Reader", sourceObject: null, "Width = Components/DerivedLabel.Icon.Outline_Thickness");
        ComponentSave derived = new ComponentSave { Name = "DerivedLabel", BaseType = "BaseLabel" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        Project.Components.Add(derived);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(reader, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenDerivedElementSavedEntryForBaseInstance()
    {
        ComponentSave baseLabel = AddComponentWithReferences("BaseLabel", sourceObject: null, "Width = 1");
        baseLabel.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = baseLabel });
        ComponentSave derived = new ComponentSave { Name = "DerivedLabel", BaseType = "BaseLabel" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.DefaultState!.Variables.Add(new VariableSave { Name = "Icon.Outline_Derived", Type = "float", SetsValue = false, ShaderParameter = "Derived" });
        Project.Components.Add(derived);
        ComponentSave reader = AddComponentWithReferences("Reader", sourceObject: null, "Width = Components/DerivedLabel.Icon.Outline_Derived");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(reader, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenReferenceReadsShaderParameterNothingNamed()
    {
        ComponentSave component = AddLabelReadingShaderParameter("Width = Icon.Outline_Thickness", marker: null, saved: false);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain("Icon.Outline_Thickness");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenSavedEntryHasNoMarker()
    {
        ComponentSave component = AddLabelReadingShaderParameter("Width = Icon.Outline_Thickness", marker: null);

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldHaveSingleItem().Code.ShouldBe("GUM0009");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameSavedForm_WhenReferenceUsesPlainParameterName()
    {
        ComponentSave component = AddLabelReadingShaderParameter("Width = Icon.Thickness", marker: "Thickness");

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe("GUM0009");
        error.Message.ShouldContain("Icon.Thickness");
        error.Message.ShouldContain("Icon.Outline_Thickness");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameEveryComponent_WhenReferenceUsesPlainVectorParameterName()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, "Width = Icon.Tint");
        component.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Icon.Outline_Tint__X", Type = "float", SetsValue = false, ShaderParameter = "Tint#0/2" });
        component.DefaultState.Variables.Add(new VariableSave { Name = "Icon.Outline_Tint__Y", Type = "float", SetsValue = false, ShaderParameter = "Tint#1/2" });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        ErrorResult error = errors.ShouldHaveSingleItem();
        error.Message.ShouldContain("Icon.Outline_Tint__X");
        error.Message.ShouldContain("Icon.Outline_Tint__Y");
    }

    private ComponentSave AddCardExposing(string name, string instanceName, string instanceBaseType, string exposedName, string exposedVariable)
    {
        ComponentSave card = new ComponentSave { Name = name, BaseType = "Container" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        if (instanceName != string.Empty)
        {
            card.Instances.Add(new InstanceSave { Name = instanceName, BaseType = instanceBaseType, ParentContainer = card });
        }
        card.DefaultState!.Variables.Add(new VariableSave { Name = exposedVariable, ExposedAsName = exposedName, Type = "string", Value = "Hi", SetsValue = true });
        Project.Components.Add(card);
        return card;
    }

    private string GetGum0009Message(string line)
    {
        ComponentSave reader = AddComponentWithReferences("Reader", sourceObject: null, line);
        return _sut.GetErrorsFor(reader, Project).ShouldHaveSingleItem().Message;
    }

    [Fact]
    public void GetErrorsFor_ShouldNameMissingElement_WhenReferencedElementDoesNotExist()
    {
        string message = GetGum0009Message("Text = Components/Card.CaptionText");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/Card.CaptionText\" reads from \"Components/Card\", which the project does not have, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldSayNoSuchVariable_WhenElementHasNoSuchVariableAtAll()
    {
        AddCardExposing("Card", "Caption", "Text", "CaptionText", "Caption.Text");

        string message = GetGum0009Message("Text = Components/Card.Nope");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/Card.Nope\" reads \"Nope\" from \"Components/Card\", which has no such variable, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameInstanceType_WhenExposedVariableInstanceTypeLostTheVariable_Issue7151()
    {
        AddCardExposing("Card", "Caption", "Container", "CaptionText", "Caption.Text");

        string message = GetGum0009Message("Text = Components/Card.CaptionText");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/Card.CaptionText\" reads \"CaptionText\" from \"Components/Card\", which exposes \"Caption.Text\", but \"Caption\"'s type (\"Container\") has no \"Text\" variable, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameMissingInstance_WhenExposedVariableInstanceIsGone_Issue7151()
    {
        AddCardExposing("Card", instanceName: "", "Text", "CaptionText", "Caption.Text");

        string message = GetGum0009Message("Text = Components/Card.CaptionText");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/Card.CaptionText\" reads \"CaptionText\" from \"Components/Card\", which exposes \"Caption.Text\", but \"Card\" has no instance \"Caption\", so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldFollowExposedChain_WhenInnerComponentExposedVariableLostItsType_Issue7151()
    {
        AddCardExposing("Inner", "Sub", "Container", "Text", "Sub.Text");
        AddCardExposing("Card", "Caption", "Inner", "CaptionText", "Caption.Text");

        string message = GetGum0009Message("Text = Components/Card.CaptionText");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/Card.CaptionText\" reads \"CaptionText\" from \"Components/Card\", which exposes \"Caption.Text\", and \"Caption\"'s type (\"Inner\") exposes \"Sub.Text\", but \"Sub\"'s type (\"Container\") has no \"Text\" variable, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameInstanceType_WhenExposedVariableIsOnBaseOfReferencedComponent_Issue7151()
    {
        AddCardExposing("Card", "Caption", "Container", "CaptionText", "Caption.Text");
        ComponentSave derived = new ComponentSave { Name = "FancyCard", BaseType = "Card" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        Project.Components.Add(derived);

        string message = GetGum0009Message("Text = Components/FancyCard.CaptionText");

        message.ShouldBe("\"Default\": the VariableReferences line \"Text = Components/FancyCard.CaptionText\" reads \"CaptionText\" from \"Components/FancyCard\", which exposes \"Caption.Text\", but \"Caption\"'s type (\"Container\") has no \"Text\" variable, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldNameInstanceType_WhenLocalReferenceReadsBrokenExposedVariable_Issue7151()
    {
        ComponentSave card = AddCardExposing("Card", "Caption", "Container", "CaptionText", "Caption.Text");
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Width = CaptionText");
        card.DefaultState!.VariableLists.Add(references);

        string message = _sut.GetErrorsFor(card, Project).ShouldHaveSingleItem().Message;

        message.ShouldBe("\"Default\": the VariableReferences line \"Width = CaptionText\" reads \"CaptionText\", which \"Card\" exposes as \"Caption.Text\", but \"Caption\"'s type (\"Container\") has no \"Text\" variable, so it never applies.");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportNothing_WhenExposedVariableInstanceTypeIsMissing()
    {
        // The missing type is reported once, as a missing base type, not again per reference.
        AddCardExposing("Card", "Caption", "Components/Gone", "CaptionText", "Caption.Text");
        ComponentSave reader = AddComponentWithReferences("Reader", sourceObject: null, "Text = Components/Card.CaptionText");

        _sut.GetErrorsFor(reader, Project).Where(item => item.Code == "GUM0009").ShouldBeEmpty();
    }

    // #8020: a component sets Slider.Minimum on its own state, then another line reads it back.
    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceReadsVariableTheOwnerSetsOnItsOwnState()
    {
        AddSliderLikeComponent("DarkPro/Controls/Slider", behaviorName: null);
        ComponentSave component = AddComponentWithReferences("Custom/PropertySlider", sourceObject: "MinText", "Text = Slider.Minimum");
        component.Instances.Add(new InstanceSave { Name = "Slider", BaseType = "DarkPro/Controls/Slider", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "MinText", BaseType = "Text", ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Slider.Minimum", Type = "System.Double", Value = 1.0, SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    // #8020: same, with the Slider behavior attached to the instance's component type.
    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenOwnerSetsVariableOnInstanceWhoseTypeHasBehaviorProperty()
    {
        AddSliderLikeComponent("DarkPro/Controls/Slider", behaviorName: "SliderBehavior");
        ComponentSave component = AddComponentWithReferences("Custom/PropertySlider", sourceObject: "MinText", "Text = Slider.Minimum");
        component.Instances.Add(new InstanceSave { Name = "Slider", BaseType = "DarkPro/Controls/Slider", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "MinText", BaseType = "Text", ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Slider.Minimum", Type = "System.Double", Value = 1.0, SetsValue = true });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").Select(item => item.Message).ShouldBeEmpty();
    }

    // #8020 shape: nothing sets Slider.Minimum anywhere, but the Slider behavior declares it.
    [Fact]
    public void GetErrorsFor_ShouldNotReportGum0009_WhenReferenceReadsBehaviorPropertyNobodySetsButDeclaresADefault()
    {
        AddSliderLikeComponent("DarkPro/Controls/Slider", behaviorName: "SliderBehavior");
        ComponentSave component = AddComponentWithReferences("Custom/PropertySlider", sourceObject: "MinText", "Text = Slider.Minimum");
        component.Instances.Add(new InstanceSave { Name = "Slider", BaseType = "DarkPro/Controls/Slider", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "MinText", BaseType = "Text", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.Where(item => item.Code == "GUM0009").ShouldBeEmpty();
    }

    // Control: nothing sets or declares Minimum, so the warning is right.
    [Fact]
    public void GetErrorsFor_ShouldReportGum0009_WhenNeitherOwnerNorTypeHasTheVariable()
    {
        AddSliderLikeComponent("DarkPro/Controls/Slider", behaviorName: null);
        ComponentSave component = AddComponentWithReferences("Custom/PropertySlider", sourceObject: "MinText", "Text = Slider.Minimum");
        component.Instances.Add(new InstanceSave { Name = "Slider", BaseType = "DarkPro/Controls/Slider", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "MinText", BaseType = "Text", ParentContainer = component });

        IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(component, Project);

        errors.ShouldHaveSingleItem().Code.ShouldBe("GUM0009");
    }

    private ComponentSave AddSliderLikeComponent(string name, string? behaviorName)
    {
        ComponentSave slider = new ComponentSave { Name = name, BaseType = "Container" };
        slider.States.Add(new StateSave { Name = "Default", ParentContainer = slider });
        if (behaviorName != null)
        {
            BehaviorSave behavior = new BehaviorSave { Name = behaviorName };
            behavior.FormsProperties.Add(new VariableSave { Name = "Minimum", Type = "double", Value = 0.0, SetsValue = true });
            behavior.FormsProperties.Add(new VariableSave { Name = "Maximum", Type = "double", Value = 0.0, SetsValue = true });
            Project.Behaviors.Add(behavior);
            slider.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behaviorName });
        }
        Project.Components.Add(slider);
        return slider;
    }

    private ComponentSave AddStylesComponent(string name, string colorInstanceName)
    {
        ComponentSave styles = new ComponentSave { Name = name, BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        styles.Instances.Add(new InstanceSave { Name = colorInstanceName, BaseType = "ColoredRectangle", ParentContainer = styles });
        Project.Components.Add(styles);
        return styles;
    }

    private ScreenSave AddScreenWithReferences(string name, string? sourceObject, params string[] lines)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        VariableListSave<string> references = new VariableListSave<string>
        {
            Name = sourceObject == null ? "VariableReferences" : sourceObject + ".VariableReferences",
            Type = "string"
        };
        references.Value.AddRange(lines);
        state.VariableLists.Add(references);
        Project.Screens.Add(screen);
        return screen;
    }

    private ComponentSave AddComponentWithReferences(string name, string? sourceObject, params string[] lines)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        VariableListSave<string> references = new VariableListSave<string>
        {
            Name = sourceObject == null ? "VariableReferences" : sourceObject + ".VariableReferences",
            Type = "string"
        };
        references.Value.AddRange(lines);
        state.VariableLists.Add(references);
        Project.Components.Add(component);
        return component;
    }

    #endregion

    #region Details (#7966)

    [Fact]
    public void Details_Gum0001_NamesBehaviorAndRequiredInstance()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "IToggle" };
        behavior.RequiredInstances.Add(new BehaviorInstanceSave { Name = "ToggleSprite", BaseType = "Sprite" });
        Project.Behaviors.Add(behavior);
        ComponentSave component = new ComponentSave { Name = "ToggleButton" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "IToggle" });
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0001");

        BehaviorInstanceRequirementDetails details = error.Details.ShouldBeOfType<BehaviorInstanceRequirementDetails>();
        details.BehaviorName.ShouldBe("IToggle");
        details.InstanceName.ShouldBe("ToggleSprite");
        details.InstanceType.ShouldBe("Sprite");
        details.RequiredBehaviors.ShouldBeEmpty();
    }

    [Fact]
    public void Details_Gum0003_NamesCategoryStateAndVariable()
    {
        ComponentSave component = new ComponentSave { Name = "TextBox", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new StateSaveCategory { Name = "TextBoxCategory" };
        StateSave focused = new StateSave { Name = "Focused", ParentContainer = component };
        focused.Variables.Add(new VariableSave { Name = "TextBoxCategoryState", Type = "TextBoxCategory", Value = "Enabled", SetsValue = true });
        category.States.Add(focused);
        component.Categories.Add(category);
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0003");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Focused");
        details.CategoryName.ShouldBe("TextBoxCategory");
        details.VariableName.ShouldBe("TextBoxCategoryState");
        details.Value.ShouldBe("Enabled");
    }

    [Fact]
    public void Details_Gum0004_NamesExpectedPath()
    {
        ComponentSave component = new ComponentSave { Name = "Gone", BaseType = "Container", IsSourceFileMissing = true };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0004");

        error.Details.ShouldBeOfType<MissingFileDetails>().ExpectedPath.ShouldBe("Components/Gone.gucx");
    }

    [Fact]
    public void Details_Gum0007_NamesStateVariableTypeAndValue()
    {
        _mockTypeResolver.Setup(item => item.GetTypeFromString("DimensionUnitType")).Returns(typeof(DimensionUnitType));
        ComponentSave component = new ComponentSave { Name = "BrokenButton" };
        component.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle" });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "Background.WidthUnits", Value = 14, Type = "DimensionUnitType", SetsValue = true });
        component.States.Add(defaultState);
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0007");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableName.ShouldBe("Background.WidthUnits");
        details.VariableType.ShouldBe("DimensionUnitType");
        details.Value.ShouldBe("14");
    }

    [Fact]
    public void Details_Gum0009_NamesStateListAndLine()
    {
        ComponentSave component = AddComponentWithReferences("Label", sourceObject: null, "X = Screens/Menus/Main.Width");

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0009");

        VariableReferenceLineDetails details = error.Details.ShouldBeOfType<VariableReferenceLineDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableListName.ShouldBe("VariableReferences");
        details.Line.ShouldBe("X = Screens/Menus/Main.Width");
    }

    [Fact]
    public void Details_Gum0010_NamesFont()
    {
        AddComponentWithTextFont("Label", "Fonts/Icons.ttf");
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Fonts/Icon.ttf", Ranges = "57344-57400" });

        ErrorResult error = _sut.GetProjectErrors(Project).Single(item => item.Code == "GUM0010");

        error.Details.ShouldBeOfType<FontRangeDetails>().Font.ShouldBe("Fonts/Icon.ttf");
    }

    [Fact]
    public void Details_Gum0011_NamesFontAndRanges()
    {
        AddComponentWithTextFont("Label", "Arial");
        Project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Arial", Ranges = "50-40" });

        ErrorResult error = _sut.GetProjectErrors(Project).Single(item => item.Code == "GUM0011");

        FontRangeDetails details = error.Details.ShouldBeOfType<FontRangeDetails>();
        details.Font.ShouldBe("Arial");
        details.Ranges.ShouldBe("50-40");
    }

    [Fact]
    public void Details_Gum0012_NamesTextFontAndCodePoints()
    {
        Project.FontRangeEntries.Single().Ranges = "32-126";
        ComponentSave component = AddComponentWithTextFont("PriceLabel", "Arial");
        component.DefaultState!.Variables.Add(new VariableSave { Name = "MyText.Text", Value = "€Ω", Type = "string", SetsValue = true });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0012");

        FontRangeDetails details = error.Details.ShouldBeOfType<FontRangeDetails>();
        details.InstanceName.ShouldBe("MyText");
        details.Font.ShouldBe("Arial");
        details.CodePoints.ShouldBe(new[] { 8364, 937 });
    }

    [Fact]
    public void Details_Gum0013_NamesLoopAndState()
    {
        ComponentSave component = AddComponentWithRowsOnInstances("Panel", ("A", "Width = B.Width + 1"), ("B", "Width = A.Width + 1"));

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0013");

        CycleDetails details = error.Details.ShouldBeOfType<CycleDetails>();
        details.StateName.ShouldBe("Default");
        details.Path.Count.ShouldBe(3);
        details.Path[0].ShouldBe(details.Path[2]);
        details.Path.ShouldContain("Panel.A.Width");
    }

    [Fact]
    public void Details_Gum0014_NamesBaseTypeLoop()
    {
        ComponentSave a = new ComponentSave { Name = "A", BaseType = "B" };
        ComponentSave b = new ComponentSave { Name = "B", BaseType = "A" };
        Project.Components.Add(a);
        Project.Components.Add(b);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = Project;

        ErrorResult error = _sut.GetErrorsFor(a, Project).Single(item => item.Code == "GUM0014");

        CycleDetails details = error.Details.ShouldBeOfType<CycleDetails>();
        details.Path.Count.ShouldBe(3);
        details.Path.ShouldContain("A");
        details.Path.ShouldContain("B");
        details.StateName.ShouldBeNull();
    }

    [Fact]
    public void Details_Gum0019_NamesStateVariableTypeAndValue()
    {
        ComponentSave component = ComponentWithDefaultVariable(new VariableSave { Name = "Width", Type = "float", Value = "wide", SetsValue = true });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0019");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableName.ShouldBe("Width");
        details.VariableType.ShouldBe("float");
        details.Value.ShouldBe("wide");
    }

    [Fact]
    public void Details_Gum0020_NamesDuplicateInstance()
    {
        ComponentSave component = ComponentWithDefaultVariable();
        component.Instances.Add(new InstanceSave { Name = "Twin", BaseType = "Container" });
        component.Instances.Add(new InstanceSave { Name = "Twin", BaseType = "Container" });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0020");

        DuplicateNameDetails details = error.Details.ShouldBeOfType<DuplicateNameDetails>();
        details.Kind.ShouldBe(DuplicateKind.Instance);
        details.Name.ShouldBe("Twin");
    }

    [Fact]
    public void Details_Gum0021_NamesDuplicateStateAndItsCategory()
    {
        ComponentSave component = ComponentWithDefaultVariable();
        StateSaveCategory category = new StateSaveCategory { Name = "Mode" };
        category.States.Add(new StateSave { Name = "On", ParentContainer = component });
        category.States.Add(new StateSave { Name = "On", ParentContainer = component });
        component.Categories.Add(category);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0021");

        DuplicateNameDetails details = error.Details.ShouldBeOfType<DuplicateNameDetails>();
        details.Kind.ShouldBe(DuplicateKind.State);
        details.Name.ShouldBe("On");
        details.CategoryName.ShouldBe("Mode");
    }

    [Fact]
    public void Details_Gum0022_NamesDuplicateVariableAndItsState()
    {
        ComponentSave component = ComponentWithDefaultVariable(
            new VariableSave { Name = "Width", Type = "float", Value = 1f, SetsValue = true },
            new VariableSave { Name = "Width", Type = "float", Value = 2f, SetsValue = true });
        component.DefaultState!.KeepOneEntryPerName();

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0022");

        DuplicateNameDetails details = error.Details.ShouldBeOfType<DuplicateNameDetails>();
        details.Kind.ShouldBe(DuplicateKind.Variable);
        details.Name.ShouldBe("Width");
        details.StateName.ShouldBe("Default");
    }

    [Fact]
    public void Gum0022_ListsTheValues_AndCoversListsAndCategoryStates()
    {
        ComponentSave component = ComponentWithDefaultVariable(
            new VariableSave { Name = "Width", Type = "float", Value = 1.5f, SetsValue = true },
            new VariableSave { Name = "Width", Type = "float", Value = 2f, SetsValue = true });
        StateSave on = new StateSave { Name = "On", ParentContainer = component };
        component.Categories.Add(new StateSaveCategory { Name = "Look", States = { on } });
        foreach (string row in new[] { "X = Y", "Width = Height" })
        {
            on.VariableLists.Add(new VariableListSave<string> { Name = "Names", Type = "string", Value = new List<string> { row } });
        }
        component.DefaultState!.KeepOneEntryPerName();
        on.KeepOneEntryPerName();

        ErrorResult[] errors = _sut.GetErrorsFor(component, Project).Where(item => item.Code == "GUM0022").ToArray();

        errors.Select(error => error.Message).ShouldBe(new[]
        {
            "State \"Default\" of \"Holder\" sets \"Width\" more than once (1.5, 2). The last value is used. Delete all but one in the file, or use Make Default on it in the Gum tool and set the value again.",
            "State \"On\" of \"Holder\" sets the list \"Names\" more than once. The last list is used. Delete all but one in the file."
        }, ignoreOrder: true);
    }

    [Fact]
    public void Gum0022_IsAWarning_ForABehaviorState()
    {
        StateSave on = new StateSave { Name = "On" };
        on.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 1f, SetsValue = true });
        on.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 2f, SetsValue = true });
        on.KeepOneEntryPerName();
        BehaviorSave behavior = new BehaviorSave { Name = "Toggle" };
        behavior.Categories.Add(new StateSaveCategory { Name = "Look", States = { on } });
        Project.Behaviors.Add(behavior);

        foreach (IEnumerable<ErrorResult> errors in new IEnumerable<ErrorResult>[] { _sut.GetAllErrors(Project), _sut.GetProjectErrors(Project) })
        {
            ErrorResult error = errors.Where(item => item.Code == "GUM0022").ShouldHaveSingleItem();
            error.Severity.ShouldBe(ErrorSeverity.Warning);
            error.ElementName.ShouldBe("Toggle");
            error.Message.ShouldBe("State \"On\" of \"Toggle\" sets \"Width\" more than once (1, 2). The last value is used. Delete all but one in the file.");
        }
    }

    [Fact]
    public void Details_Gum0023_NamesDuplicateReference()
    {
        Project.ComponentReferences.Add(new ElementReference { Name = "Button", ElementType = ElementType.Component });
        Project.ComponentReferences.Add(new ElementReference { Name = "Button", ElementType = ElementType.Component });

        ErrorResult error = _sut.GetProjectErrors(Project).Single(item => item.Code == "GUM0023");

        DuplicateNameDetails details = error.Details.ShouldBeOfType<DuplicateNameDetails>();
        details.Kind.ShouldBe(DuplicateKind.Component);
        details.Name.ShouldBe("Button");
    }

    [Fact]
    public void Details_Gum0024_NamesParentLoop()
    {
        ComponentSave component = ComponentWithDefaultVariable(
            new VariableSave { Name = "A.Parent", Type = "string", Value = "B", SetsValue = true },
            new VariableSave { Name = "B.Parent", Type = "string", Value = "A", SetsValue = true });
        component.Instances.Add(new InstanceSave { Name = "A", BaseType = "Container" });
        component.Instances.Add(new InstanceSave { Name = "B", BaseType = "Container" });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0024");

        CycleDetails details = error.Details.ShouldBeOfType<CycleDetails>();
        details.Path.Count.ShouldBe(3);
        details.Path[0].ShouldBe(details.Path[2]);
        details.StateName.ShouldBe("Default");
    }

    [Fact]
    public void Details_Gum0025_NamesInstanceAndScreenType()
    {
        Project.Screens.Add(new ScreenSave { Name = "MainMenu" });
        ComponentSave component = ComponentWithDefaultVariable();
        component.Instances.Add(new InstanceSave { Name = "Menu", BaseType = "MainMenu" });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0025");

        TypeReferenceDetails details = error.Details.ShouldBeOfType<TypeReferenceDetails>();
        details.InstanceName.ShouldBe("Menu");
        details.Type.ShouldBe("MainMenu");
    }

    [Fact]
    public void Details_Gum0025_NamesScreenBaseType()
    {
        Project.Screens.Add(new ScreenSave { Name = "MainMenu" });
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "MainMenu" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0025");

        TypeReferenceDetails details = error.Details.ShouldBeOfType<TypeReferenceDetails>();
        details.InstanceName.ShouldBeNull();
        details.Type.ShouldBe("MainMenu");
    }

    [Fact]
    public void Details_Gum0021_NamesDuplicateCategory()
    {
        ComponentSave component = ComponentWithDefaultVariable();
        component.Categories.Add(new StateSaveCategory { Name = "Mode" });
        component.Categories.Add(new StateSaveCategory { Name = "Mode" });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0021");

        DuplicateNameDetails details = error.Details.ShouldBeOfType<DuplicateNameDetails>();
        details.Kind.ShouldBe(DuplicateKind.Category);
        details.Name.ShouldBe("Mode");
    }

    [Fact]
    public void Details_Gum0026_NamesStateVariableAndValue()
    {
        ComponentSave component = ComponentWithDefaultVariable(new VariableSave { Name = "ModeState", Type = "Mode", Value = "Missing", SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Mode" };
        category.States.Add(new StateSave { Name = "On", ParentContainer = component });
        component.Categories.Add(category);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0026");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableName.ShouldBe("ModeState");
        details.Value.ShouldBe("Missing");
    }

    // The variable that picks the state can be exposed by a base of the instance's component (#9580).
    [Theory]
    [InlineData("Big", false)]
    [InlineData("Missing", true)]
    public void GetErrorsFor_StatePickedThroughAnInheritedExposedVariable_ReportsOnlyAnUnknownState(string picked, bool isReported)
    {
        ComponentSave icon = new ComponentSave { Name = "Icon", BaseType = "Container" };
        icon.States.Add(new StateSave { Name = "Default", ParentContainer = icon });
        StateSaveCategory style = new StateSaveCategory { Name = "Style" };
        style.States.Add(new StateSave { Name = "Big", ParentContainer = icon });
        icon.Categories.Add(style);
        Project.Components.Add(icon);
        ComponentSave mid = new ComponentSave { Name = "Mid", BaseType = "Container" };
        mid.States.Add(new StateSave { Name = "Default", ParentContainer = mid });
        mid.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Icon", ParentContainer = mid });
        mid.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.StyleState", Type = "Style", ExposedAsName = "InnerStyleState", SetsValue = false });
        Project.Components.Add(mid);
        ComponentSave derived = new ComponentSave { Name = "Derived", BaseType = "Mid" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Icon", DefinedByBase = true, ParentContainer = derived });
        Project.Components.Add(derived);
        ComponentSave component = ComponentWithDefaultVariable(new VariableSave { Name = "One.InnerStyleState", Type = "Style", Value = picked, SetsValue = true });
        component.Instances.Add(new InstanceSave { Name = "One", BaseType = "Derived", ParentContainer = component });

        _sut.GetErrorsFor(component, Project).Count(item => item.Code == "GUM0026").ShouldBe(isReported ? 1 : 0);
    }

    [Fact]
    public void Details_Gum0027_NamesStateAndVariable()
    {
        HeadlessErrorChecker checker = new HeadlessErrorChecker(_mockTypeResolver.Object) { ReportsLeftoverInstanceVariables = true };
        ComponentSave component = ComponentWithDefaultVariable(new VariableSave { Name = "Ghost.Width", Type = "float", Value = 1f, SetsValue = true });

        ErrorResult error = checker.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0027");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableName.ShouldBe("Ghost.Width");
    }

    [Fact]
    public void Details_Gum0028_NamesStateVariableAndType()
    {
        ComponentSave component = ComponentWithDefaultVariable(new VariableSave { Name = "Wobble", Type = "Blorp", Value = 1, SetsValue = true });

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0028");

        StateVariableDetails details = error.Details.ShouldBeOfType<StateVariableDetails>();
        details.StateName.ShouldBe("Default");
        details.VariableName.ShouldBe("Wobble");
        details.VariableType.ShouldBe("Blorp");
    }

    [Fact]
    public void Details_Gum0030_NamesMissingBaseType()
    {
        ComponentSave component = new ComponentSave { Name = "Orphan", BaseType = "Nope" };
        Project.Components.Add(component);

        ErrorResult error = _sut.GetErrorsFor(component, Project).Single(item => item.Code == "GUM0030");

        TypeReferenceDetails details = error.Details.ShouldBeOfType<TypeReferenceDetails>();
        details.InstanceName.ShouldBeNull();
        details.Type.ShouldBe("Nope");
    }

    [Fact]
    public void Details_Gum0031_NamesExpectedPath()
    {
        Project.BehaviorReferences.Add(new BehaviorReference { Name = "IGone" });
        Project.Behaviors.Add(new BehaviorSave { Name = "IGone", IsSourceFileMissing = true });

        ErrorResult error = _sut.GetProjectErrors(Project).Single(item => item.Code == "GUM0031");

        error.Details.ShouldBeOfType<MissingFileDetails>().ExpectedPath.ShouldEndWith("IGone.behx");
    }

    private ComponentSave ComponentWithDefaultVariable(params VariableSave[] variables)
    {
        ComponentSave component = new ComponentSave { Name = "Holder", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(variables);
        component.States.Add(defaultState);
        Project.Components.Add(component);
        return component;
    }

    #endregion
}
