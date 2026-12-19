using System;
using System.Collections.Generic;
using Gum.DataTypes;
using RenderingLibrary;
using ToolsUtilities;

namespace Gum;

/// <summary>
/// Lifecycle hooks a GumService raises so an optional package can set itself up without a call in game code. They are
/// static so a package can subscribe before any service exists (from a module initializer), and they fire on every
/// Initialize and Uninitialize, so a package that tears down on <see cref="AddUninitializing"/> is set up again by the
/// next Initialize. Raised by the MonoGame, KNI, FNA and raylib GumService; the Skia services raise
/// <see cref="AddInitializing"/>, <see cref="AddProjectLoading"/> and <see cref="AddUninitializing"/> (always as the last service), the hooks the packages
/// that support Skia (Gum.Expressions, ShadowDusk, Gum.DesignTokens) need.
/// </summary>
/// <remarks>
/// Each handler carries an order (see <see cref="GumAddOnOrder"/>). <see cref="AddGraphicsDeviceReady"/> handlers run
/// lowest order first and <see cref="AddUninitializing"/> handlers highest first, whatever order the packages
/// registered in, so packages that chain one shared hook (a resolver wrapping the one before it) always chain the same
/// way. Handlers with the same order run in registration order. Initializing runs before GraphicsDeviceReady, which runs
/// before ProjectLoading.
/// </remarks>
public static class GumServiceEvents
{
    private static readonly OrderedHandlers<Action<IGumService>> InitializingHandlers = new OrderedHandlers<Action<IGumService>>();
    private static readonly OrderedHandlers<Action<IGumService>> GraphicsDeviceReadyHandlers = new OrderedHandlers<Action<IGumService>>();
    private static readonly OrderedHandlers<Action<IGumService, GumProjectSave, string>> ProjectLoadingHandlers = new OrderedHandlers<Action<IGumService, GumProjectSave, string>>();
    private static readonly OrderedHandlers<Action<IGumService, bool>> UninitializingHandlers = new OrderedHandlers<Action<IGumService, bool>>();

    /// <summary>
    /// Runs at the start of Initialize, before the graphics device is set up. On MonoGame, KNI and FNA, runtime types
    /// registered here land in the layer every service shares.
    /// </summary>
    public static void AddInitializing(int order, Action<IGumService> handler) => InitializingHandlers.Add(order, handler);

    /// <summary>Runs during Initialize once the service's graphics device exists, before any project loads.</summary>
    public static void AddGraphicsDeviceReady(int order, Action<IGumService> handler) => GraphicsDeviceReadyHandlers.Add(order, handler);

    /// <summary>
    /// Runs during Initialize right after the project file is read and assigned to <c>ObjectFinder</c>, before its
    /// elements are initialized and its variable references applied. The string is the folder of the .gumx.
    /// </summary>
    public static void AddProjectLoading(int order, Action<IGumService, GumProjectSave, string> handler) => ProjectLoadingHandlers.Add(order, handler);

    /// <summary>
    /// Runs at the start of Uninitialize, highest order first, while the service is still live. The bool is true when
    /// no other service is live, so process-wide state can be released.
    /// </summary>
    public static void AddUninitializing(int order, Action<IGumService, bool> handler) => UninitializingHandlers.Add(order, handler);

    /// <summary>Removes a handler added with any of the Add methods. An equal delegate (same method and target) matches.</summary>
    public static void Remove(Delegate handler)
    {
        InitializingHandlers.Remove(handler);
        GraphicsDeviceReadyHandlers.Remove(handler);
        ProjectLoadingHandlers.Remove(handler);
        UninitializingHandlers.Remove(handler);
    }

    internal static void RaiseInitializing(IGumService service)
    {
        foreach (Action<IGumService> handler in InitializingHandlers.Snapshot(reverse: false))
        {
            handler(service);
        }
    }

    internal static void RaiseGraphicsDeviceReady(IGumService service)
    {
        foreach (Action<IGumService> handler in GraphicsDeviceReadyHandlers.Snapshot(reverse: false))
        {
            handler(service);
        }
    }

    /// <summary>
    /// Raises the project-loading hooks for the project read from <paramref name="gumxPath"/>, then fails when the project
    /// lists design token files and nothing resolves them (see <see cref="DesignTokenRequirement"/>).
    /// </summary>
    internal static void RaiseProjectLoading(IGumService service, GumProjectSave project, string gumxPath)
    {
        string directory = FileManager.GetDirectory(FileManager.IsRelative(gumxPath) ? FileManager.MakeAbsolute(gumxPath) : gumxPath);
        foreach (Action<IGumService, GumProjectSave, string> handler in ProjectLoadingHandlers.Snapshot(reverse: false))
        {
            handler(service, project, directory);
        }
        DesignTokenRequirement.ThrowIfUnresolved(project);
    }

    internal static void RaiseUninitializing(IGumService service, bool isLastService)
    {
        foreach (Action<IGumService, bool> handler in UninitializingHandlers.Snapshot(reverse: true))
        {
            handler(service, isLastService);
        }
    }

    /// <summary>The handlers of each hook in the order they run, as "Hook: DeclaringType.Method". For tests.</summary>
    internal static IReadOnlyList<string> DescribeHandlers()
    {
        List<string> lines = new List<string>();
        void Describe(string hook, Delegate[] handlers)
        {
            foreach (Delegate handler in handlers)
            {
                lines.Add(hook + ": " + handler.Method.DeclaringType?.FullName + "." + handler.Method.Name);
            }
        }
        Describe("Initializing", InitializingHandlers.Snapshot(reverse: false));
        Describe("GraphicsDeviceReady", GraphicsDeviceReadyHandlers.Snapshot(reverse: false));
        Describe("ProjectLoading", ProjectLoadingHandlers.Snapshot(reverse: false));
        Describe("Uninitializing", UninitializingHandlers.Snapshot(reverse: true));
        return lines;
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
                if (_items.RemoveAll(item => item.Handler.Equals(handler)) > 0)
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
    /// <summary>The ShadowDusk packages (MonoGame, KNI, FNA, raylib, SkiaSharp): wrap the shader resolver registered before them, so they go first.</summary>
    public const int ShadowDusk = 100;
    /// <summary>Gum.Shapes.MonoGame/KNI: shape runtime types and the Apos.Shapes renderer.</summary>
    public const int Shapes = 200;
    /// <summary>KernSmith.MonoGameGum/KniGum/FnaGum/RaylibGum: in-memory font creation.</summary>
    public const int KernSmith = 300;
    /// <summary>Gum.Expressions: expression evaluation in variable references.</summary>
    public const int Expressions = 400;
    /// <summary>Gum.DesignTokens: resolves design token rows once the project is read, so it runs after the others.</summary>
    public const int DesignTokens = 500;
}
