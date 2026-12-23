#nullable enable
using Gum.Forms.Controls;
using Gum.Wireframe;
using Keys = Gum.Forms.Input.Keys;

namespace Gum.Tests.Shared;

/// <summary>
/// Resets the process-wide Forms input state: registered keyboards and gamepads, key combos, focus and
/// queued click and push actions. A test base class calls <see cref="Reset"/> when a test ends, so a
/// device one test registers (a gamepad with B pressed, for example) does not act on a later test's controls.
/// </summary>
public static class FormsInputState
{
    public static void Reset()
    {
        FrameworkElement.KeyboardsForUiControl.Clear();
        FrameworkElement.GamePadsForUiControl.Clear();

        FrameworkElement.ClickCombos.Clear();
        FrameworkElement.ClickCombos.Add(new KeyCombo
        {
            PushedKey = Keys.Enter,
            HeldKey = null,
            IsTriggeredOnRepeat = false
        });

        FrameworkElement.TabKeyCombos.Clear();
        FrameworkElement.TabKeyCombos.Add(new KeyCombo
        {
            PushedKey = Keys.Tab,
            HeldKey = null,
            IsTriggeredOnRepeat = true
        });

        FrameworkElement.TabReverseKeyCombos.Clear();
        FrameworkElement.TabReverseKeyCombos.Add(new KeyCombo
        {
            PushedKey = Keys.Tab,
            HeldKey = Keys.LeftShift,
            IsTriggeredOnRepeat = true
        });
        FrameworkElement.TabReverseKeyCombos.Add(new KeyCombo
        {
            PushedKey = Keys.Tab,
            HeldKey = Keys.RightShift,
            IsTriggeredOnRepeat = true
        });

        // Empty is the true default (opt-in, unlike Tab/Click above) -- just clear, don't re-seed.
        FrameworkElement.UpKeyCombos.Clear();
        FrameworkElement.DownKeyCombos.Clear();
        FrameworkElement.LeftKeyCombos.Clear();
        FrameworkElement.RightKeyCombos.Clear();

        InteractiveGue.CurrentInputReceiver = null;
        InteractiveGue.ClearNextClickActions();
        // A Menu popup left open at the end of a test (e.g. via MenuItem.IsSelected = true) queues
        // a pending push action (Menu.HandleNextPush) that isn't cleared by ClearNextClickActions.
        // Left uncleared, it fires against the next test's cursor state instead, closing over a
        // torn-down Menu whose Visual no longer resolves EffectiveManagers correctly.
        InteractiveGue.ClearNextPushActions();
    }
}
