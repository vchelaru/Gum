using System;
using System.Collections.Generic;
using Gum.DataTypes;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Lifecycle hooks every GumService raises, so an optional package (Gum.DesignTokens, Gum.Shapes, ShadowDusk, KernSmith,
/// Gum.Expressions) can set itself up without the game calling it. They are static so a package can subscribe before any
/// service exists, and they fire on every Initialize and Uninitialize, so a package that tears down on Uninitializing is set
/// up again by the next Initialize.
/// </summary>
/// <remarks>
/// Each handler carries an order (see <see cref="GumAddOnOrder"/>). Initialize-side hooks run lowest order first and
/// <see cref="AddUninitializing"/> runs highest first, whatever order the packages registered in, so packages that chain
/// one shared hook (a resolver wrapping the one before it) always chain the same way.
/// </remarks>
public static class GumServiceEvents
{
    private static readonly OrderedHandlers<Action<IGumService>> InitializingHandlers = new();
    private static readonly OrderedHandlers<Action<IGumService>> GraphicsDeviceReadyHandlers = new();
    private static readonly OrderedHandlers<Action<IGumService, GumProjectSave, string>> ProjectLoadingHandlers = new();
    private static readonly OrderedHandlers<Action<IGumService, bool>> UninitializingHandlers = new();

    /// <summary>
    /// Runs at the start of Initialize, before the graphics device is set up. Runtime-type registrations made here land
    /// in the layer every service shares.
    /// </summary>
    public static void AddInitializing(int order, Action<IGumService> handler) => InitializingHandlers.Add(order, handler);

    /// <summary>Runs during Initialize once the service's graphics device exists, before any project loads.</summary>
    public static void AddGraphicsDeviceReady(int order, Action<IGumService> handler) => GraphicsDeviceReadyHandlers.Add(order, handler);

    /// <summary>
    /// Runs during Initialize after the .gumx is loaded and assigned to ObjectFinder, before its elements are initialized
    /// and its variable references applied. The string is the folder of the .gumx.
    /// </summary>
    public static void AddProjectLoading(int order, Action<IGumService, GumProjectSave, string> handler) =>
        ProjectLoadingHandlers.Add(order, handler);

    /// <summary>
    /// Runs at the start of Uninitialize, highest order first, while the service and its project are still live. The bool
    /// is true when no other service is live, so process-wide state can be released.
    /// </summary>
    public static void AddUninitializing(int order, Action<IGumService, bool> handler) => UninitializingHandlers.Add(order, handler);

    /// <summary>Removes a handler added with any of the Add methods. For tests.</summary>
    public static void Remove(Delegate handler)
    {
        InitializingHandlers.Remove(handler);
        GraphicsDeviceReadyHandlers.Remove(handler);
        ProjectLoadingHandlers.Remove(handler);
        UninitializingHandlers.Remove(handler);
    }

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseInitializing(IGumService service)
    {
        foreach (Action<IGumService> handler in InitializingHandlers.Snapshot(reverse: false))
        {
            handler(service);
        }
    }

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseGraphicsDeviceReady(IGumService service)
    {
        foreach (Action<IGumService> handler in GraphicsDeviceReadyHandlers.Snapshot(reverse: false))
        {
            handler(service);
        }
    }

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseProjectLoading(IGumService service, GumProjectSave project, string projectDirectory)
    {
        foreach (Action<IGumService, GumProjectSave, string> handler in ProjectLoadingHandlers.Snapshot(reverse: false))
        {
            handler(service, project, projectDirectory);
        }
    }

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseUninitializing(IGumService service, bool isLastService)
    {
        foreach (Action<IGumService, bool> handler in UninitializingHandlers.Snapshot(reverse: true))
        {
            handler(service, isLastService);
        }
    }

    private sealed class OrderedHandlers<T> where T : Delegate
    {
        private readonly object _gate = new();
        private readonly List<(int Order, long Sequence, T Handler)> _items = new();
        private long _nextSequence;
        private T[]? _forward;
        private T[]? _reverse;

        public void Add(int order, T handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }
            lock (_gate)
            {
                _items.Add((order, _nextSequence++, handler));
                // Stable by registration order within the same order value.
                _items.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Sequence.CompareTo(b.Sequence));
                _forward = null;
                _reverse = null;
            }
        }

        public void Remove(Delegate handler)
        {
            lock (_gate)
            {
                if (_items.RemoveAll(item => item.Handler == (object)handler) > 0)
                {
                    _forward = null;
                    _reverse = null;
                }
            }
        }

        public T[] Snapshot(bool reverse)
        {
            lock (_gate)
            {
                if (_forward == null)
                {
                    _forward = new T[_items.Count];
                    for (int i = 0; i < _items.Count; i++)
                    {
                        _forward[i] = _items[i].Handler;
                    }
                    _reverse = (T[])_forward.Clone();
                    Array.Reverse(_reverse);
                }
                return reverse ? _reverse! : _forward;
            }
        }
    }
}

/// <summary>
/// The order each optional Gum package hooks into <see cref="GumServiceEvents"/>. Lower runs first on Initialize. It matches
/// the order the setup docs and <c>gumcli new</c> have always called the <c>UseX()</c> methods in.
/// </summary>
public static class GumAddOnOrder
{
    /// <summary>Gum.*.ShadowDusk: wraps the shader resolver registered before it.</summary>
    public const int ShadowDusk = 100;
    /// <summary>Gum.Shapes.*: shape runtime types and the Apos.Shapes renderer.</summary>
    public const int Shapes = 200;
    /// <summary>KernSmith.*Gum: in-memory font creation.</summary>
    public const int KernSmith = 300;
    /// <summary>Gum.Expressions: Roslyn expression evaluation for variable references.</summary>
    public const int Expressions = 400;
    /// <summary>Gum.DesignTokens: design token resolution.</summary>
    public const int DesignTokens = 500;
}
