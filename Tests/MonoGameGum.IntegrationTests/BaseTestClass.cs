using Gum.GueDeriving;
using Gum.Wireframe;
using Gum.Forms.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gum.Input;
using Gum.Tests.Shared;

namespace MonoGameGum.IntegrationTests;
public class BaseTestClass : IDisposable
{
    // Captured before the constructor body runs, so it is the state the previous test left.
    private readonly FileManagerState _fileManagerState = FileManagerState.Capture();
    private readonly GraphicalUiElementState _graphicalUiElementState = GraphicalUiElementState.Capture();

    public BaseTestClass()
    {
        // UseFallbackFonts would check and report the texts of earlier tests that are not collected yet.
        TextRuntime.ForgetTextsMissingCharacters();
    }

    public virtual void Dispose()
    {
        // GumService.Default follows IGumService.Default, the current service. A test that initialized a service
        // and left it initialized would make the next test's GumService.Default.Initialize throw, so a service
        // that is still the initialized default is uninitialized here.
        if (global::RenderingLibrary.IGumService.Default is global::Gum.GumService leaked && leaked.IsInitialized)
        {
            try
            {
                leaked.Uninitialize();
            }
            catch
            {
                // The test's game may already be disposed; the next test starts from a fresh default anyway.
            }
        }

        FrameworkElement.KeyboardsForUiControl.Clear();
        FrameworkElement.ClickCombos.Clear();
        FrameworkElement.ClickCombos.Add(new KeyCombo
        {
            PushedKey = Gum.Forms.Input.Keys.Enter,
            HeldKey = null,
            IsTriggeredOnRepeat = false
        });

        FrameworkElement.TabKeyCombos.Clear();
        FrameworkElement.TabKeyCombos.Add(new KeyCombo
        {
            PushedKey = Gum.Forms.Input.Keys.Tab,
            HeldKey = null,
            IsTriggeredOnRepeat = true
        });

        FrameworkElement.TabReverseKeyCombos.Clear();
        FrameworkElement.TabReverseKeyCombos.Add(new KeyCombo
        {
            PushedKey = Gum.Forms.Input.Keys.Tab,
            HeldKey = Gum.Forms.Input.Keys.LeftShift,
            IsTriggeredOnRepeat = true
        });
        FrameworkElement.TabReverseKeyCombos.Add(new KeyCombo
        {
            PushedKey = Gum.Forms.Input.Keys.Tab,
            HeldKey = Gum.Forms.Input.Keys.RightShift,
            IsTriggeredOnRepeat = true
        });

        // just to remove any mocks:
        FrameworkElement.MainCursor = new Cursor(null);

        InteractiveGue.CurrentInputReceiver = null;

        // Root is null until a test initializes the default service.
        GumService.Default.Root?.Children.Clear();
        GumService.Default.ModalRoot?.Children.Clear();
        GumService.Default.PopupRoot?.Children.Clear();

        // ObjectFinder.Self is a process-wide singleton. A project or fallback Standard Element a test
        // leaves would change how later tests resolve elements, and fail tests that assert on the
        // "no project loaded" state (e.g. LoadAnimations_ThrowsException_WhenNoProjectLoaded).
        ObjectFinderState.Reset();

        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = false;

        _fileManagerState.Restore();
        _graphicalUiElementState.Restore();

        // Clear any per-capability factories a test registered into the static
        // RenderableRegistry so they don't leak into the next test.
        RenderableRegistry.Reset();
    }
}
