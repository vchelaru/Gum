using System.Reflection;
using Gum.Avalonia.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit.v3;

[assembly: Gum.Avalonia.Tests.Harness.HeldInputGuard]

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Starts every test with no modifier key held. The tool's modifier state is a singleton that keeps what the last key
/// or pointer event reported. A harness window that closes clears it; this covers a test whose window stays open or
/// that sets the state itself.
/// </summary>
public sealed class HeldInputGuardAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest, IXunitTest test) =>
        TestAppBuilder.Services.GetRequiredService<AvaloniaModifierKeyState>().Current = default;
}
