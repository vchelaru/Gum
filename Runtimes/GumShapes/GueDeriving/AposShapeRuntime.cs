using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework;
using Gum.Renderables;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// Base class for the shapes that only Gum.Shapes draws, with common properties like color, gradient, and
/// dropshadow.
/// </summary>
public abstract class AposShapeRuntime : CoreShapeRuntime
{
    private static bool _registered;

    /// <summary>
    /// Whether the <c>Svg</c> standard type resolves to this backend's Apos.Shapes-backed
    /// <see cref="SvgRuntime"/>. Defaults to <c>true</c>, which is what games want: it is the only
    /// thing that makes an <c>Svg</c> element loaded from a .gumx render at all on MonoGame/KNI.
    /// </summary>
    /// <remarks>
    /// The Gum tool sets this to <c>false</c>. The tool loads this assembly (through
    /// EditorTabPlugin_XNA / KniGumShapes) <i>and</i> the Skia plugin, whose
    /// <c>MainSkiaPlugin.HandleCreateRenderbleFor</c> draws <c>Svg</c> through Svg.Skia. Because
    /// <c>RegisterGueInstantiation</c> is the primary creation path and a registered runtime
    /// installs its own renderable, registering <c>Svg</c> here would outrank that plugin hook and
    /// silently move the editor's preview onto Apos.Shapes — which ignores CSS <c>&lt;style&gt;</c>
    /// blocks, <c>text</c>, <c>use</c>, <c>clipPath</c>, <c>mask</c>, <c>filter</c> and
    /// <c>pattern</c>, so a real drawing would preview differently than it does today. The editor
    /// therefore keeps Svg.Skia and only shipped games use this runtime (issues #4505, #4506).
    ///
    /// This is the opposite call from Arc's (issue #2925), where the plugin gave the type up so the
    /// tool and runtime could share one path — Arc has no fidelity gap between the two backends.
    /// </remarks>
    public static bool IsSvgRuntimeEnabled { get; set; } = true;

    /// <summary>
    /// Whether the <c>LottieAnimation</c> standard type resolves to this backend's Apos.Shapes-backed
    /// <see cref="LottieAnimationRuntime"/>. Defaults to <c>true</c>, which is what games want. The Gum tool sets this
    /// to <c>false</c> for the reason given on <see cref="IsSvgRuntimeEnabled"/>: its Skia plugin draws more of the format.
    /// </summary>
    public static bool IsLottieAnimationRuntimeEnabled { get; set; } = true;

