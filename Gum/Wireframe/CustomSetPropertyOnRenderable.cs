#if MONOGAME || KNI || XNA4 || FNA
#define XNALIKE
#endif
using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.Graphics.Animation;
using Gum.RenderingLibrary;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilitiesStandard.Helpers;
using System.Net;
using System.IO;
using Gum.Localization;
using System.Security.Policy;
using Gum.Managers;
using Gum.Converters;
using Gum.Wireframe;

#if !FRB && !RAYLIB
using Gum.GueDeriving;
#endif

// FRB has no compiled XRuntime types - Glue (FlatRedBall's editor) generates a per-project
// XRuntime.Generated.cs that this shared Gum file can't reference by concrete type. These FRB-only
// aliases point at small FRB-only interfaces (declared below, under #if FRB) that mirror the subset
// of properties Glue's generated runtimes are known to implement with matching names/types, so the
// FRB dispatch branches below can use the same alias-and-cast idiom the other backends already use
// via the real compiled Gum.GueDeriving runtime classes.
#if FRB
using SpriteRuntimeType = Gum.Wireframe.ISpriteRuntime;
using NineSliceRuntimeType = Gum.Wireframe.INineSliceRuntime;
using ContainerRuntimeType = Gum.Wireframe.IContainerRuntime;
using PolygonRuntimeType = Gum.Wireframe.IPolygonRuntime;
using TextRuntimeType = Gum.Wireframe.ITextRuntime;
#else
using SpriteRuntimeType = Gum.GueDeriving.SpriteRuntime;
using NineSliceRuntimeType = Gum.GueDeriving.NineSliceRuntime;
using ContainerRuntimeType = Gum.GueDeriving.ContainerRuntime;
using PolygonRuntimeType = Gum.GueDeriving.PolygonRuntime;
using TextRuntimeType = Gum.GueDeriving.TextRuntime;
#endif



#if RAYLIB
using Gum.Renderables;
using Gum.GueDeriving;
using RaylibGum.Helpers;
// The font a BBCode font-run resolves to. On Raylib that is a Raylib_cs.Font; on the XNA-family
// backends it is a BitmapFont. Mirrored #if so the shared BBCode stack-resolution loop below stays
// type-neutral (see ApplyFontVariables) - only the font-CREATION body is platform-gated.
using ResolvedFont = Raylib_cs.Font;
// The type of InMemoryFontCreator below. On Raylib it produces a live Raylib_cs.Font resource;
// on the XNA-family backends it produces a pre-baked BitmapFont glyph atlas.
using FontCreatorType = RaylibGum.Renderables.IRaylibFontCreator;
namespace RaylibGum.Renderables;
#else
using RenderingLibrary.Math.Geometry;
using Microsoft.Xna.Framework.Graphics;
using ResolvedFont = RenderingLibrary.Graphics.BitmapFont;
using FontCreatorType = RenderingLibrary.Graphics.Fonts.IInMemoryFontCreator;
namespace Gum.Wireframe;
#endif

#if FRB
// FRB-only interfaces so this file's FRB dispatch branches can use the same alias-and-cast idiom as
// the other backends (see SpriteRuntimeType/etc. aliases above). Nothing outside FRB compiles or
// sees these - Glue's generated runtime classes don't implement them yet (tracked in #3731).
public interface ISpriteRuntime
{
    int Alpha { get; set; }
    int Red { get; set; }
    int Green { get; set; }
    int Blue { get; set; }
    Gum.RenderingLibrary.Blend Blend { get; set; }
}

public interface INineSliceRuntime
{
    Gum.RenderingLibrary.Blend Blend { get; set; }
    float? CustomFrameTextureCoordinateWidth { get; set; }
    int Red { get; set; }
    int Green { get; set; }
    int Blue { get; set; }
    float BorderScale { get; set; }
    bool IsTilingMiddleSections { get; set; }
}

public interface IContainerRuntime
{
    int Alpha { get; set; }
    bool IsRenderTarget { get; set; }
}

public interface IPolygonRuntime
{
    int Alpha { get; set; }
    int Red { get; set; }
    int Green { get; set; }
    int Blue { get; set; }
}

public interface ITextRuntime
{
    float FontScale { get; set; }
    float LineHeightMultiplier { get; set; }
    float LetterSpacing { get; set; }
    int Alpha { get; set; }
    int Red { get; set; }
    int Green { get; set; }
    int Blue { get; set; }
    HorizontalAlignment HorizontalAlignment { get; set; }
    VerticalAlignment VerticalAlignment { get; set; }
    int? MaxLettersToShow { get; set; }
    int? MaxNumberOfLines { get; set; }
    TextOverflowHorizontalMode TextOverflowHorizontalMode { get; set; }
}
#endif

public partial class CustomSetPropertyOnRenderable
{
    /// <summary>
    /// The active localization service used by the runtime. Assigning a new
    /// instance fires <see cref="LocalizationServiceChanged"/> so consumers
    /// (e.g. <c>GumService</c>) can re-wire <see cref="ILocalizationService.CurrentLanguageChanged"/>
    /// subscriptions for runtime language switching. Backed by <see cref="LocalizationRuntimeState.Current"/>
    /// so GumCommon-layer code (e.g. Gum.Expressions' variable-reference evaluator) can read the
    /// active service without depending on this (per-platform-runtime-compiled) type.
    /// </summary>
    public static ILocalizationService? LocalizationService
    {
        get => LocalizationRuntimeState.Current;
        set
        {
            if (ReferenceEquals(LocalizationRuntimeState.Current, value))
            {
                return;
            }
            ILocalizationService? previous = LocalizationRuntimeState.Current;
            LocalizationRuntimeState.Current = value;
            LocalizationServiceChanged?.Invoke(previous, value);
        }
    }

    /// <summary>
    /// Raised when <see cref="LocalizationService"/> is replaced. Arguments are
    /// (previousService, newService) — either may be null.
    /// </summary>
    public static event Action<ILocalizationService?, ILocalizationService?>? LocalizationServiceChanged;

    private static readonly ConditionalWeakTable<GraphicalUiElement, string> _localizationKeys = new();

    /// <summary>
    /// Returns the original (pre-translation) string assigned via the localization
    /// path on the given element, or null if no localizable text has been assigned
    /// (or it was overwritten via <c>SetTextNoTranslate</c>).
    /// </summary>
    public static string? TryGetLocalizationKey(GraphicalUiElement element)
    {
        return _localizationKeys.TryGetValue(element, out string? key) ? key : null;
    }

#if !FRB
    private static IRuntimeFontService? _fontService;

    /// <summary>
    /// Optional font service used for on-demand font creation. In the Gum tool this is
    /// assigned at startup; game runtimes can assign their own implementation.
    /// </summary>
    public static IRuntimeFontService? FontService
    {
        get => _fontService;
        set
        {
            _fontService = value;
            // #4563: a signature cached as unresolvable was only unresolvable against the *previous*
            // FontService -- swapping it in (or clearing it) is a "try again" signal, not a no-op.
            _knownUnresolvableFontKeys.Clear();
        }
    }
#endif

    private static FontCreatorType? _inMemoryFontCreator;

    /// <summary>Bumped on every assignment of <see cref="InMemoryFontCreator"/>, so per-creator memos (issue #8035) go stale.</summary>
    internal static int InMemoryFontCreatorVersion { get; private set; }

    /// <summary>
    /// Optional in-memory font creator. When set, font generation bypasses disk entirely. On the
    /// XNA-family backends the creator produces a <c>BitmapFont</c> directly from raw pixel
    /// data and .fnt metadata; on Raylib it produces a <c>Raylib_cs.Font</c> from a
    /// <see cref="BmfcSave"/> descriptor (for example, by rasterizing an atlas with KernSmith). If
    /// null or if creation fails, falls back to the disk-based <see cref="FontService"/> path (or
    /// the existing disk / system-font path on Raylib).
    /// </summary>
    public static FontCreatorType? InMemoryFontCreator
    {
        get => _inMemoryFontCreator;
        set
        {
            _inMemoryFontCreator = value;
            InMemoryFontCreatorVersion++;
            // #4563: same reasoning as FontService's setter above -- a new (or removed) creator gets
            // a fresh attempt at any signature previously marked unresolvable.
            _knownUnresolvableFontKeys.Clear();
#if !RAYLIB

            // #6154: keep the creator's alpha mode in step with Renderer.UsePremultipliedAlpha.
            // Unsubscribe first so repeated assignment never subscribes twice. A switch that is off
            // is not pushed on assignment, so a creator the host configured itself is left alone.
            Renderer.UsePremultipliedAlphaChanged -= PushPremultiplyAlphaToFontCreator;
            Renderer.UsePremultipliedAlphaChanged += PushPremultiplyAlphaToFontCreator;
            if (Renderer.UsePremultipliedAlpha)
            {
                PushPremultiplyAlphaToFontCreator(true);
            }
#endif
        }
    }

#if !RAYLIB
    private static void PushPremultiplyAlphaToFontCreator(bool premultiply)
    {
        if (_inMemoryFontCreator is IPremultipliableFontCreator premultipliable)
        {
            premultipliable.PremultiplyAlpha = premultiply;
        }
    }
#endif

    public static event Action<string>? PropertyAssignmentError;

    /// <summary>
    /// Raises <see cref="PropertyAssignmentError"/>. Exposed so callers outside this class (e.g.
    /// <c>TextRuntime.RegenerateOversampledFont</c>, which catches <see cref="InMemoryFontCreator"/>
    /// failures on its own render-time path) can surface a failure the same way the property-assignment
    /// cascade in this class does, instead of letting the exception propagate.
    /// </summary>
    /// <remarks>
    /// Also writes <paramref name="message"/> to <see cref="Console.Error"/> unconditionally -- #4565:
    /// <see cref="PropertyAssignmentError"/> has no default subscriber (only the Gum tool's editor
    /// plugin and tests subscribe), so a consumer that never wires the event up got these failures
    /// completely silently. This is the single choke point every <c>PropertyAssignmentError?.Invoke</c>
    /// call site in this class routes through, so the console write covers all of them without each
    /// site needing its own logging call. <c>Console.Error</c> (not <see cref="System.Diagnostics.Debug"/>,
    /// which no-ops in a Release-configuration NuGet package) because it works in every build
    /// configuration and is forwarded to the browser console on Blazor WASM. A subscriber that throws is caught and
    /// written there too, so it never breaks the assignment that reported (#9205).
    /// </remarks>
    internal static void RaisePropertyAssignmentError(string message) =>
        GumRuntime.ElementSaveExtensions.RaisePropertyAssignmentError(PropertyAssignmentError, message);

    // GumRuntime reports a variable reference it cannot apply through this class, but sits below it, so it holds only a hook.
    // SystemManagers sets it again when it wires the dispatcher; this covers a host that never gets that far (unit tests, hosts
    // that build elements before initializing).
#pragma warning disable CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void WireReferenceErrorReporting()
    {
        GumRuntime.ElementSaveExtensions.ReportPropertyAssignmentError = RaisePropertyAssignmentError;
    }

    /// <summary>
    /// Optional resolver that turns a render-target shader file reference (e.g. an <c>.fx</c> path on
    /// the XNA-family backends or raylib, assigned via
    /// <c>ContainerRuntime.SourceShaderFile</c>) into a platform effect object, which is stored in
    /// <see cref="RenderableBase.RenderTargetEffect"/>. Gum core ships no shader loader; the consumer
    /// (or an opt-in library, the shader equivalent of Gum.Shapes) registers this — typically
    /// capturing its own graphics device in the closure on xnalike, or calling
    /// <c>Raylib.LoadShader</c> on raylib. The returned object is boxed into the backend-agnostic
    /// <see cref="RenderableBase.RenderTargetEffect"/> slot (a
    /// <c>Microsoft.Xna.Framework.Graphics.Effect</c> on xnalike, a <c>Raylib_cs.Shader</c> on
    /// raylib). If null, assigning a shader file is a load failure, reported like a missing file, whose
    /// message names the ShadowDusk package to add; the container renders unshaded only under
    /// <see cref="MissingFileBehavior.ConsumeSilently"/>. Return null to signal a failed load (missing file / compile error); resolution then
    /// honors <see cref="GraphicalUiElement.MissingFileBehavior"/>, mirroring sprite source-file
    /// handling.
    /// </summary>
    public static Func<string, object?>? RenderTargetEffectResolver
    {
        get => _renderTargetEffectResolvers.PathResolver;
        set => _renderTargetEffectResolvers.PathResolver = value;
    }

    /// <summary>
    /// The same resolver as <see cref="RenderTargetEffectResolver"/>, but handed a <see cref="ShaderSource"/> (the
    /// logical name plus a way to open the bytes) instead of a path, so a shader served from a stream or a
    /// <c>.gumpkg</c> bundle resolves like a loose file, and a resolver decides what it can load from the
    /// content rather than the file name. Return null to decline. The last of the two properties assigned wins,
    /// and each reads back as an adapter of the other.
    /// </summary>
    public static Func<global::Gum.ShaderSource, object?>? RenderTargetEffectSourceResolver
    {
        get => _renderTargetEffectResolvers.SourceResolver;
        set => _renderTargetEffectResolvers.SourceResolver = value;
    }

    /// <summary>
    /// The resolver the ShadowDusk package installs. It runs before <see cref="RenderTargetEffectResolver"/> and is handed
    /// that resolver to fall back to, so assigning <see cref="RenderTargetEffectResolver"/> before or after
    /// <c>GumService.Initialize</c> neither replaces ShadowDusk nor is replaced by it. Game code does not assign it.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Func<global::Gum.ShaderSource, Func<global::Gum.ShaderSource, object?>?, object?>? RenderTargetEffectAddOnResolver
    {
        get => _renderTargetEffectResolvers.AddOnResolver;
        set => _renderTargetEffectResolvers.AddOnResolver = value;
    }

    /// <summary>
    /// Resolves <paramref name="source"/> the way <c>SourceShaderFile</c> does: through the ShadowDusk package's resolver
    /// when it is installed, then <see cref="RenderTargetEffectResolver"/>. Null when no resolver is registered or every
    /// one declined. A resolver that fails throws.
    /// </summary>
    public static object? ResolveRenderTargetEffect(global::Gum.ShaderSource source) => _renderTargetEffectResolvers.Resolve(source);

    private static readonly global::Gum.ShaderResolverSlot<object> _renderTargetEffectResolvers = new global::Gum.ShaderResolverSlot<object>();

#if RAYLIB
    private const string ShadowDuskPackageId = "Gum.raylib.ShadowDusk";
#elif KNI
    private const string ShadowDuskPackageId = "Gum.KNI.ShadowDusk";
#elif FNA
    private const string ShadowDuskPackageId = "Gum.FNA.ShadowDusk";
#else
    private const string ShadowDuskPackageId = "Gum.MonoGame.ShadowDusk";
#endif

    /// <summary>
    /// Additional logic to perform before falling back to reflection.
    /// This can be added by libraries adding additional runtime types
    /// </summary>
    public static Func<IRenderableIpso, GraphicalUiElement, string, object, bool>? AdditionalPropertyOnRenderable = null;

    // bool return: whether the assignment was actually handled here, so GraphicalUiElement.SetProperty
    // can fall back to a Component's own custom variable when nothing in this dispatch claims the
    // name (issue #4891).
    public static bool SetPropertyOnRenderable(IRenderableIpso renderableIpso, GraphicalUiElement graphicalUiElement, string propertyName, object? value)
    {
#if !FRB
        // A component's own Radius variable is not the Circle's, so it does not resize it (#9955).
        if (propertyName == "Radius"
            && graphicalUiElement.TrySetDeclaredCustomVariable(propertyName, value, typeof(Gum.GueDeriving.CircleRuntime)))
        {
            return true;
        }
#endif

        bool handled = false;

        // The handlers below take a non-null value. They unbox value-typed properties (a null value
        // there throws, as it always has) and read reference-typed ones with as, which tolerates null.
        object dispatchValue = value!;

        // First try special-casing.

        if (renderableIpso is Text renderableText)
        {
            handled = TrySetPropertyOnText(renderableText, graphicalUiElement, propertyName, dispatchValue);
        }
#if !FRB
        // Issue #2925 — dispatch by RUNTIME type for CircleRuntime / RectangleRuntime before
        // falling through to the renderable-type tree. Both runtimes now own two renderable
        // slots (fill + stroke) and their mContainedObjectAsIpso may be the fill slot, so a
        // renderable-type-only dispatch lands legacy "Color" / "Alpha" / "Red" / etc. on the
        // wrong slot. Routing through the runtime's typed property setters keeps each variable
        // landing where its pre-two-slot equivalent did, independent of which slot is contained.
        //
        // Included on RAYLIB too (#4176): the v3 shape properties (IsFilled/FillRed/FillGreen/
        // FillBlue/FillAlpha/Stroke*/CustomRadius*/Blend/Color) only exist on the runtime, not on
        // either raylib renderable slot, so without this dispatch they silently fell through to
        // SetPropertyThroughReflection, which reflects on the renderable and drops them — a
        // Rectangle with a custom fill color saved in a project rendered with its default fill
        // instead on raylib, indistinguishable from a real rendering bug.
        else if (graphicalUiElement is Gum.GueDeriving.CircleRuntime circleRuntime)
        {
            handled = TrySetPropertyOnCircleRuntime(circleRuntime, propertyName, dispatchValue);
        }
        else if (graphicalUiElement is Gum.GueDeriving.RectangleRuntime rectangleRuntime)
        {
            handled = TrySetPropertyOnRectangleRuntime(rectangleRuntime, propertyName, dispatchValue);
        }
#if RAYLIB
        // #7296 — raylib's ArcRuntime keeps Thickness on the runtime (PreRender resolves
        // StrokeWidthUnits and pushes it to the LineArc every frame). Without this dispatch the
        // variable fell to SetPropertyThroughReflection, landed on the LineArc, and was
        // overwritten by the runtime's default 10 on the next PreRender, so every loaded Arc drew
        // at the default thickness.
        else if (graphicalUiElement is Gum.GueDeriving.ArcRuntime arcRuntime)
        {
            handled = TrySetPropertyOnArcRuntime(arcRuntime, propertyName, dispatchValue);
        }
#endif
#endif
#if !RAYLIB
        else if (renderableIpso is LineCircle)
        {
            handled = TrySetPropertyOnLineCircle(renderableIpso, graphicalUiElement, propertyName, dispatchValue);
        }
        else if (renderableIpso is LineRectangle)
        {
            handled = TrySetPropertyOnLineRectangle(renderableIpso, graphicalUiElement, propertyName, dispatchValue);
        }
        // A PolygonRuntime with a fill (#8598) contains the fill rather than its LinePolygon, so it
        // dispatches here by runtime type too; the handler routes everything through the runtime.
        else if (renderableIpso is LinePolygon
#if !FRB
            || graphicalUiElement is PolygonRuntimeType
#endif
            )
        {
            handled = TrySetPropertyOnLinePolygon(renderableIpso, graphicalUiElement, propertyName, dispatchValue);
        }
        else if (renderableIpso is SolidRectangle)
        {
            handled = TrySetPropertyOnSolidRectangle(renderableIpso, propertyName, dispatchValue, handled);
        }
#endif

        else if (renderableIpso is Sprite renderableSprite)
        {
            handled = TrySetPropertyOnSprite(renderableSprite, graphicalUiElement, propertyName, dispatchValue);
        }
        else if (renderableIpso is NineSlice nineSlice)
        {
            handled = TrySetPropertyOnNineSlice(nineSlice, graphicalUiElement, propertyName, dispatchValue, handled);
        }
        else if (renderableIpso is InvisibleRenderable invisibleRenderable)
        {
            handled = TrySetPropertyOnContainer(invisibleRenderable, graphicalUiElement, propertyName, dispatchValue);
        }

        if (!handled && AdditionalPropertyOnRenderable != null)
        {
            handled = AdditionalPropertyOnRenderable(renderableIpso, graphicalUiElement, propertyName, dispatchValue);
        }

#if !FRB
        if (!handled)
        {
            handled = TrySetRenderableOnlyProperty(renderableIpso, graphicalUiElement, propertyName, dispatchValue);
        }
#endif

        if (!handled)
        {
            handled = GraphicalUiElement.SetPropertyThroughReflection(renderableIpso, graphicalUiElement, propertyName, value);
        }

        return handled;
    }

#if !RAYLIB
    private static bool TrySetPropertyOnSolidRectangle(IRenderableIpso renderableIpso, string propertyName, object value, bool handled)
    {
        var solidRect = (SolidRectangle)renderableIpso;

        if (propertyName == "Blend")
        {
            var valueAsGumBlend = (Gum.RenderingLibrary.Blend)value;

            var valueAsXnaBlend = valueAsGumBlend.ToBlendState();

            solidRect.BlendState = valueAsXnaBlend;

            handled = true;
        }
        else if (propertyName == "Alpha")
        {
            int valueAsInt = (int)value;
            solidRect.Alpha = valueAsInt;
            handled = true;
        }
        else if (propertyName == "Red")
        {
            int valueAsInt = (int)value;
            solidRect.Red = valueAsInt;
            handled = true;
        }
        else if (propertyName == "Green")
        {
            int valueAsInt = (int)value;
            solidRect.Green = valueAsInt;
            handled = true;
        }
        else if (propertyName == "Blue")
        {
            int valueAsInt = (int)value;
            solidRect.Blue = valueAsInt;
            handled = true;
        }
        else if (propertyName == "Color")
        {
            //var valueAsColor = (Color)value;
            if (value is System.Drawing.Color drawingColor)
            {
                solidRect.Color = drawingColor;
            }
            else if (value is Microsoft.Xna.Framework.Color xnaColor)
            {
                solidRect.Color = xnaColor.ToSystemDrawing();

            }

            handled = true;
        }

        return handled;
    }
#endif

