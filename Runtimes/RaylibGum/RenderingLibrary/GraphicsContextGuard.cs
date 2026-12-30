using System;
using System.Runtime.InteropServices;

namespace RenderingLibrary;

/// <summary>
/// Thrown when a texture or font is created on a thread that has no current OpenGL context. Kept apart from
/// the load failures <see cref="Gum.Wireframe.GraphicalUiElement.MissingFileBehavior"/> covers, so handlers of
/// those rethrow it.
/// </summary>
internal sealed class MissingGraphicsContextException : InvalidOperationException
{
    public MissingGraphicsContextException(string message) : base(message)
    {
    }
}

/// <summary>
/// Thrown when a font needs a larger texture than the GPU allows. The same font at a smaller size can still be made.
/// </summary>
internal sealed class FontTooLargeException : InvalidOperationException
{
    public FontTooLargeException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>
/// Stops a texture or font from being created on a thread without a current OpenGL context, where raylib only
/// logs a warning and returns an empty texture. raylib cannot report the current context, so the operating
/// system is asked. Called where a texture or font is created, never while drawing an existing one.
/// </summary>
internal static unsafe class GraphicsContextGuard
{
    // The calls that return the calling thread's context, null where the library or the export is missing.
    // Two on Linux, because a window can use either GLX or EGL.
    private static readonly delegate* unmanaged<IntPtr> _getCurrentContext;
    private static readonly delegate* unmanaged<IntPtr> _getCurrentEglContext;

    static GraphicsContextGuard()
    {
        if (OperatingSystem.IsWindows())
        {
            _getCurrentContext = Find("wglGetCurrentContext", "opengl32.dll");
        }
        else if (OperatingSystem.IsMacOS())
        {
            _getCurrentContext = Find("CGLGetCurrentContext", "/System/Library/Frameworks/OpenGL.framework/OpenGL");
        }
        else if (OperatingSystem.IsLinux())
        {
            _getCurrentContext = Find("glXGetCurrentContext", "libGL.so.1", "libGLX.so.0", "libGL.so");
            _getCurrentEglContext = Find("eglGetCurrentContext", "libEGL.so.1", "libEGL.so");
        }
    }

    /// <summary>
    /// Throws when a raylib window is open and the calling thread has no current OpenGL context.
    /// </summary>
    /// <param name="content">What is being created, as it reads after "Could not load", for example a quoted path.</param>
    public static void ThrowIfNoContext(string content) =>
        ThrowIfNoContext(content, Raylib.IsWindowReady(), HasCurrentContext());

    /// <summary>
    /// The decision without the system calls. <paramref name="hasContext"/> is null when the system gave no answer,
    /// which never throws.
    /// </summary>
    internal static void ThrowIfNoContext(string content, bool isWindowReady, bool? hasContext)
    {
        if (isWindowReady && hasContext == false)
        {
            throw new MissingGraphicsContextException(
                $"Could not load {content}: this thread has no current OpenGL context, so raylib cannot create a texture or font on it. " +
                "Load on the main thread. If this code runs after an await, call GumService.Default.UseSingleThreadedAsync() " +
                "once after Initialize so it resumes there.");
        }
    }

    /// <summary>
    /// Whether the calling thread has a current OpenGL context, or null when the system cannot be asked.
    /// </summary>
    internal static bool? HasCurrentContext()
    {
        if (_getCurrentContext == null && _getCurrentEglContext == null)
        {
            return null;
        }

        // A raylib native built for software rendering has no context, and one built for OpenGL ES gets its
        // context from EGL, which is only asked on Linux.
        GlVersion version = Rlgl.GetVersion();
        bool canAnswer = version is GlVersion.OpenGl11 or GlVersion.OpenGl21 or GlVersion.OpenGl33 or GlVersion.OpenGl43
            || (version >= GlVersion.OpenGlEs20 && _getCurrentEglContext != null);
        if (!canAnswer)
        {
            return null;
        }

        return (_getCurrentContext != null && _getCurrentContext() != IntPtr.Zero)
            || (_getCurrentEglContext != null && _getCurrentEglContext() != IntPtr.Zero);
    }

    private static int? _maxTextureSize;

    /// <summary>
    /// The largest texture side the GPU allows (GL_MAX_TEXTURE_SIZE), or null when there is no context to ask or raylib
    /// cannot look up the OpenGL function.
    /// </summary>
    internal static int? GetMaxTextureSize()
    {
        if (_maxTextureSize == null && Raylib.IsWindowReady() && HasCurrentContext() != false)
        {
            delegate* unmanaged<int, int*, void> getInteger;
            fixed (byte* name = "glGetIntegerv\0"u8)
            {
                getInteger = (delegate* unmanaged<int, int*, void>)Rlgl.GetProcAddress((sbyte*)name);
            }
            int size = 0;
            if (getInteger != null)
            {
                const int maxTextureSizeName = 0x0D33;
                getInteger(maxTextureSizeName, &size);
            }
            _maxTextureSize = size > 0 ? size : null;
        }
        return _maxTextureSize;
    }

    private static delegate* unmanaged<IntPtr> Find(string export, params string[] libraries)
    {
        foreach (string library in libraries)
        {
            if (NativeLibrary.TryLoad(library, out IntPtr handle)
                && NativeLibrary.TryGetExport(handle, export, out IntPtr address))
            {
                return (delegate* unmanaged<IntPtr>)address;
            }
        }
        return null;
    }
}