    /// <summary>
    /// Registers the ColoredCircle, Line, and RoundedRectangle runtime types with Gum so that
    /// instances loaded from .gumx project files are instantiated as the corresponding *Runtime classes.
    /// Called automatically by the runtime via the [ModuleInitializer] attribute - applications do not
    /// need to call this directly.
    ///
    /// On Mono/WASM (Blazor) the [ModuleInitializer] does not fire reliably until a type from this
    /// assembly is touched, which is too late if the .gumx loads before any shape type is referenced.
    /// To handle that, GumService.Initialize and ShapeRenderer.Initialize also call this method via
    /// reflection / direct call. The guard below makes those redundant calls cheap no-ops.
    /// </summary>
#pragma warning disable CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    public static void RegisterRuntimeTypes()
    {
        // All factory registrations live OUTSIDE the _registered guard on purpose.
        // ElementSave + event registrations are idempotent and guarded; registry factories
        // must be re-applied every call because GumService.Uninitialize and
        // BaseTestClass.Dispose both reset RenderableRegistry between Initialize cycles
        // (issue #2761 "load-order contract"). The runtime that receives a shape as its contained
        // object points the shape's PreRenderOwner back at itself (OnContainedObjectSet), so the
        // factories need no context.
        //
        // Issue #2768 two-slot model: each shape runtime (CircleRuntime, RectangleRuntime)
        // resolves a fill renderable AND a stroke renderable at construction. On the Apos
        // backend both slots are an Apos shape — the fill factory sets IsFilled=true on its
        // instance, the stroke factory sets IsFilled=false on its instance. The runtime holds
        // both and they draw simultaneously.
        // Issue #3112 — each slot factory only hands out an Apos shape once ShapeRenderer is
        // actually initialized. Until then it returns null, which RenderableRegistry treats as
        // graceful degradation: CircleRuntime / RectangleRuntime fall back to core's no-shapes
        // default renderable (DefaultStrokedCircleRenderable / DefaultFilledRectangleRenderable).
        // Without this gate, merely having the shapes assembly loaded — e.g. force-registered by
        // GumService.Initialize's reflection scan on WASM, where every assembly loads up front —
        // would route a plain Rectangle/Circle the user never opted into to an Apos renderable
        // that throws "ShapeRenderer is null" at draw. Returning null! (not null) keeps the
        // nullable-enabled Func<GraphicalUiElement, T> signature quiet; the registry and the
        // runtime constructors both expect and handle null here.
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IFilledCircleRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!;
            return new Circle { IsFilled = true };
        });
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IStrokedCircleRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return new Circle { IsFilled = false, IsPairedStroke = true };
        });
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IFilledRectangleRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return new RoundedRectangle { IsFilled = true };
        });
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IStrokedRectangleRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return new RoundedRectangle { IsFilled = false, IsPairedStroke = true };
        });
        // Issue #8598 - a polygon has a fill slot only. Its outline stays core's LinePolygon, which
        // also holds the points that hit testing and the tool's point editing read.
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IFilledPolygonRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return new FilledPolygon { IsFilled = true };
        });
        RenderableRegistry.RegisterFactory<Gum.GueDeriving.IArcRenderable>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return new Arc();
        });
        // Issue #7060 - a Forms Image's radial fill. Stateless, so one instance serves every image.
        RenderableRegistry.RegisterFactory<Gum.Forms.IRadialImageFillRenderer>(() =>
        {
            if (!ShapeRenderer.Self.IsInitialized) return null!; // #3112 gate (see above)
            return RadialImageFillRenderer.Instance;
        });

        if (_registered) return;
        _registered = true;

        // Construct the MonoGameGum.GueDeriving shim subclasses (not the new Gum.GueDeriving
        // base types). This file's namespace is Gum.GueDeriving on non-FRB builds, so an
        // unqualified `new RoundedRectangleRuntime()` would resolve to the base type — but
        // already-generated user code casts the loaded instance to the deprecated shim namespace
        // (`... as global::MonoGameGum.GueDeriving.RoundedRectangleRuntime`), and that cast only
        // succeeds when the instance is the most-derived shim. Instantiating the base yields null
        // and a NullReferenceException downstream (issue #3380). Mirrors the same fix in
        // RenderingLibrary.SystemManagers.RegisterComponentRuntimeInstantiations for the standard
        // (non-Apos) runtime types. On FRB builds these qualified names resolve to FRB's own
        // MonoGameGum.GueDeriving types, matching the prior behavior. Drop the qualification once
        // the MonoGameGum.GueDeriving shims are removed.
#pragma warning disable CS0618 // Type or member is obsolete
        ElementSaveExtensions.RegisterGueInstantiation(
            "ColoredCircle",
            () => new global::MonoGameGum.GueDeriving.ColoredCircleRuntime());

        ElementSaveExtensions.RegisterGueInstantiation(
            "Line",
            () => new global::MonoGameGum.GueDeriving.LineRuntime());

        ElementSaveExtensions.RegisterGueInstantiation(
            "RoundedRectangle",
            () => new global::MonoGameGum.GueDeriving.RoundedRectangleRuntime());