    private static bool TrySetPropertyOnContainer(InvisibleRenderable invisibleRenderable, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        // A plain GraphicalUiElement (the Gum tool's wrapper for every element) has no runtime to
        // forward to, so the renderable is set directly (#5169).
        var containerRuntime = graphicalUiElement as ContainerRuntimeType;

        switch (propertyName)
        {
#if !FRB
            // Blend lives on the runtime only; a plain GraphicalUiElement still takes the fallback (#8615).
            case "Blend" when containerRuntime != null:
                try
                {
                    containerRuntime.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value);
                }
                catch (System.Exception exception) when (exception is System.InvalidCastException or System.ArgumentException)
                {
                    return false;
                }
                return true;
#endif
            case "IsRenderTarget":
                {
                    bool valueAsBool = value as bool? ?? false;
                    if (containerRuntime != null)
                    {
                        containerRuntime.IsRenderTarget = valueAsBool;
                    }
                    else
                    {
                        invisibleRenderable.IsRenderTarget = valueAsBool;
                    }
                    return true;
                }
            case "SourceShaderFile":
                AssignSourceShaderFileOnContainer(invisibleRenderable, graphicalUiElement, value as string);
                return true;
            case "ShaderParameters":
                AssignShaderParametersOnContainer(invisibleRenderable, graphicalUiElement, value as string);
                return true;
            case "Alpha":
                {
                    int alpha = InvisibleRenderable.NormalizeDispatchedAlpha(value);
                    if (containerRuntime != null)
                    {
                        containerRuntime.Alpha = alpha;
                    }
                    else
                    {
                        invisibleRenderable.Alpha = alpha;
                    }
                    return true;
                }
            default:
                // A saved shader parameter variable such as Outline_Thickness (#7010).
                return ShaderParameterVariables.TrySetVariable(invisibleRenderable, propertyName, value);
        }
    }

    /// <summary>
    /// Replaces the container's shader parameters with the values in the saved <c>ShaderParameters</c>
    /// text (see <see cref="ShaderParameterText"/>). An entry that cannot be read is skipped and
    /// reported without dropping the rest.
    /// </summary>
    public static void AssignShaderParametersOnContainer(IRenderTargetRenderable effectOwner, GraphicalUiElement graphicalUiElement, string? value)
    {
        string? error = ShaderParameterVariables.AssignText(effectOwner, value);
        if (error != null)
        {
            string message = "Error setting ShaderParameters on Container";
            if (graphicalUiElement.Tag != null)
            {
                message += $" in {graphicalUiElement.Tag}";
            }
            RaisePropertyAssignmentError(message + "\n" + error);
        }
    }

    /// <summary>
    /// Resolves a render-target shader file reference (e.g. an <c>.fx</c> path on the XNA-family
    /// backends or raylib) into a platform effect via
    /// <see cref="RenderTargetEffectResolver"/> and stores it in the container's
    /// <see cref="RenderableBase.RenderTargetEffect"/> slot. Mirrors
    /// <see cref="AssignSourceFileOnSprite"/>: the resolved effect is cached in
    /// <see cref="LoaderManager"/> by normalized path so a shader referenced by multiple containers
    /// loads once, and a failed resolve honors <see cref="GraphicalUiElement.MissingFileBehavior"/>.
    /// With no resolver registered, or one that returns null, the file fails like a missing file whatever its
    /// extension (the message names the ShadowDusk package); under ConsumeSilently the container renders
    /// unshaded and the error is reported through PropertyAssignmentError. Called internally by the string property path.
    /// </summary>
    public static void AssignSourceShaderFileOnContainer(IRenderTargetRenderable effectOwner, GraphicalUiElement graphicalUiElement, string? value)
    {
        // First, so the container's shader variables follow the file whatever happens below (#7010).
        ShaderParameterVariables.SetShaderFile(effectOwner, value);

        if (string.IsNullOrEmpty(value))
        {
            effectOwner.RenderTargetEffect = null;
            return;
        }

        // No resolver registered: a shader that cannot load fails like a missing file (#7053) rather than
        // silently rendering unshaded. The consumer registers a resolver (the ShadowDusk package for the
        // runtime, or their own, e.g. Raylib.LoadShader on raylib).
        if (!_renderTargetEffectResolvers.HasResolver)
        {
            string noResolverMessage = ShaderResolverRequirement.BuildNoResolverMessage(value, graphicalUiElement.Tag, ShadowDuskPackageId);
            if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
            {
                throw new System.IO.FileNotFoundException(noResolverMessage);
            }
            effectOwner.RenderTargetEffect = null;
            RaisePropertyAssignmentError(noResolverMessage);
            return;
        }

        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

        if (ToolsUtilities.FileManager.IsRelative(value) && ToolsUtilities.FileManager.IsUrl(value) == false)
        {
            value = ToolsUtilities.FileManager.RelativeDirectory + value;
            value = ToolsUtilities.FileManager.RemoveDotDotSlash(value);
        }

        // LoaderManager caches disposables by normalized path (same convention as the texture
        // cache) so a shader referenced by multiple containers loads once. A raylib Shader is a
        // struct (not IDisposable), so it falls through the disposable cache below and simply
        // re-resolves each time — acceptable for a first implementation.
        if (loaderManager.CacheTextures)
        {
            var cachedEffect = loaderManager.GetDisposable(value);
            if (cachedEffect != null)
            {
                effectOwner.RenderTargetEffect = cachedEffect;
                return;
            }
        }

        object? resolvedEffect = null;
        Exception? resolveException = null;
        try
        {
            resolvedEffect = _renderTargetEffectResolvers.Resolve(global::Gum.ShaderSource.FromFile(value));
        }
        catch (Exception ex)
        {
            resolveException = ex;
        }

        if (resolvedEffect == null)
        {
            // Resolver registered but couldn't produce an effect (missing file or compile/load error).
            // Mirror Sprite source-file handling: honor MissingFileBehavior, else report the error.
            if (ShaderResolverRequirement.IsCompileFailure(resolveException))
            {
                // The file was read and the compiler rejected it, so "check if the file exists" would mislead.
                string compileMessage = ShaderResolverRequirement.BuildCompileFailureMessage(value, graphicalUiElement.Tag, resolveException!);
                if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                {
                    throw new System.IO.FileNotFoundException(compileMessage, resolveException);
                }
                effectOwner.RenderTargetEffect = null;
                RaisePropertyAssignmentError(compileMessage);
                return;
            }

            string message = $"Error setting SourceShaderFile on Container";
            if (graphicalUiElement.Tag != null)
            {
                message += $" in {graphicalUiElement.Tag}";
            }
            message += $"\n{value}";
            message += "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory";
            message += "\nThe current relative directory is:\n" + ToolsUtilities.FileManager.RelativeDirectory;
            if (resolveException == null)
            {
                // The resolver returned nothing without throwing (the ShadowDusk loaders throw when they
                // fail), so no resolver in the chain handled the file.
                message += "\n" + ShaderResolverRequirement.BuildDeclinedHint(ShadowDuskPackageId);
            }
            if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
            {
                if (ObjectFinder.Self.GumProjectSave == null)
                {
                    message += "\nNo Gum project has been loaded";
                }
                throw new System.IO.FileNotFoundException(message, resolveException);
            }
            effectOwner.RenderTargetEffect = null;
            RaisePropertyAssignmentError(resolveException != null ? message + "\n" + resolveException.ToString() : message);
            return;
        }

        if (loaderManager.CacheTextures && resolvedEffect is IDisposable disposableEffect)
        {
            loaderManager.AddDisposable(value, disposableEffect);
        }

        effectOwner.RenderTargetEffect = resolvedEffect;
    }

#if !FRB
    // The NineSlice's nullable per-side values: border scale (#6983) and source cut (#8354). Null clears a
    // side so it falls back to the shared value. Returns false for any other property.
    private static bool TrySetNineSliceSide(NineSliceRuntimeType? runtime, NineSlice nineSlice, string propertyName, object? value)
    {
        float? side = value as float?;
        switch (propertyName)
        {
            case "CustomBorderScaleLeft": if (runtime != null) { runtime.CustomBorderScaleLeft = side; } else { nineSlice.CustomBorderScaleLeft = side; } return true;
            case "CustomBorderScaleTop": if (runtime != null) { runtime.CustomBorderScaleTop = side; } else { nineSlice.CustomBorderScaleTop = side; } return true;
            case "CustomBorderScaleRight": if (runtime != null) { runtime.CustomBorderScaleRight = side; } else { nineSlice.CustomBorderScaleRight = side; } return true;
            case "CustomBorderScaleBottom": if (runtime != null) { runtime.CustomBorderScaleBottom = side; } else { nineSlice.CustomBorderScaleBottom = side; } return true;
            case "CustomFrameTextureCoordinateLeft": if (runtime != null) { runtime.CustomFrameTextureCoordinateLeft = side; } else { nineSlice.CustomFrameTextureCoordinateLeft = side; } return true;
            case "CustomFrameTextureCoordinateTop": if (runtime != null) { runtime.CustomFrameTextureCoordinateTop = side; } else { nineSlice.CustomFrameTextureCoordinateTop = side; } return true;
            case "CustomFrameTextureCoordinateRight": if (runtime != null) { runtime.CustomFrameTextureCoordinateRight = side; } else { nineSlice.CustomFrameTextureCoordinateRight = side; } return true;
            case "CustomFrameTextureCoordinateBottom": if (runtime != null) { runtime.CustomFrameTextureCoordinateBottom = side; } else { nineSlice.CustomFrameTextureCoordinateBottom = side; } return true;
            default: return false;
        }
    }
#endif

    private static bool TrySetPropertyOnNineSlice(NineSlice nineSlice, GraphicalUiElement graphicalUiElement, string propertyName, object value, bool handled)
    {

        var nineSliceRuntime = graphicalUiElement as NineSliceRuntimeType;

        if (propertyName == "SourceFile")
        {
            graphicalUiElement.ChangeRenderableAndUpdateLayout((value: value as string, graphicalUiElement, nineSlice),
                static state => AssignSourceFileOnNineSlice(state.value, state.graphicalUiElement, state.nineSlice));
            handled = true;
        }
        else if (propertyName == "Blend")
        {
            var valueAsGumBlend = (Gum.RenderingLibrary.Blend)value;

            if (nineSliceRuntime != null)
            {
                nineSliceRuntime.Blend = valueAsGumBlend;
            }
#if !FRB
            else
            {
#if RAYLIB
                nineSlice.Blend = valueAsGumBlend;
#else
                nineSlice.BlendState = valueAsGumBlend.ToBlendState();
#endif
            }
#endif

            handled = true;
        }
#if !FRB
        // The next layout applies the texture values, so the shown frame's region has to reach them. A Forms-behavior
        // root is not a NineSliceRuntime, whose setter does that.
        else if (propertyName == "CurrentChainName")
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.CurrentChainName = (string)value; }
            else
            {
                nineSlice.AnimationLogic.CurrentChainName = (string)value;
                graphicalUiElement.UpdateTextureValuesAfterChainChange(nineSlice, nineSlice.AnimationLogic.UpdateToCurrentAnimationFrame());
                graphicalUiElement.UpdateLayout();
            }
            handled = true;
        }
#endif
        else if (propertyName == nameof(NineSlice.CustomFrameTextureCoordinateWidth))
        {
            var asFloat = value as float?;

            if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateWidth = asFloat; }
#if !FRB
            else { nineSlice.CustomFrameTextureCoordinateWidth = asFloat; }
#endif

            handled = true;
        }
        else if (propertyName == "Color")
        {
#if FRB
#if !RAYLIB
            if (value is System.Drawing.Color drawingColor)
            {
                nineSlice.Color = drawingColor;
            }
            else if (value is Microsoft.Xna.Framework.Color xnaColor)
            {
                nineSlice.Color = xnaColor.ToSystemDrawing();

            }
            handled = true;
#else
            if (value is System.Drawing.Color drawingColor)
            {
                nineSlice.Color = drawingColor.ToRaylib();
                handled = true;
            }
#endif
#else
            if (nineSliceRuntime != null)
            {
                if (value is System.Drawing.Color drawingColor)
                {
#if RAYLIB
                    nineSliceRuntime.Color = drawingColor.ToRaylib();
#else
                    // NineSliceRuntime.Color is XNA-typed on this backend (unlike the renderable's
                    // System.Drawing-typed Color), so the incoming System.Drawing value needs the
                    // same ToXNA conversion the runtime's own getter uses in reverse.
                    nineSliceRuntime.Color = global::RenderingLibrary.Graphics.XNAExtensions.ToXNA(drawingColor);
#endif
                    handled = true;
                }
#if !RAYLIB
                else if (value is Microsoft.Xna.Framework.Color xnaColor)
                {
                    nineSliceRuntime.Color = xnaColor;
                    handled = true;
                }
#endif
            }
#endif
        }
        else if(propertyName == "Red")
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.Red = (int)value; }
#if !FRB
            else { nineSlice.Red = (int)value; }
#endif
            handled = true;
        }
        else if (propertyName == "Green")
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.Green = (int)value; }
#if !FRB
            else { nineSlice.Green = (int)value; }
#endif
            handled = true;
        }
        else if (propertyName == "Blue")
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.Blue = (int)value; }
#if !FRB
            else { nineSlice.Blue = (int)value; }
#endif
            handled = true;
        }
        else if (propertyName == "Texture")
        {
            graphicalUiElement.ChangeRenderableAndUpdateLayout((nineSlice, texture: (Texture2D)value),
                static state => state.nineSlice.SetSingleTexture(state.texture));
            handled = true;
        }
        else if(propertyName == nameof(NineSlice.BorderScale))
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.BorderScale = (float)value; }
#if !FRB
            else { nineSlice.BorderScale = (float)value; }
#endif
            handled = true;
        }
#if !FRB
        else if(TrySetNineSliceSide(nineSliceRuntime, nineSlice, propertyName, value))
        {
            handled = true;
        }
