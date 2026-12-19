#if !FNA
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using ShadowDusk.Core;
using ShadowDusk.Wasm;

namespace Gum;

/// <summary>
/// The browser half of <see cref="ShadowDuskEffectLoader"/>. ShadowDusk's browser compiler loads its WASM modules
/// asynchronously and a shader load is synchronous, so a shader that loads before the modules are ready gets an
/// unshaded stand-in, and every container drawing with the stand-in gets the compiled effect once they are.
/// </summary>
internal static class BrowserShaderCompilation
{
    private sealed class PendingShader
    {
        public PendingShader(Effect standIn, string name, string text, PlatformTarget target, CapabilityProfile? profile)
        {
            StandIn = standIn;
            Name = name;
            Text = text;
            Target = target;
            Profile = profile;
        }

        public Effect StandIn { get; }
        public string Name { get; }
        public string Text { get; }
        public PlatformTarget Target { get; }
        public CapabilityProfile? Profile { get; }
    }

    private static readonly List<PendingShader> _pending = new List<PendingShader>();
    private static IShaderCompiler? _compiler;
    private static Task? _initialization;
    private static bool _isReady;

    /// <summary>Test seam: a compiler used instead of ShadowDusk's WASM compiler.</summary>
    internal static IShaderCompiler? CompilerOverride;

    public static bool IsReady => _isReady;

    public static IShaderCompiler Compiler => _compiler ??= CompilerOverride ?? CreateWasmCompiler();

    /// <summary>
    /// Returns a stand-in that draws the container unshaded until the compiler is ready, then gets the compiled effect.
    /// Call <see cref="StartInitialization"/> first.
    /// </summary>
    public static Effect Defer(GraphicsDevice graphicsDevice, string name, string text, PlatformTarget target, CapabilityProfile? profile)
    {
        Effect standIn = new SpriteEffect(graphicsDevice);
        _pending.Add(new PendingShader(standIn, name, text, target, profile));
        return standIn;
    }

    /// <summary>Starts loading the compiler's WASM modules, once. They may already be loaded, which makes it ready at once.</summary>
    internal static void StartInitialization()
    {
        _initialization ??= InitializeAsync();
    }

    /// <summary>Test seam: forgets the compiler, its state and any shader waiting for it.</summary>
    internal static void Reset()
    {
        _pending.Clear();
        _compiler = null;
        _initialization = null;
        _isReady = false;
    }

    private static IShaderCompiler CreateWasmCompiler()
    {
        if (!OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("ShadowDusk's WASM shader compiler runs only in a browser.");
        }
        return new WasmShaderCompiler();
    }

    private static async Task InitializeAsync()
    {
        try
        {
            // Single-threaded in the browser, so the continuation runs on the game's thread between frames.
            await Compiler.InitializeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Nothing awaits this task, so the reason would otherwise be lost. Containers stay unshaded.
            Console.Error.WriteLine("Gum could not load ShadowDusk's browser shader compiler, so shaders stay unshaded:\n" + exception);
            return;
        }

        _isReady = true;
        ApplyPending();
    }

    private static void ApplyPending()
    {
        List<PendingShader> pending = new List<PendingShader>(_pending);
        _pending.Clear();

        Dictionary<Effect, Effect> replacements = new Dictionary<Effect, Effect>();
        foreach (PendingShader shader in pending)
        {
            Effect? effect;
            try
            {
                effect = ShadowDuskEffectLoader.TryLoad(shader.StandIn.GraphicsDevice, shader.Name, shader.Text, shader.Target, shader.Profile);
            }
            catch (InvalidOperationException exception)
            {
                // A compile error; the load already returned, so the container keeps drawing unshaded.
                Console.Error.WriteLine(exception.Message);
                continue;
            }
            if (effect == null)
            {
                continue;
            }

            replacements[shader.StandIn] = effect;
            LoaderManager loader = LoaderManager.Self;
            if (ReferenceEquals(loader.GetDisposable(shader.Name), shader.StandIn))
            {
                loader.AddDisposable(shader.Name, effect, LoaderManager.ExistingContentBehavior.Replace);
            }
        }

        Renderer? renderer = SystemManagers.Default?.Renderer;
        if (renderer != null)
        {
            foreach (Layer layer in renderer.Layers)
            {
                foreach (IRenderableIpso renderable in layer.Renderables)
                {
                    Replace(renderable, replacements);
                }
            }
        }

        foreach (Effect standIn in replacements.Keys)
        {
            standIn.Dispose();
        }
    }

    private static void Replace(IRenderableIpso renderable, Dictionary<Effect, Effect> replacements)
    {
        // A layer holds the GraphicalUiElement; the effect sits on the renderable it wraps.
        object? owner = renderable is IHasRenderableComponent wrapper ? wrapper.RenderableComponent : renderable;
        if (owner is IRenderTargetRenderable renderTarget
            && renderTarget.RenderTargetEffect is Effect current
            && replacements.TryGetValue(current, out Effect? effect))
        {
            renderTarget.RenderTargetEffect = effect;
        }
        foreach (IRenderableIpso child in renderable.Children)
        {
            Replace(child, replacements);
        }
    }
}
#endif
