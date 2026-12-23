using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.Avalonia.Services;
using Gum.Avalonia.Tests.EndToEnd;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Key = Avalonia.Input.Key;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>No modifier one test holds reaches the next.</summary>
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
}