#pragma warning restore CS0618

        // Svg is registered unqualified, unlike the three above: it is a new type (issue #4506) with
        // no MonoGameGum.GueDeriving shim and therefore no already-generated user code casting to
        // the deprecated namespace, so the shim-instantiation workaround of issue #3380 doesn't
        // apply. On FRB builds this file's namespace is MonoGameGum.GueDeriving, so the name
        // resolves to the FRB-side type there, matching the qualified registrations above.
        //
        // IsSvgRuntimeEnabled is read inside the factory rather than around this call on purpose:
        // this method is a [ModuleInitializer], so it runs the instant the assembly loads and a
        // host cannot set a flag before it. Deferring the check to creation time makes the opt-out
        // order-independent. Returning null! (not null) keeps the nullable-enabled
        // Func<GraphicalUiElement> signature quiet; CreateGueForElement handles a null factory
        // result by falling through to CustomCreateGraphicalComponentFunc - the same graceful
        // degradation the RenderableRegistry factories above rely on for the #3112 gate.
        ElementSaveExtensions.RegisterGueInstantiation(
            "Svg",
            () => IsSvgRuntimeEnabled ? new SvgRuntime() : null!);
        ElementSaveExtensions.RegisterGueInstantiation(
            "LottieAnimation",
            () => IsLottieAnimationRuntimeEnabled ? new LottieAnimationRuntime() : null!);

        StandardElementsManager.Self.CustomGetDefaultState =
            CombineGetDefaultState(StandardElementsManager.Self.CustomGetDefaultState);

        // Removed first so a registration after UninitializeRuntimeTypes does not add the hook a second time.
        CustomSetPropertyOnRenderable.AdditionalPropertyOnRenderable -=
            MonoGameGumShapes.CustomSetPropertyOnRenderable.SetPropertyOnRenderableFunc;
        CustomSetPropertyOnRenderable.AdditionalPropertyOnRenderable +=
            MonoGameGumShapes.CustomSetPropertyOnRenderable.SetPropertyOnRenderableFunc;
    }

    /// <summary>
    /// Mirror of <see cref="RegisterRuntimeTypes"/> for teardown (issue #4416). GumService lives in
    /// MonoGameGum, which this assembly references — not the other way around — so GumService.
    /// Uninitialize() cannot call <see cref="ShapeRenderer.Uninitialize"/> directly. Instead it
    /// locates this method by name via reflection (GumService.XnaLike.cs's
    /// UninitializeRuntimeTypesThroughReflection, the teardown mirror of the RegisterRuntimeTypes
    /// scan documented above) and invokes it during Uninitialize, resetting ShapeRenderer's Apos.
    /// Shapes GPU state so Initialize can run again.
    ///
    /// Also resets <see cref="_registered"/> (issue #4417) — GumService.Uninitialize() clears
    /// ElementSaveExtensions' registrations via ClearRegistrations(), but without this reset
    /// RegisterRuntimeTypes' _registered guard would skip re-applying its RegisterGueInstantiation
    /// calls on the next Initialize, permanently losing the ColoredCircle/Line/RoundedRectangle
    /// registrations after a single Uninitialize -> Initialize cycle.
    /// </summary>
    public static void UninitializeRuntimeTypes()
    {
        _registered = false;
        ShapeRenderer.Self.Uninitialize();
    }

    private static StateSave? HandleCustomGetDefaultState(string arg)
    {
        switch (arg)
        {
            case "Arc":
                return StandardElementsManager.GetArcState();
            case "ColoredCircle":
                return StandardElementsManager.GetColoredCircleState();
            case "Line":
                return StandardElementsManager.GetLineState();
            case "RoundedRectangle":
                return StandardElementsManager.GetRoundedRectangleState();

            // Issue #4506 — Svg now renders on this backend too, so it needs a default state here
            // for the from-file path. Gated on the same flag as the runtime registration so that
            // "Svg disabled" means fully disabled; in the tool this returns null and the Skia
            // plugin's resolver answers, as it did before. (Either answer would be identical
            // anyway - the plugin's DefaultStateManager.GetSvgState() forwards to this very
            // method - but leaving the type wholly to one owner is easier to reason about.)
            // Note the state includes color variables that this backend's SvgRuntime deliberately
            // does not implement (see its remarks) - they no-op rather than tint.
            case "Svg" when IsSvgRuntimeEnabled:
                return StandardElementsManager.GetSvgState();
            case "LottieAnimation" when IsLottieAnimationRuntimeEnabled:
                return StandardElementsManager.GetLottieAnimationState();

            // Not a shape this runtime knows about - null lets CombineGetDefaultState fall back
            // to whatever resolver was already registered (e.g. the Skia plugin, for
            // Canvas) instead of guessing Container's default state.
            default:
                return null;
        }
    }

    /// <summary>
    /// Combines this runtime's own default-state resolution with <paramref name="existing"/>, so
    /// registering this runtime's types never discards another resolver's answer for a type this
    /// runtime doesn't recognize.
    /// </summary>
    /// <remarks>
    /// <see cref="StandardElementsManager.CustomGetDefaultState"/> is invoked with a single
    /// <c>Invoke()</c> call, and a multicast delegate's <c>Invoke()</c> only returns its LAST
    /// subscriber's result - every earlier subscriber still runs, but its return value is thrown
    /// away. Chaining onto it with <c>+=</c> (as this runtime used to) silently discarded whatever
    /// an earlier-registered resolver had already answered for any type this runtime doesn't
    /// recognize. In the Gum tool process, where both this runtime (KniGumShapes) and the Skia
    /// plugin register a resolver, that meant Svg/LottieAnimation/Canvas silently fell back to
    /// Container's default state - injecting Container-only variables (e.g. IsRenderTarget) into
    /// those standards' .gutx files on every project load.
    /// </remarks>
    internal static Func<string, StateSave?> CombineGetDefaultState(Func<string, StateSave?>? existing) =>
        type => HandleCustomGetDefaultState(type) ?? existing?.Invoke(type);

    /// <summary>
    /// The underlying Apos.Shapes renderable that draws this shape. Derived runtime classes return
    /// the concrete renderable they wrap (for example, ColoredCircleRuntime returns its Circle).
    /// </summary>
    protected abstract RenderableShapeBase ContainedRenderable { get; }

    internal override IShapeValues ShapeValues => ContainedRenderable;

    // These shapes' Apos draws add a 1 px anti-alias fringe outside the nominal thickness.
    internal override bool IsFringeOutsideStroke => ContainedRenderable is Circle or RoundedRectangle or Line;

    /// <summary>
    /// Wires <paramref name="shape"/> into this runtime as the contained renderable AND hooks its
    /// PreRender so that <see cref="CoreShapeRuntime.PreRender"/> on this runtime is actually invoked each frame.
    ///
    /// IMPORTANT: derived ctors must call this instead of <c>SetContainedObject</c> directly. The
    /// renderer adds the renderable (the shape) to the layer, not this runtime, so the renderer's
    /// PreRender walk only reaches the shape's PreRender - never the runtime's. Without this hook,
    /// values that the runtime resolves in PreRender (like unit-bearing StrokeWidth) never reach
    /// the renderable. See <see cref="CoreShapeRuntime.PreRender"/>.
    /// </summary>
    protected void SetContainedShape(RenderableShapeBase shape)
    {
        SetContainedObject(shape);
        shape.OnPreRender = PreRender;
        // Otherwise the shape holds its own defaults, and setting one value later changes the others too.
        PushPreRenderValues(shape);
    }

    public override GraphicalUiElement Clone()
    {
        AposShapeRuntime toReturn = (AposShapeRuntime)base.Clone();
        // The cloned shape drops OnPreRender, so hook it to the clone or the clone's stroke width
        // and antialiasing never reach its shape.
        if (toReturn.RenderableComponent is RenderableShapeBase shape)
        {
            shape.OnPreRender = toReturn.PreRender;
        }
        return toReturn;
    }
}
