using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Moq.AutoMock;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests;
public class SetVariableLogicTests : BaseTestClass
{
    private readonly AutoMocker mocker;
    private readonly FakeDialogService _fakeDialogService;
    private readonly SetVariableLogic _setVariableLogic;

    public SetVariableLogicTests()
    {
        mocker = new();

        mocker.GetMock<IProjectState>()
            .Setup(x => x.GumProjectSave)
            .Returns(new GumProjectSave());
        mocker.GetMock<IProjectState>()
            .Setup(x => x.ProjectDirectory)
            .Returns("c:/TestProject/");

        _fakeDialogService = new FakeDialogService();
        mocker.Use<IDialogService>(_fakeDialogService);

        _setVariableLogic = mocker.CreateInstance<SetVariableLogic>();
    }

    [Fact]
    public void ReactToPropertyValueChanged_OnTheAnimationPreviewState_IsRefusedWithoutSaveUndoOrPluginEvent()
    {
        // A writer that does not check for a preview itself, setting a value on the shown state the way
        // canvas tools read it, and reporting the change.
        ComponentSave container = new ComponentSave { Name = "Button" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        StateSave preview = container.GetDefaultStateOrThrow().Clone();
        mocker.GetMock<ISelectedState>().Setup(x => x.CustomCurrentStateSave).Returns(preview);
        preview.SetValue("Width", 99f, "float");

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "Width", 64f, container, null, preview, refresh: true);

        response.Succeeded.ShouldBeFalse();
        mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Never);
        mocker.GetMock<IFileCommands>().VerifyNoOtherCalls();
        mocker.GetMock<IPluginManager>().Verify(
            x => x.VariableSet(It.IsAny<ElementSave>(), It.IsAny<InstanceSave>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<bool>()),
            Times.Never);
    }

    [Fact]
    public void ReactToChangedVariables_AppliesTheLinesOnce_AfterEveryChangedAndRemovedVariable()
    {
        ComponentSave card = new ComponentSave { Name = "Card" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = card };
        card.States.Add(state);
        foreach (string name in new[] { "X", "Y", "Width", "Height" })
        {
            state.SetValue(name, 10f, "float");
        }
        StateSave before = state.Clone();
        state.SetValue("X", 20f, "float");
        state.SetValue("Y", 20f, "float");
        state.Variables.RemoveAll(variable => variable.Name == "Height");
        List<string> calls = new List<string>();
        Mock<IDisposable> batch = new Mock<IDisposable>();
        batch.Setup(x => x.Dispose()).Callback(() => calls.Add("lines"));
        Mock<IVariableReferenceLogic> references = mocker.GetMock<IVariableReferenceLogic>();
        references.Setup(x => x.BeginReferenceBatch()).Returns(batch.Object);
        references.Setup(x => x.DoVariableReferenceReaction(card, null, It.IsAny<string>(), state, It.IsAny<string>(), true, true, 10f))
            .Callback((ElementSave _, InstanceSave? _, string name, StateSave _, string _, bool _, bool _, object? _) => calls.Add(name));

        _setVariableLogic.ReactToChangedVariables(card, state, before, refresh: false);

        calls.ShouldBe(new[] { "X", "Y", "Height", "lines" });
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnLottieMessage_WhenExtensionIsLottie()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "animation.lottie", element, instance, "SourceFile");

        result.ShouldBe("The .lottie format is not supported. Please use a .json Lottie file instead.");
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNotSupported_WhenExtensionIsUnknown()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "file.xyz", element, instance, "SourceFile");

        result.ShouldBe("The extension xyz is not supported");
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenARegisteredImageDecoderDeclaresTheExtension()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();
        WebpDeclaringDecoder decoder = new WebpDeclaringDecoder();
        global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Add(decoder);
        try
        {
            string? result = _setVariableLogic.GetWhySourcefileIsInvalid(
                "photo.WEBP", element, instance, "SourceFile");

            result.ShouldBeNull();
        }
        finally
        {
            global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Remove(decoder);
        }
    }

    private sealed class WebpDeclaringDecoder : global::RenderingLibrary.Content.IImageDecoder
    {
        public System.Collections.Generic.IEnumerable<string>? SupportedExtensions => new[] { ".webp" };

        public bool TryDecode(string fileName, System.IO.Stream stream, out global::RenderingLibrary.Content.DecodedImage? image)
        {
            image = null;
            return false;
        }
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsJpg()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "photo.jpg", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsPng()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "image.png", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsAchx()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "animation.achx", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Theory]
    [InlineData("image.jpeg")]
    [InlineData("image.bmp")]
    [InlineData("image.gif")]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsLoadableImage(string fileName)
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            fileName, element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsAchj()
    {
        // .achj (JSON) counterpart of .achx (#4476/#4480) — setting a Sprite's SourceFile to an
        // .achj must not be rejected by this validation gate.
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "animation.achj", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenPluginAcceptsExtension()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        mocker.GetMock<IPluginManager>()
            .Setup(x => x.GetIfExtensionIsValid("custom", element, instance, "SourceFile"))
            .Returns(true);

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "file.custom", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenValueIsUrl()
    {
        ComponentSave element = new ComponentSave();
        InstanceSave instance = new InstanceSave();

        string result = _setVariableLogic.GetWhySourcefileIsInvalid(
            "https://example.com/image.xyz", element, instance, "SourceFile");

        result.ShouldBeNull();
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRemoveVariable_WhenVariableDidNotExistBefore()
    {
        // Case 1: Variable did not exist at all before the property grid created it
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "LottieInstance";
        instance.BaseType = "LottieAnimation";

        // Simulate what the property grid does: set the value on the state (creates new VariableSave)
        container.DefaultState.SetValue(
            "LottieInstance.SourceFile",
            "animation.lottie");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            null,
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeFalse();

        // The variable should be removed entirely — it didn't exist before
        VariableSave variable = container.DefaultState.GetVariableSave("LottieInstance.SourceFile");
        variable.ShouldBeNull();
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRestoreSetsValueFalse_WhenVariableWasExposedBefore()
    {
        // Case 2: Variable existed with SetsValue=false (exposed variable)
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "LottieInstance";
        instance.BaseType = "LottieAnimation";

        // Pre-create the variable with SetsValue=false and ExposedAsName (simulates an exposed variable)
        VariableSave existingVariable = new VariableSave();
        existingVariable.Name = "LottieInstance.SourceFile";
        existingVariable.Type = "string";
        existingVariable.SetsValue = false;
        existingVariable.IsFile = true;
        existingVariable.ExposedAsName = "LottieSourceFile";
        container.DefaultState.Variables.Add(existingVariable);

        // Simulate the property grid setting a new value (modifies existing VariableSave)
        container.DefaultState.SetValue(
            "LottieInstance.SourceFile",
            "animation.lottie");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            null,
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeFalse();

        // The variable should remain but with SetsValue=false restored
        VariableSave variable = container.DefaultState.GetVariableSave("LottieInstance.SourceFile");
        variable.ShouldNotBeNull();
        variable.SetsValue.ShouldBeFalse();
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRestoreOldValue_WhenVariableHadPreviousValue()
    {
        // Case 3: Variable existed with SetsValue=true and a valid previous value
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "LottieInstance";
        instance.BaseType = "LottieAnimation";

        // Set an initial valid value
        container.DefaultState.SetValue(
            "LottieInstance.SourceFile",
            "animation.json");

        // Simulate the property grid changing to an invalid value
        container.DefaultState.SetValue(
            "LottieInstance.SourceFile",
            "animation.lottie");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            "animation.json",
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeFalse();

        // The variable should remain with the old valid value restored
        VariableSave variable = container.DefaultState.GetVariableSave("LottieInstance.SourceFile");
        variable.ShouldNotBeNull();
        variable.SetsValue.ShouldBeTrue();
        (variable.Value as string).ShouldBe("animation.json");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldNotRecordUndo_WhenSourceFileExtensionIsInvalid()
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "LottieInstance";
        instance.BaseType = "LottieAnimation";

        container.DefaultState.SetValue(
            "LottieInstance.SourceFile",
            "animation.lottie");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            "",
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeFalse();
        mocker.GetMock<Gum.Undo.IUndoManager>()
            .Verify(x => x.RequestLock(), Times.Never());
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRecordUndo_WhenSourceFileExtensionIsValid()
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "SpriteInstance";
        instance.BaseType = "Sprite";

        container.DefaultState.SetValue(
            "SpriteInstance.SourceFile",
            "image.png");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            "",
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeTrue();
        mocker.GetMock<Gum.Undo.IUndoManager>()
            .Verify(x => x.RequestLock(), Times.Once());
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRecordTheUndo_AfterPluginsReact()
    {
        // A plugin's reaction to the change belongs to the same undo step: after an element's
        // BaseType changes, the inheritance plugin replaces the inherited instances, and undoing
        // the change must bring them back.
        ComponentSave component = new ComponentSave { Name = "IconButton" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        List<string> order = new List<string>();
        mocker.GetMock<Gum.Undo.IUndoManager>()
            .Setup(x => x.RequestLock())
            .Returns(() => new Gum.Undo.UndoLock(() => order.Add("undo recorded")));
        mocker.GetMock<IPluginManager>()
            .Setup(x => x.VariableSet(component, null, "BaseType", "Container", true))
            .Callback(() => order.Add("plugins reacted"));

        _setVariableLogic.ReactToPropertyValueChanged("BaseType", "Container", component, null, state, refresh: false);

        order.ShouldBe(new[] { "plugins reacted", "undo recorded" });
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRevertBaseType_WhenProjectDoesNotSupportTheType()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementSave text = new StandardElementSave { Name = "Text" };
        text.States.Add(new StateSave { Name = "Default", ParentContainer = text });
        project.StandardElements.Add(text);
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave container = new ComponentSave { Name = "Owner" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = container };
        container.States.Add(state);
        InstanceSave instance = new InstanceSave { Name = "Thing", BaseType = "Text", ParentContainer = container };
        container.Instances.Add(instance);
        mocker.GetMock<IProjectRestrictions>().Setup(x => x.IsInstanceTypeBlocked(text)).Returns(true);

        _setVariableLogic.ReactToPropertyValueChanged("BaseType", "Sprite", container, instance, state, refresh: false);

        instance.BaseType.ShouldBe("Sprite");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldSetTextureAddressToCustom_WhenSourceFileExtensionIsAchx()
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "SpriteInstance";
        instance.BaseType = "Sprite";

        container.DefaultState.SetValue(
            "SpriteInstance.SourceFile",
            "animation.achx");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            "",
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeTrue();
        VariableSave textureAddress = container.DefaultState.GetVariableSave("SpriteInstance.TextureAddress");
        textureAddress.ShouldNotBeNull();
        textureAddress.Value.ShouldBe(TextureAddress.Custom);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldSetTextureAddressToCustom_WhenSourceFileExtensionIsAchj()
    {
        // .achj (JSON) counterpart of the .achx test above (#4476/#4480) — this must not be
        // rejected by GetWhySourcefileIsInvalid, and must also flip TextureAddress to Custom
        // the same way .achx does, or per-frame texture coordinates never get applied.
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "SpriteInstance";
        instance.BaseType = "Sprite";

        container.DefaultState.SetValue(
            "SpriteInstance.SourceFile",
            "animation.achj");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            "",
            container,
            instance,
            container.DefaultState,
            refresh: false);

        response.Succeeded.ShouldBeTrue();
        VariableSave textureAddress = container.DefaultState.GetVariableSave("SpriteInstance.TextureAddress");
        textureAddress.ShouldNotBeNull();
        textureAddress.Value.ShouldBe(TextureAddress.Custom);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldPreserveSourceFile_WhenBaseTypeChangesFromNineSliceToSprite()
    {
        // Repro for issue #4196: a NineSlice instance has SourceFile set; changing its
        // BaseType to Sprite should not drop the SourceFile value.
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "MyInstance";
        instance.BaseType = "NineSlice";

        container.DefaultState.SetValue("MyInstance.SourceFile", "image.png");

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        instance.BaseType = "Sprite";

        _setVariableLogic.ReactToPropertyValueChanged(
            "BaseType",
            "NineSlice",
            container,
            instance,
            container.DefaultState,
            refresh: false,
            recordUndo: false,
            trySave: false);

        VariableSave variable = container.DefaultState.GetVariableSave("MyInstance.SourceFile");
        variable.ShouldNotBeNull();
        (variable.Value as string).ShouldBe("image.png");
    }

    [Theory]
    [InlineData("RenderTargetTextureSource")]
    [InlineData("DefaultChildContainer")]
    public void ReactToPropertyValueChanged_ShouldClearVariable_WhenNoneSelected(string variableName)
    {
        // Picking "<NONE>" in the dropdown must clear the variable back to default rather than
        // persisting the sentinel string, which would read as a set value. The variable comes from
        // the state being set, not from the selection.
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "SpriteInstance";
        instance.BaseType = "Sprite";

        container.DefaultState.SetValue($"SpriteInstance.{variableName}", "<NONE>");
        VariableSave variable = container.DefaultState.GetVariableSave($"SpriteInstance.{variableName}").ShouldNotBeNull();

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        _setVariableLogic.ReactToPropertyValueChanged(
            variableName,
            null,
            container,
            instance,
            container.DefaultState,
            refresh: false,
            recordUndo: false,
            trySave: false);

        variable.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("RenderTargetTextureSource", null)]
    [InlineData("DefaultChildContainer", null)]
    [InlineData("Parent", "")]
    public void ReactToPropertyValueChanged_ShouldClearAnExposedVariable_WhenNoneSelected(string variableName, string? expected)
    {
        (ComponentSave card, InstanceSave front) = CreateInstanceExposing(variableName, "Exposed");
        card.DefaultState!.SetValue("Front.Exposed", "<NONE>", "string");

        _setVariableLogic.ReactToPropertyValueChanged(
            "Exposed", null, card, front, card.DefaultState, refresh: false, recordUndo: false, trySave: false);

        card.DefaultState.GetVariableSave("Front.Exposed").ShouldNotBeNull().Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("TextureAddress", "Exposed", true)]
    [InlineData("Red", "TextureAddress", false)]
    public void RefreshInResponseToVariableChange_ShouldGoByTheVariableBehindAnExposedName(string variableName, string exposedName, bool isRebuilt)
    {
        (ComponentSave card, InstanceSave front) = CreateInstanceExposing(variableName, exposedName);

        _setVariableLogic.RefreshInResponseToVariableChange(exposedName, card, front);

        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshVariables(true), isRebuilt ? Times.Once() : Times.Never());
    }

    // Card holds Front, a Badge, which exposes the variable of the Sprite it holds.
    private static (ComponentSave Card, InstanceSave Front) CreateInstanceExposing(string variableName, string exposedName)
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave badge = new ComponentSave { Name = "Badge" };
        badge.States.Add(new StateSave { Name = "Default", ParentContainer = badge });
        badge.Instances.Add(new InstanceSave { Name = "Content", BaseType = "Sprite", ParentContainer = badge });
        badge.DefaultState!.Variables.Add(new VariableSave { Name = "Content." + variableName, Type = "string", ExposedAsName = exposedName });
        ComponentSave card = new ComponentSave { Name = "Card" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        InstanceSave front = new InstanceSave { Name = "Front", BaseType = "Badge", ParentContainer = card };
        card.Instances.Add(front);
        project.Components.Add(badge);
        project.Components.Add(card);
        return (card, front);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldForceRefreshVariables_WhenAssigningStateOnInstance()
    {
        // Repro: BaseComponent has a category "Category1"; an instance of it is placed
        // on a screen. Assigning the instance's "Category1State" should force a full
        // grid rebuild because IsDefault / subtext on sibling variable rows
        // depend on which categorized state is active.
        ComponentSave baseComponent = new ComponentSave { Name = "BaseComponent" };
        StateSave baseDefault = new StateSave { Name = "Default", ParentContainer = baseComponent };
        baseComponent.States.Add(baseDefault);
        StateSaveCategory category = new StateSaveCategory { Name = "Category1" };
        category.States.Add(new StateSave { Name = "A", ParentContainer = baseComponent });
        category.States.Add(new StateSave { Name = "B", ParentContainer = baseComponent });
        baseComponent.Categories.Add(category);

        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave screenDefault = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenDefault);
        InstanceSave instance = new InstanceSave { Name = "BaseComponentInstance", BaseType = "BaseComponent" };
        screen.Instances.Add(instance);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(baseComponent);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        screenDefault.SetValue("BaseComponentInstance.Category1State", "A");

        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedElement).Returns(screen);
        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedStateSave).Returns(screenDefault);

        _setVariableLogic.ReactToPropertyValueChanged(
            "Category1State",
            null,
            screen,
            instance,
            screenDefault,
            refresh: true,
            recordUndo: false,
            trySave: false);

        mocker.GetMock<IGuiCommands>()
            .Verify(x => x.RefreshVariables(true), Times.AtLeastOnce);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldNotRebuildTreeView_WhenCommitIsIntermediate()
    {
        // Dragging the StrokeWidth label scrubs the value via intermediate commits. A structural
        // rebuild (tree view + grid) per tick destroys the control being dragged and breaks the
        // drag. The rebuild must wait for the full commit on release.
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        _setVariableLogic.ReactToPropertyValueChanged(
            "StrokeWidth",
            2f,
            screen,
            null,
            state,
            refresh: true,
            recordUndo: false,
            trySave: false,
            isFullCommit: false);

        mocker.GetMock<IGuiCommands>()
            .Verify(x => x.RefreshElementTreeView(It.IsAny<ElementSave>()), Times.Never);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldRebuildTreeView_WhenCommitIsFull()
    {
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        _setVariableLogic.ReactToPropertyValueChanged(
            "StrokeWidth",
            2f,
            screen,
            null,
            state,
            refresh: true,
            recordUndo: false,
            trySave: false,
            isFullCommit: true);

        mocker.GetMock<IGuiCommands>()
            .Verify(x => x.RefreshElementTreeView(It.IsAny<ElementSave>()), Times.AtLeastOnce);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReactToPropertyValueChanged_ShouldTellPluginsWhetherTheCommitIsFull(bool isFullCommit)
    {
        // Plugins whose reaction is expensive (error checking, code generation) use this to skip
        // the intermediate ticks of a drag and only react to the committed value (issue #4946).
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        _setVariableLogic.ReactToPropertyValueChanged(
            "X",
            0f,
            screen,
            null,
            state,
            refresh: false,
            recordUndo: false,
            trySave: false,
            isFullCommit: isFullCommit);

        mocker.GetMock<IPluginManager>()
            .Verify(x => x.VariableSet(screen, null, "X", 0f, isFullCommit), Times.Once);
    }

    [Fact]
    public void ReactToPropertyValueChanged_SourceFileInAnUnsavedProject_DoesNotThrow()
    {
        // Cancelling the New Project dialog leaves a project with no file, so no project directory.
        mocker.GetMock<IProjectState>().Setup(x => x.ProjectDirectory).Returns((string?)null);
        ComponentSave container = new ComponentSave { Name = "MyComponent" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        InstanceSave instance = new InstanceSave { Name = "SpriteInstance", BaseType = "Sprite", ParentContainer = container };
        container.Instances.Add(instance);
        container.DefaultState.Variables.Add(new VariableSave
            { Name = "SpriteInstance.SourceFile", Type = "string", Value = "image.png", IsFile = true, SetsValue = true });
        mocker.GetMock<ISelectedState>().Setup(x => x.SelectedStateSave).Returns(container.DefaultState);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile",
            null,
            container,
            instance,
            container.DefaultState,
            refresh: false,
            recordUndo: false,
            trySave: false);

        response.Succeeded.ShouldBeTrue();
        container.DefaultState.GetValue("SpriteInstance.SourceFile").ShouldBe("image.png");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ParentSetOnTheComponentItself_DoesNotThrow()
    {
        // The Parent row also shows when the component itself is selected, not only its instances.
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Container", ParentContainer = component });
        VariableSave parentVariable = new VariableSave { Name = "Parent", Type = "string", Value = "Child", SetsValue = true };
        state.Variables.Add(parentVariable);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "Parent",
            null,
            component,
            null,
            state,
            refresh: false,
            recordUndo: false,
            trySave: false);

        response.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldSuppressFontRegeneration_WhileCommitIsIntermediate()
    {
        // Issue #4005 follow-up: dragging a numeric font-affecting variable (e.g. DropshadowOffsetX)
        // must not trigger a real font/KernSmith regeneration on every intermediate tick. The flag
        // must be true for the duration of the plugin dispatch (which is what eventually reaches
        // CustomSetPropertyOnRenderable via the wireframe update) and reset to false afterward.
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        bool? suppressedDuringDispatch = null;
        mocker.GetMock<IPluginManager>()
            .Setup(x => x.VariableSet(It.IsAny<ElementSave>(), It.IsAny<InstanceSave>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<bool>()))
            .Callback(() => suppressedDuringDispatch = GraphicalUiElement.SuppressFontRegeneration);

        _setVariableLogic.ReactToPropertyValueChanged(
            "DropshadowOffsetX",
            0f,
            screen,
            null,
            state,
            refresh: false,
            recordUndo: false,
            trySave: false,
            isFullCommit: false);

        suppressedDuringDispatch.ShouldBe(true);
        GraphicalUiElement.SuppressFontRegeneration.ShouldBeFalse();
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldNotSuppressFontRegeneration_WhenCommitIsFull()
    {
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        bool? suppressedDuringDispatch = null;
        mocker.GetMock<IPluginManager>()
            .Setup(x => x.VariableSet(It.IsAny<ElementSave>(), It.IsAny<InstanceSave>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<bool>()))
            .Callback(() => suppressedDuringDispatch = GraphicalUiElement.SuppressFontRegeneration);

        _setVariableLogic.ReactToPropertyValueChanged(
            "DropshadowOffsetX",
            0f,
            screen,
            null,
            state,
            refresh: true,
            recordUndo: false,
            trySave: false,
            isFullCommit: true);

        suppressedDuringDispatch.ShouldBe(false);
        GraphicalUiElement.SuppressFontRegeneration.ShouldBeFalse();
    }

    [Fact]
    public void IsStateVariable_ShouldReturnTrue_WhenCategoryIsInheritedFromBaseType()
    {
        // DerivedComponent inherits from BaseComponent which defines Category1.
        // Assigning Category1State on an instance of DerivedComponent should still
        // be detected as a state variable.
        ComponentSave baseComponent = new ComponentSave { Name = "BaseComponent" };
        baseComponent.States.Add(new StateSave { Name = "Default", ParentContainer = baseComponent });
        StateSaveCategory category = new StateSaveCategory { Name = "Category1" };
        category.States.Add(new StateSave { Name = "A", ParentContainer = baseComponent });
        baseComponent.Categories.Add(category);

        ComponentSave derivedComponent = new ComponentSave { Name = "DerivedComponent", BaseType = "BaseComponent" };
        derivedComponent.States.Add(new StateSave { Name = "Default", ParentContainer = derivedComponent });

        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "DerivedComponentInstance", BaseType = "DerivedComponent" };
        screen.Instances.Add(instance);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(baseComponent);
        project.Components.Add(derivedComponent);
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;

        bool result = SetVariableLogic.IsStateVariable("Category1State", screen, instance);

        result.ShouldBeTrue();
    }

    [Fact]
    public void RefreshInResponseToVariableChange_ShouldDoNothing_WhenVariableOnlyChangesAValue()
    {
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "TextInstance", BaseType = "Text" };
        screen.Instances.Add(instance);

        _setVariableLogic.RefreshInResponseToVariableChange("X", screen, instance);

        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshElementTreeView(It.IsAny<ElementSave>()), Times.Never);
        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshVariables(It.IsAny<bool>()), Times.Never);
        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshVariableValues(), Times.Never);
    }

    [Fact]
    public void RefreshInResponseToVariableChange_ShouldRebuildTreeAndGridOnce_WhenVariableIsBaseType()
    {
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "TextInstance", BaseType = "Label" };
        screen.Instances.Add(instance);

        _setVariableLogic.RefreshInResponseToVariableChange("BaseType", screen, instance);

        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshElementTreeView(screen), Times.Once);
        mocker.GetMock<IGuiCommands>().Verify(x => x.RefreshVariables(true), Times.Once);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldStoreRelativeFontPath_WhenTtfIsInsideProject()
    {
        // Repro for #5665: the Font row's file picker returns an absolute path. A TTF inside the
        // project must be saved relative to it, or the project breaks on any other machine.
        mocker.GetMock<IProjectState>()
            .Setup(x => x.ProjectDirectory)
            .Returns("/TestProject/");

        (ComponentSave container, InstanceSave instance, VariableSave variable) =
            CreateTextInstanceWithFont("/TestProject/Fonts/Sins 7.ttf");

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "Font", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false);

        response.Succeeded.ShouldBeTrue();
        _fakeDialogService.ShowChoiceCallCount.ShouldBe(0);
        variable.Value.ShouldBe("Fonts/Sins 7.ttf");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldStoreForwardSlashes_WhenFontPathIsRelativeWithBackslashes()
    {
        // A canvas drop or a typed value hands the Font row a relative path in the OS's spelling.
        mocker.GetMock<IProjectState>()
            .Setup(x => x.ProjectDirectory)
            .Returns("/TestProject/");

        (ComponentSave container, InstanceSave instance, VariableSave variable) =
            CreateTextInstanceWithFont("Fonts\\Sins 7.ttf");

        _setVariableLogic.ReactToPropertyValueChanged(
            "Font", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false).Succeeded.ShouldBeTrue();

        variable.Value.ShouldBe("Fonts/Sins 7.ttf");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldStoreRelativeFontPath_WhenTtfIsOutsideProjectAndReferencedInPlace()
    {
        // Choosing "Reference the file in its current location" must still not bake this
        // machine's absolute path into the project; other file variables get a ../ path.
        mocker.GetMock<IProjectState>()
            .Setup(x => x.ProjectDirectory)
            .Returns("/TestProject/");

        (ComponentSave container, InstanceSave instance, VariableSave variable) =
            CreateTextInstanceWithFont("/SharedFonts/Sins 7.ttf");

        _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: false);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "Font", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false);

        _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: null);

        response.Succeeded.ShouldBeTrue();
        variable.Value.ShouldBe("../SharedFonts/Sins 7.ttf");
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldGenerateFontsForTheEditedState_WhenAnotherElementIsSelected()
    {
        (ComponentSave container, InstanceSave instance, _) = CreateTextInstanceWithFont("Arial");
        StateSave selectedElsewhere = new StateSave { Name = "Default" };
        mocker.GetMock<ISelectedState>().Setup(x => x.SelectedStateSave).Returns(selectedElsewhere);

        _setVariableLogic.ReactToPropertyValueChanged(
            "Font", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false);

        mocker.GetMock<IFontManager>().Verify(
            x => x.GenerateMissingFontsForReferencingElements(It.IsAny<GumProjectSave>(), container.DefaultState!), Times.Once);
        mocker.GetMock<IFontManager>().Verify(
            x => x.GenerateMissingFontsForReferencingElements(It.IsAny<GumProjectSave>(), selectedElsewhere), Times.Never);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldConvertTheInnerInstance_WhenItsExposedUnitsChangeOnTheElement()
    {
        // The element is selected and its exposed "Bar.WidthUnits" is edited, so no instance is selected.
        GumProjectSave project = new GumProjectSave { ConvertVariablesOnUnitTypeChange = true };
        ObjectFinder.Self.GumProjectSave = project;
        mocker.GetMock<IProjectState>().Setup(x => x.GumProjectSave).Returns(project);
        ComponentSave container = new ComponentSave { Name = "Card" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = container };
        container.States.Add(state);
        InstanceSave bar = new InstanceSave { Name = "Bar", BaseType = "Container", ParentContainer = container };
        container.Instances.Add(bar);
        state.SetValue("Width", 300f, "float");
        state.SetValue("Bar.Width", 100f, "float");
        state.SetValue("Bar.WidthUnits", DimensionUnitType.PercentageOfParent, nameof(DimensionUnitType));
        mocker.GetMock<ISelectedState>().Setup(x => x.SelectedElement).Returns(container);
        mocker.GetMock<ISelectedState>().Setup(x => x.SelectedStateSave).Returns(state);

        _setVariableLogic.ReactToPropertyValueChanged(
            "WidthUnits", DimensionUnitType.Absolute, container, bar, state, refresh: false);

        state.GetValue("Bar.Width").ShouldBe(100f * 100f / project.DefaultCanvasWidth);
        state.GetValue("Width").ShouldBe(300f);
    }

    private (ComponentSave container, InstanceSave instance, VariableSave variable) CreateTextInstanceWithFont(string fontPath)
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave { Name = "TextInstance", BaseType = "Text" };

        container.DefaultState.SetValue("TextInstance.Font", fontPath);
        VariableSave variable = container.DefaultState.GetVariableSave("TextInstance.Font").ShouldNotBeNull();

        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        return (container, instance, variable);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldNotShowCopyDialog_WhenBatchFileCopyDecisionIsSetToFalse()
    {
        // A SourceFile path that resolves outside the project folder should normally
        // trigger the "copy or reference?" dialog. With SetBatchFileCopyDecision(false),
        // the dialog must be suppressed and the response must succeed (reference-in-place).
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave();
        instance.Name = "SpriteInstance";
        instance.BaseType = "Sprite";

        // "../../ExternalFolder/image.png" resolves to c:/ExternalFolder/image.png,
        // which is outside c:/TestProject/.
        container.DefaultState.SetValue("SpriteInstance.SourceFile", "../../ExternalFolder/image.png");

        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: false);

        GeneralResponse response = _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false);

        _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: null);

        response.Succeeded.ShouldBeTrue();
        _fakeDialogService.ShowChoiceCallCount.ShouldBe(0);
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldShowCopyDialog_WhenSourceFileIsAbsolutePathOutsideProject()
    {
        // Repro for #5715: a file dropped from another drive reaches SourceFile as an absolute
        // path (MakeRelative has no relative form across drives). It is outside the project, so
        // the "copy or reference?" dialog must appear.
        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;

        InstanceSave instance = new InstanceSave { Name = "SpriteInstance", BaseType = "Sprite" };

        container.DefaultState.SetValue("SpriteInstance.SourceFile", "d:/OtherDrive/image.png");

        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);

        _setVariableLogic.ReactToPropertyValueChanged(
            "SourceFile", null, container, instance, container.DefaultState, refresh: false,
            recordUndo: false, trySave: false);

        _fakeDialogService.ShowChoiceCallCount.ShouldBe(1);
    }

    private class FakeDialogService : IDialogService
    {
        public int ShowChoiceCallCount { get; private set; }
        public Action<ChoiceDialogViewModel>? ChoiceDialogStub { get; set; }

        public MessageDialogResult ShowMessage(string message, string? title = null, MessageDialogStyle? style = null)
            => MessageDialogResult.Canceled;

        public bool Show<T>(T dialogViewModel) where T : DialogViewModel => false;

        public bool Show<T>(Action<T>? initializer, out T viewModel) where T : DialogViewModel
        {
            if (typeof(T) == typeof(ChoiceDialogViewModel))
            {
                ChoiceDialogViewModel choice = new ChoiceDialogViewModel();
                initializer?.Invoke((T)(object)choice);
                ChoiceDialogStub?.Invoke(choice);
                ShowChoiceCallCount++;
                viewModel = (T)(object)choice;
                return false;
            }

            viewModel = null!;
            return false;
        }

        public string? GetUserString(string message, string? title = null, GetUserStringOptions? options = null) => null;

        public List<string>? OpenFile(OpenFileDialogOptions? options = null) => null;

        public string? SaveFile(SaveFileDialogOptions? options = null) => null;

        public string? OpenFolder(OpenFolderDialogOptions? options = null) => null;
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldAddTextureAddressValues_WhenSettingTextureAddresOnNineSlice()
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new Gum.DataTypes.Variables.StateSave());
        container.DefaultState.ParentContainer = container;
        container.DefaultState.SetValue(
            "NineSliceInstance.TextureAddress",
            TextureAddress.Custom);
        container.DefaultState.SetValue(
            "NineSliceInstance.SourceFile",
            "c:/MyFile.png");

        InstanceSave instance = new InstanceSave();
        instance.Name = "NineSliceInstance";

        Mock<ISelectedState> selectedState = mocker.GetMock<ISelectedState>();
        selectedState
            .Setup(x => x.SelectedInstance)
            .Returns(instance);

        _setVariableLogic.ReactToPropertyValueChanged(
            "TextureAddress",
            TextureAddress.EntireTexture,
            container,
            instance,
            container.DefaultState!,
            refresh: true);
    }

    private (ComponentSave container, InstanceSave instance) CreateCustomSpriteWithSource(string absolutePath)
    {
        ComponentSave container = new ComponentSave();
        container.States.Add(new Gum.DataTypes.Variables.StateSave());
        container.DefaultState!.ParentContainer = container;
        container.DefaultState!.SetValue("SpriteInstance.TextureAddress", TextureAddress.Custom);
        container.DefaultState!.SetValue("SpriteInstance.SourceFile", absolutePath);
        container.DefaultState!.SetValue("SpriteInstance.TextureWidth", 99, "int");
        container.DefaultState!.SetValue("SpriteInstance.TextureHeight", 98, "int");
        InstanceSave instance = new InstanceSave { Name = "SpriteInstance" };
        mocker.GetMock<ISelectedState>().Setup(x => x.SelectedInstance).Returns(instance);
        mocker.GetMock<IProjectManager>()
            .Setup(x => x.MakeAbsoluteIfNecessary(It.IsAny<string>()))
            .Returns<string>(x => x);
        return (container, instance);
    }

    private sealed class FakeFormatDecoder : global::RenderingLibrary.Content.IImageDecoder
    {
        public bool Throws;
        public System.Collections.Generic.IEnumerable<string>? SupportedExtensions => new[] { "fake" };

        public bool TryDecode(string fileName, System.IO.Stream stream, out global::RenderingLibrary.Content.DecodedImage? image)
        {
            if (Throws) throw new System.IO.InvalidDataException("bad fake");
            image = new global::RenderingLibrary.Content.DecodedImage(new byte[7 * 3 * 4], 7, 3);
            return true;
        }
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldSetTextureSize_WhenSourceFileIsDecoderProvidedFormat()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fake");
        System.IO.File.WriteAllBytes(path, new byte[] { 1 });
        var decoder = new FakeFormatDecoder();
        global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Add(decoder);
        try
        {
            var (container, instance) = CreateCustomSpriteWithSource(path);

            _setVariableLogic.ReactToPropertyValueChanged(
                "TextureAddress", TextureAddress.EntireTexture, container, instance, container.DefaultState!, refresh: true);

            container.DefaultState!.GetValue("SpriteInstance.TextureWidth").ShouldBe(7);
            container.DefaultState!.GetValue("SpriteInstance.TextureHeight").ShouldBe(3);
        }
        finally
        {
            global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Remove(decoder);
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldReportErrorAndKeepCoordinates_WhenNoDecoderCanReadSourceFile()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fake");
        System.IO.File.WriteAllBytes(path, new byte[] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 });
        try
        {
            var (container, instance) = CreateCustomSpriteWithSource(path);

            Should.NotThrow(() => _setVariableLogic.ReactToPropertyValueChanged(
                "TextureAddress", TextureAddress.EntireTexture, container, instance, container.DefaultState!, refresh: true));

            container.DefaultState!.GetValue("SpriteInstance.TextureWidth").ShouldBe(99);
            mocker.GetMock<IOutputManager>().Verify(x => x.AddError(It.IsAny<string>()), Times.Once);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldReportErrorInsteadOfThrowing_WhenDecoderThrows()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fake");
        System.IO.File.WriteAllBytes(path, new byte[] { 1 });
        var decoder = new FakeFormatDecoder { Throws = true };
        global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Add(decoder);
        try
        {
            var (container, instance) = CreateCustomSpriteWithSource(path);

            Should.NotThrow(() => _setVariableLogic.ReactToPropertyValueChanged(
                "TextureAddress", TextureAddress.EntireTexture, container, instance, container.DefaultState!, refresh: true));

            mocker.GetMock<IOutputManager>().Verify(x => x.AddError(It.IsAny<string>()), Times.Once);
        }
        finally
        {
            global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Remove(decoder);
            System.IO.File.Delete(path);
        }
    }

    [Theory]
    [InlineData("pic.fake")]
    [InlineData("pic.FAKE")]
    [InlineData("dir.with.dots/pic.fake")]
    public void GetWhySourcefileIsInvalid_ShouldReturnNull_WhenExtensionIsDeclaredByRegisteredDecoder(string file)
    {
        var decoder = new FakeFormatDecoder();
        global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Add(decoder);
        try
        {
            _setVariableLogic.GetWhySourcefileIsInvalid(file, new ComponentSave(), new InstanceSave(), "SourceFile").ShouldBeNull();
        }
        finally
        {
            global::RenderingLibrary.Content.LoaderManager.Self.ImageDecoders.Remove(decoder);
        }
    }

    [Fact]
    public void GetWhySourcefileIsInvalid_ShouldReturnNotSupported_WhenDecoderFormatHasNoDecoderRegistered()
    {
        _setVariableLogic.GetWhySourcefileIsInvalid("pic.fake", new ComponentSave(), new InstanceSave(), "SourceFile")
            .ShouldBe("The extension fake is not supported");
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpg")]
    [InlineData("gif")]
    [InlineData("bmp")]
    public void ReactToPropertyValueChanged_ShouldResetTextureCoordinatesToImageSize_WhenSourceFileIsBuiltInFormat(string extension)
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + "." + extension);
        byte[] bytes;
        if (extension == "gif")
        {
            bytes = new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 14, 0, 6, 0 };
        }
        else if (extension == "bmp")
        {
            bytes = new byte[26];
            bytes[0] = 0x42;
            bytes[1] = 0x4D;
            bytes[18] = 14;
            bytes[22] = 6;
        }
        else
        {
            using var bitmap = new SkiaSharp.SKBitmap(14, 6);
            using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(
                extension == "png" ? SkiaSharp.SKEncodedImageFormat.Png : SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
            bytes = data.ToArray();
        }
        System.IO.File.WriteAllBytes(path, bytes);
        try
        {
            var (container, instance) = CreateCustomSpriteWithSource(path);
            container.DefaultState!.SetValue("SpriteInstance.TextureLeft", 5, "int");
            container.DefaultState!.SetValue("SpriteInstance.TextureTop", 6, "int");

            _setVariableLogic.ReactToPropertyValueChanged(
                "TextureAddress", TextureAddress.EntireTexture, container, instance, container.DefaultState!, refresh: true);

            container.DefaultState!.GetValue("SpriteInstance.TextureLeft").ShouldBe(0);
            container.DefaultState!.GetValue("SpriteInstance.TextureTop").ShouldBe(0);
            container.DefaultState!.GetValue("SpriteInstance.TextureWidth").ShouldBe(14);
            container.DefaultState!.GetValue("SpriteInstance.TextureHeight").ShouldBe(6);
            mocker.GetMock<IOutputManager>().Verify(x => x.AddError(It.IsAny<string>()), Times.Never);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldReportErrorAndLeaveVariablesAlone_WhenExtensionIsUnknownAndNoDecoderRegistered()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xyz");
        System.IO.File.WriteAllBytes(path, new byte[] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 });
        try
        {
            var (container, instance) = CreateCustomSpriteWithSource(path);

            Should.NotThrow(() => _setVariableLogic.ReactToPropertyValueChanged(
                "TextureAddress", TextureAddress.EntireTexture, container, instance, container.DefaultState!, refresh: true));

            container.DefaultState!.GetValue("SpriteInstance.TextureWidth").ShouldBe(99);
            container.DefaultState!.GetValue("SpriteInstance.TextureHeight").ShouldBe(98);
            mocker.GetMock<IOutputManager>().Verify(x => x.AddError(It.IsAny<string>()), Times.Once);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Anim.achx")]
    [InlineData("Anim.achj")]
    public void ReactToPropertyValueChanged_ShouldCopyChainTexturesKeepingRelativePaths_WhenCopyingAnimationChain(string chainName)
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string external = System.IO.Path.Combine(root, "External");
        string project = System.IO.Path.Combine(root, "Project");
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(external, "Sub"));
        System.IO.Directory.CreateDirectory(project);
        try
        {
            string chainPath = System.IO.Path.Combine(external, chainName);
            WriteChainFile(chainPath, fileRelativeTextures: true, "Sheet.png", "Sub/Other.png");
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(external, "Sheet.png"), new byte[] { 1 });
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(external, "Sub", "Other.png"), new byte[] { 2 });

            var (container, instance) = CreateSpriteWithSourceFileInProject(chainPath, project);
            // Picks "Copy" in the copy-or-reference dialog.
            _fakeDialogService.ChoiceDialogStub = choice =>
                choice.SelectedValue = choice.OptionValues.Single(option => option.StartsWith("Copy"));

            _setVariableLogic.ReactToPropertyValueChanged(
                "SourceFile", null, container, instance, container.DefaultState, refresh: false,
                recordUndo: false, trySave: false);

            _fakeDialogService.ShowChoiceCallCount.ShouldBe(1);
            container.DefaultState.GetValue("SpriteInstance.SourceFile").ShouldBe(chainName);
            System.IO.File.Exists(System.IO.Path.Combine(project, chainName)).ShouldBeTrue();
            System.IO.File.Exists(System.IO.Path.Combine(project, "Sheet.png")).ShouldBeTrue();
            System.IO.File.Exists(System.IO.Path.Combine(project, "Sub", "Other.png")).ShouldBeTrue();
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ReactToPropertyValueChanged_ShouldNotCopyChainTextures_WhenTexturesAreProjectRelative()
    {
        // Without FileRelativeTextures the textures resolve against the project folder before and after the
        // copy, so copying them would only duplicate files.
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string external = System.IO.Path.Combine(root, "External");
        string project = System.IO.Path.Combine(root, "Project");
        System.IO.Directory.CreateDirectory(external);
        System.IO.Directory.CreateDirectory(project);
        try
        {
            string chainPath = System.IO.Path.Combine(external, "Anim.achx");
            WriteChainFile(chainPath, fileRelativeTextures: false, "Sheet.png");
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(external, "Sheet.png"), new byte[] { 1 });

            var (container, instance) = CreateSpriteWithSourceFileInProject(chainPath, project);

            _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: true);
            _setVariableLogic.ReactToPropertyValueChanged(
                "SourceFile", null, container, instance, container.DefaultState, refresh: false,
                recordUndo: false, trySave: false);
            _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: null);

            System.IO.File.Exists(System.IO.Path.Combine(project, "Anim.achx")).ShouldBeTrue();
            System.IO.File.Exists(System.IO.Path.Combine(project, "Sheet.png")).ShouldBeFalse();
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    private (ComponentSave container, InstanceSave instance) CreateSpriteWithSourceFileInProject(string sourceFile, string projectDirectory)
    {
        mocker.GetMock<IProjectState>()
            .Setup(x => x.ProjectDirectory)
            .Returns(projectDirectory.Replace('\\', '/') + "/");

        ComponentSave container = new ComponentSave();
        container.States.Add(new StateSave());
        container.DefaultState.ParentContainer = container;
        InstanceSave instance = new InstanceSave { Name = "SpriteInstance", BaseType = "Sprite" };
        container.DefaultState.SetValue("SpriteInstance.SourceFile", sourceFile);

        mocker.GetMock<ISelectedState>()
            .Setup(x => x.SelectedStateSave)
            .Returns(container.DefaultState);
        return (container, instance);
    }

    private static void WriteChainFile(string path, bool fileRelativeTextures, params string[] textures)
    {
        string relative = fileRelativeTextures ? "true" : "false";
        string contents;
        if (path.EndsWith(".achj", StringComparison.OrdinalIgnoreCase))
        {
            string frames = string.Join(",", textures.Select(t => $"{{\"textureName\":\"{t}\",\"frameLength\":0.1}}"));
            contents = $"{{\"fileRelativeTextures\":{relative},\"animationChains\":[{{\"name\":\"Idle\",\"frames\":[{frames}]}}]}}";
        }
        else
        {
            string frames = string.Concat(textures.Select(t => $"<Frame><TextureName>{t}</TextureName><FrameLength>0.1</FrameLength></Frame>"));
            contents = "<?xml version=\"1.0\" encoding=\"utf-8\"?><AnimationChainArraySave>" +
                $"<FileRelativeTextures>{relative}</FileRelativeTextures>" +
                $"<AnimationChain><Name>Idle</Name>{frames}</AnimationChain></AnimationChainArraySave>";
        }
        System.IO.File.WriteAllText(path, contents);
    }
}
