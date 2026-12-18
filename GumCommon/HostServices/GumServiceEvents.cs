using System;
using System.Collections.Generic;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Lifecycle hooks a GumService raises so an optional package can set itself up without a call in game code. They are
/// static so a package can subscribe before any service exists (from a module initializer), and they fire on every
/// Initialize and Uninitialize, so a package that tears down on <see cref="AddUninitializing"/> is set up again by the
/// next Initialize. Raised by the MonoGame, KNI and FNA GumService.
/// </summary>
/// <remarks>
/// Each handler carries an order (see <see cref="GumAddOnOrder"/>). <see cref="AddGraphicsDeviceReady"/> handlers run
/// lowest order first and <see cref="AddUninitializing"/> handlers highest first, whatever order the packages
/// registered in, so packages that chain one shared hook (a resolver wrapping the one before it) always chain the same
/// way. Handlers with the same order run in registration order.
/// </remarks>
public static class GumServiceEvents
{
    private static readonly OrderedHandlers<Action<IGumService>> GraphicsDeviceReadyHandlers = new OrderedHandlers<Action<IGumService>>();
    private static readonly OrderedHandlers<Action<IGumService, bool>> UninitializingHandlers = new OrderedHandlers<Action<IGumService, bool>>();

    /// <summary>Runs during Initialize once the service's graphics device exists, before any project loads.</summary>
    public static void AddGraphicsDeviceReady(int order, Action<IGumService> handler) => GraphicsDeviceReadyHandlers.Add(order, handler);

    /// <summary>
    /// Runs at the start of Uninitialize, highest order first, while the service is still live. The bool is true when
    /// no other service is live, so process-wide state can be released.
    /// </summary>
    public static void AddUninitializing(int order, Action<IGumService, bool> handler) => UninitializingHandlers.Add(order, handler);

    /// <summary>Removes a handler added with any of the Add methods.</summary>
    public static void Remove(Delegate handler)
    {
        GraphicsDeviceReadyHandlers.Remove(handler);
        UninitializingHandlers.Remove(handler);
    }

    internal static void RaiseGraphicsDeviceReady(IGumService service)
    {
        foreach (Action<IGumService> handler in GraphicsDeviceReadyHandlers.Snapshot(reverse: false))
        {
            handler(service);
        }
    }

    internal static void RaiseUninitializing(IGumService service, bool isLastService)
    {
        foreach (Action<IGumService, bool> handler in UninitializingHandlers.Snapshot(reverse: true))
        {
            handler(service, isLastService);
        }
    }

    private sealed class OrderedHandlers<T> where T : Delegate
    {
        private readonly object _gate = new object();
        private readonly List<(int Order, long Sequence, T Handler)> _items = new List<(int Order, long Sequence, T Handler)>();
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

        // A copy, so a handler that adds or removes handlers does not change the list being raised.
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
/// The order each optional Gum package hooks into <see cref="GumServiceEvents"/>. Lower runs first on Initialize and
/// last on Uninitialize.
/// </summary>
public static class GumAddOnOrder
{
    /// <summary>Gum.MonoGame/KNI/FNA.ShadowDusk: wraps the shader resolver registered before it, so it goes first.</summary>
    public const int ShadowDusk = 100;
}
