using System;
using System.Runtime.InteropServices;

namespace GumTestSupport;

/// <summary>
/// Keeps a test process that creates a window from becoming the front app on macOS, where it would take the
/// keyboard from whoever is typing. Elsewhere the tests' windows stay hidden, so nothing is needed.
/// </summary>
public static class BackgroundTestProcess
{
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjectiveCPath = "/usr/lib/libobjc.dylib";

    // Native code keeps a pointer to this, so it must never be collected.
    private static readonly SetActivationPolicyMethod _refusePolicyChange = (_, _, _) => 0;

    /// <summary>Call before the first window is created.</summary>
    public static void KeepInBackground()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // SDL (MonoGame, KNI) activates the process unless this is set. It reads the native environment, which
        // Environment.SetEnvironmentVariable does not change; that call is for the processes a test starts.
        SetNativeVariable("SDL_MAC_BACKGROUND_APP", "1", overwrite: 1);
        Environment.SetEnvironmentVariable("SDL_MAC_BACKGROUND_APP", "1");

        // GLFW (raylib) makes the process a Dock app at the end of glfwInit. raylib's library does not export
        // glfwInitHint, which turns that off, so refuse the change: a process without an app bundle starts
        // with the "prohibited" policy, and macOS never activates one.
        NativeLibrary.Load(AppKitPath);
        IntPtr method = class_getInstanceMethod(objc_getClass("NSApplication"), sel_registerName("setActivationPolicy:"));
        method_setImplementation(method, Marshal.GetFunctionPointerForDelegate(_refusePolicyChange));
    }

    private delegate byte SetActivationPolicyMethod(IntPtr receiver, IntPtr selector, nint policy);

    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetNativeVariable(string name, string value, int overwrite);

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr class_getInstanceMethod(IntPtr type, IntPtr selector);

    [DllImport(ObjectiveCPath)]
    private static extern IntPtr method_setImplementation(IntPtr method, IntPtr implementation);
}
