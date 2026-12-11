using Gum.Forms.Controls;
using Gum.Wireframe;
using System;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
namespace Gum.Input;

/// <summary>
/// A cursor implementation providing mouse and touch input functionality.
/// This class includes properties necessary for interacting with Gum UI elements, such 
/// as push, click, and position tracking.
/// </summary>
public partial class Cursor
{
    /// <summary>
    /// Constructs a <see cref="Cursor"/> for the current (MonoGame/KNI/FNA) platform, passing
    /// the game's <see cref="GameWindow"/> so mobile touch positions can be offset by the
    /// window's client bounds. Mirrors the Raylib platform's <c>Cursor.CreateForCurrentPlatform()</c>.
    /// </summary>
    /// <param name="game">The optional <see cref="Game"/> instance, used only to source the
    /// <see cref="GameWindow"/> for mobile touch-offset math.</param>
    internal static Cursor CreateForCurrentPlatform(Game? game)
    {
        Cursor cursor = new Cursor(game?.Window);
        BrowserMouseButtonEvents.Default.Attach(cursor);
        return cursor;
    }

    /// <summary>
    /// Reads the mouse for this frame. <see cref="Activity(double)"/> calls it; a subclass overrides it to
    /// replace the input source, for automation and tests, without reading the OS mouse.
    /// </summary>
    protected virtual MouseState GetMouseState()
    {
        return Microsoft.Xna.Framework.Input.Mouse.GetState();
    }

    /// <summary>
    /// Reads the touch points for this frame. <see cref="Activity(double)"/> calls it; a subclass overrides it
    /// to replace the input source, for automation and tests, without reading the OS touch panel.
    /// </summary>
    protected virtual TouchCollection GetTouchCollection()
    {
        TouchCollection touchCollection;
        // In MonoGame there's no way to check if GameWindow has been set.
        // This code could pass its own GameWindow, but that requires assumptions
        // or additional objects being carried through Cursor to get to here. Instead
        // we'll try/catch it. The catch shouldn't happen in actual games so it should be
        // cheap.
        try
        {
            touchCollection = TouchPanel.GetState();
        }
        catch
        {
            touchCollection = new TouchCollection();
        }
        return touchCollection;
    }

    /// <summary>Reads the mouse now, between frames, so a button event can note where it happened.</summary>
    internal MouseState ReadMouseStateForEvent() => GetMouseState();

    private int? GetViewportLeft() =>
        global::RenderingLibrary.SystemManagers.Default.Renderer.GraphicsDevice?.Viewport.Bounds.Left;

    private int? GetViewportTop() =>
        global::RenderingLibrary.SystemManagers.Default.Renderer.GraphicsDevice?.Viewport.Bounds.Top;
}
