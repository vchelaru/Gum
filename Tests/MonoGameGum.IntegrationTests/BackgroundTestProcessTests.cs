using System.Runtime.InteropServices;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests;

/// <summary>The test host must not take the focus on macOS. Creates no window, so a failing run takes none either.</summary>
public class BackgroundTestProcessTests
{
    [Fact]
    public void SdlBackgroundHint_ShouldBeInTheNativeAndTheInheritedEnvironment()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS activates a process that creates a window.");

        Marshal.PtrToStringUTF8(GetNativeVariable("SDL_MAC_BACKGROUND_APP")).ShouldBe("1");
        Environment.GetEnvironmentVariable("SDL_MAC_BACKGROUND_APP").ShouldBe("1");
    }

    [DllImport("libc", EntryPoint = "getenv")]
    private static extern IntPtr GetNativeVariable(string name);
}

/// <summary>The same for a library that asks AppKit for a Dock app itself, as GLFW does.</summary>
[Collection(SharedGame.CollectionName)]
public class BackgroundActivationPolicyTests
{
    private const string ObjectiveCPath = "/usr/lib/libobjc.dylib";

    [Fact]
    public void SetActivationPolicy_ShouldLeaveTheProcessInTheBackground()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS has an activation policy.");
        const nint accessory = 1;
        const nint prohibited = 2;
        IntPtr app = SendMessage(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));

        // Accessory rather than Regular: if the change goes through, it still doesn't take the focus.
        SendMessage(app, sel_registerName("setActivationPolicy:"), accessory);

        SendMessage(app, sel_registerName("activationPolicy")).ShouldBe(prohibited);
    }

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjectiveCPath, EntryPoint = "objc_msgSend")]
    private static extern nint SendMessage(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveCPath, EntryPoint = "objc_msgSend")]
    private static extern nint SendMessage(IntPtr receiver, IntPtr selector, nint argument);
}
