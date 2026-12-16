using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Moq.AutoMock;
using Shouldly;

namespace Gum.Presentation.Tests.Managers;

/// <summary>The platform-dependent defaults of <see cref="HotkeyManager"/>.</summary>
public class HotkeyManagerTests
{
    [Fact]
    public void ShowHotkeys_KeyCombination_ShouldBeCtrlSlash()
    {
        AutoMocker mocker = new AutoMocker();
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();

        hotkeyManager.ShowHotkeys.Key.ShouldBe(GumKey.OemQuestion);
        hotkeyManager.ShowHotkeys.IsCtrlDown.ShouldBeTrue();
    }

    [Fact]
    public void PreviewKeyDownAppWide_CtrlSlash_InvokesGuiCommandsShowHotkeysAndSetsHandled()
    {
        AutoMocker mocker = new AutoMocker();
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        GumKeyEventArgs e = new() { Key = GumKey.OemQuestion, IsCtrlDown = true };

        bool handled = hotkeyManager.PreviewKeyDownAppWide(e);

        handled.ShouldBeTrue();
        e.Handled.ShouldBeTrue();
        mocker.GetMock<IGuiCommands>().Verify(g => g.ShowHotkeys(), Times.Once);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void PreviewKeyDownAppWide_CtrlS_SavesAll(bool ctrl, bool shift, bool expectSave)
    {
        AutoMocker mocker = new AutoMocker();
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        GumKeyEventArgs e = new() { Key = GumKey.S, IsCtrlDown = ctrl, IsShiftDown = shift };

        bool handled = hotkeyManager.PreviewKeyDownAppWide(e);

        handled.ShouldBe(expectSave);
        mocker.GetMock<IFileCommands>().Verify(f => f.SaveAll(), expectSave ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(false, GumKey.Y, false, GumKey.Z, true)]
    [InlineData(true, GumKey.Z, true, GumKey.Y, false)]
    public void Redo_IsCtrlY_ExceptOnMacOS_WhereItIsShiftCmdZ(bool isMacOS,
        GumKey redoKey, bool redoShift, GumKey redoAltKey, bool redoAltShift)
    {
        AutoMocker mocker = new AutoMocker();
        mocker.GetMock<IOperatingSystemInfo>().Setup(o => o.IsMacOS).Returns(isMacOS);

        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();

        hotkeyManager.Redo.Key.ShouldBe(redoKey);
        hotkeyManager.Redo.IsCtrlDown.ShouldBeTrue();
        hotkeyManager.Redo.IsShiftDown.ShouldBe(redoShift);
        hotkeyManager.RedoAlt.Key.ShouldBe(redoAltKey);
        hotkeyManager.RedoAlt.IsCtrlDown.ShouldBeTrue();
        hotkeyManager.RedoAlt.IsShiftDown.ShouldBe(redoAltShift);
    }

    [Theory]
    [InlineData(GumKey.Z, false, true)]
    [InlineData(GumKey.Y, false, false)]
    public void PreviewKeyDownAppWide_UndoAndRedo_GoToTheFocusedUndoTarget_InsteadOfTheElementHistory(GumKey key, bool shift, bool isUndo)
    {
        AutoMocker mocker = new AutoMocker();
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        Mock<Gum.Undo.IUndoTarget> target = new();
        GumKeyEventArgs e = new() { Key = key, IsCtrlDown = true, IsShiftDown = shift };

        hotkeyManager.PreviewKeyDownAppWide(e, enableEntireAppZoom: true, undoTarget: target.Object).ShouldBeTrue();

        target.Verify(t => t.PerformUndo(), isUndo ? Times.Once() : Times.Never());
        target.Verify(t => t.PerformRedo(), isUndo ? Times.Never() : Times.Once());
        mocker.GetMock<Gum.Undo.IUndoManager>().Verify(u => u.PerformUndo(), Times.Never);
        mocker.GetMock<Gum.Undo.IUndoManager>().Verify(u => u.PerformRedo(), Times.Never);
    }

    [Theory]
    [InlineData(false, GumKey.Delete, null)]
    [InlineData(true, GumKey.Back, GumKey.Delete)]
    public void Delete_IsBackspaceWithForwardDeleteAsAlternate_OnMacOS(bool isMacOS,
        GumKey deleteKey, GumKey? deleteAltKey)
    {
        AutoMocker mocker = new AutoMocker();
        mocker.GetMock<IOperatingSystemInfo>().Setup(o => o.IsMacOS).Returns(isMacOS);

        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();

        hotkeyManager.Delete.Key.ShouldBe(deleteKey);
        hotkeyManager.DeleteAlt?.Key.ShouldBe(deleteAltKey);
        (hotkeyManager.DeleteAlt == null).ShouldBe(deleteAltKey == null);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Backspace_DeletesTheSelectionInTheTreeAndCanvas_OnlyOnMacOS(bool isMacOS, int deletesPerKey)
    {
        // A Mac keyboard's "delete" key arrives as Backspace (#5552).
        AutoMocker mocker = new AutoMocker();
        mocker.GetMock<IOperatingSystemInfo>().Setup(o => o.IsMacOS).Returns(isMacOS);
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        GumKeyEventArgs inTree = new() { Key = GumKey.Back };
        GumKeyEventArgs inCanvas = new() { Key = GumKey.Back };

        hotkeyManager.HandleKeyDownElementTreeView(inTree);
        hotkeyManager.HandleEditorKeyDown(inCanvas);

        mocker.GetMock<IEditCommands>().Verify(c => c.DeleteSelection(), Times.Exactly(deletesPerKey * 2));
        inTree.Handled.ShouldBe(isMacOS);
        inCanvas.Handled.ShouldBe(isMacOS);
    }

    [Fact]
    public void PreviewKeyDownAppWide_Backspace_IsLeftForTheFocusedTextField_OnMacOS()
    {
        // The app-wide pass sees every key, including those typed in a text field.
        AutoMocker mocker = new AutoMocker();
        mocker.GetMock<IOperatingSystemInfo>().Setup(o => o.IsMacOS).Returns(true);
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        GumKeyEventArgs e = new() { Key = GumKey.Back };

        bool handled = hotkeyManager.PreviewKeyDownAppWide(e);

        handled.ShouldBeFalse();
        e.Handled.ShouldBeFalse();
        mocker.GetMock<IEditCommands>().Verify(c => c.DeleteSelection(), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Delete_StillDeletesTheSelection_OnEveryPlatform(bool isMacOS)
    {
        AutoMocker mocker = new AutoMocker();
        mocker.GetMock<IOperatingSystemInfo>().Setup(o => o.IsMacOS).Returns(isMacOS);
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();

        hotkeyManager.HandleKeyDownElementTreeView(new GumKeyEventArgs { Key = GumKey.Delete });

        mocker.GetMock<IEditCommands>().Verify(c => c.DeleteSelection(), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F_InTheTreeOrCanvas_AsksTheCanvasToFocusOnTheSelection(bool inCanvas)
    {
        // #5981: one request in both places, framing the selected instances and allowed to zoom in.
        AutoMocker mocker = new AutoMocker();
        WeakReferenceMessenger messenger = new WeakReferenceMessenger();
        mocker.Use<IMessenger>(messenger);
        List<ZoomCanvasToFitSelectionMessage> requests = new List<ZoomCanvasToFitSelectionMessage>();
        object recipient = new object();
        messenger.Register<ZoomCanvasToFitSelectionMessage>(recipient, (_, message) => requests.Add(message));
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        GumKeyEventArgs e = new() { Key = GumKey.F };

        if (inCanvas)
        {
            hotkeyManager.HandleEditorKeyDown(e);
        }
        else
        {
            hotkeyManager.HandleKeyDownElementTreeView(e);
        }

        requests.Count.ShouldBe(1);
        requests[0].FrameSelectedInstances.ShouldBeTrue();
        requests[0].MaxZoomPercent.ShouldBeGreaterThan(100);
        e.Handled.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void F_WithAModifier_DoesNotFocusOnTheSelection(bool ctrl, bool shift, bool alt)
    {
        AutoMocker mocker = new AutoMocker();
        WeakReferenceMessenger messenger = new WeakReferenceMessenger();
        mocker.Use<IMessenger>(messenger);
        int requests = 0;
        object recipient = new object();
        messenger.Register<ZoomCanvasToFitSelectionMessage>(recipient, (_, _) => requests++);
        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();

        hotkeyManager.HandleKeyDownElementTreeView(new GumKeyEventArgs { Key = GumKey.F, IsCtrlDown = ctrl, IsShiftDown = shift, IsAltDown = alt });
        hotkeyManager.HandleEditorKeyDown(new GumKeyEventArgs { Key = GumKey.F, IsCtrlDown = ctrl, IsShiftDown = shift, IsAltDown = alt });

        requests.ShouldBe(0, "Ctrl+F is Search");
    }

    [Fact]
    public void HandleKeyDownElementTreeView_F2OnInstance_ValidatesNameAheadOfTime()
    {
        // Rename Instance must validate as the user types (like Rename Behavior/Rename Element
        // already do), instead of only finding out after OK has already closed the dialog -- see
        // https://github.com/vchelaru/Gum/issues/4888
        AutoMocker mocker = new AutoMocker();

        var container = new ComponentSave();
        var instance = new InstanceSave { Name = "OldName", ParentContainer = container };
        mocker.GetMock<ISelectedState>().Setup(s => s.SelectedInstance).Returns(instance);

        string whyNotValid = "bad name";
        mocker.GetMock<INameVerifier>()
            .Setup(v => v.IsInstanceNameValid("Invalid@Name", instance, container, out whyNotValid))
            .Returns(false);
        string noError = null;
        mocker.GetMock<INameVerifier>()
            .Setup(v => v.IsInstanceNameValid("ValidName", instance, container, out noError))
            .Returns(true);

        GetUserStringOptions capturedOptions = null;
        mocker.GetMock<IDialogService>()
            .Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Callback<string, string, GetUserStringOptions>((_, _, options) => capturedOptions = options)
            .Returns((string)null);

        HotkeyManager hotkeyManager = mocker.CreateInstance<HotkeyManager>();
        hotkeyManager.HandleKeyDownElementTreeView(new GumKeyEventArgs { Key = GumKey.F2 });

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Validator.ShouldNotBeNull();
        capturedOptions.Validator!("Invalid@Name").ShouldBe("bad name");
        capturedOptions.Validator!("ValidName").ShouldBeNull();
    }
}