#endif
        else if(propertyName == nameof(NineSlice.IsTilingMiddleSections))
        {
            if (nineSliceRuntime != null) { nineSliceRuntime.IsTilingMiddleSections = (bool)value; }
#if !FRB
            else { nineSlice.IsTilingMiddleSections = (bool)value; }
#endif
            handled = true;
        }

            // Texture coordiantes like TextureLeft, TextureRight, TextureWidth, and TextureHeight
            // are handled by GraphicalUiElement so we don't have to handle it here

            return handled;
    }

    private static void AssignSourceFileOnNineSlice(string? value, GraphicalUiElement graphicalUiElement, NineSlice nineSlice)
    {
        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

        if (string.IsNullOrEmpty(value))
        {
            nineSlice.SetSingleTexture(null);
        }
        else if (AnimationChainListFileLoader.IsAnimationChainFile(value))
        {
            AnimationChainList? animationChainList = AnimationChainListFileLoader.Load(ref value, loaderManager);

            nineSlice.AnimationChains = animationChainList;

            nineSlice.RefreshCurrentChainToDesiredName();

            graphicalUiElement.UpdateTextureValuesAfterChainChange(nineSlice, nineSlice.UpdateToCurrentAnimationFrame());

        }
        else
        {
            if (ToolsUtilities.FileManager.IsRelative(value))
            {
                value = ToolsUtilities.FileManager.RelativeDirectory + value;
                value = ToolsUtilities.FileManager.RemoveDotDotSlash(value);
            }

#if !RAYLIB
            if (NineSliceExtensions.GetIfShouldUsePattern(value))
            {
                nineSlice.SetTexturesUsingPattern(value, SystemManagers.Default);
            }
            else
#endif
            {

#if !RAYLIB
                Microsoft.Xna.Framework.Graphics.Texture2D? texture =
                    Sprite.InvalidTexture;

                try
                {
                    texture =
                        loaderManager.LoadContent<Microsoft.Xna.Framework.Graphics.Texture2D>(value);
                }
                catch (Exception)
                {
                    // Treated the same as a missing file below.
                    texture = null;
                }

                if (texture == null)
                {
                    // On desktop the loader returns null for a missing file instead of throwing, and a
                    // genuine load error is funneled here too. Honor MissingFileBehavior; otherwise fall
                    // back to the invalid-texture placeholder, matching the prior catch behavior.
                    if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                    {
                        string message = $"Error setting SourceFile on NineSlice named {nineSlice.Name}:\n{value}";
                        throw new System.IO.FileNotFoundException(message);
                    }
                    texture = Sprite.InvalidTexture;
                }
                nineSlice.SetSingleTexture(texture);
#else
                // Raylib has neither atlas (AtlasedTexture) nor tiled-pattern
                // (SetTexturesUsingPattern) NineSlice support, and no InvalidTexture placeholder
                // (Sprite.InvalidTexture lives on the XNA-only RenderingLibrary.Graphics.Sprite) -
                // so a load failure here can only honor MissingFileBehavior.ThrowException or
                // leave the texture unset.
                Texture2D? texture = null;

                try
                {
                    texture =
                        loaderManager.LoadContent<Texture2D>(value);
                }
                catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
                {
                    if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                    {
                        string message = $"Error setting SourceFile on NineSlice named {nineSlice.Name}:\n{value}";
                        throw new System.IO.FileNotFoundException(message);
                    }
                    // do nothing?
                }
                nineSlice.SetSingleTexture(texture);
#endif

            }
        }
    }

    private static bool TrySetPropertyOnSprite(Sprite sprite, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        bool handled = false;

        var spriteRuntime = graphicalUiElement as SpriteRuntimeType;

        switch (propertyName)
        {
            case "SourceFile":
                {
                    var asString = value as String;
                    handled = AssignSourceFileOnSprite(sprite, graphicalUiElement, asString);
                    break;
                }
            case nameof(Sprite.Alpha):
                {
                    int valueAsInt = (int)value;
                    if (spriteRuntime != null) { spriteRuntime.Alpha = valueAsInt; } else { sprite.Alpha = valueAsInt; }
                    handled = true;
                    break;
                }
            case nameof(Sprite.Red):
                {
                    int valueAsInt = (int)value;
                    if (spriteRuntime != null) { spriteRuntime.Red = valueAsInt; } else { sprite.Red = valueAsInt; }
                    handled = true;
                    break;
                }
            case nameof(Sprite.Green):
                {
                    int valueAsInt = (int)value;
                    if (spriteRuntime != null) { spriteRuntime.Green = valueAsInt; } else { sprite.Green = valueAsInt; }
                    handled = true;
                    break;
                }
            case nameof(Sprite.Blue):
                {
                    int valueAsInt = (int)value;
                    if (spriteRuntime != null) { spriteRuntime.Blue = valueAsInt; } else { sprite.Blue = valueAsInt; }
                    handled = true;
                    break;
                }
            case nameof(Sprite.Color):
                {
#if !FRB
                    if (spriteRuntime != null)
                    {
                        if (value is System.Drawing.Color drawingColor)
                        {
#if RAYLIB
                            spriteRuntime.Color = drawingColor.ToRaylib();
#else
                            // SpriteRuntime.Color is XNA-typed on this backend (unlike the renderable's
                            // System.Drawing-typed Color), so the incoming System.Drawing value needs the
                            // same ToXNA conversion the runtime's own getter uses in reverse.
                            spriteRuntime.Color = global::RenderingLibrary.Graphics.XNAExtensions.ToXNA(drawingColor);
#endif
                        }
#if !RAYLIB
                        else if (value is Microsoft.Xna.Framework.Color xnaColor)
                        {
                            spriteRuntime.Color = xnaColor;
                        }
#endif
                    }
                    else
#endif
                    {
#if RAYLIB && !FRB
                        if (value is System.Drawing.Color drawingColor)
                        {
                            sprite.Color = drawingColor.ToRaylib();
                        }
#else
                        if (value is System.Drawing.Color drawingColor)
                        {
                            sprite.Color = drawingColor;
                        }
                        else if (value is Microsoft.Xna.Framework.Color xnaColor)
                        {
                            sprite.Color = xnaColor.ToSystemDrawing();
                        }
#endif
                    }
                    handled = true;
                    break;
                }
            case "Blend":
                {
                    var valueAsGumBlend = (Gum.RenderingLibrary.Blend)value;
                    if (spriteRuntime != null)
                    {
                        spriteRuntime.Blend = valueAsGumBlend;
                    }
                    else
                    {
#if RAYLIB && !FRB
                        sprite.Blend = valueAsGumBlend;
#else
                        sprite.BlendState = valueAsGumBlend.ToBlendState();
#endif
                    }
                    handled = true;
                    break;
                }
            case nameof(Sprite.Animate):
                {
#if !FRB
                    if (spriteRuntime != null) { spriteRuntime.Animate = (bool)value; } else
#endif
                    { sprite.Animate = (bool)value; }
                    handled = true;
                    break;
                }
            case nameof(Sprite.CurrentChainName):
                {
#if !FRB
                    if (spriteRuntime != null) { spriteRuntime.CurrentChainName = (string)value; } else
#endif
                    { sprite.CurrentChainName = (string)value; }
                    graphicalUiElement.UpdateTextureValuesAfterChainChange(sprite, sprite.UpdateToCurrentAnimationFrame());
                    graphicalUiElement.UpdateLayout();
                    handled = true;
                    break;
                }
#if !FRB
            case nameof(SpriteRuntime.RenderTargetTextureSource):
                {
                    var runtime = graphicalUiElement as SpriteRuntime;
                    if (runtime != null)
                    {
                        if (value == null)
                        {
                            runtime.RenderTargetTextureSource = null;
                        }
                        else if (value is IRenderableIpso renderableIpso)
                        {
                            runtime.RenderTargetTextureSource = renderableIpso;
                        }
                        else if (value is string asStringValue)
                        {
                            runtime.RenderTargetTextureSource =
                                (graphicalUiElement.GetTopParent() as GraphicalUiElement)?.FindByName(asStringValue);
                        }
                        handled = true;
                    }
                    break;
                }
#endif
        }

        return handled;
    }

    #region Text

    // The single owner of Text/TextNoTranslate assignment: localization, BBCode detection, and the
    // width-wrapper/re-layout logic. Called directly by TextRuntime.Text/SetTextNoTranslate
    // (MonoGameGum/GueDeriving/TextRuntime.cs) and, for FRB (which has no TextRuntime), by
    // TrySetPropertyOnText below. Public so both call sites can reach it (#3706).
    public static void SetText(Text textRenderable, GraphicalUiElement graphicalUiElement, string propertyName, object? value)
    {
        string? valueAsString = value as string;
        string? displayText = GetDisplayText(graphicalUiElement, propertyName, valueAsString);

        // Setting what a tagged text already shows changes nothing, so skip the parse and the
        // measure-and-wrap below, matching how Text.RawText ignores an equal plain string (#7779).
        // This compares the translated result, so a key whose translation is tagged skips too (#7786).
        if (textRenderable.IsBbCodeEnabled && displayText != null && displayText.Contains("[") && IsBbCodeAlreadyParsed(textRenderable, graphicalUiElement, displayText))
        {
            TrackLocalizationKey(graphicalUiElement, propertyName, valueAsString);
            return;
        }

        // Measures the new text unwrapped when RelativeToChildren, then lays out or restores the renderable's width.
        graphicalUiElement.AssignTextAndUpdateLayout(textRenderable,
            (textRenderable, graphicalUiElement, propertyName, valueAsString, displayText), AssignText);
    }

    // The string a Text assignment ends up showing: a value that already contains markup is used as-is,
    // otherwise the "Text" property is translated (the translation may itself contain markup).
    private static string? GetDisplayText(GraphicalUiElement graphicalUiElement, string propertyName, string? valueAsString)
    {
        if (valueAsString == null || valueAsString.Contains("["))
        {
            return valueAsString;
        }

#if !FRB
        // TextRuntime doesn't exist under FRB (see Guard symmetry in coder.md), so a bare
        // GraphicalUiElement(Text) - not possible outside FRB per TrySetPropertyOnText above -
        // is treated as translatable, matching pre-LocalizeText behavior.
        var shouldTranslate = graphicalUiElement is not Gum.GueDeriving.TextRuntime textRuntimeForLocalization
            || textRuntimeForLocalization.LocalizeText;
#else
        var shouldTranslate = true;
#endif
        // A null Text stays null; translating it would display the service placeholder.
        if (LocalizationService != null && propertyName == "Text" && shouldTranslate)
        {
            return LocalizationService.Translate(valueAsString);
        }

        return valueAsString;
    }

    // Track the original (untranslated) value so RefreshLocalization can
    // re-translate this element if CurrentLanguage changes later.
    // - "Text" with an active LocalizationService stores the raw input.
    // - "TextNoTranslate" always clears any previously-stored key so user
    //   input or explicitly-untranslated values aren't re-translated later.
    private static void TrackLocalizationKey(GraphicalUiElement graphicalUiElement, string propertyName, string? valueAsString)
    {
        if (propertyName == "TextNoTranslate")
        {
            _localizationKeys.Remove(graphicalUiElement);
        }
        else if (LocalizationService != null && valueAsString != null)
        {
            _localizationKeys.AddOrUpdate(graphicalUiElement, valueAsString);
        }
        else
        {
            _localizationKeys.Remove(graphicalUiElement);
        }
    }

    // What the last SetBbCodeText read besides the markup's tags: the stripped text it produced and the base
    // font and dropshadow values it seeded the per-run fonts from. Width is not here: the Text re-wraps itself
    // when its width changes, and a font change re-parses in ReactToFontValueChange.
    private sealed class BbCodeParseRecord
    {
        public string? Markup;
        public string? StrippedText;
        public HashSet<string> KnownTagsSnapshot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Effect tags are known only for some project versions, so a parse is stale when that changes.
        public bool AreEffectsEnabled;
        public string? FontName;
        public float FontSize;
        public int OutlineThickness;
        public bool UseFontSmoothing;
        public bool IsItalic;
        public bool IsBold;
        public bool UseCustomFont;
        public bool HasDropshadow;
        public float DropshadowOffsetX;
        public float DropshadowOffsetY;
        public float DropshadowBlur;
        public int DropshadowRed;
        public int DropshadowGreen;
        public int DropshadowBlue;
        public int DropshadowAlpha;
    }

    private static readonly ConditionalWeakTable<Text, BbCodeParseRecord> _bbCodeParseRecords = new();

    // Compares (and, when write is true, copies) the owner values SetBbCodeText reads. True when any differed.
    private static bool UpdateRecordFromOwner(BbCodeParseRecord record, GraphicalUiElement graphicalUiElement, bool write)
    {
#if FRB
        var textRuntime = graphicalUiElement;
#else
        var textRuntime = graphicalUiElement as Gum.GueDeriving.TextRuntime;
#endif
        if (textRuntime == null)
        {
            return false;
        }

        string? fontName = textRuntime.UseCustomFont ? textRuntime.CustomFontFile : textRuntime.Font;
#if FRB
        bool hasDropshadow = false;
        float dsX = 0, dsY = 0, dsBlur = 0;
        int dsR = 0, dsG = 0, dsB = 0, dsA = 0;
#else
        bool hasDropshadow = textRuntime.HasDropshadow;
        float dsX = textRuntime.DropshadowOffsetX, dsY = textRuntime.DropshadowOffsetY, dsBlur = textRuntime.DropshadowBlur;
        int dsR = textRuntime.DropshadowRed, dsG = textRuntime.DropshadowGreen, dsB = textRuntime.DropshadowBlue, dsA = textRuntime.DropshadowAlpha;
#endif
        bool differs =
            record.FontName != fontName ||
            record.FontSize != textRuntime.FontSize ||
            record.OutlineThickness != textRuntime.OutlineThickness ||
            record.UseFontSmoothing != textRuntime.UseFontSmoothing ||
            record.IsItalic != textRuntime.IsItalic ||
            record.IsBold != textRuntime.IsBold ||
            record.UseCustomFont != textRuntime.UseCustomFont ||
            record.HasDropshadow != hasDropshadow ||
            record.DropshadowOffsetX != dsX || record.DropshadowOffsetY != dsY || record.DropshadowBlur != dsBlur ||
            record.DropshadowRed != dsR || record.DropshadowGreen != dsG ||
            record.DropshadowBlue != dsB || record.DropshadowAlpha != dsA;

        if (write)
        {
            record.FontName = fontName;
            record.FontSize = textRuntime.FontSize;
            record.OutlineThickness = textRuntime.OutlineThickness;
            record.UseFontSmoothing = textRuntime.UseFontSmoothing;
            record.IsItalic = textRuntime.IsItalic;
            record.IsBold = textRuntime.IsBold;
            record.UseCustomFont = textRuntime.UseCustomFont;
            record.HasDropshadow = hasDropshadow;
            record.DropshadowOffsetX = dsX;
            record.DropshadowOffsetY = dsY;
            record.DropshadowBlur = dsBlur;
            record.DropshadowRed = dsR;
            record.DropshadowGreen = dsG;
            record.DropshadowBlue = dsB;
            record.DropshadowAlpha = dsA;
        }
        return differs;
    }

    // True when parsing this markup again would rebuild exactly what the text already holds.
    private static bool IsBbCodeAlreadyParsed(Text textRenderable, GraphicalUiElement graphicalUiElement, string markup)
    {
        if (!_bbCodeParseRecords.TryGetValue(textRenderable, out BbCodeParseRecord? record) ||
            record.Markup != markup ||
            textRenderable.StoredMarkupText != markup ||
            textRenderable.RawText != record.StrippedText ||
            !record.KnownTagsSnapshot.SetEquals(Tags) ||
            record.AreEffectsEnabled != BbCodeTextEffect.AreEnabled)
        {
            return false;
        }

        // [state=Name] expands from the element's states, and a token value from the token files; either can
        // change without the string changing. Any '{' counts, which also re-parses braces that are not tokens.
        if (markup.IndexOf("[state", StringComparison.OrdinalIgnoreCase) >= 0 || markup.IndexOf('{') >= 0)
        {
            return false;
        }

        return !UpdateRecordFromOwner(record, graphicalUiElement, write: false);
    }

    private static void RememberBbCodeParse(Text asText, GraphicalUiElement graphicalUiElement, string bbcode)
    {
        BbCodeParseRecord record = _bbCodeParseRecords.GetValue(asText, static _ => new BbCodeParseRecord());
        record.Markup = bbcode;
        record.StrippedText = asText.RawText;
        record.KnownTagsSnapshot.Clear();
        record.KnownTagsSnapshot.UnionWith(Tags);
        record.AreEffectsEnabled = BbCodeTextEffect.AreEnabled;
        UpdateRecordFromOwner(record, graphicalUiElement, write: true);
    }

    private static void AssignText((Text textRenderable, GraphicalUiElement graphicalUiElement, string propertyName, string? valueAsString, string? displayText) state)
    {
        var (textRenderable, graphicalUiElement, propertyName, valueAsString, displayText) = state;

        TrackLocalizationKey(graphicalUiElement, propertyName, valueAsString);

        ApplyDisplayText(textRenderable, graphicalUiElement, displayText);
    }

    // Shows displayText on the renderable: parsed as BBCode when it has markup and parsing is enabled, else as-is.
    private static void ApplyDisplayText(Text textRenderable, GraphicalUiElement graphicalUiElement, string? displayText)
    {
        bool clearedRuns = textRenderable.InlineVariables.Count > 0;
        textRenderable.InlineVariables.Clear();
#if XNALIKE
        // Releases the zoomed fonts of the runs just cleared.
        textRenderable.HasNewFontRuns |= clearedRuns;
#endif
#if !FRB
        textRenderable.ParsedBbCodeTags = null;
#endif
        if (textRenderable.IsBbCodeEnabled && displayText?.Contains("[") == true)
        {
            textRenderable.StoredMarkupText = displayText;
            SetBbCodeText(textRenderable, graphicalUiElement, textRenderable.StoredMarkupText);
        }
        else
        {
            textRenderable.StoredMarkupText = null;
            if (clearedRuns && textRenderable.RawText == displayText)
            {
                // Tagged to plain with the same letters: RawText's setter sees no change and would keep the
                // wrap and size measured with the runs just cleared (#8322).
                textRenderable.UpdateWrappedText();
                textRenderable.UpdatePreRenderDimensions();
            }
            else
            {
                textRenderable.RawText = displayText;
            }
        }
    }

    /// <summary>
    /// Parses the BBCode markup <paramref name="text"/> shows again and lays the element out, so tags whose value
    /// comes from outside the string (a design token, a <c>[State=Name]</c>) pick up a change. Hot reload calls it
    /// after a reload for text whose markup has a token. Does nothing for text with no stored markup.
    /// </summary>
    public static void ReparseTextMarkup(IText text, GraphicalUiElement graphicalUiElement)
    {
        if (text is not Text textRenderable || string.IsNullOrEmpty(textRenderable.StoredMarkupText))
        {
            return;
        }

        string markup = textRenderable.StoredMarkupText;
        graphicalUiElement.AssignTextAndUpdateLayout(textRenderable, (textRenderable, graphicalUiElement, markup),
            static state => ApplyDisplayText(state.textRenderable, state.graphicalUiElement, state.markup));
    }

    /// <summary>
    /// Turns BBCode parsing of <paramref name="textRenderable"/> on or off and re-applies the text it shows under
    /// the new setting, laying the element out again as a Text assignment does. Text-input controls turn it off
    /// so the characters they edit are the characters drawn (#8329).
    /// </summary>
    public static void SetIsBbCodeEnabled(Text textRenderable, GraphicalUiElement graphicalUiElement, bool value)
    {
        if (textRenderable.IsBbCodeEnabled == value)
        {
            return;
        }

        // The markup as assigned: kept in StoredMarkupText while parsed, in RawText while literal.
        string? assignedText = textRenderable.StoredMarkupText ?? textRenderable.RawText;
        textRenderable.IsBbCodeEnabled = value;
        graphicalUiElement.AssignTextAndUpdateLayout(textRenderable, (textRenderable, graphicalUiElement, assignedText),
            static state => ApplyDisplayText(state.textRenderable, state.graphicalUiElement, state.assignedText));
    }

    // Public (not private) is deliberate: FlatRedBall's Glue tool generates FRB game projects'
    // TextRuntime.Generated.cs with a hardcoded direct call to
    // global::Gum.Wireframe.CustomSetPropertyOnRenderable.TrySetPropertyOnText(...) (and the same for
    // TextNoTranslate). Since FRB1 compiles this file as source (not a compiled DLL, via
    // GumCoreShared.projitems), narrowing this method breaks every FRB game's build with CS0117 even
    // though nothing in this repo calls it directly. See issue #3641.
    public static bool TrySetPropertyOnText(Text textRenderable, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        bool handled = false;

        // Null under FRB until Glue's generated TextRuntime implements ITextRuntime, so FRB writes the
        // renderable directly.
        var textRuntime = graphicalUiElement as TextRuntimeType;
#if FRB
        // FRB's font properties live on GraphicalUiElement itself (see FrbGraphicalUiElementFontExtensions).
        var fontTarget = graphicalUiElement;
#else
        var fontTarget = textRuntime;
#endif

        void ReactToFontValueChange()
        {
            // Through the element, which also lays out when the text's measured size changed.
            graphicalUiElement.UpdateToFontValues();

            handled = true;
        }

        if (propertyName == "Text" || propertyName == "TextNoTranslate")
        {
#if FRB
            // FRB has no TextRuntime to delegate to, so SetText remains the direct owner here.
            SetText(textRenderable, graphicalUiElement, propertyName, value);
#else
            // Runtime-type-first: delegate to TextRuntime.Text/SetTextNoTranslate, which own the
            // logic via the shared SetText helper. Matches the shape dispatcher's pattern (#3706).
            // Every current runtime (MonoGame, Raylib, Skia, Sokol) registers "Text" as a
            // TextRuntime via RegisterGueInstantiation, so textRuntime is non-null everywhere
            // except FRB (handled separately above via #if FRB). New Text functionality can
            // assume TextRuntime exists and skip FRB - FRB gets no new functionality unless
            // skipping it would break FRB outright. The else below is just a defensive fallback
            // for a registration gap, not a normal path.
            if (textRuntime != null)
            {
                if (propertyName == "Text")
                {
                    textRuntime.Text = value as string;
                }
                else
                {
                    textRuntime.SetTextNoTranslate(value as string);
                }
            }
            else
            {
                SetText(textRenderable, graphicalUiElement, propertyName, value);
            }
#endif
            handled = true;
        }
        else if (propertyName == "IsBbCodeEnabled")
        {
            SetIsBbCodeEnabled(textRenderable, graphicalUiElement, (bool)value);
            handled = true;
        }
        else if (propertyName == "LocalizeText")
        {
#if !FRB
            // No TextRuntime under FRB (see Guard symmetry in coder.md) - FRB gets no new
            // functionality here, so this is a no-op there rather than a compile error.
            if (textRuntime != null)
            {
                textRuntime.LocalizeText = (bool)value;
            }
#endif
            handled = true;
        }
        else if (propertyName == "Font Scale" || propertyName == "FontScale")
        {
            // The renderable branches below write the renderable directly when the element is not a
            // TextRuntime: always under FRB, and for a Text root with a non-Label Forms behavior,
            // which builds as a DefaultFromFile*Runtime (#8713).
            if (textRuntime != null) { textRuntime.FontScale = (float)value; } else
            {
                textRenderable.FontScale = (float)value;
                // we want to update if the text's size is based on its "children" (the letters it contains)
                if (graphicalUiElement.WidthUnits == DimensionUnitType.RelativeToChildren ||
                    // If height is relative to children, it could be in a stack
                    graphicalUiElement.HeightUnits == DimensionUnitType.RelativeToChildren)
                {
                    graphicalUiElement.UpdateLayout();
                }
            }
            handled = true;

        }
        else if (propertyName == "Font")
        {
#if RAYLIB
            if (value is Font font)
            {
                if (textRuntime != null)
                {
                    textRuntime.Typeface = font;
                }
                else
                {
                    textRenderable.Font = font;
                }
                handled = true;
            }
            else if (value is string fontString)
            {
                if (textRuntime != null)
                {
                    textRuntime.Font = fontString;
                }

                ReactToFontValueChange();
            }
#else
            if(fontTarget != null)
            {
                fontTarget.Font = (value as string)!;
            }

            ReactToFontValueChange();
#endif
        }
#if XNALIKE || RAYLIB
        else if (propertyName == nameof(fontTarget.UseCustomFont))
        {
            if (fontTarget != null)
            {
                fontTarget.UseCustomFont = (bool)value;
            }

            ReactToFontValueChange();
        }

        else if (propertyName == nameof(fontTarget.CustomFontFile))
        {
            if (fontTarget != null)
            {
                fontTarget.CustomFontFile = (string)value;
            }
            ReactToFontValueChange();

        }
#if USE_GUMCOMMON
        // "BitmapFont" is the pre-rename string kept for back-compat with any persisted/generated
        // code still calling SetProperty("BitmapFont", ...); the property itself is now Typeface.
        else if(propertyName == nameof(Gum.GueDeriving.TextRuntime.Typeface) || propertyName == "BitmapFont")
        {
            if (textRuntime != null) { textRuntime.Typeface = (BitmapFont)value; } else { textRenderable.BitmapFont = (BitmapFont)value; }
            handled = true;
        }
#elif RAYLIB
        // "CustomFont" is the pre-rename string kept for back-compat, mirroring the XNALIKE arm above.
        else if (propertyName == nameof(Gum.GueDeriving.TextRuntime.Typeface) || propertyName == "CustomFont")
        {
            if (textRuntime != null) { textRuntime.Typeface = (Font)value; } else { textRenderable.Font = (Font)value; }
            handled = true;
        }
#endif
#endif
        else if (propertyName == nameof(fontTarget.FontSize))
        {
            if (fontTarget != null)
            {
#if FRB
                fontTarget.FontSize = (int)value;
#else
                // A fractional FontSize carried by a reference arrives as a float.
                fontTarget.FontSize = Convert.ToSingle(value);
#endif
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(fontTarget.OutlineThickness))
        {
            if (fontTarget != null)
            {
                fontTarget.OutlineThickness = (int)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(fontTarget.IsItalic))
        {
            if (fontTarget != null)
            {
                fontTarget.IsItalic = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(fontTarget.IsBold))
        {
            if (fontTarget != null)
            {
                fontTarget.IsBold = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == "LineHeightMultiplier")
        {
            if (textRuntime != null) { textRuntime.LineHeightMultiplier = (float)value; }
            else if (textRenderable.LineHeightMultiplier != (float)value)
            {
                textRenderable.LineHeightMultiplier = (float)value;
                graphicalUiElement.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == "LetterSpacing")
        {
            if (textRuntime != null) { textRuntime.LetterSpacing = (float)value; }
            else if (textRenderable.LetterSpacing != (float)value)
            {
                textRenderable.LetterSpacing = (float)value;
                graphicalUiElement.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == nameof(fontTarget.UseFontSmoothing))
        {
            if (fontTarget != null)
            {
                fontTarget.UseFontSmoothing = (bool)value;
            }
            ReactToFontValueChange();
        }
#if !FRB
        // Dropshadow (issue #4005) only exists on Gum.GueDeriving.TextRuntime -- FRB's
        // GraphicalUiElement (the #if FRB textRuntime fallback above) has no such properties, so
        // these cases must stay out of the FRB build (see FrbGraphicalUiElementFontExtensions).
        else if (propertyName == nameof(textRuntime.HasDropshadow))
        {
            if (textRuntime != null)
            {
                textRuntime.HasDropshadow = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowOffsetX))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowOffsetX = (float)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowOffsetY))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowOffsetY = (float)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowBlur))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowBlur = (float)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowRed))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowRed = (int)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowGreen))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowGreen = (int)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowBlue))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowBlue = (int)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(textRuntime.DropshadowAlpha))
        {
            if (textRuntime != null)
            {
                textRuntime.DropshadowAlpha = (int)value;
            }
            ReactToFontValueChange();
        }
