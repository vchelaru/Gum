using System;
using Gum.Expressions;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Enables Roslyn-based expression evaluation for variable references on any Gum host.
/// </summary>
public static class GumServiceExpressionsExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;

    /// <summary>
    /// Makes every GumService turn expressions on at the start of Initialize (the last service's Uninitialize clears the
    /// evaluator), so the game needs no <see cref="UseExpressions{T}"/> call. Called by the module initializer this package
    /// adds to the game project; safe to call more than once.
    /// </summary>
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
        // SPIKE: order logging for the autoreg spike.
        Console.Error.WriteLine("[Gum.Expressions] Register()");
        GumServiceEvents.AddInitializing(GumAddOnOrder.Expressions, _ =>
        {
            Console.Error.WriteLine("[Gum.Expressions] Initializing: GumExpressionService.Initialize()");
            GumExpressionService.Initialize();
        });
    }

    /// <summary>
    /// Enables expressions in variable references (for example <c>Width + 10</c>). Call once at startup,
    /// after <c>Initialize</c>. Without it, variable references fall back to simple dot-path lookups.
    /// Replaces <see cref="GumExpressionService.Initialize"/>. Generic over the service type so the host's own
    /// <c>GumService</c> flows through a chain.
    /// </summary>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T UseExpressions<T>(this T gumService) where T : IGumService
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        GumExpressionService.Initialize();
        return gumService;
    }
}
