using System;
using Gum.Expressions;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Roslyn-based expression evaluation for variable references on any Gum host. Referencing the package sets it up: the
/// package adds a module initializer to the game project that calls <see cref="Register"/>.
/// </summary>
public static class GumServiceExpressionsExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;

    /// <summary>
    /// Makes every GumService turn expressions on at the start of Initialize, so variable references can use them (for
    /// example <c>Width + 10</c>). The last service's Uninitialize on MonoGame, KNI, FNA and raylib clears the evaluator,
    /// and the next Initialize turns it on again.
    /// </summary>
    /// <remarks>
    /// Called by the module initializer the package compiles into the game project; game code does not call it.
    /// Calling it again does nothing.
    /// </remarks>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }
            _registered = true;
        }
        GumServiceEvents.AddInitializing(GumAddOnOrder.Expressions, OnInitializing);
    }

    // Undoes Register, so a test process without the module initializer leaves no handler behind.
    internal static void UnregisterForTests()
    {
        lock (Gate)
        {
            GumServiceEvents.Remove((Action<IGumService>)OnInitializing);
            _registered = false;
        }
    }

    private static void OnInitializing(IGumService service) => GumExpressionService.Initialize();

    /// <summary>Does nothing. Referencing the package turns expressions on.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the Gum.Expressions package sets it up, so this call does nothing; delete it. " +
        "Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseExpressions<T>(this T gumService) where T : IGumService => gumService;
}
