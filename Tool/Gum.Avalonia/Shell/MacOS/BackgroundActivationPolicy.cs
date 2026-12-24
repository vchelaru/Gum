using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Gum.Avalonia.Services.MacOS;

namespace Gum.Avalonia.Shell.MacOS;

/// <summary>
/// Keeps an unattended run from becoming the front app. macOS activates a launched app that shows a window on screen,
/// whatever the window's <c>ShowActivated</c> says, unless its activation policy is "prohibited".
/// </summary>
[SupportedOSPlatform("macos")]
internal static class BackgroundActivationPolicy
{
    private const nint Prohibited = 2;

#pragma warning disable RS0030 // Sanctioned per-OS P/Invoke file for the Avalonia head.
    [DllImport(ObjectiveC.LibraryPath, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendSetActivationPolicy(IntPtr receiver, IntPtr selector, nint policy);
#pragma warning restore RS0030

    /// <summary>Call after Avalonia is set up, which resets the policy, and before the first window is shown.</summary>
    public static void Apply()
    {
        IntPtr app = ObjectiveC.SendMessage(ObjectiveC.objc_getClass("NSApplication"), ObjectiveC.sel_registerName("sharedApplication"));
        SendSetActivationPolicy(app, ObjectiveC.sel_registerName("setActivationPolicy:"), Prohibited);
    }
}
