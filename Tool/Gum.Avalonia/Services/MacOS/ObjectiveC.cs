using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Gum.Avalonia.Services.MacOS;

/// <summary>The Objective-C runtime calls the head's sanctioned macOS P/Invoke files share.</summary>
[SupportedOSPlatform("macos")]
internal static class ObjectiveC
{
    public const string LibraryPath = "/usr/lib/libobjc.A.dylib";

#pragma warning disable RS0030 // Sanctioned per-OS P/Invoke file for the Avalonia head.
    [DllImport(LibraryPath)]
    public static extern IntPtr objc_getClass(string name);

    [DllImport(LibraryPath)]
    public static extern IntPtr sel_registerName(string name);

    [DllImport(LibraryPath, EntryPoint = "objc_msgSend")]
    public static extern IntPtr SendMessage(IntPtr receiver, IntPtr selector);
#pragma warning restore RS0030
}