#endif
        else if (propertyName == nameof(Blend))
        {
#if FRB
            var valueAsGumBlend = (RenderingLibrary.Blend)value;
#else
            // Fully-qualified because this also compiles under RAYLIB, whose namespace here is
            // RaylibGum.Renderables, not nested under Gum.
            var valueAsGumBlend = (Gum.RenderingLibrary.Blend)value;
            if (textRuntime != null) { textRuntime.Blend = valueAsGumBlend; } else
#endif
#if RAYLIB && !FRB
            { textRenderable.Blend = valueAsGumBlend; }
#else
            { textRenderable.BlendState = valueAsGumBlend.ToBlendState(); }
#endif
            handled = true;
        }
        else if (propertyName == "Alpha")
        {
            if (textRuntime != null) { textRuntime.Alpha = (int)value; } else
            { textRenderable.Alpha = (int)value; }
            handled = true;
        }
        else if (propertyName == "Red")
        {
            if (textRuntime != null) { textRuntime.Red = (int)value; } else
            { textRenderable.Red = (int)value; }
            handled = true;
        }
        else if (propertyName == "Green")
        {
            if (textRuntime != null) { textRuntime.Green = (int)value; } else
            { textRenderable.Green = (int)value; }
            handled = true;
        }
        else if (propertyName == "Blue")
        {
            if (textRuntime != null) { textRuntime.Blue = (int)value; } else
            { textRenderable.Blue = (int)value; }
            handled = true;
        }
        else if (propertyName == "Color")
        {
#if RAYLIB && !FRB
            // Only System.Drawing.Color arrives from a loaded project on raylib.
            if (value is System.Drawing.Color drawingColor)
            {
                if (textRuntime != null) { textRuntime.Color = drawingColor.ToRaylib(); } else { textRenderable.Color = drawingColor.ToRaylib(); }
                handled = true;
            }
#else
            if (value is System.Drawing.Color drawingColor)
            {
#if !FRB
                // TextRuntime.Color is XNA-typed (unlike the renderable's System.Drawing Color).
                if (textRuntime != null) { textRuntime.Color = global::RenderingLibrary.Graphics.XNAExtensions.ToXNA(drawingColor); } else
#endif
                { textRenderable.Color = drawingColor; }
                handled = true;
            }
            else if (value is Microsoft.Xna.Framework.Color xnaColor)
            {
#if !FRB
                if (textRuntime != null) { textRuntime.Color = xnaColor; } else
#endif
                { textRenderable.Color = xnaColor.ToSystemDrawing(); }
                handled = true;
            }
#endif
        }

        else if (propertyName == "HorizontalAlignment")
        {
            if (textRuntime != null) { textRuntime.HorizontalAlignment = (HorizontalAlignment)value; } else
            { textRenderable.HorizontalAlignment = (HorizontalAlignment)value; }
            handled = true;
        }
        else if (propertyName == "VerticalAlignment")
        {
            if (textRuntime != null) { textRuntime.VerticalAlignment = (VerticalAlignment)value; } else
            { textRenderable.VerticalAlignment = (VerticalAlignment)value; }
            handled = true;
        }
        else if (propertyName == "MaxLettersToShow")
        {
            if (textRuntime != null) { textRuntime.MaxLettersToShow = (int?)value; } else
            { textRenderable.MaxLettersToShow = (int?)value; }
            handled = true;
        }
        else if (propertyName == "MaxNumberOfLines")
        {
            if (textRuntime != null) { textRuntime.MaxNumberOfLines = (int?)value; }
            else if (textRenderable.MaxNumberOfLines != (int?)value)
            {
                textRenderable.MaxNumberOfLines = (int?)value;
                graphicalUiElement.UpdateLayout();
            }
            handled = true;
        }

        else if (propertyName == nameof(TextOverflowHorizontalMode))
        {
            bool isEllipsis = (TextOverflowHorizontalMode)value == TextOverflowHorizontalMode.EllipsisLetter;
            if (textRuntime != null) { textRuntime.TextOverflowHorizontalMode = (TextOverflowHorizontalMode)value; }
            else if (textRenderable.IsTruncatingWithEllipsisOnLastLine != isEllipsis)
            {
                textRenderable.IsTruncatingWithEllipsisOnLastLine = isEllipsis;
                graphicalUiElement.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == nameof(TextOverflowVerticalMode))
        {
            graphicalUiElement.TextOverflowVerticalMode = (TextOverflowVerticalMode)value;
            graphicalUiElement.RefreshTextOverflowVerticalMode();
#if !FRB
            // The renderable keeps its own copy, which reflection used to write (#8615).
            textRenderable.TextOverflowVerticalMode = (TextOverflowVerticalMode)value;
            handled = true;
#endif
        }

        return handled;
    }

    // The eight font-resolution stacks (see BbCodeFontStacks, shared with FontReferenceCollector). Inline
    // [FontSize]/[IsBold]/etc. tags push their value on open and pop on close, so a run resolves to the font
    // implied by every tag currently open over it - the whole reason nested markup needs a stack rather
    // than a flat lookup. A [HasDropshadow] tag toggles just the on/off flag per run - offset/blur/color
    // stay whole-text (set via TextRuntime.Dropshadow*), the same split [OutlineThickness] uses against the
    // whole-text OutlineColor. See #3528.
    static BbCodeFontStacks fontStacks = new BbCodeFontStacks();

    // The base text's dropshadow offset/blur/color, snapshotted once per SetBbCodeText call (no BBCode
    // tag varies these mid-text - only on/off, via fontStacks.HasDropshadow above) and applied to every per-run
    // font resolved by GetAndCreateFontIfNecessary, matching the base-font path
    // (TextRuntime.CopyFontGenerationFieldsTo / GetFontCacheFileName). See #3625.
    static float currentDropshadowOffsetX;
    static float currentDropshadowOffsetY;
    static float currentDropshadowBlur;
    static byte currentDropshadowRed;
    static byte currentDropshadowGreen;
    static byte currentDropshadowBlue;
    static byte currentDropshadowAlpha;

    // Copies the current run's HasDropshadow (from the stack) and the snapshotted base-text
    // offset/blur/color (see the fields above) onto a per-run BmfcSave.
    static void ApplyCurrentDropshadowTo(BmfcSave bmfcSave)
    {
        bmfcSave.HasDropshadow = fontStacks.HasDropshadow.Peek();
        bmfcSave.DropshadowOffsetX = currentDropshadowOffsetX;
        bmfcSave.DropshadowOffsetY = currentDropshadowOffsetY;
        bmfcSave.DropshadowBlur = currentDropshadowBlur;
        bmfcSave.DropshadowRed = currentDropshadowRed;
        bmfcSave.DropshadowGreen = currentDropshadowGreen;
        bmfcSave.DropshadowBlue = currentDropshadowBlue;
        bmfcSave.DropshadowAlpha = currentDropshadowAlpha;
    }

    /// <summary>
    /// Builds the <see cref="BmfcSave"/> for an in-memory inline-run font creation inside
    /// <c>GetAndCreateFontIfNecessary</c>. Identical on every platform - only the created font's type
    /// (<c>BitmapFont</c> vs <c>Raylib_cs.Font</c>) and how it's cached differ, which stay #if-gated in
    /// the caller.
    /// </summary>
    static BmfcSave BuildInlineRunBmfcSave(
        float fontSize, int outlineThickness, bool useFontSmoothing, bool isItalic, bool isBold,
        string? fontFilePath, string fontName)
    {
        BmfcSave bmfcSave = new BmfcSave();
        bmfcSave.FontSize = fontSize;
        bmfcSave.OutlineThickness = outlineThickness;
        bmfcSave.UseSmoothing = useFontSmoothing;
        bmfcSave.IsItalic = isItalic;
        bmfcSave.IsBold = isBold;
        ApplyCurrentDropshadowTo(bmfcSave);
        ApplyFontCacheNaming(bmfcSave, fontFilePath);

        if (fontFilePath != null)
        {
            bmfcSave.FontFile = ResolveFontFilePath(fontFilePath);
            bmfcSave.FontName = System.IO.Path.GetFileNameWithoutExtension(fontFilePath);
        }
        else
        {
            bmfcSave.FontName = fontName;
        }

        var gumProject = ObjectFinder.Self.GumProjectSave;
        ApplyProjectFontRanges(bmfcSave, gumProject, fontFilePath ?? fontName);
        bmfcSave.SpacingHorizontal = gumProject?.FontSpacingHorizontal ?? 1;
        bmfcSave.SpacingVertical = gumProject?.FontSpacingVertical ?? 1;

        return bmfcSave;
    }

    /// <summary>
    /// Builds the <see cref="BmfcSave"/> for a family-name/CustomFontFile font sync - shared by
    /// <c>GetOrCreateBakedFont</c> (both its in-memory and disk/FontService branches) and its Raylib
    /// mirror inside <c>ApplyFontVariables</c>. Identical on every platform: copies
    /// <paramref name="textRuntime"/>'s font generation fields (size, outline, bold, italic,
    /// dropshadow - via <c>CopyFontGenerationFieldsTo</c>) plus the current project's font
    /// ranges/spacing.
    /// </summary>
    /// <remarks>
    /// Same dual signature as <c>GetOrCreateBakedFont</c>: under FRB, <c>CopyFontGenerationFieldsTo</c>
    /// is the FRB-only extension method on <see cref="GraphicalUiElement"/> (FRB has no TextRuntime);
    /// everywhere else it's an instance method on <see cref="Gum.GueDeriving.TextRuntime"/> itself, so
    /// the parameter must stay typed as TextRuntime there or overload resolution fails to find it.
    /// </remarks>
#if FRB
    internal static BmfcSave BuildFontSyncBmfcSave(GraphicalUiElement textRuntime, string? fontFilePath)
#else
    internal static BmfcSave BuildFontSyncBmfcSave(Gum.GueDeriving.TextRuntime textRuntime, string? fontFilePath)
