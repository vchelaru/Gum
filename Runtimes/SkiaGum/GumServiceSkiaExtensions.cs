using SkiaSharp;
using System;

namespace Gum;

/// <summary>
/// The built-in <c>Use...</c> and <c>Enable...</c> calls of every Skia host. Each is generic over the service type and returns
/// it, so the host's own <c>GumService</c> flows through a chain
/// (<c>GumUI.EnableExpandToWindow().UseKeyboardDefaults().UseGamepadDefaults()</c>) and the add-on calls that
/// follow still bind. They are extensions, not instance members, because an instance member declared on
/// <see cref="GumServiceSkiaBase"/> could only return that base type.
/// </summary>
public static class GumServiceSkiaExtensions
{
    /// <summary>
    /// Registers the service's keyboard (created during <c>Initialize</c>) as one of
    /// <c>FrameworkElement.KeyboardsForUiControl</c> so Forms controls respond to it.
    /// </summary>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">Gum has not been initialized, so there is no keyboard.</exception>
    public static T UseKeyboardDefaults<T>(this T gumService) where T : GumServiceSkiaBase
    {
        ((global::RenderingLibrary.IGumService)gumService).UseKeyboardDefaults();
        return gumService;
    }

    /// <summary>
    /// Registers the service's gamepads as <c>FrameworkElement.GamePadsForUiControl</c> so Forms controls
    /// respond to gamepad input.
    /// </summary>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T UseGamepadDefaults<T>(this T gumService) where T : GumServiceSkiaBase
    {
        ((global::RenderingLibrary.IGumService)gumService).UseGamepadDefaults();
        return gumService;
    }

    /// <inheritdoc cref="WindowFitController.EnableZoomToWindow" path="/summary"/>
    /// <inheritdoc cref="WindowFitController.EnableZoomToWindow" path="/remarks"/>
    /// <param name="gumService">The service whose canvas follows the window.</param>
    /// <param name="mode">Whether window height or window width drives the zoom factor.</param>
    /// <param name="defaultZoom">The zoom factor at the reference resolution.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T EnableZoomToWindow<T>(this T gumService,
        WindowZoomMode mode = WindowZoomMode.HeightDominant, float defaultZoom = 1f) where T : GumServiceSkiaBase
    {
        gumService.WindowFit.EnableZoomToWindow(mode, defaultZoom);
        return gumService;
    }

    /// <inheritdoc cref="WindowFitController.EnableExpandToWindow" path="/summary"/>
    /// <inheritdoc cref="WindowFitController.EnableExpandToWindow" path="/remarks"/>
    /// <param name="gumService">The service whose canvas follows the window.</param>
    /// <param name="defaultZoom">A camera zoom multiplier. With <c>1f</c> the canvas matches the window pixel-for-pixel.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T EnableExpandToWindow<T>(this T gumService, float defaultZoom = 1f) where T : GumServiceSkiaBase
    {
        gumService.WindowFit.EnableExpandToWindow(defaultZoom);
        return gumService;
    }

    /// <summary>
    /// Starts watching the Gum project source files at the given path.
    /// When any .gumx, .gucx, .gusx, or .gutx file changes, the project
    /// is reloaded and active elements in Root have their state reapplied.
    /// </summary>
    /// <param name="gumService">The service to reload.</param>
    /// <param name="absoluteGumxSourcePath">
    /// Absolute path to the source .gumx file (not the bin/Content copy).
    /// </param>
    /// <remarks>
    /// Reloads the element tree, re-applies *Animations.ganx/.ganj files, and re-applies the project's
    /// texture filter.
    /// </remarks>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T EnableHotReload<T>(this T gumService, string absoluteGumxSourcePath) where T : GumServiceSkiaBase
    {
        gumService.StartHotReload(absoluteGumxSourcePath);
        return gumService;
    }

    /// <summary>
    /// Like <c>RefreshTextures()</c> on the service, but only for Sprites and NineSlices under <c>Root</c>,
    /// <c>PopupRoot</c> and <c>ModalRoot</c> whose <c>Texture</c> is <paramref name="bitmap"/>. An extension, not a
    /// member, so a host's public service exposes no SkiaSharp type.
    /// </summary>
    /// <param name="gumService">The service to refresh.</param>
    /// <param name="bitmap">The bitmap that was edited.</param>
    public static void RefreshTextures(this GumServiceSkiaBase gumService, SKBitmap bitmap)
    {
        gumService.Root?.RefreshTextures(bitmap);
        gumService.PopupRoot?.RefreshTextures(bitmap);
        gumService.ModalRoot?.RefreshTextures(bitmap);
    }

    /// <summary>
    /// Installs a single-threaded synchronization context on the calling thread so <c>await</c>
    /// continuations resume on the host's primary thread. Call once, after <c>Initialize</c>; later calls
    /// are no-ops. Skip it when you have installed your own context.
    /// </summary>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T UseSingleThreadedAsync<T>(this T gumService) where T : GumServiceSkiaBase
    {
        ((global::RenderingLibrary.IGumService)gumService).UseSingleThreadedAsync();
        return gumService;
    }
}
