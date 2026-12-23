using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.Avalonia.Services;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework.Input;
using Shouldly;
using Key = Avalonia.Input.Key;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>No key, modifier or mouse button one test holds reaches the next.</summary>
public class HeldInputGuardTests
{
    [AvaloniaFact]
    public void AltHeldByTheLastKeyOfAHarness_IsReleasedWhenItsWindowCloses()
    {
        AvaloniaModifierKeyState modifiers = TestAppBuilder.Services.GetRequiredService<AvaloniaModifierKeyState>();
        using (ProjectTreeHarness tree = new ProjectTreeHarness())
        {
            // The release reports Alt too, as the user lets go of the arrow first.
            tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
            modifiers.IsAltDown.ShouldBeTrue();
        }

        modifiers.IsAltDown.ShouldBeFalse();
    }

    [Fact]
    public void ModifierATestLeftHeld_IsNotHeldInTheNext()
    {
        MethodInfo method = typeof(HeldInputGuardTests).GetMethod(nameof(ModifierATestLeftHeld_IsNotHeldInTheNext))!;
        AvaloniaModifierKeyState modifiers = TestAppBuilder.Services.GetRequiredService<AvaloniaModifierKeyState>();
        modifiers.Current = KeyModifiers.Alt;

        // The guards the runner itself applies to every test.
        foreach (HeldInputGuardAttribute guard in typeof(HeldInputGuardTests).Assembly.GetCustomAttributes<HeldInputGuardAttribute>())
        {
            guard.Before(method, null!);
        }

        modifiers.IsAltDown.ShouldBeFalse();
    }

    [Fact]
    public void KeyAndButtonHeldOnTheCanvas_AreNotHeldInTheNextHarness()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using (CanvasHarness canvas = new CanvasHarness())
            {
                ComponentSave card = canvas.Project.AddComponent("Card");
                InstanceSave box = canvas.AddInstance(card, "Box", "Rectangle", 40, 40, 80, 40);
                canvas.Tree.Click(canvas.Tree.NodeFor(box));
                canvas.HoldKey(Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.None);
                canvas.PressButton(canvas.WindowPointOf(80, 60));
                canvas.Canvas.InputHost.GetPointerState().IsLeftDown.ShouldBeTrue();
                canvas.Canvas.InputHost.GetKeyboardState().IsKeyDown(Keys.Right).ShouldBeTrue();
            }

            using CanvasHarness next = new CanvasHarness();
            next.Canvas.InputHost.GetPointerState().IsLeftDown.ShouldBeFalse();
            next.Canvas.InputHost.GetKeyboardState().GetPressedKeys().ShouldBeEmpty();
        });
    }
}
