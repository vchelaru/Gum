using System;
using System.Collections.Generic;
using System.Linq;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// The GLFW key code for each <see cref="GumKeys"/> value that GLFW has a key for. Silk.NET, BRUTAL and raylib
/// each declare their own key enum with GLFW's numbers, so one table serves all three. An engine that numbers
/// its keys differently (SDL scancodes, Stride) keeps its own table.
/// </summary>
internal static class GlfwKeyCodes
{
    private static readonly Dictionary<GumKeys, int> _gumToGlfw = new Dictionary<GumKeys, int>
    {
        { GumKeys.Back, 259 },
        { GumKeys.Tab, 258 },
        { GumKeys.Enter, 257 },
        { GumKeys.Pause, 284 },
        { GumKeys.CapsLock, 280 },
        { GumKeys.Escape, 256 },
        { GumKeys.Space, 32 },
        { GumKeys.PageUp, 266 },
        { GumKeys.PageDown, 267 },
        { GumKeys.End, 269 },
        { GumKeys.Home, 268 },
        { GumKeys.Left, 263 },
        { GumKeys.Up, 265 },
        { GumKeys.Right, 262 },
        { GumKeys.Down, 264 },
        { GumKeys.PrintScreen, 283 },
        { GumKeys.Insert, 260 },
        { GumKeys.Delete, 261 },

        { GumKeys.D0, 48 },
        { GumKeys.D1, 49 },
        { GumKeys.D2, 50 },
        { GumKeys.D3, 51 },
        { GumKeys.D4, 52 },
        { GumKeys.D5, 53 },
        { GumKeys.D6, 54 },
        { GumKeys.D7, 55 },
        { GumKeys.D8, 56 },
        { GumKeys.D9, 57 },

        { GumKeys.A, 65 },
        { GumKeys.B, 66 },
        { GumKeys.C, 67 },
        { GumKeys.D, 68 },
        { GumKeys.E, 69 },
        { GumKeys.F, 70 },
        { GumKeys.G, 71 },
        { GumKeys.H, 72 },
        { GumKeys.I, 73 },
        { GumKeys.J, 74 },
        { GumKeys.K, 75 },
        { GumKeys.L, 76 },
        { GumKeys.M, 77 },
        { GumKeys.N, 78 },
        { GumKeys.O, 79 },
        { GumKeys.P, 80 },
        { GumKeys.Q, 81 },
        { GumKeys.R, 82 },
        { GumKeys.S, 83 },
        { GumKeys.T, 84 },
        { GumKeys.U, 85 },
        { GumKeys.V, 86 },
        { GumKeys.W, 87 },
        { GumKeys.X, 88 },
        { GumKeys.Y, 89 },
        { GumKeys.Z, 90 },

        { GumKeys.LeftWindows, 343 },
        { GumKeys.RightWindows, 347 },
        { GumKeys.Apps, 348 },

        { GumKeys.NumPad0, 320 },
        { GumKeys.NumPad1, 321 },
        { GumKeys.NumPad2, 322 },
        { GumKeys.NumPad3, 323 },
        { GumKeys.NumPad4, 324 },
        { GumKeys.NumPad5, 325 },
        { GumKeys.NumPad6, 326 },
        { GumKeys.NumPad7, 327 },
        { GumKeys.NumPad8, 328 },
        { GumKeys.NumPad9, 329 },
        { GumKeys.Multiply, 332 },
        { GumKeys.Add, 334 },
        { GumKeys.Subtract, 333 },
        { GumKeys.Decimal, 330 },
        { GumKeys.Divide, 331 },

        { GumKeys.F1, 290 },
        { GumKeys.F2, 291 },
        { GumKeys.F3, 292 },
        { GumKeys.F4, 293 },
        { GumKeys.F5, 294 },
        { GumKeys.F6, 295 },
        { GumKeys.F7, 296 },
        { GumKeys.F8, 297 },
        { GumKeys.F9, 298 },
        { GumKeys.F10, 299 },
        { GumKeys.F11, 300 },
        { GumKeys.F12, 301 },

        { GumKeys.NumLock, 282 },
        { GumKeys.Scroll, 281 },

        { GumKeys.LeftShift, 340 },
        { GumKeys.RightShift, 344 },
        { GumKeys.LeftControl, 341 },
        { GumKeys.RightControl, 345 },
        { GumKeys.LeftAlt, 342 },
        { GumKeys.RightAlt, 346 },

        { GumKeys.OemSemicolon, 59 },
        { GumKeys.OemPlus, 61 },
        { GumKeys.OemComma, 44 },
        { GumKeys.OemMinus, 45 },
        { GumKeys.OemPeriod, 46 },
        { GumKeys.OemQuestion, 47 },
        { GumKeys.OemTilde, 96 },
        { GumKeys.OemOpenBrackets, 91 },
        { GumKeys.OemPipe, 92 },
        { GumKeys.OemCloseBrackets, 93 },
        { GumKeys.OemQuotes, 39 },
        { GumKeys.OemBackslash, 92 },
    };

    /// <summary>
    /// Creates a host's table by converting each code to the host's key enum with <paramref name="toEngineKey"/>.
    /// </summary>
    public static Dictionary<GumKeys, TEngineKey> CreateTable<TEngineKey>(Func<int, TEngineKey> toEngineKey) =>
        _gumToGlfw.ToDictionary(pair => pair.Key, pair => toEngineKey(pair.Value));
}