#endif
    {
        BmfcSave bmfcSave = new BmfcSave();
        textRuntime.CopyFontGenerationFieldsTo(
            bmfcSave, fontFilePath != null ? ResolveFontFilePath(fontFilePath) : null);
        ApplyFontCacheNaming(bmfcSave, fontFilePath);

        var gumProject = ObjectFinder.Self.GumProjectSave;
        ApplyProjectFontRanges(bmfcSave, gumProject, fontFilePath ?? bmfcSave.FontName);
        bmfcSave.SpacingHorizontal = gumProject?.FontSpacingHorizontal ?? 1;
        bmfcSave.SpacingVertical = gumProject?.FontSpacingVertical ?? 1;

        return bmfcSave;
    }

    static List<(TagInfo Tag, bool IsOpening)> allTags = new List<(TagInfo Tag, bool IsOpening)>();

    private static string CanonicalTagName(string name) => BbCodeFontStacks.CanonicalTagName(name);

    /// <summary>
    /// Expands every <c>[state=Name]</c> tag into the allowlisted variables of the named state and resolves
    /// design token values (see <see cref="BbCodeFontStacks.ExpandTags"/>). States are looked up via
    /// <see cref="GraphicalUiElementExtensions.TryGetStateByName"/> - the same States-then-Categories
    /// resolution <see cref="GraphicalUiElement.ApplyState(string)"/> uses, so a state defined in the
    /// Gum tool's States tab, inside a categorized state, or added in code all resolve identically.
    /// </summary>
    private static List<FoundTag> ExpandTags(List<FoundTag> results, GraphicalUiElement graphicalUiElement) =>
        BbCodeFontStacks.ExpandTags(results, name =>
            graphicalUiElement.TryGetStateByName(name, out Gum.DataTypes.Variables.StateSave? state) ? state : null);

    /// <summary>
    /// Parses BBCode markup, assigns the tag-stripped text to <see cref="Text.RawText"/>, and populates
    /// <see cref="Text.InlineVariables"/> with the per-run styling the renderer applies: Color / Red /
    /// Green / Blue and FontScale runs in the loop below, plus the resolved-font runs for the font family
    /// tags (Font / FontSize / OutlineThickness / IsBold / IsItalic / HasDropshadow) produced by
    /// <see cref="ApplyFontVariables"/> using the same stack model on every platform. A <c>[Custom]</c> tag's
    /// per-letter callback is applied identically on every platform: it produces one
    /// <see cref="ParameterizedLetterCustomizationCall"/> InlineVariable per character, which each
    /// platform's Text renderer resolves and applies at draw time (#3640). A <c>[state=Name]</c> tag is
    /// expanded by <see cref="ExpandTags"/> into the allowlisted subset of that state's variables
    /// BEFORE either loop below runs, so it needs no dedicated handling here - the expanded entries just
    /// look like any other literal nested tag. Token values and <c>[Typography]</c> expand the same way.
    /// </summary>
    private static void SetBbCodeText(Text asText, GraphicalUiElement graphicalUiElement, string bbcode)
    {
        // The rendering/wrapping code ignores '\r', so normalize CRLF to LF before computing indexes.
        // Parsing and stripping from the same normalized string keeps InlineVariable indexes aligned
        // with the RawText the renderer sees.
        // [Glyph=...] tags become their character first so every other tag's indexes are computed
        // against the final text.
        var normalized = BbCodeParser.ReplaceGlyphTags(bbcode.Replace("\r\n", "\n"));

        var results = BbCodeParser.Parse(normalized, Tags);
        var strippedText = BbCodeParser.RemoveTags(normalized, results);

        asText.SetRawTextBeforeRuns(strippedText);
#if !FRB
        // Kept as parsed (before ExpandTags) so TextRuntime.GetTagAtIndex can find a tag by its range.
        asText.ParsedBbCodeTags = results;
#endif

        try
        {
            AddInlineVariables(asText, graphicalUiElement, results, strippedText);
        }
        finally
        {
            // Wrapped and measured once, after the runs exist, so line breaks (#3520, #3532) and the reported size
            // (#3481) account for a run's real size. Also when a run's font throws, so the lines show the new text.
            asText.UpdateWrappedText();
            asText.UpdatePreRenderDimensions();
        }

        RememberBbCodeParse(asText, graphicalUiElement, bbcode);
    }

    private static void AddInlineVariables(Text asText, GraphicalUiElement graphicalUiElement, List<FoundTag> results, string strippedText)
    {
        // Must happen after RemoveTags (see ExpandStateTags) - expanded entries are for value
        // application only, not text stripping.
        var expandedResults = ExpandTags(results, graphicalUiElement);

        // Color / Red / Green / Blue / FontScale runs don't use the font-resolution stacks, so they are
        // emitted regardless of whether the owning element is a TextRuntime.
        foreach (var item in expandedResults)
        {
            object? castedValue = item.Open.Argument;
            var shouldApply = false;
            string canonicalName = CanonicalTagName(item.Name);
            switch (canonicalName)
            {
                case "Red":
                case "Green":
                case "Blue":
                case "Alpha":
                    // A missing or non-numeric argument (e.g. [Red] or [Red=abc]) leaves the run uncolored.
                    if (byte.TryParse(item.Open.Argument, out byte parsedByte))
                    {
                        castedValue = parsedByte;
                        shouldApply = true;
                    }
                    break;
                case "Color":
                    {
                        // An unrecognized value (a misspelled name, [Color=]) leaves the run in the base color.
                        System.Drawing.Color? parsedColor = BbCodeFontStacks.ParseColor(item.Open.Argument);
                        if (parsedColor.HasValue)
                        {
                            castedValue = parsedColor.Value;
                            shouldApply = true;
                        }
                    }
                    break;
                case "FontScale":
                    {
                        if (float.TryParse(item.Open.Argument, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                        {
                            castedValue = parsed;
                            shouldApply = true;
                        }
                    }
                    break;
                case "Custom":
                    if(castedValue is string functionName)
                    {
                        var startStripped = item.Open.StartStrippedIndex;

                        var substring = strippedText.Substring(startStripped, item.Close.StartStrippedIndex - startStripped);


                        // this function needs to be called on every letter:
                        for (int i = 0; i < substring.Length; i++)
                        {
                            var call = new ParameterizedLetterCustomizationCall
                            {
                                FunctionName = functionName,
                                CharacterIndex = startStripped + i,
                                TextBlock = substring
                            };
                            // we probably need to check and add variables only as needed
                            var inlineVariable = new InlineVariable
                            {
                                CharacterCount = 1,
                                StartIndex = startStripped + i,
                                VariableName = "Custom",
                                Value = call
                            };

                            asText.InlineVariables.Add(inlineVariable);
                        }
                    }

                    // we apply the inline ourselves
                    shouldApply = false;
                    break;
                default:
                    {
                        // A built-in effect ([Wave], [Rainbow], ...) rides the per-letter [Custom] path, which every
                        // renderer evaluates on each draw, with the effect in place of a named function.
                        BbCodeTextEffect? effect = BbCodeTextEffect.Create(canonicalName, item.Open.Argument);
                        if (effect != null)
                        {
                            int startStripped = item.Open.StartStrippedIndex;
                            int length = item.Close.StartStrippedIndex - startStripped;
                            effect.SpanStart = startStripped;
                            string substring = strippedText.Substring(startStripped, length);
                            for (int i = 0; i < length; i++)
                            {
                                asText.InlineVariables.Add(new InlineVariable
                                {
                                    CharacterCount = 1,
                                    StartIndex = startStripped + i,
                                    VariableName = "Custom",
                                    Value = new ParameterizedLetterCustomizationCall
                                    {
                                        BuiltInEffect = effect,
                                        CharacterIndex = startStripped + i,
                                        TextBlock = substring
                                    }
                                });
                            }
                        }
                    }
                    break;
                    // Font / FontSize / OutlineThickness / IsBold / IsItalic / HasDropshadow family swaps
                    // are handled below in ApplyFontVariables (stack model), not here.
            }

            if (shouldApply)
            {
                asText.InlineVariables.Add(new InlineVariable
                {
                    CharacterCount = item.Close.StartStrippedIndex - item.Open.StartStrippedIndex,
                    StartIndex = item.Open.StartStrippedIndex,
                    VariableName = canonicalName,
                    // shouldApply is only set alongside a parsed value.
                    Value = castedValue!
                });
            }
        }

#if FRB
        var textRuntime = graphicalUiElement;
#else
        var textRuntime = graphicalUiElement as Gum.GueDeriving.TextRuntime;
#endif

        // Per-run font resolution requires the eight stacks to be seeded from a TextRuntime's base font
        // values. A Text owned by a non-TextRuntime GraphicalUiElement has no such values, so we neither seed
        // nor resolve here - otherwise ApplyFontVariables would peek/pop unseeded (stale or empty) stacks,
        // giving a wrong font or an InvalidOperationException. One guard covers seeding and resolution; the
        // text is still wrapped/measured below regardless. (Under #if FRB, textRuntime == graphicalUiElement,
        // never null, so this guard is always-true and FRB behavior is unchanged - a pure structural move.)
        if (textRuntime != null)
        {
            string? baseFontName;
            if (textRuntime.UseCustomFont)
            {
                baseFontName = textRuntime.CustomFontFile;
                if (baseFontName?.EndsWith(".fnt") == true)
                {
                    baseFontName = baseFontName.Substring(0, baseFontName.Length - ".fnt".Length);
                }
            }
            else
            {
                baseFontName = textRuntime.Font;
            }

#if FRB
            // FRB's GraphicalUiElement has no dropshadow font properties (see the FRB extension
            // methods below), so per-run resolution never applies a dropshadow there either.
            bool baseHasDropshadow = false;
            currentDropshadowOffsetX = 0f;
            currentDropshadowOffsetY = 0f;
            currentDropshadowBlur = 0f;
            currentDropshadowRed = 0;
            currentDropshadowGreen = 0;
            currentDropshadowBlue = 0;
            currentDropshadowAlpha = 0;
#else
            bool baseHasDropshadow = textRuntime.HasDropshadow;
            currentDropshadowOffsetX = textRuntime.DropshadowOffsetX;
            currentDropshadowOffsetY = textRuntime.DropshadowOffsetY;
            currentDropshadowBlur = textRuntime.DropshadowBlur;
            currentDropshadowRed = (byte)textRuntime.DropshadowRed;
            currentDropshadowGreen = (byte)textRuntime.DropshadowGreen;
            currentDropshadowBlue = (byte)textRuntime.DropshadowBlue;
            currentDropshadowAlpha = (byte)textRuntime.DropshadowAlpha;
#endif

            fontStacks.Seed(baseFontName, textRuntime.FontSize, textRuntime.OutlineThickness,
                textRuntime.UseFontSmoothing, textRuntime.IsItalic, textRuntime.IsBold,
                textRuntime.UseCustomFont, baseHasDropshadow);

            ApplyFontVariables(asText, textRuntime, expandedResults);
        }
    }

    /// <summary>
    /// Resolves the Font / FontSize / OutlineThickness / IsBold / IsItalic / HasDropshadow BBCode tags into per-run
    /// resolved-font (<c>"BitmapFont"</c>) inline variables using a stack model: each open tag pushes its
    /// value and each close tag pops it, so a run resolves to the font implied by every tag open over it.
    /// The push/pop/sort/character-count loop is identical on every platform; only the font-CREATION body
    /// (<c>GetAndCreateFontIfNecessary</c>) is platform-specific, since Raylib produces a
    /// <c>Raylib_cs.Font</c> (or, with no creator, falls back to scaling the base atlas) while the
    /// XNA-family backends produce a <c>BitmapFont</c>.
    /// </summary>
    private static void ApplyFontVariables(Text asText, GraphicalUiElement textRuntime, List<FoundTag> results)
    {
        BbCodeFontStacks.FillInTextOrder(results, allTags);

        InlineVariable? lastFontInlineVariable = null;
        // Every BBCode push (open tag) and pop (close tag) below calls
        // GetAndCreateFontIfNecessary. The pop case re-asks for a font that was
        // already resolved on the matching push — caching is intentionally NOT
        // this method's job. LoaderManager handles cache hits on the second
        // lookup, so the cost of asking twice is the cache check, not a full
        // font generation. Do not add caching here; if a generation path is
        // slow on cache hits, fix it in the underlying loader.
        foreach (var (tag, isOpening) in allTags)
        {
            // The run's value: a resolved Raylib_cs.Font (crisp), or - for a [FontSize] tag with no font
            // creator wired - the raw pixel size as a float (ResolveRunFont then scales the base atlas).
            object? castedValue = null;
            float globalFontScaleInFont = 1;
            string convertedName = "BitmapFont"; // shared historical run-marker name (see ResolvedFont note).
            if (fontStacks.Apply(tag.Name, tag.Argument, isOpening, out bool pushed))
            {
                castedValue = GetAndCreateFontIfNecessary(out globalFontScaleInFont);
#if RAYLIB
                if (CanonicalTagName(tag.Name) == "FontSize")
                {
                    // Platform-necessary Raylib fallback: with no font creator wired, no crisp font can be
                    // rasterized at the requested size, so store the raw pixel size as a float and let the
                    // renderer scale the base atlas to it (a blurry-but-correct approximation). The XNA
                    // path never needs this - it can new BitmapFont(...) at any size.
                    // The close tag must end that run too (#6468): back to the enclosing [FontSize] when
                    // one is still open, else 0, which means "back to the base font" and which Text does
                    // not treat as a size run. Without it the open run would stretch to the end of the text.
                    castedValue ??= pushed ? fontStacks.FontSize.Peek()
                        : fontStacks.FontSize.Count > 1 ? fontStacks.FontSize.Peek() : 0f;
                }
#endif
            }

            if (castedValue != null)
            {
                if (lastFontInlineVariable != null)
                {
                    lastFontInlineVariable.CharacterCount = tag.StartStrippedIndex - lastFontInlineVariable.StartIndex;
                }

                var inlineVariable = new InlineVariable
                {
                    StartIndex = tag.StartStrippedIndex,
                    VariableName = convertedName,
                    Value = castedValue,
                    GlobalFontScaleInFont = globalFontScaleInFont
                };

                asText.InlineVariables.Add(inlineVariable);
#if XNALIKE
                asText.HasNewFontRuns = true;
#endif

                lastFontInlineVariable = inlineVariable;
            }
        }

        // Close off the last font run so it extends to the end of the text.
        if (lastFontInlineVariable != null)
        {
            lastFontInlineVariable.CharacterCount = (asText.RawText?.Length ?? 0) - lastFontInlineVariable.StartIndex;
        }

        // Creates (or returns a cached) resolved font for the current stack state. Only the font-CREATION
        // body is platform-specific; everything above is shared on every platform. Returns null when no
        // creator is available or creation fails - the caller then leaves the range at the base font (no
        // run) or, for a [FontSize] tag, falls back to scaling the base atlas (Raylib only). The Raylib body
        // preserves the Dispose-then-AddDisposable cache-heal from the former TryGetOrCreateFontAtSize.
        // The run's size is multiplied by the part of GlobalFontScale the base font holds, as FontSize is; when that
        // size cannot be made the run gets its plain size and globalFontScaleInFont is 1.
        ResolvedFont? GetAndCreateFontIfNecessary(out float globalFontScaleInFont)
        {
            globalFontScaleInFont = 1;
            // A TextRuntime with no Font or CustomFontFile (e.g. AssignFontInConstructor = false) has no
            // family to resolve a run font from, so the range stays at the base font.
            string? currentFontName = fontStacks.FontName.Peek();
            if (string.IsNullOrEmpty(currentFontName))
            {
                return null;
            }

#if !RAYLIB
#if XNALIKE && !FRB
            if (asText.GlobalFontScaleInFont != 1 && !fontStacks.UseCustomFont.Peek()
                && GetOrCreateScaledFont((Gum.GueDeriving.TextRuntime)textRuntime, BuildCurrentRunBmfcSave(currentFontName),
                    asText.GlobalFontScaleInFont) is BitmapFont scaledFont)
            {
                if (FontService != null)
                {
                    // The project still needs the file of the font the tag asks for.
                    GetOrCreateUnscaledFont(currentFontName);
                }
                globalFontScaleInFont = asText.GlobalFontScaleInFont;
                return scaledFont;
            }
#endif
            return GetOrCreateUnscaledFont(currentFontName);
#else
            // Raylib can only produce a crisp font for the current stack state via a wired IRaylibFontCreator
            // (it cannot `new BitmapFont(file)` the way the XNA path does). The Raylib path always uses the
            // FontCache key/creator - it does not branch on fontStacks.UseCustomFont (matching the pre-#3624
            // behavior, where custom fonts were not re-generated per inline run).
            if (InMemoryFontCreator == null || fontStacks.FontSize.Peek() <= 0)
            {
                return null;
            }

            if (asText.GlobalFontScaleInFont != 1 && GetOrCreateRunFont(currentFontName, asText.GlobalFontScaleInFont) is Raylib_cs.Font scaledFont)
            {
                globalFontScaleInFont = asText.GlobalFontScaleInFont;
                return scaledFont;
            }
            return GetOrCreateRunFont(currentFontName, globalFontScale: 1);
#endif
        }

        BmfcSave BuildCurrentRunBmfcSave(string fontName) => BuildInlineRunBmfcSave(
            fontStacks.FontSize.Peek(), fontStacks.OutlineThickness.Peek(), fontStacks.UseFontSmoothing.Peek(),
            fontStacks.IsItalic.Peek(), fontStacks.IsBold.Peek(), BmfcSave.IsFontFilePath(fontName) ? fontName : null, fontName);

#if !RAYLIB
        BitmapFont? GetOrCreateUnscaledFont(string currentFontName)
        {
            var fontFileName = GetFontFileName(currentFontName);

            var font = global::RenderingLibrary.Content.LoaderManager.Self.GetDisposable(fontFileName) as BitmapFont;

#if XNALIKE && !FRB
            if (font != null && Gum.GueDeriving.TextRuntime.IsBakedOnDemand(font))
            {
                ((Gum.GueDeriving.TextRuntime)textRuntime).GrowSharedFont(font, BuildCurrentRunBmfcSave(currentFontName));
            }
#endif

            if (font == null)
            {
                font = GetFontDisposable(fontFileName);
            }

            // no cache, does it need to be created?
            if (font == null)
            {
                // Try in-memory font creation first (no disk I/O)
                if (InMemoryFontCreator != null)
                {
                    try
                    {
                        font = InMemoryFontCreator.TryCreateFont(BuildCurrentRunBmfcSave(currentFontName));
                        if (font != null)
                        {
                            // #3530: Replace so re-adding an already-occupied key heals it instead of throwing.
                            global::RenderingLibrary.Content.LoaderManager.Self.AddDisposable(fontFileName, font,
                                global::RenderingLibrary.Content.LoaderManager.ExistingContentBehavior.Replace);
                        }
                    }
                    catch (Exception ex)
                    {
                        // Fall through to disk-based path, but surface the failure instead of leaving it
                        // completely silent (previously: catch { } with zero diagnostics anywhere - #4464).
                        RaisePropertyAssignmentError(
                            $"Error creating in-memory font '{currentFontName}' via {InMemoryFontCreator.GetType().Name}:\n{ex}");
                    }
                }

                // Fall back to disk-based font creation
                if (font == null)
                {
                    // this could be a custom font, so let's see if it exists:

                    string fileName = String.Empty;
                    bool isFontBeingGenerated = false;
                    if (ToolsUtilities.FileManager.FileExists(fontFileName))
                    {
                        fileName = fontFileName;
                    }
#if !FRB
                    else if (FontService != null)
                    {
                        fileName = FontService.AbsoluteFontCacheFolder +
                            ToolsUtilities.FileManager.RemovePath(fontFileName);
                    }

                    if (FontService != null && !ToolsUtilities.FileManager.FileExists(fileName))
                    {
                        // user could have typed anything in there, so who knows if this will succeed. Therefore, try/catch:
                        try
                        {
                            // BBCode inline font creation: when BBCode tags like [FontSize=24] reference a font
                            // that doesn't exist, create it on demand. This parallels the font creation in
                            // UpdateToFontValues — both use FontService.CreateFontIfNecessary with the same pattern.
                            isFontBeingGenerated = FontService.CreateFontIfNecessary(BuildCurrentRunBmfcSave(currentFontName)) == FontFileStatus.Generating;
                        }
                        catch (Exception ex)
                        {
                            // Fall through to the default font, but surface the failure instead of
                            // swallowing it (#4732).
                            RaisePropertyAssignmentError(
                                $"Error generating font '{currentFontName}' via {FontService.GetType().Name}:\n{ex}");
                        }
                    }
#endif

                    if (isFontBeingGenerated)
                    {
                        // #4799: another request is still writing this font's files. Use the default
                        // font for now without caching it under this key, so the next resolution
                        // loads the finished files instead of the placeholder.
                        font = Text.DefaultBitmapFont;
                    }
                    else
                    {
                        if (ToolsUtilities.FileManager.FileExists(fileName))
                        {
                            font = new BitmapFont(fileName);
                        }
                        else
                        {
                            // This can happen when closing tags are encountered at the end of a font. If no font exists, we can just go to the default
                            font = Text.DefaultBitmapFont;
                        }
                        // #3530: Replace so re-adding an already-occupied key heals it instead of throwing.
                        // No default font loaded yet means nothing to cache.
                        if (font != null)
                        {
                            global::RenderingLibrary.Content.LoaderManager.Self.AddDisposable(fontFileName, font,
                                global::RenderingLibrary.Content.LoaderManager.ExistingContentBehavior.Replace);
                        }
                    }
                }
            }

            if (font != null && font != Text.DefaultBitmapFont && !fontStacks.UseCustomFont.Peek()
                && ResolvedFontSources is { } sources && !sources.TryGetValue(font, out _))
            {
                sources.Add(font, BuildCurrentRunBmfcSave(currentFontName));
            }

            return font;
        }
#else
        Raylib_cs.Font? GetOrCreateRunFont(string fontName, float globalFontScale)
        {
            var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

            try
            {
                BmfcSave? scaledFont = globalFontScale == 1 ? null
                    : BuildCurrentRunBmfcSave(fontName).AtSize(fontStacks.FontSize.Peek() * globalFontScale);
                string fontCacheName = scaledFont?.FontCacheFileName ?? GetCurrentRunFontCacheFileName(fontName);
                string fullFileName = ToolsUtilities.FileManager.Standardize(fontCacheName, preserveCase: true, makeAbsolute: true);

                // Reuse an already-generated font (its Raylib_cs.Font wraps an unmanaged GPU texture, so
                // regenerating every layout would leak VRAM). Mirrors the base-font cache check.
                if (loaderManager.GetDisposable(fullFileName) is ManagedFont cachedManagedFont
                    && cachedManagedFont.Font.BaseSize != 0)
                {
                    return cachedManagedFont.Font;
                }

                Raylib_cs.Font? createdFont = InMemoryFontCreator!.TryCreateFont(scaledFont ?? BuildCurrentRunBmfcSave(fontName));
                if (createdFont.HasValue && createdFont.Value.BaseSize != 0)
                {
                    // Dispose first so a poisoned empty slot (see the base path) can't make AddDisposable
                    // throw; then cache under the same FontCache key the base-font path uses so a base text
                    // and an inline run at the same size/style share one atlas.
                    loaderManager.Dispose(fullFileName);
                    loaderManager.AddDisposable(fullFileName, new ManagedFont(createdFont.Value));
                    return createdFont.Value;
                }
            }
            catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
            {
                // Fall through to null - the caller uses the base font / base-atlas scale fallback -
                // but surface the failure instead of leaving it completely silent.
                RaisePropertyAssignmentError(
                    $"Error creating in-memory font '{fontName}' via {InMemoryFontCreator!.GetType().Name}:\n{ex}");
            }

            return null;
        }
#endif

        string GetCurrentRunFontCacheFileName(string fontName) => BmfcSave.GetFontCacheFileNameFor(
            fontStacks.FontSize.Peek(),
            fontName,
            fontStacks.OutlineThickness.Peek(),
            fontStacks.UseFontSmoothing.Peek(),
            fontStacks.IsItalic.Peek(),
            fontStacks.IsBold.Peek(),
            BmfcSave.IsFontFilePath(fontName) ? fontName : null,
            fontStacks.HasDropshadow.Peek(),
            currentDropshadowOffsetX,
            currentDropshadowOffsetY,
            currentDropshadowBlur,
            currentDropshadowRed,
            currentDropshadowGreen,
            currentDropshadowBlue,
            currentDropshadowAlpha,
            ProjectHashesFontCacheNames);

#if !RAYLIB
        string GetFontFileName(string fontName)
        {
            string fontFileNameName;
            if (fontStacks.UseCustomFont.Peek())
            {
                fontFileNameName = fontName + ".fnt";
            }
            else
            {
                fontFileNameName = GetCurrentRunFontCacheFileName(fontName);
            }

            var fullFileName = ToolsUtilities.FileManager.RemoveDotDotSlash(ToolsUtilities.FileManager.Standardize(fontFileNameName, preserveCase: true, makeAbsolute: true));
            return fullFileName;
        }
#endif
    }

    /// <summary>
    /// Whether the loaded project names font cache files with a hash of the font file's path (#6007).
    /// </summary>
    internal static bool ProjectHashesFontCacheNames =>
        ObjectFinder.Self.GumProjectSave?.UsesPathHashedFontCacheNames == true;

    /// <summary>
    /// Names <paramref name="bmfcSave"/>'s cache file the way the loaded project does (#6007): with a
    /// hash of the font file's path from <c>GumxVersions.FontCachePathHash</c> on, without it below
    /// that. <paramref name="fontFilePathAsReferenced"/> is the path as the Text typed it, because
    /// <see cref="BmfcSave.FontFile"/> is usually already resolved to an absolute path by then and the
    /// lookup of the baked .fnt uses the typed one.
    /// </summary>
    internal static void ApplyFontCacheNaming(BmfcSave bmfcSave, string? fontFilePathAsReferenced)
    {
        bmfcSave.IncludePathHashInCacheName = ProjectHashesFontCacheNames;
        bmfcSave.FontFileAsReferenced = fontFilePathAsReferenced;
    }

    /// <summary>
    /// Sets <paramref name="bmfcSave"/>'s ranges from the project: the entry for <paramref name="fontIdentity"/>
    /// (a system family name, or the font file path as typed), else the project-wide range, else the
    /// default ranges when no project is loaded.
    /// </summary>
    private static void ApplyProjectFontRanges(BmfcSave bmfcSave, GumProjectSave? gumProject, string? fontIdentity)
    {
        bool isFontSpecific = false;
        bmfcSave.Ranges = gumProject?.GetFontRanges(fontIdentity, out isFontSpecific) ?? BmfcSave.GetEffectiveDefaultRanges();
        bmfcSave.RangesAreFontSpecific = isFontSpecific;
    }

    /// <summary>
    /// Resolves a font file path (from a <c>[Font=path]</c> tag, or a code-set CustomFontFile/Font
    /// path) to an absolute path. Font generators (bmfont.exe/KernSmith) resolve relative paths
    /// against their own working directory, not the project directory, so relative paths must be
    /// made absolute here. Mirrors the XNA-side method of the same name.
    /// </summary>
    private static string ResolveFontFilePath(string fontFilePath)
    {
        if (System.IO.Path.IsPathRooted(fontFilePath))
        {
            return fontFilePath;
        }

        // A project built in code and never loaded from or saved to disk has no FullFileName, so
        // there is no project directory to resolve against -- treat it like no project at all.
        // FileManager.GetDirectory throws on null, and the FontService branch of GetOrCreateBakedFont
        // swallows that, silently skipping font generation.
        var gumProject = ObjectFinder.Self.GumProjectSave;
        if (!string.IsNullOrEmpty(gumProject?.FullFileName))
        {
            string projectDir = ToolsUtilities.FileManager.GetDirectory(gumProject.FullFileName);
            return System.IO.Path.GetFullPath(System.IO.Path.Combine(projectDir, fontFilePath));
        }

        // #3703: no .gumx project loaded (code-only games) -- fall back to FileManager.RelativeDirectory,
        // matching the documented CustomFontFile contract ("relative to FileManager.RelativeDirectory,
        // which is the Content folder for code-only projects, or the folder containing the .gumx
        // project"). Previously this branch returned the path unresolved, so KernSmith/bmfont.exe
        // received a relative path that resolved against the process's working directory instead --
        // which may not be the exe's own directory.
        return ToolsUtilities.FileManager.Standardize(fontFilePath, preserveCase: true, makeAbsolute: true);
    }

    /// <summary>
    /// The canonical set of recognized BbCode tag names. Forwarder to the GumCommon-side
    /// <see cref="BbCodeParser.KnownTags"/> so the Raylib and MonoGame paths recognize an identical tag set
    /// (and a tag added to <see cref="BbCodeParser.KnownTags"/> is picked up here automatically). Kept as a
    /// public member so existing callers referencing <c>CustomSetPropertyOnRenderable.Tags</c> still compile.
    /// </summary>
    public static HashSet<string> Tags => BbCodeParser.KnownTags;

    // #4563: signatures (GetOrCreateBakedFont's `fullFileName` cache key) for which every resolution
    // tier has already failed. Checked up front so a repeated request for the identical signature
    // short-circuits instead of re-running the in-memory-creator/FontService/disk cascade -- which can
    // be slow to fail (e.g. a rasterizer backend unsupported on the current platform). This can't be
    // folded into LoaderManager's own font cache: a `null` GetDisposable result there is indistinguishable
    // from "never attempted", and Text.DefaultBitmapFont -- the fallback a naive fix might cache instead
    // -- is itself null on most real hosts (SystemManagers/LoaderManager only populate it when the
    // default font is a .fnt bitmap font, not the far more common SpriteFont/"hudFont" default).
    private static readonly HashSet<string> _knownUnresolvableFontKeys = new();

    // Tests clear it between cases, so whether a font error is reported doesn't depend on which test asked first.
    internal static void ClearKnownUnresolvableFonts() => _knownUnresolvableFontKeys.Clear();

    // Disk probes GetOrCreateBakedFont makes for a font file. Tests and benchmarks read it to see what a font
    // request costs in file checks.
    internal static int FontFileExistsProbeCount;

    private static bool FontFileExists(string fullFileName)
    {
        FontFileExistsProbeCount++;
        return ToolsUtilities.FileManager.FileExists(fullFileName);
    }

    // True while every tier has failed for this signature and its file is still missing. The font may have been
    // generated since (the tool saves the project before it writes the .fnt, and hot reload copies it in later), so
    // a file that exists now gets a fresh attempt.
    private static bool IsKnownUnresolvable(string fullFileName, string? key = null)
    {
        key ??= fullFileName;
        if (!_knownUnresolvableFontKeys.Contains(key))
        {
            return false;
        }

        if (!FontFileExists(fullFileName))
        {
            return true;
        }

        _knownUnresolvableFontKeys.Remove(key);
        return false;
    }

#if !RAYLIB

    /// <summary>
    /// What each font this class resolves was made from, so font oversampling and the tool's canvas, which sets its
    /// own table, can make the same font at another size. Null records nothing. Custom .fnt files and the default
    /// font a missing font falls back to have no entry.
    /// </summary>
    internal static System.Runtime.CompilerServices.ConditionalWeakTable<BitmapFont, BmfcSave>? ResolvedFontSources = new();

#if XNALIKE && !FRB
    /// <summary>
    /// Makes a font for <c>GlobalFontScale</c> in memory in a host whose <see cref="FontService"/> writes fonts into the
    /// project, where a size no element asks for must not appear. The tool's canvas sets it. Returns null when it cannot
    /// make the font, after reporting that.
    /// </summary>
    internal static Func<BmfcSave, BitmapFont?>? ScaledFontMaker;

    /// <summary>
    /// The font <paramref name="normalFont"/> describes at its size times <c>GlobalFontScale</c>, as a text of that
    /// FontSize would get. Null when the scale changes nothing or no such font can be found; the text then stretches
    /// its normal font. <see cref="FontService"/> is not asked, since it would write the font into the project.
    /// </summary>
    private static BitmapFont? GetOrCreateScaledFont(Gum.GueDeriving.TextRuntime textRuntime, BmfcSave normalFont, float globalFontScale)
    {
        if (globalFontScale == 1 || normalFont.FontSize * globalFontScale < 1)
        {
            return null;
        }

        BmfcSave scaledFont = normalFont.AtSize(normalFont.FontSize * globalFontScale);
        string fullFileName = ToolsUtilities.FileManager.Standardize(scaledFont.FontCacheFileName, preserveCase: true, makeAbsolute: true);
        // A font that exists only in memory must not make the tool believe the project has the file.
        string cacheKey = FontService == null ? fullFileName : fullFileName + "|GlobalFontScale";

        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;
        if (loaderManager.GetDisposable(cacheKey) is BitmapFont cachedFont && !HasDisposedTexture(cachedFont))
        {
            textRuntime.GrowSharedFont(cachedFont, scaledFont);
            return cachedFont;
        }

        BitmapFont? font = null;
#if !KNI
        if (!FontFileExists(fullFileName))
#endif
        {
            font = GetFontDisposable(scaledFont.FontCacheFileName);
        }
        if (font == null)
        {
            HashSet<int>? onDemandRanges = Gum.GueDeriving.TextRuntime.BakesNativeFontOnDemand
                ? new HashSet<int>(BmfcSave.ParseCharRanges(scaledFont.Ranges)) : null;
            font = textRuntime.CreateOversampledFont(scaledFont.Clone(), onDemandRanges) ?? ScaledFontMaker?.Invoke(scaledFont);
            if (font == null)
            {
                return null;
            }
            loaderManager.AddDisposable(cacheKey, font, global::RenderingLibrary.Content.LoaderManager.ExistingContentBehavior.Replace);
        }
        if (ResolvedFontSources is { } sources && !sources.TryGetValue(font, out _))
        {
            sources.Add(font, scaledFont);
        }
        return font;
    }
#endif

    /// <summary>
    /// The font of a text's own font properties at the current <c>GlobalFontScale</c>.
    /// <paramref name="globalFontScaleInFont"/> is the scale its size holds, 1 when it has to be stretched.
    /// </summary>
#if FRB
    private static BitmapFont? GetOrCreateBakedFont(GraphicalUiElement textRuntime,
#else
    private static BitmapFont? GetOrCreateBakedFont(Gum.GueDeriving.TextRuntime textRuntime,
#endif
        global::RenderingLibrary.Content.LoaderManager loaderManager, string? fontFilePath, out float globalFontScaleInFont)
    {
        globalFontScaleInFont = 1;
#if XNALIKE && !FRB
        float globalFontScale = SystemManagers.GlobalFontScale;
        if (globalFontScale != 1
            && GetOrCreateScaledFont(textRuntime, BuildFontSyncBmfcSave(textRuntime, fontFilePath), globalFontScale) is BitmapFont scaledFont)
        {
            if (FontService != null)
            {
                // The project still needs the file of the font the text asks for.
                GetOrCreateBakedFont(textRuntime, loaderManager, fontFilePath);
            }
            globalFontScaleInFont = globalFontScale;
            return scaledFont;
        }
#endif
        return GetOrCreateBakedFont(textRuntime, loaderManager, fontFilePath);
    }

    /// <summary>
    /// Resolves (loading/generating as needed) a <see cref="BitmapFont"/> for <paramref name="fontFilePath"/>
    /// (a .ttf/.otf source, or null to resolve by family name) combined with <paramref name="textRuntime"/>'s
    /// other font properties (size, outline, bold, italic, dropshadow). Shared by the family-name/Font path
    /// and the CustomFontFile-as-.ttf/.otf path (#3703) so both bake through the same
    /// cache/embedded-resource/InMemoryFontCreator/FontService/disk cascade.
    /// </summary>
#if FRB
    // FRB doesn't yet have a TextRuntime, so we have to do this:
    private static BitmapFont? GetOrCreateBakedFont(GraphicalUiElement textRuntime,
        global::RenderingLibrary.Content.LoaderManager loaderManager, string? fontFilePath)
#else
    private static BitmapFont? GetOrCreateBakedFont(Gum.GueDeriving.TextRuntime textRuntime,
        global::RenderingLibrary.Content.LoaderManager loaderManager, string? fontFilePath)
#endif
    {
        BitmapFont? font = null;

        string fontName = textRuntime.GetFontCacheFileName(fontFilePath);

        string fullFileName = ToolsUtilities.FileManager.Standardize(fontName, preserveCase: true, makeAbsolute: true);

        if (IsKnownUnresolvable(fullFileName))
        {
            return null;
        }

        // Issue #4665: BitmapFont's "-shadow.fnt" sibling probe is opt-in (see
        // BitmapFont.EnsureShadowChecked doc / the checkForShadowSibling constructor parameter) so it
        // never runs for a font nobody configured with a dropshadow. Safe to key purely off
        // HasDropshadow here (rather than deferring): GetFontCacheFileName already bakes dropshadow
        // into fullFileName (a "_ds{blur}" suffix), so a dropshadow and non-dropshadow request for the
        // same base font are never the same cache entry/BitmapFont instance to begin with.
#if FRB
        // FRB doesn't compile TextRuntime (GueDeriving), so there is no HasDropshadow to read here --
        // textRuntime is the bare GraphicalUiElement param above.
        bool wantsDropshadow = false;
#else
        bool wantsDropshadow = textRuntime.HasDropshadow;
#endif

        font = loaderManager.GetDisposable(fullFileName) as BitmapFont;

        // Attempt to load from Embedded Resource, unless the project has its own font file for these
        // properties (#7604): the embedded fonts are Latin-1 only, so they would hide a generated font
        // that holds more glyphs. The disk load below picks the project's file up. The file check runs
        // only when the cache missed, because only then can the embedded font be picked.
        if (fontName != null && font == null)
        {
#if KNI
            // KNI may run in a browser without File.Exists, so the embedded font keeps precedence there.
            bool projectHasFontFile = false;
#else
            bool projectHasFontFile = FontFileExists(fullFileName);
#endif
            if (!projectHasFontFile)
            {
                font = GetFontDisposable(fontName);
            }
        }

        // Try in-memory font creation first (no disk I/O)
        if (font == null && InMemoryFontCreator != null)
        {
            try
            {
                BmfcSave bmfcSave = BuildFontSyncBmfcSave(textRuntime, fontFilePath);
#if XNALIKE && !FRB
                // While oversampling, this font mostly only measures; see TextRuntime.BakesNativeFontOnDemand.
                font = Gum.GueDeriving.TextRuntime.BakesNativeFontOnDemand
                    ? textRuntime.TryCreateOnDemandFont(InMemoryFontCreator, bmfcSave, new HashSet<int>(BmfcSave.ParseCharRanges(bmfcSave.Ranges)))
                    : InMemoryFontCreator.TryCreateFont(bmfcSave);
#else
                font = InMemoryFontCreator.TryCreateFont(bmfcSave);
#endif
                if (font != null)
                {
                    loaderManager.AddDisposable(fullFileName, font);
                }
            }
            catch (Exception ex)
            {
                // Fall through to disk-based path, but surface the failure instead of leaving it
                // completely silent (previously: catch { } with zero diagnostics anywhere - #4464).
                RaisePropertyAssignmentError(
                    $"Error creating in-memory font '{fontName}' via {InMemoryFontCreator.GetType().Name}:\n{ex}");
            }
        }

#if !FRB
        // Disk-based font creation: ask FontService to generate .fnt/.png files,
        // then load from disk. This is the fallback when no InMemoryFontCreator
        // is available or when in-memory creation fails.
        if (font == null && FontService != null)
        {
            try
            {
                BmfcSave bmfcSave = BuildFontSyncBmfcSave(textRuntime, fontFilePath);

                if (FontService.CreateFontIfNecessary(bmfcSave) == FontFileStatus.Generating)
                {
                    // #4799: another request is still writing this font's files. Neither the
                    // placeholder that would load now nor an "unresolvable" mark may be cached, or
                    // the text stays wrong after generation finishes; the caller falls back to the
                    // default font and asks again on its next resolution.
                    return null;
                }
            }
            catch (Exception ex)
            {
                // Font creation can fail for many reasons (invalid font name, missing bmfont.exe, etc.)
                // Fall through to the disk load attempt or default font fallback, but surface the
                // failure -- previously a bare catch { } left only the generic "nothing resolved"
                // message below, which blames the wrong tier (#4732).
                RaisePropertyAssignmentError(
                    $"Error generating font '{fontName}' via {FontService.GetType().Name}:\n{ex}");
            }
        }
#endif

        if (font == null || font.Texture?.IsDisposed == true)
        {
#if KNI
                try
                {
                    // this could be running in browser where we don't have File.Exists, so JUST DO IT
                    font = new BitmapFont(fullFileName, checkForShadowSibling: wantsDropshadow);

                    loaderManager.AddDisposable(fullFileName, font);
                }
                catch
                {
                    // font doesn't exist, carry on...
                }
#else
            // so normally we would just let the content loader check if the file exists but since we're not going to
            // use the content loader for BitmapFont, we're going to protect this with a file.exists.
            if (FontFileExists(fullFileName))
            {
                // kill the old font:
                if(font?.Texture?.IsDisposed == true)
                {
                    loaderManager.Dispose(fullFileName);
                }

                try
                {
                    font = new BitmapFont(fullFileName, checkForShadowSibling: wantsDropshadow);
                    loaderManager.AddDisposable(fullFileName, font);
                }
                catch (System.Text.DecoderFallbackException exception)
                {
                    throw new Exception($"Error trying to load font from file {fullFileName}:\n" + exception, exception);
                }
            }
#endif
        }

        // FRB may dispose fonts, so let's check:

#if FULL_DIAGNOSTICS
        if (font != null && HasDisposedTexture(font))
        {
            throw new InvalidOperationException("The returned font has a disposed texture");
        }
#endif

        // Surface it once NOTHING resolved a usable font (embedded resource, in-memory creator, disk
        // FontService generation, and a pre-existing disk file all failed) -- regardless of whether an
        // InMemoryFontCreator was even wired. A host that never wires InMemoryFontCreator/FontService at
        // all (e.g. gumcli's screenshot pipeline, or any runtime with no KernSmith/bmfont integration
        // configured) used to fall back to the default font with zero diagnostics anywhere - #4553.
        if (font == null)
        {
            RaisePropertyAssignmentError(
                $"No usable font could be resolved for '{fontName}' (in-memory creator, disk cache, and font service all failed) - falling back to the default font.");

            // #4563: remember this signature is unresolvable so a repeated request (e.g. every other
            // Text-bearing control sharing a broken/unsupported font) short-circuits at the
            // top-of-function check above instead of re-running the whole cascade.
            _knownUnresolvableFontKeys.Add(fullFileName);
        }
        else if (ResolvedFontSources is { } sources && !sources.TryGetValue(font, out _))
        {
            sources.Add(font, BuildFontSyncBmfcSave(textRuntime, fontFilePath));
        }

        return font;
    }

    /// <summary>
    /// Whether any of <paramref name="font"/>'s texture pages has been disposed, which happens when another system
    /// owns the textures (such as FlatRedBall).
    /// </summary>
    internal static bool HasDisposedTexture(BitmapFont font)
    {
        Texture2D?[] textures = font.Textures;
        for (int i = 0; i < textures.Length; i++)
        {
            if (textures[i]?.IsDisposed == true)
            {
                return true;
            }
        }
        return false;
    }
#endif

#if RAYLIB
    /// <summary>
    /// Resolves (loading/generating as needed) a <see cref="Raylib_cs.Font"/> for <paramref name="fontFilePath"/>
    /// (a .ttf source, or null to resolve by family name) combined with <paramref name="textRuntime"/>'s
    /// other font properties (size, outline, bold, italic, dropshadow). Mirrors the XNALIKE side's
    /// <c>GetOrCreateBakedFont</c> (BitmapFont) cascade -- shared by the family-name/Font path and the
    /// CustomFontFile-as-.ttf path (#4558) so both bake through the same cache/InMemoryFontCreator/disk
    /// cascade, and so <c>UseAutomaticFontGrowth</c> can track either identity.
    /// </summary>
    private static Raylib_cs.Font GetOrCreateBakedFont(Gum.GueDeriving.TextRuntime textRuntime,
        global::RenderingLibrary.Content.LoaderManager loaderManager, string? fallbackFontFamily, string? fontFilePath,
        out float globalFontScaleInFont)
    {
        float globalFontScale = SystemManagers.GlobalFontScale;
        if (globalFontScale != 1 && textRuntime.FontSize * globalFontScale >= 1)
        {
            globalFontScaleInFont = globalFontScale;
            Raylib_cs.Font scaledFont = GetOrCreateBakedFont(textRuntime, loaderManager, fallbackFontFamily, fontFilePath, globalFontScale);
            if (scaledFont.BaseSize != 0)
            {
                return scaledFont;
            }
        }
        globalFontScaleInFont = 1;
        return GetOrCreateBakedFont(textRuntime, loaderManager, fallbackFontFamily, fontFilePath, globalFontScale: 1);
    }

    // The font at FontSize times globalFontScale, or an empty one when nothing supplies it.
    private static Raylib_cs.Font GetOrCreateBakedFont(Gum.GueDeriving.TextRuntime textRuntime,
        global::RenderingLibrary.Content.LoaderManager loaderManager, string? fallbackFontFamily, string? fontFilePath, float globalFontScale)
    {
        BmfcSave? scaledFont = globalFontScale == 1 ? null
            : BuildFontSyncBmfcSave(textRuntime, fontFilePath).AtSize(textRuntime.FontSize * globalFontScale);
        string fontName = scaledFont?.FontCacheFileName ?? textRuntime.GetFontCacheFileName(fontFilePath);
        string fullFileName = ToolsUtilities.FileManager.Standardize(fontName, preserveCase: true, makeAbsolute: true);

        // Cache hit: reuse the already-generated/loaded font rather than regenerating. A Raylib_cs.Font
        // wraps an unmanaged GPU texture, so regenerating on every font property change would leak VRAM
        // (the previous texture is never reclaimed).
        //
        // Only short-circuit on a USABLE cached font (BaseSize != 0). When no FontCache .fnt exists on
        // disk and no stream hook supplies it, the loader caches an empty default(Font) (BaseSize 0)
        // under this key (ContentLoader.LoadFont). Without this guard the early-return would hand that
        // empty font to every text after the first instead of falling through to the disk / system-font
        // fallback below.
        //
        // A font the native TTF fallback loaded is reused only while no creator is wired; once one is, the
        // creator's font replaces it, as it replaces an empty placeholder.
        if (loaderManager.GetDisposable(fullFileName) is ManagedFont cachedManagedFont
            && cachedManagedFont.Font.BaseSize != 0
            && !(cachedManagedFont is NativeFallbackManagedFont && InMemoryFontCreator != null))
        {
            return cachedManagedFont.Font;
        }

        // #4563: every Text sharing a font nothing resolves skips the cascade (and its report) after the first.
        // A scaled size is marked apart, because a text that asks for that size itself has more fallbacks.
        string unresolvableKey = scaledFont == null ? fullFileName : fullFileName + "|GlobalFontScale";
        if (IsKnownUnresolvable(fullFileName, unresolvableKey))
        {
            return default;
        }

        // In-memory font creation (no disk I/O). BuildFontSyncBmfcSave is shared with the XNALIKE
        // path's GetOrCreateBakedFont; only the created-font type (Raylib_cs.Font vs BitmapFont) and how
        // it is cached are necessarily platform-gated. Null/failure falls through to the disk/system-font
        // path below.
        if (InMemoryFontCreator != null)
        {
            try
            {
                BmfcSave bmfcSave = scaledFont ?? BuildFontSyncBmfcSave(textRuntime, fontFilePath);

                Raylib_cs.Font? createdFont = InMemoryFontCreator.TryCreateFont(bmfcSave);
                if (createdFont.HasValue && createdFont.Value.BaseSize != 0)
                {
                    // Heal a poisoned cache slot: the disk-fallback path below can legitimately cache an
                    // empty (BaseSize 0) placeholder under this exact key when no FontCache .fnt exists on
                    // disk (see the cache-hit guard above) -- e.g. when a font is requested before
                    // InMemoryFontCreator gets wired up. AddDisposable's default
                    // ExistingContentBehavior.ThrowException would throw on that occupied slot; left
                    // unguarded, the caller's catch swallows it and the newly created (working) font --
                    // and its GPU texture -- is discarded, forever re-triggering this (expensive)
                    // rasterization on every subsequent request. Dispose the old entry first (a no-op if
                    // nothing is cached) so the slot is free.
                    loaderManager.Dispose(fullFileName);
                    loaderManager.AddDisposable(fullFileName, new ManagedFont(createdFont.Value));
                    return createdFont.Value;
                }
            }
            catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
            {
                // Fall through to the disk / system-font path, but surface the failure - previously
                // silent, leaving Raylib's default font on screen with no indication the in-memory
                // creator failed.
                RaisePropertyAssignmentError(
                    $"Error creating in-memory font '{fontName}' via {InMemoryFontCreator.GetType().Name}:\n{ex}");
            }
        }

        var fontFromGum = loaderManager.LoadContent<Raylib_cs.Font>(fullFileName);
        // Font can be null when only CustomFontFile is set; there is then no family to fall back to.
        if (fontFromGum.BaseSize == 0 && fallbackFontFamily != null)
        {
            fontFromGum = LoadNativeFallbackFont(textRuntime, loaderManager, fullFileName, fallbackFontFamily, scaledFont);
        }
        // A wired InMemoryFontCreator declining (returning null) is a documented, normal signal --
        // IRaylibFontCreator.TryCreateFont falls through to disk/system-font on purpose, and that
        // fallback succeeding here is not a failure worth reporting. Only surface it once NOTHING
        // resolved a usable font -- regardless of whether an InMemoryFontCreator was even wired, so a
        // host that never wires one at all (e.g. no KernSmith integration configured) isn't silent
        // either - #4553.
        if (fontFromGum.BaseSize == 0)
        {
            if (scaledFont == null)
            {
                RaisePropertyAssignmentError(
                    $"No usable font could be resolved for '{fontName}' (in-memory creator, disk cache, and system font all failed) - falling back to raylib's default font.");
            }
            else if (InMemoryFontCreator != null)
            {
                RaisePropertyAssignmentError($"No font could be found for '{fontName}' - stretching the font of the normal size.");
            }
            _knownUnresolvableFontKeys.Add(unresolvableKey);
        }

        return fontFromGum;
    }

    /// <summary>
    /// Loads <paramref name="fontFamily"/> (a family name or font file path) natively at the Text's FontSize and
    /// caches it under <paramref name="cacheKey"/>, which carries the size, so each size gets its own atlas and
    /// is disposed through <see cref="ManagedFont"/> (#6591). A system family loads its bold/italic cut, as on
    /// Skia (#6620). A custom content loader is asked first and its
    /// font is used as it returns it; a name no font file matches still goes through
    /// <see cref="global::RenderingLibrary.Content.LoaderManager.LoadContent{T}"/>. With <paramref name="scaledFont"/>,
    /// the font for another GlobalFontScale, only a font of its exact size counts.
    /// </summary>
    private static Raylib_cs.Font LoadNativeFallbackFont(Gum.GueDeriving.TextRuntime textRuntime,
        global::RenderingLibrary.Content.LoaderManager loaderManager, string cacheKey, string fontFamily, BmfcSave? scaledFont = null)
    {
        if (loaderManager.ContentLoader is not global::RenderingLibrary.Content.ContentLoader)
        {
            if (scaledFont != null)
            {
                return default;
            }
            Raylib_cs.Font customFont = loaderManager.LoadContent<Raylib_cs.Font>(fontFamily);
            if (customFont.BaseSize != 0)
            {
                return customFont;
            }
        }

        int fontSize = System.Math.Max(1, (int)System.MathF.Round(scaledFont?.FontSize ?? textRuntime.FontSize));
        Raylib_cs.Font? nativeFont = global::RenderingLibrary.Content.ContentLoader.TryLoadTtfFont(
            fontFamily, fontSize, textRuntime.IsBold, textRuntime.IsItalic);
        if (nativeFont == null)
        {
            return scaledFont != null ? default : loaderManager.LoadContent<Raylib_cs.Font>(fontFamily);
        }

        // The slot may hold the empty placeholder cached when no FontCache .fnt was found under this key.
        loaderManager.Dispose(cacheKey);
        loaderManager.AddDisposable(cacheKey, new NativeFallbackManagedFont(nativeFont.Value));
        // A plain TTF atlas has no outline; Text draws one from this (#6639). A thickness of 0 clears a stale entry.
        global::RenderingLibrary.RaylibFontOutlineRegistry.Register(nativeFont.Value.Texture.Id, scaledFont?.OutlineThickness ?? textRuntime.OutlineThickness);
        return nativeFont.Value;
    }
#endif

    public static void UpdateToFontValues(IText text, GraphicalUiElement graphicalUiElement)
    {
        // Resolve the font against the service the element belongs to, not whichever is current (#6066).
        using global::Gum.GumContext.DefaultScope defaultScope = global::Gum.GumContext.EnterDefault(global::Gum.GumContext.OwnerOf(graphicalUiElement));
        UpdateToFontValuesInContext(text, graphicalUiElement);
    }

    private static void UpdateToFontValuesInContext(IText text, GraphicalUiElement graphicalUiElement)
    {
        // The XNA-like and raylib font loader, wired to GraphicalUiElement.UpdateFontFromProperties.
        // Both the direct setters and the string path reach it through
        // GraphicalUiElement.UpdateToFontValues, which defers while layout is suspended (#4567) and
        // lays out afterward. The check below keeps a direct call deferring the same way.
        if (GraphicalUiElement.IsAllLayoutSuspended || graphicalUiElement.IsLayoutSuspended)
        {
            graphicalUiElement.IsFontDirty = true;
            return;
        }

        // Skip entirely (no IsFontDirty flag, no auto-flush) -- the tool clears this flag and
        // re-invokes SetProperty with the final value on the full commit, which is what actually
        // performs the (single) real generation. See GraphicalUiElement.SuppressFontRegeneration.
        if (GraphicalUiElement.SuppressFontRegeneration)
        {
            return;
        }

        var asText = (Text)text;

#if !RAYLIB
        // Residual properties could exist on a Text instance, so we need to
        // tolerate a missing item and not crash.

#if FRB
        // FRB doesn't yet have a TextRuntime, so we have to do this:
        var textRuntime = graphicalUiElement;
#else
        var textRuntime = graphicalUiElement as Gum.GueDeriving.TextRuntime;

        // A font property being re-resolved (through either this string path or the direct
        // TextRuntime property setters, which funnel back into this same method via the
        // UpdateFontFromProperties delegate -- see the gum-property-assignment skill) means
        // whatever automatic font oversampling (issue #4317) was in effect is stale: it compensated
        // for the OLD FontSize's raster, not the new font this method is about to assign. Reset here,
        // the single point both paths converge on, so a Font/FontSize change never leaves an old
        // compensation ratio applied to a newly-resolved font -- which would otherwise render at the
        // wrong size until the next zoom change happened to trigger a fresh regeneration. Guarded by
        // textRuntime != null below (a bare Text renderable with no owning TextRuntime never has
        // oversampling applied to begin with).
#endif
        if (text == null || textRuntime == null)
        {
            return;
        }

#if XNALIKE && !FRB
        // This file also compiles (unchanged) for SilkNetGum (SKIA), which has no oversampling
        // machinery at all -- so this must stay XNALIKE-gated even though it's already inside the
        // non-FRB branch above. RaylibGum (via the namespace-swapped #else branch below) has its own
        // equivalent reset (issue #4330, Raylib parity for #4317). FRB is excluded too: an FRB build
        // that also defines XNALIKE would otherwise see textRuntime typed as the plain
        // GraphicalUiElement from the #if FRB branch above (no TextRuntime type available there yet),
        // not TextRuntime.
        if (asText.OversampleCompensationScale != 1f)
        {
            asText.OversampleCompensationScale = 1f;
        }
        textRuntime.ResetAutomaticOversamplingState();
#endif

        BitmapFont? font = null;
        float globalFontScaleInFont = 1;

        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

        if (textRuntime.UseCustomFont)
        {
            // #3670/#3703: a .ttf CustomFontFile routes through the same bake cascade as
            // Font-as-path (below) rather than the .fnt-only BitmapFont load — CustomFontFile
            // previously silently no-op'd on TTF paths since BitmapFont only parses .fnt.
            // BmfcSave.ResolveTtfSourcePath is the single shared "is this a font file" decision
            // every backend's font-loading path uses (also called from Skia's GumFontMapper).
            string? customTtfPath = BmfcSave.ResolveTtfSourcePath(
                useCustomFont: true, textRuntime.CustomFontFile, textRuntime.Font);

            if (customTtfPath != null)
            {
                font = GetOrCreateBakedFont(textRuntime, loaderManager, customTtfPath, out globalFontScaleInFont);
            }
            else if (!string.IsNullOrEmpty(textRuntime.CustomFontFile))
            {
                // Keyed by the absolute path (which includes the project folder) so two projects that
                // both use a relative name like Fonts/MyFont.fnt do not share one cache entry.
                string customFontCacheKey = ToolsUtilities.FileManager.Standardize(
                    textRuntime.CustomFontFile, preserveCase: true, makeAbsolute: true);
                font = loaderManager.GetDisposable(customFontCacheKey) as BitmapFont;
                if (font == null)
                {
#if KNI
                        try
                        {
                            // this could be running in browser where we don't have File.Exists, so JUST DO IT
                            font = new BitmapFont(textRuntime.CustomFontFile);
                            loaderManager.AddDisposable(customFontCacheKey, font);
                        }
                        catch
                        {
                            // font doesn't exist, carry on...
                        }
#else
                    // so normally we would just let the content loader check if the file exists but since we're not going to
                    // use the content loader for BitmapFont, we're going to protect this with a file.exists.
                    if (ToolsUtilities.FileManager.FileExists(textRuntime.CustomFontFile))
                    {
                        try
                        {
                            font = new BitmapFont(textRuntime.CustomFontFile);
                            loaderManager.AddDisposable(customFontCacheKey, font);

                        }
                        catch(System.Text.DecoderFallbackException exception)
                        {
                            throw new Exception($"Error trying to load font from file {textRuntime.CustomFontFile}:\n" + exception, exception);
                        }
                    }
#endif
                }
                else if (HasDisposedTexture(font))
                {
                    // The BitmapFont is cached by Gum, but the underlying Texture2D might be managed by something else (like FRB).
                    // This means that the Texture can be disposed without the BitmapFont being disposed. If this is the case we should
                    // ask the underlying system for a new .png, but we can keep the same BitmapFont since that should stay the same and
                    // .fnt parsing can be the slow part for large fonts.
                    font.ReAssignTextures();
                }
            }


        }
        else
        {
            if (textRuntime.FontSize > 0 && !string.IsNullOrEmpty(textRuntime.Font))
            {
                string? fontFilePath = BmfcSave.ResolveTtfSourcePath(
                    useCustomFont: false, customFontFile: null, textRuntime.Font);
                font = GetOrCreateBakedFont(textRuntime, loaderManager, fontFilePath, out globalFontScaleInFont);
            }
        }

        var fontToSet = font ?? Text.DefaultBitmapFont;

        // No layout here: GraphicalUiElement.UpdateToFontValues, the only caller, lays out when
        // the measured size changed.
        asText.AssignResolvedFont(fontToSet, globalFontScaleInFont);
#else
        var textRuntime = graphicalUiElement as TextRuntime;

        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

        if(textRuntime != null)
        {
            // A font property being re-resolved means whatever automatic font oversampling (issue
            // #4330, Raylib parity for #4317) was in effect is stale: it compensated for the OLD
            // FontSize's raster, not the new font this method is about to assign. Reset here, the
            // single point both the direct-property-setter and string/state paths converge on, so a
            // Font/FontSize change never leaves a stale compensation ratio applied to a newly-resolved
            // font. Mirrors the XNALIKE branch above.
            if (asText.OversampleCompensationScale != 1f)
            {
                asText.OversampleCompensationScale = 1f;
            }
            textRuntime.ResetAutomaticOversamplingState();

            // The font family and size are authoritative on the TextRuntime — both the direct
            // property setters and the string/state path write them there. Sync them onto the
            // renderable so its font-based fallbacks (and rendering) stay correct. This subsumes
            // what the former HandleUpdateFontValues stub did, but also actually loads the font.
            asText.FontFamily = textRuntime.Font;
            // Skip the size sync when unchanged: the setter recomputes line height (a native text
            // measure), and on the double-call string path the second pass would otherwise repeat it.
            if (asText.FontSize != textRuntime.FontSize)
            {
                asText.FontSize = textRuntime.FontSize;
            }

            // #3703: guard against a null/empty CustomFontFile -- UseCustomFont can be (and, per
            // the sample demo, commonly is) set to true before CustomFontFile is assigned, and
            // FileManager.Standardize(null, ...) throws ArgumentException rather than returning
            // gracefully. Mirrors the XNA-like branch's !string.IsNullOrEmpty(CustomFontFile) guard.
            if (textRuntime.UseCustomFont == true && !string.IsNullOrEmpty(textRuntime.CustomFontFile))
            {
                // #4558: a .ttf CustomFontFile routes through the same bake cascade (cache/
                // InMemoryFontCreator/disk, via GetOrCreateBakedFont below) as Font-as-path uses,
                // instead of loading natively via LoaderManager.LoadContent -- otherwise
                // UseAutomaticFontGrowth has no InMemoryFontCreator-tracked identity to grow. Mirrors
                // the XNALIKE branch's #3670/#3703 CustomFontFile-as-.ttf handling.
                string? customTtfPath = BmfcSave.ResolveTtfSourcePath(
                    useCustomFont: true, textRuntime.CustomFontFile, textRuntime.Font);

                if (customTtfPath != null)
                {
                    var bakedFont = GetOrCreateBakedFont(textRuntime, loaderManager, asText.FontFamily, customTtfPath, out float globalFontScaleInFont);
                    asText.AssignResolvedFont(bakedFont, globalFontScaleInFont);
                }
                else
                {
                    // A non-.ttf CustomFontFile (e.g. an already-baked format raylib can't grow): load
                    // it natively, same as before this fix. UseAutomaticFontGrowth doesn't apply here
                    // since there's no InMemoryFontCreator-tracked identity for it.
                    string fullFileName = ToolsUtilities.FileManager.Standardize(
                        textRuntime.CustomFontFile, preserveCase: true, makeAbsolute: true);

                    var fontFromGum = loaderManager.LoadContent<Raylib_cs.Font>(fullFileName);
                    if (fontFromGum.BaseSize == 0 && asText.FontFamily != null)
                    {
                        string familyCacheKey = ToolsUtilities.FileManager.Standardize(
                            textRuntime.GetFontCacheFileName(null), preserveCase: true, makeAbsolute: true);
                        fontFromGum = LoadNativeFallbackFont(textRuntime, loaderManager, familyCacheKey, asText.FontFamily);
                    }
                    asText.AssignResolvedFont(fontFromGum, 1);
                }
            }
            else
            {
                if (textRuntime.FontSize > 0 && !string.IsNullOrEmpty(textRuntime.Font))
                {
                    // Same "which property is a font file" decision the XNA-like branch makes, so a
                    // Font value that points at a .ttf/.otf rasterizes from that file instead of
                    // being looked up as a system family name (#4515).
                    string? fontFilePath = BmfcSave.ResolveTtfSourcePath(
                        useCustomFont: false, customFontFile: null, textRuntime.Font);

                    var bakedFont = GetOrCreateBakedFont(textRuntime, loaderManager, asText.FontFamily, fontFilePath, out float globalFontScaleInFont);
                    asText.AssignResolvedFont(bakedFont, globalFontScaleInFont);
                }
            }
        }
#endif

        // Re-parse BBCode segments so they pick up the new base font values. Without this, only the
        // non-tagged text updates; segments after BBCode tags retain old font properties because their
        // InlineVariables still reference the previous resolved font.
        if (!string.IsNullOrEmpty(asText.StoredMarkupText))
        {
            asText.InlineVariables.Clear();
            SetBbCodeText(asText, graphicalUiElement, asText.StoredMarkupText);
        }
    }

#if !RAYLIB
    private static BitmapFont? GetFontDisposable(string fontName)
    {
#if KNI
        string prefix = "KniGum";
#elif FNA
        string prefix = "FnaGum";
#else
        string prefix = "MonoGameGum.Content";
#endif

        string fontFilenameOnly = Path.GetFileName(fontName);
        string embeddedFontName = $"EmbeddedResource.{prefix}.{fontFilenameOnly}";
        return global::RenderingLibrary.Content.LoaderManager.Self.GetDisposable(embeddedFontName) as BitmapFont;
    }
#endif

    #endregion

#if !RAYLIB
    private static bool TrySetPropertyOnLineRectangle(IRenderableIpso mContainedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        bool handled = false;

        if (propertyName == "Alpha")
        {
            ((LineRectangle)mContainedObjectAsIpso).Alpha = (int)value;
            handled = true;
        }

        else if (propertyName == "Red")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineRectangle)mContainedObjectAsIpso).Color;
            color = color.WithRed((byte)valueAsInt);

            ((LineRectangle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Green")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineRectangle)mContainedObjectAsIpso).Color;
            color = color.WithGreen((byte)valueAsInt);

            ((LineRectangle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Blue")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineRectangle)mContainedObjectAsIpso).Color;
            color = color.WithBlue((byte)valueAsInt);

            ((LineRectangle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }
        else if (propertyName == "Color")
        {
            //var valueAsColor = (Color)value;
            //((LineRectangle)mContainedObjectAsIpso).Color = valueAsColor;
            var lineRectangle = (LineRectangle) mContainedObjectAsIpso;
            //var valueAsColor = (Color)value;
            if (value is System.Drawing.Color drawingColor)
            {
                lineRectangle.Color = drawingColor;
            }
            else if (value is Microsoft.Xna.Framework.Color xnaColor)
            {
                lineRectangle.Color = xnaColor.ToSystemDrawing();

            }

            handled = true;
        }
        else if(propertyName == "IsRenderTarget")
        {
            ((LineRectangle)mContainedObjectAsIpso).IsRenderTarget = value as bool? ?? false;
            handled = true;
        }
        else if (propertyName == "SourceShaderFile")
        {
            // The Gum editor backs Containers with a LineRectangle, so the render-target
            // post-process shader resolves onto the LineRectangle's IRenderTargetRenderable slot
            // (the runtime's InvisibleRenderable path does the same in TrySetPropertyOnContainer).
            AssignSourceShaderFileOnContainer((LineRectangle)mContainedObjectAsIpso, graphicalUiElement, value as string);
            handled = true;
        }
        else if (propertyName == "ShaderParameters")
        {
            AssignShaderParametersOnContainer((LineRectangle)mContainedObjectAsIpso, graphicalUiElement, value as string);
            handled = true;
        }
        else
        {
            // A saved shader parameter variable such as Outline_Thickness (#7010).
            handled = ShaderParameterVariables.TrySetVariable((LineRectangle)mContainedObjectAsIpso, propertyName, value);
        }

        return handled;
    }
#endif

#if !RAYLIB
    private static bool TrySetPropertyOnLineCircle(IRenderableIpso mContainedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        bool handled = false;

        if (propertyName == "Alpha")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineCircle)mContainedObjectAsIpso).Color;
            color = color.WithAlpha((byte)valueAsInt);

            ((LineCircle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Red")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineCircle)mContainedObjectAsIpso).Color;
            color = color.WithRed((byte)valueAsInt);

            ((LineCircle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Green")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineCircle)mContainedObjectAsIpso).Color;
            color = color.WithGreen((byte)valueAsInt);

            ((LineCircle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Blue")
        {
            int valueAsInt = (int)value;

            var color =
                ((LineCircle)mContainedObjectAsIpso).Color;
            color = color.WithBlue((byte)valueAsInt);

            ((LineCircle)mContainedObjectAsIpso).Color = color;
            handled = true;
        }

        else if (propertyName == "Color")
        {
            if(value is System.Drawing.Color drawingColor)
            {
                ((LineCircle)mContainedObjectAsIpso).Color = drawingColor;
            }
            else if(value is Microsoft.Xna.Framework.Color xnaColor)
            {
                ((LineCircle)mContainedObjectAsIpso).Color = xnaColor.ToSystemDrawing();
            }
            handled = true;
        }

        else if (propertyName == "Radius")
        {
            var valueAsFloat = (float)value;
            ((LineCircle)mContainedObjectAsIpso).Width = 2 * valueAsFloat;
            ((LineCircle)mContainedObjectAsIpso).Height = 2 * valueAsFloat;
            ((LineCircle)mContainedObjectAsIpso).Radius = valueAsFloat;
            graphicalUiElement.Width = 2 * valueAsFloat;
            graphicalUiElement.Height = 2 * valueAsFloat;
        }

        return handled;
    }
#endif

#if !RAYLIB
    private static bool TrySetPropertyOnLinePolygon(IRenderableIpso mContainedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        bool handled = false;

        var polygonRuntime = graphicalUiElement as PolygonRuntimeType;

        if (propertyName == "Alpha")
        {
            int valueAsInt = (int)value;

            if (polygonRuntime != null)
            {
                polygonRuntime.Alpha = valueAsInt;
            }
            handled = true;
        }

        else if (propertyName == "Red")
        {
            int valueAsInt = (int)value;

            if (polygonRuntime != null)
            {
                polygonRuntime.Red = valueAsInt;
            }
            handled = true;
        }

        else if (propertyName == "Green")
        {
            int valueAsInt = (int)value;

            if (polygonRuntime != null)
            {
                polygonRuntime.Green = valueAsInt;
            }
            handled = true;
        }

        else if (propertyName == "Blue")
        {
            int valueAsInt = (int)value;

            if (polygonRuntime != null)
            {
                polygonRuntime.Blue = valueAsInt;
            }
            handled = true;
        }

        else if (propertyName == "Color")
        {
            var valueAsColor = (Color)value;
#if FRB
            ((LinePolygon)mContainedObjectAsIpso).Color = valueAsColor;
#else
            if (polygonRuntime != null)
            {
                polygonRuntime.Color = valueAsColor.ToUserColor();
            }
#endif
            handled = true;
        }


        else if (propertyName == "Points")
        {
            var points = (List<Vector2>)value;

#if FRB
            ((LinePolygon)mContainedObjectAsIpso).SetPoints(points);
#else
            if (polygonRuntime != null)
            {
                polygonRuntime.SetPoints(points);
            }
            else
            {
                ((LinePolygon)mContainedObjectAsIpso).SetPoints(points);
            }
#endif
            handled = true;
        }
#if !FRB
        else if (polygonRuntime != null)
        {
            handled = TrySetFillPropertyOnPolygonRuntime(polygonRuntime, propertyName, value);
        }
#endif

        return handled;
    }
#endif

#if !FRB
    // #8605: the Polygon standard's fill variables, on every backend that compiles PolygonRuntime here.
    private static bool TrySetFillPropertyOnPolygonRuntime(PolygonRuntimeType polygonRuntime, string propertyName, object value)
    {
        switch (propertyName)
        {
            case "IsFilled": polygonRuntime.IsFilled = (bool)value; return true;
            case "FillRed": polygonRuntime.FillRed = (int)value; return true;
            case "FillGreen": polygonRuntime.FillGreen = (int)value; return true;
            case "FillBlue": polygonRuntime.FillBlue = (int)value; return true;
            case "FillAlpha": polygonRuntime.FillAlpha = (int)value; return true;
        }
        return false;
    }
#endif

    public static bool AssignSourceFileOnSprite(Sprite sprite, GraphicalUiElement graphicalUiElement, string? value)
    {
        // Resolve the file against the service the element belongs to, not whichever is current (#6066).
        using global::Gum.GumContext.DefaultScope defaultScope = global::Gum.GumContext.EnterDefault(global::Gum.GumContext.OwnerOf(graphicalUiElement));
        return AssignSourceFileOnSpriteInContext(sprite, graphicalUiElement, value);
    }

    // Lays out only when a unit the element uses reads a texture value that changed.
    private static void SetSpriteTextureAndUpdateLayout(Sprite sprite, GraphicalUiElement graphicalUiElement, Texture2D? texture) =>
        graphicalUiElement.ChangeRenderableAndUpdateLayout((sprite, texture), static state => state.sprite.Texture = state.texture);

    private static bool AssignSourceFileOnSpriteInContext(Sprite sprite, GraphicalUiElement graphicalUiElement, string? value)
    {
        bool handled;

        var loaderManager =
            global::RenderingLibrary.Content.LoaderManager.Self;

        if (string.IsNullOrEmpty(value))
        {
            SetSpriteTextureAndUpdateLayout(sprite, graphicalUiElement, null);
        }
        else if (AnimationChainListFileLoader.IsAnimationChainFile(value))
        {
            AnimationChainList? animationChainList = null;
            try
            {
                animationChainList = AnimationChainListFileLoader.Load(ref value, loaderManager);
                sprite.AnimationChains = animationChainList;
            }
#if RAYLIB
            // No OpenGL context on this thread is not a missing file.
            catch (global::RenderingLibrary.MissingGraphicsContextException)
            {
                throw;
            }
#endif
            catch(Exception ex)
            {
                string message = $"Error setting SourceFile to on Sprite";

                if (graphicalUiElement.Tag != null)
                {
                    message += $" in {graphicalUiElement.Tag}";
                }
                message += $"\n{value}";
                message += "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory";
                message += "\nThe current relative directory is:\n" + ToolsUtilities.FileManager.RelativeDirectory;
                if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                {
                    if (ObjectFinder.Self.GumProjectSave == null)
                    {
                        message += "\nNo Gum project has been loaded";
                    }

                    throw new System.IO.FileNotFoundException(message, ex);
                }
                sprite.AnimationChains = null;

                RaisePropertyAssignmentError(message + "\n" + ex.ToString());
            }


            sprite.RefreshCurrentChainToDesiredName();

            graphicalUiElement.UpdateTextureValuesAfterChainChange(sprite, sprite.UpdateToCurrentAnimationFrame());
            handled = true;
        }
        else
        {
            if (ToolsUtilities.FileManager.IsRelative(value) && ToolsUtilities.FileManager.IsUrl(value) == false)
            {
                value = ToolsUtilities.FileManager.RelativeDirectory + value;

                value = ToolsUtilities.FileManager.RemoveDotDotSlash(value);
            }

            // We used to check if the file exists. But internally something may
            // alias a file. Ultimately the content loader should make that decision,
            // not the GUE
            Texture2D? texture = null;
            Exception? loadException = null;
            try
            {
                texture = loaderManager.LoadContent<Texture2D>(value);
            }
#if RAYLIB
            // No OpenGL context on this thread is not a missing file.
            catch (global::RenderingLibrary.MissingGraphicsContextException)
            {
                throw;
            }
#endif
            catch (Exception ex)
            // Jan 1, 2025 - we used to only catch certain types of exceptions, but this list keeps growing as there
            // are a variety of types of crashes that can occur. NineSlice catches all exceptions, so let's just do that!
            //when (ex is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException or WebException or IOException)
            {
                loadException = ex;
            }

            if (texture == null)
            {
                // On desktop the loader returns null for a missing file instead of throwing, and a
                // genuine load error is funneled here too (loadException). Report it the same way the
                // catch used to.
                string message = $"Error setting SourceFile on Sprite";

                if (graphicalUiElement.Tag != null)
                {
                    message += $" in {graphicalUiElement.Tag}";
                }
                message += $"\n{value}";
                message += "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory";
                message += "\nThe current relative directory is:\n" + ToolsUtilities.FileManager.RelativeDirectory;
                if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                {
                    if (ObjectFinder.Self.GumProjectSave == null)
                    {
                        message += "\nNo Gum project has been loaded";
                    }

                    throw new System.IO.FileNotFoundException(message, loadException);
                }
                SetSpriteTextureAndUpdateLayout(sprite, graphicalUiElement, null);

                RaisePropertyAssignmentError(loadException != null ? message + "\n" + loadException.ToString() : message);
            }
            else
            {
                SetSpriteTextureAndUpdateLayout(sprite, graphicalUiElement, texture);
            }
        }
        handled = true;
        return handled;
    }

    public static void AddRenderableToManagers(IRenderableIpso renderable, ISystemManagers iSystemManagers, Layer? layer)
    {
        var managers = (SystemManagers)iSystemManagers;

#if !RAYLIB
        if (renderable is Sprite sprite)
        {
            managers.SpriteManager.Add(sprite, layer);
        }
        else if (renderable is NineSlice nineSlice)
        {
            managers.SpriteManager.Add(nineSlice, layer);
        }
        else if (renderable is LineRectangle lineRectangle)
        {
            managers.ShapeManager.Add(lineRectangle, layer);
        }
        else if (renderable is SolidRectangle solidRectangle)
        {
            managers.ShapeManager.Add(solidRectangle, layer);
        }
        else if (renderable is Text text)
        {
            managers.TextManager.Add(text, layer);
        }
        else if (renderable is LineCircle lineCircle)
        {
            managers.ShapeManager.Add(lineCircle, layer);
        }
        else if (renderable is LinePolygon linePolygon)
        {
            managers.ShapeManager.Add(linePolygon, layer);
        }
        else if (renderable is InvisibleRenderable invisibleRenderable)
        {
            managers.SpriteManager.Add(invisibleRenderable, layer);
        }
        else
#endif
        {
            if (layer == null)
            {
                managers.Renderer.Layers[0].Add(renderable);
            }
            else
            {
                layer.Add(renderable);
            }
        }
    }

    /// <summary>
    /// Detaches <paramref name="renderable"/> from the renderer so it stops drawing. On raylib,
    /// where the add path (<see cref="AddRenderableToManagers"/>) is purely layer-based (no
    /// Sprite/Shape/TextManager), removal just searches the renderer's layers for the renderable
    /// and removes it (issue #3048). On XNA-like backends, removal dispatches by renderable type
    /// to the matching manager, mirroring the type-dispatch add path.
    /// </summary>
    public static void RemoveRenderableFromManagers(IRenderableIpso renderable, ISystemManagers iSystemManagers)
    {
#if RAYLIB
        if (renderable == null)
        {
            return;
        }

        var managers = (SystemManagers)iSystemManagers;

        foreach (var layer in managers.Renderer.Layers)
        {
            if (layer.Renderables.Contains(renderable))
            {
                layer.Remove(renderable);
                return;
            }
        }
#else
        var managers = (SystemManagers)iSystemManagers;

        if (renderable is Sprite asSprite)
        {
            managers.SpriteManager.Remove(asSprite);
        }
        else if (renderable is NineSlice asNineSlice)
        {
            managers.SpriteManager.Remove(asNineSlice);
        }
        else if (renderable is global::RenderingLibrary.Math.Geometry.LineRectangle asLineRectangle)
        {
            managers.ShapeManager.Remove(asLineRectangle);
        }
        else if (renderable is global::RenderingLibrary.Math.Geometry.LinePolygon asLinePolygon)
        {
            managers.ShapeManager.Remove(asLinePolygon);
        }
        else if (renderable is global::RenderingLibrary.Graphics.SolidRectangle solidRectangle)
        {
            managers.ShapeManager.Remove(solidRectangle);
        }
        else if (renderable is Text asText)
        {
            managers.TextManager.Remove(asText);
        }
        else if (renderable is LineCircle asLineCircle)
        {
            managers.ShapeManager.Remove(asLineCircle);
        }
        else if (renderable is InvisibleRenderable asInvisibleRenderable)
        {
            managers.SpriteManager.Remove(asInvisibleRenderable);
        }
        else if (renderable != null)
        {
            // This could be a custom visual object, so don't do anything:
            //throw new NotImplementedException();
            managers.Renderer.RemoveRenderable(renderable);
        }
        if (renderable is IManagedObject asManagedObject)
        {
            asManagedObject.RemoveFromManagers();
        }
#endif
    }

    public static void ThrowExceptionsForMissingFiles(GraphicalUiElement graphicalUiElement)
    {
#if XNALIKE
        // We can't throw exceptions when assigning values on fonts because the font values get set one-by-one
        // and the end result of all values determines which file to load. For example, an object may set the following
        // variables one-by-one:
        // * FontSize
        // * Font
        // * OutlineThickness
        // Let's say the Font gets set to Arial. The FontSize may not have been set yet, so whatever value happens
        // to be there will be used to load the font (like 12). But the user may not have Arial12 in their project,
        // and if we threw an exception on-the-spot, the user would see a message about missing Arial12, even though
        // the project doesn't actually use Arial12.
        // We need to wait until the graphical UI element is fully created before we try to throw an exception, so
        // that's what we're going to do here:
        if (graphicalUiElement.RenderableComponent is Text asText)
        {

#if FRB
        // FRB doesn't yet have a TextRuntime, so we have to do this:
        var textRuntime = graphicalUiElement;
#else
            // Outside FRB a Text renderable is always wrapped in a TextRuntime.
            var textRuntime = (Gum.GueDeriving.TextRuntime)graphicalUiElement;

#endif


            // check it
            if (asText.BitmapFont == null)
            {
                if (textRuntime.UseCustomFont)
                {
                    var fontName = ToolsUtilities.FileManager.Standardize(textRuntime.CustomFontFile ?? string.Empty, preserveCase: true, makeAbsolute: true);

                    throw new System.IO.FileNotFoundException($"Missing:{fontName}");
                }
                else
                {
                    if (textRuntime.FontSize > 0 && !string.IsNullOrEmpty(textRuntime.Font))
                    {
                        string fontName = textRuntime.GetFontCacheFileName(
                            BmfcSave.IsFontFilePath(textRuntime.Font) ? textRuntime.Font : null);

                        var standardized = ToolsUtilities.FileManager.Standardize(fontName, preserveCase: true, makeAbsolute: true);

                        throw new System.IO.FileNotFoundException($"Missing:{standardized}");
                    }
                }
            }
            else
            {
                // we have a valid font file, so let's make sure the BitmapFont matches the expected font
                if (textRuntime.UseCustomFont)
                {
                    var expectedFont = textRuntime.CustomFontFile?.Replace("\\", "/");
                    var currentFont = asText.BitmapFont.FontFile?.Replace("\\", "/");

                    if (expectedFont != null && !expectedFont.Equals(currentFont, StringComparison.InvariantCultureIgnoreCase))
                    {
                        throw new System.IO.FileNotFoundException($"Expected:{expectedFont} but currently using:{currentFont}");
                    }
                }
            }
        }
#endif

        foreach (var element in graphicalUiElement.ContainedElements)
        {
            ThrowExceptionsForMissingFiles(element);
        }
    }

#if RAYLIB
    private static bool TrySetPropertyOnArcRuntime(Gum.GueDeriving.ArcRuntime arcRuntime, string propertyName, object value)
    {
        if (propertyName == "Thickness")
        {
            arcRuntime.Thickness = System.Convert.ToSingle(value);
            return true;
        }
        return TrySetGradientUnit(arcRuntime.RenderableComponent as Gum.Renderables.GradientShapeRenderable, propertyName, value);
    }

    // The gradient *Units variables arrive as PositionUnitType (endpoints) or DimensionUnitType
    // (radii). With no dispatch they fell to SetPropertyThroughReflection and were lost, so a
    // percent-authored gradient was read as raw pixels (#7306, #7312). Arc only: Circle and Rectangle
    // use TrySetGradientProperty, with the same endpoint-unit conversion.
    private static bool TrySetGradientUnit(Gum.Renderables.GradientShapeRenderable? renderable, string propertyName, object value)
    {
        if (renderable == null)
        {
            return false;
        }
        switch (propertyName)
        {
            case "GradientX1Units":
                renderable.GradientX1Units = Gum.GueDeriving.ShapeGradientProperties.ToGradientPositionUnit(value);
                return true;
            case "GradientY1Units":
                renderable.GradientY1Units = Gum.GueDeriving.ShapeGradientProperties.ToGradientPositionUnit(value);
                return true;
            case "GradientX2Units":
                renderable.GradientX2Units = Gum.GueDeriving.ShapeGradientProperties.ToGradientPositionUnit(value);
                return true;
            case "GradientY2Units":
                renderable.GradientY2Units = Gum.GueDeriving.ShapeGradientProperties.ToGradientPositionUnit(value);
                return true;
            case "GradientInnerRadiusUnits":
                renderable.GradientInnerRadiusUnits = (DimensionUnitType)value;
                return true;
            case "GradientOuterRadiusUnits":
                renderable.GradientOuterRadiusUnits = (DimensionUnitType)value;
                return true;
        }
        return false;
    }
#endif

#if !FRB
    // Issue #2925 — legacy variable routing for the two-slot CircleRuntime. The legacy
    // properties (Color/Alpha/Red/Green/Blue) on the runtime are intentionally obsolete and
    // already route to the stroke slot internally, preserving pre-two-slot behavior. Going
    // through them here means the helper does not need to know which slot is the contained
    // object or which backend produced the renderable.
    private static bool TrySetPropertyOnCircleRuntime(Gum.GueDeriving.CircleRuntime circleRuntime, string propertyName, object value)
    {
#pragma warning disable CS0618 // legacy obsolete properties are the public surface this dispatch was written against
        switch (propertyName)
        {
            // #4176: CircleRuntime.Color is backend-typed (Raylib_cs.Color on raylib,
            // Microsoft.Xna.Framework.Color elsewhere), so the conversion branches by platform.
            // Mirrors the raylib NineSlice/Sprite/Text "Color" cases elsewhere in this file: only
            // System.Drawing.Color arrives from a loaded project, so that's the only branch needed.
            case "Color":
#if RAYLIB
                if (value is System.Drawing.Color raylibDrawingColor)
                {
                    circleRuntime.Color = raylibDrawingColor.ToRaylib();
                }
                else
                {
                    return false;
                }
#else
                if (value is System.Drawing.Color drawingColor)
                {
                    circleRuntime.Color = new Microsoft.Xna.Framework.Color(drawingColor.R, drawingColor.G, drawingColor.B, drawingColor.A);
                }
                else if (value is Microsoft.Xna.Framework.Color xnaColor)
                {
                    circleRuntime.Color = xnaColor;
                }
                else
                {
                    return false;
                }
#endif
                return true;
            case "Alpha":
                circleRuntime.Alpha = (int)value;
                return true;
            case "Red":
                circleRuntime.Red = (int)value;
                return true;
            case "Green":
                circleRuntime.Green = (int)value;
                return true;
            case "Blue":
                circleRuntime.Blue = (int)value;
                return true;
            case "Radius":
                circleRuntime.Radius = System.Convert.ToSingle(value);
                return true;
            // Issue #2768 v3 shape surface (fill/stroke as independent channels) — these
            // properties only exist on the runtime, not on either renderable slot, so without
            // an explicit case they fell through to SetPropertyThroughReflection, which
            // reflects on the contained renderable slot and silently drops them (a Circle
            // saved with IsFilled=true loaded back unfilled).
            case "IsFilled":
                circleRuntime.IsFilled = (bool)value;
                return true;
            case "FillRed":
                circleRuntime.FillRed = (int)value;
                return true;
            case "FillGreen":
                circleRuntime.FillGreen = (int)value;
                return true;
            case "FillBlue":
                circleRuntime.FillBlue = (int)value;
                return true;
            case "FillAlpha":
                circleRuntime.FillAlpha = (int)value;
                return true;
            case "StrokeRed":
                circleRuntime.StrokeRed = (int)value;
                return true;
            case "StrokeGreen":
                circleRuntime.StrokeGreen = (int)value;
                return true;
            case "StrokeBlue":
                circleRuntime.StrokeBlue = (int)value;
                return true;
            case "StrokeAlpha":
                circleRuntime.StrokeAlpha = (int)value;
                return true;
            case "StrokeWidth":
                circleRuntime.StrokeWidth = System.Convert.ToSingle(value);
                return true;
            case "Blend":
                circleRuntime.Blend = (Gum.RenderingLibrary.Blend)value;
                return true;
            // #4169: Dropshadow* is the same runtime-only shape as the Fill/Stroke cases above -
            // no case at all here (not even a legacy-era one), so it fell straight through to
            // SetPropertyThroughReflection and was silently dropped.
            case "HasDropshadow":
                circleRuntime.HasDropshadow = (bool)value;
                return true;
            // DropshadowColor is backend-typed same as "Color" above.
            case "DropshadowColor":
#if RAYLIB
                if (value is System.Drawing.Color raylibDropshadowDrawingColor)
                {
                    circleRuntime.DropshadowColor = raylibDropshadowDrawingColor.ToRaylib();
                }
                else
                {
                    return false;
                }
#else
                if (value is System.Drawing.Color dropshadowDrawingColor)
                {
                    circleRuntime.DropshadowColor = new Microsoft.Xna.Framework.Color(dropshadowDrawingColor.R, dropshadowDrawingColor.G, dropshadowDrawingColor.B, dropshadowDrawingColor.A);
                }
                else if (value is Microsoft.Xna.Framework.Color xnaDropshadowColor)
                {
                    circleRuntime.DropshadowColor = xnaDropshadowColor;
                }
                else
                {
                    return false;
                }
#endif
                return true;
            case "DropshadowAlpha":
                circleRuntime.DropshadowAlpha = (int)value;
                return true;
            case "DropshadowRed":
                circleRuntime.DropshadowRed = (int)value;
                return true;
            case "DropshadowGreen":
                circleRuntime.DropshadowGreen = (int)value;
                return true;
            case "DropshadowBlue":
                circleRuntime.DropshadowBlue = (int)value;
                return true;
            case "DropshadowOffsetX":
                circleRuntime.DropshadowOffsetX = System.Convert.ToSingle(value);
                return true;
            case "DropshadowOffsetY":
                circleRuntime.DropshadowOffsetY = System.Convert.ToSingle(value);
                return true;
            case "DropshadowBlur":
                circleRuntime.DropshadowBlur = System.Convert.ToSingle(value);
                return true;
        }
        return Gum.GueDeriving.ShapeGradientProperties.TrySetGradientProperty(circleRuntime, propertyName, value);
#pragma warning restore CS0618
    }

    // Standard variables that only the renderable holds. Reflection used to find them (#8615); the
    // conversions are the ones it made.
    private static bool TrySetRenderableOnlyProperty(IRenderableIpso renderable, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        try
        {
            switch (renderable)
            {
                case Sprite sprite:
                    switch (propertyName)
                    {
                        case nameof(Sprite.FlipVertical): sprite.FlipVertical = System.Convert.ToBoolean(value); return true;
                        case nameof(Sprite.ColorOperation): sprite.ColorOperation = GraphicalUiElement.ToEnum<ColorOperation>(value); return true;
                    }
                    break;
                case NineSlice nineSlice:
                    switch (propertyName)
                    {
                        // Through the runtime, which raises PropertyChanged; raylib's renderable has no Animate.
                        case "Animate":
                            bool animate = System.Convert.ToBoolean(value);
                            if (graphicalUiElement is NineSliceRuntimeType nineSliceRuntime)
                            {
                                nineSliceRuntime.Animate = animate;
                            }
                            else
                            {
                                nineSlice.AnimationLogic.Animate = animate;
                            }
                            return true;
                        case nameof(NineSlice.Alpha): nineSlice.Alpha = System.Convert.ToInt32(value); return true;
                        case nameof(NineSlice.ColorOperation): nineSlice.ColorOperation = GraphicalUiElement.ToEnum<ColorOperation>(value); return true;
                    }
                    break;
#if RAYLIB
                // ColoredRectangle's renderable on raylib.
                case SolidRectangle solidRectangle:
                    switch (propertyName)
                    {
                        case nameof(SolidRectangle.Red): solidRectangle.Red = System.Convert.ToInt32(value); return true;
                        case nameof(SolidRectangle.Green): solidRectangle.Green = System.Convert.ToInt32(value); return true;
                        case nameof(SolidRectangle.Blue): solidRectangle.Blue = System.Convert.ToInt32(value); return true;
                        // Nothing on raylib draws a ColoredRectangle's blend.
                        case "Blend": graphicalUiElement.RecordVariableWithoutMember(propertyName, value); return true;
                    }
                    break;
                case LinePolygon linePolygon:
                    switch (propertyName)
                    {
                        case nameof(LinePolygon.Red): linePolygon.Red = System.Convert.ToInt32(value); return true;
                        case nameof(LinePolygon.Green): linePolygon.Green = System.Convert.ToInt32(value); return true;
                        case nameof(LinePolygon.Blue): linePolygon.Blue = System.Convert.ToInt32(value); return true;
                        // Reflection found no settable Points, so a project's points never reached the polygon.
                        case "Points" when value is System.Collections.Generic.ICollection<System.Numerics.Vector2> points:
                            if (graphicalUiElement is PolygonRuntimeType polygonRuntime)
                            {
                                polygonRuntime.SetPoints(points);
                            }
                            else
                            {
                                linePolygon.SetPoints(points);
                            }
                            return true;
                    }
                    if (graphicalUiElement is PolygonRuntimeType filledPolygonRuntime
                        && TrySetFillPropertyOnPolygonRuntime(filledPolygonRuntime, propertyName, value))
                    {
                        return true;
                    }
                    break;
#endif
            }
        }
        catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
        {
            return false;
        }
        return false;
    }

    // Issue #2925 — same pattern for RectangleRuntime.
    private static bool TrySetPropertyOnRectangleRuntime(Gum.GueDeriving.RectangleRuntime rectangleRuntime, string propertyName, object value)
    {
#pragma warning disable CS0618
        switch (propertyName)
        {
            // #4176: RectangleRuntime.Color is backend-typed (Raylib_cs.Color on raylib,
            // Microsoft.Xna.Framework.Color elsewhere), so the conversion branches by platform.
            // Mirrors the raylib NineSlice/Sprite/Text "Color" cases elsewhere in this file: only
            // System.Drawing.Color arrives from a loaded project, so that's the only branch needed.
            case "Color":
#if RAYLIB
                if (value is System.Drawing.Color raylibDrawingColor)
                {
                    rectangleRuntime.Color = raylibDrawingColor.ToRaylib();
                }
                else
                {
                    return false;
                }
#else
                if (value is System.Drawing.Color drawingColor)
                {
                    rectangleRuntime.Color = new Microsoft.Xna.Framework.Color(drawingColor.R, drawingColor.G, drawingColor.B, drawingColor.A);
                }
                else if (value is Microsoft.Xna.Framework.Color xnaColor)
                {
                    rectangleRuntime.Color = xnaColor;
                }
                else
                {
                    return false;
                }
#endif
                return true;
            case "Alpha":
                rectangleRuntime.Alpha = (int)value;
                return true;
            case "Red":
                rectangleRuntime.Red = (int)value;
                return true;
            case "Green":
                rectangleRuntime.Green = (int)value;
                return true;
            case "Blue":
                rectangleRuntime.Blue = (int)value;
                return true;
            case "CornerRadius":
                rectangleRuntime.CornerRadius = System.Convert.ToSingle(value);
                return true;
            case "CustomRadiusTopLeft":
                rectangleRuntime.CustomRadiusTopLeft = (float?)value;
                return true;
            case "CustomRadiusTopRight":
                rectangleRuntime.CustomRadiusTopRight = (float?)value;
                return true;
            case "CustomRadiusBottomLeft":
                rectangleRuntime.CustomRadiusBottomLeft = (float?)value;
                return true;
            case "CustomRadiusBottomRight":
                rectangleRuntime.CustomRadiusBottomRight = (float?)value;
                return true;
            // Issue #2768 v3 shape surface (fill/stroke as independent channels) — these
            // properties only exist on the runtime, not on either renderable slot, so without
            // an explicit case they fell through to SetPropertyThroughReflection, which
            // reflects on the contained renderable slot and silently drops them (a Rectangle
            // saved with IsFilled=true loaded back unfilled).
            case "IsFilled":
                rectangleRuntime.IsFilled = (bool)value;
                return true;
            case "FillRed":
                rectangleRuntime.FillRed = (int)value;
                return true;
            case "FillGreen":
                rectangleRuntime.FillGreen = (int)value;
                return true;
            case "FillBlue":
                rectangleRuntime.FillBlue = (int)value;
                return true;
            case "FillAlpha":
                rectangleRuntime.FillAlpha = (int)value;
                return true;
            case "StrokeRed":
                rectangleRuntime.StrokeRed = (int)value;
                return true;
            case "StrokeGreen":
                rectangleRuntime.StrokeGreen = (int)value;
                return true;
            case "StrokeBlue":
                rectangleRuntime.StrokeBlue = (int)value;
                return true;
            case "StrokeAlpha":
                rectangleRuntime.StrokeAlpha = (int)value;
                return true;
            case "StrokeWidth":
                rectangleRuntime.StrokeWidth = System.Convert.ToSingle(value);
                return true;
            case "Blend":
                rectangleRuntime.Blend = (Gum.RenderingLibrary.Blend)value;
                return true;
            // #4169: Dropshadow* is the same runtime-only shape as the Fill/Stroke cases above -
            // no case at all here (not even a legacy-era one), so it fell straight through to
            // SetPropertyThroughReflection and was silently dropped.
            case "HasDropshadow":
                rectangleRuntime.HasDropshadow = (bool)value;
                return true;
            // DropshadowColor is backend-typed same as "Color" above.
            case "DropshadowColor":
#if RAYLIB
                if (value is System.Drawing.Color raylibDropshadowDrawingColor)
                {
                    rectangleRuntime.DropshadowColor = raylibDropshadowDrawingColor.ToRaylib();
                }
                else
                {
                    return false;
                }
#else
                if (value is System.Drawing.Color dropshadowDrawingColor)
                {
                    rectangleRuntime.DropshadowColor = new Microsoft.Xna.Framework.Color(dropshadowDrawingColor.R, dropshadowDrawingColor.G, dropshadowDrawingColor.B, dropshadowDrawingColor.A);
                }
                else if (value is Microsoft.Xna.Framework.Color xnaDropshadowColor)
                {
                    rectangleRuntime.DropshadowColor = xnaDropshadowColor;
                }
                else
                {
                    return false;
                }
#endif
                return true;
            case "DropshadowAlpha":
                rectangleRuntime.DropshadowAlpha = (int)value;
                return true;
            case "DropshadowRed":
                rectangleRuntime.DropshadowRed = (int)value;
                return true;
            case "DropshadowGreen":
                rectangleRuntime.DropshadowGreen = (int)value;
                return true;
            case "DropshadowBlue":
                rectangleRuntime.DropshadowBlue = (int)value;
                return true;
            case "DropshadowOffsetX":
                rectangleRuntime.DropshadowOffsetX = System.Convert.ToSingle(value);
                return true;
            case "DropshadowOffsetY":
                rectangleRuntime.DropshadowOffsetY = System.Convert.ToSingle(value);
                return true;
            case "DropshadowBlur":
                rectangleRuntime.DropshadowBlur = System.Convert.ToSingle(value);
                return true;
        }
        return Gum.GueDeriving.ShapeGradientProperties.TrySetGradientProperty(rectangleRuntime, propertyName, value);
#pragma warning restore CS0618
    }
#endif
}

#if FRB
// FRB compiles Gum source without a TextRuntime, so the shared font-loading code above uses
// GraphicalUiElement directly and cannot see TextRuntime's font-cache helpers (which live behind
// #if !FRB). These extension methods provide the same helpers on GraphicalUiElement for the FRB
// build. FRB's GraphicalUiElement has no dropshadow font properties, so dropshadow is intentionally
// omitted here (matching the pre-#3413 inline behavior on FRB).
internal static class FrbGraphicalUiElementFontExtensions
{
    internal static string GetFontCacheFileName(this GraphicalUiElement textRuntime, string? fontFilePath)
    {
        return BmfcSave.GetFontCacheFileNameFor(
            textRuntime.FontSize,
            textRuntime.Font,
            textRuntime.OutlineThickness,
            textRuntime.UseFontSmoothing,
            textRuntime.IsItalic,
            textRuntime.IsBold,
            fontFilePath,
            includePathHash: CustomSetPropertyOnRenderable.ProjectHashesFontCacheNames);
    }

    internal static void CopyFontGenerationFieldsTo(this GraphicalUiElement textRuntime,
        BmfcSave bmfcSave, string? resolvedFontFilePath)
    {
        bmfcSave.FontSize = textRuntime.FontSize;
        bmfcSave.OutlineThickness = textRuntime.OutlineThickness;
        bmfcSave.UseSmoothing = textRuntime.UseFontSmoothing;
        bmfcSave.IsItalic = textRuntime.IsItalic;
        bmfcSave.IsBold = textRuntime.IsBold;

        if (resolvedFontFilePath != null)
        {
            bmfcSave.FontFile = resolvedFontFilePath;
            bmfcSave.FontName = System.IO.Path.GetFileNameWithoutExtension(resolvedFontFilePath);
        }
        else
        {
            bmfcSave.FontName = textRuntime.Font;
            bmfcSave.FontFile = null;
        }
    }
}
#endif
