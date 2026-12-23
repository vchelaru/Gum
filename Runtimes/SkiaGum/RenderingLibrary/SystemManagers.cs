using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using SkiaGum;
using SkiaGum.Content;
using Gum.GueDeriving;
using SkiaGum.Renderables;
using SkiaPlugin.Managers;
using System;
using Texture2D = SkiaSharp.SKBitmap;

namespace RenderingLibrary
{
    public partial class SystemManagers : ISystemManagers
    {
        #region Fields/Properties

        /// <summary>
        /// The font scale value. This can be used to scale all fonts globally,
        /// generally in response to a font scaling value like the Android font scale setting.
        /// </summary>
        public static float GlobalFontScale
        {
            get => GraphicalUiElement.GlobalFontScale;
            set => GraphicalUiElement.GlobalFontScale = value;
        }

        // Mirrors the MonoGame/Raylib AssemblyPrefix pattern (issue #3561) so
        // LoadEmbeddedTexture2d below and Gum.Forms.DefaultVisuals.V3.Styling's embedded
        // sprite-sheet lookup resolve to this assembly's embedded resources.
        public static string AssemblyPrefix => "SkiaGum.Content";

        // Matches the MonoGame/raylib SystemManagers.Default contract (non-nullable, null only before
        // Initialize) so source shared across backends sees the same nullability in every build.
        static SystemManagers _default = null!;

        /// <summary>
        /// The SystemManagers created by Gum initialization (e.g. GumService.Initialize). Not usable before that.
        /// </summary>
        public static SystemManagers Default
        {
            get => _default;
            set
            {
                _default = value;
                ISystemManagers.Default = value;
            }
        }

        SkiaSharp.SKCanvas? _canvas;

        /// <summary>
        /// The canvas renderables draw to. Assigned by the host (e.g. GumService.Initialize or Draw(SKCanvas)) before drawing.
        /// </summary>
        public SkiaSharp.SKCanvas Canvas
        {
            get => _canvas ?? throw new InvalidOperationException(
                "SystemManagers.Canvas has not been assigned. Initialize GumService with a canvas, or draw with GumService.Draw(SKCanvas), before drawing.");
            set => _canvas = value;
        }

        // The assigned canvas, or null, without the getter's throw. GumBatch restores it at End.
        internal SkiaSharp.SKCanvas? CanvasOrNull
        {
            get => _canvas;
            set => _canvas = value;
        }


        RenderingLibrary.Graphics.Renderer? _renderer;

        /// <summary>
        /// The Renderer used by this SystemManagers, created by <see cref="Initialize"/>.
        /// </summary>
        public RenderingLibrary.Graphics.Renderer Renderer
        {
            get => _renderer ?? throw new InvalidOperationException(
                "SystemManagers.Renderer is not available until Initialize is called.");
            private set => _renderer = value;
        }
        public bool EnableTouchEvents { get => throw new System.NotImplementedException(); set => throw new System.NotImplementedException(); }

        IRenderer ISystemManagers.Renderer => Renderer;

        // Shutdown: disposes the renderer's cached render-target surfaces; nothing before Initialize.
        internal void ReleaseRenderTargets() => _renderer?.ReleaseRenderTargets();

        // Null before Initialize, so a renderable drawn by hand onto a canvas does not throw.
        internal RenderingLibrary.Graphics.RenderStateChangeStatistics? RenderStatisticsIfInitialized =>
            _renderer?.RenderStateChangeStatistics;

        /// <summary>Set while an SVG export draws; null in a game.</summary>
        internal RenderingLibrary.Graphics.SvgRecorder? SvgRecorder { get; set; }

        // Null unless an SVG export is drawing to this canvas. A render target's own surface is an ordinary raster canvas.
        internal RenderingLibrary.Graphics.SvgRecorder? SvgRecorderFor(SkiaSharp.SKCanvas canvas) =>
            SvgRecorder is { } recorder && ReferenceEquals(recorder.Canvas, canvas) ? recorder : null;

        // Null outside a Renderer draw entry point, so a sprite rendered by hand draws immediately. Null for an SVG
        // too, whose canvas ignores DrawAtlas.
        internal RenderingLibrary.Graphics.SpriteAtlasBatch? ActiveSpriteBatch =>
            SvgRecorder != null && SvgRecorderFor(Canvas) != null ? null : _renderer?.ActiveSpriteBatch;

        // Null outside a Renderer draw entry point, so a NineSlice or Text rendered by hand draws immediately.
        internal RenderingLibrary.Graphics.NineSliceVertexBatch? ActiveNineSliceBatch => _renderer?.ActiveNineSliceBatch;

        // Null outside a Renderer draw entry point, so a Text rendered by hand draws immediately.
        internal RenderingLibrary.Graphics.TextBlobBatch? ActiveTextBatch => _renderer?.ActiveTextBatch;

        // Null outside a Renderer walk, so a renderable drawn by hand applies its own clip.
        internal IRenderableIpso? ClipAppliedByWalk => _renderer?.ClipAppliedByWalk;

        #endregion

        static bool HasInitializedGlobal = false;

        /// <summary>
        /// Wires the Gum runtime to Skia: content loading, property assignment, fonts and the
        /// standard runtime types.
        /// </summary>
        /// <remarks>
        /// The first call in the process registers the standard runtime types (<c>TextRuntime</c>,
        /// <c>ContainerRuntime</c> and the rest) with <see cref="GumRuntime.ElementSaveExtensions"/>. A repeat
        /// call registers only the standard types missing from the registry and never overrides a host
        /// registration, so a <c>RegisterGueInstantiation("Text", ...)</c> for a custom <c>TextRuntime</c>
        /// subclass survives it. To return to the stock runtimes, call
        /// <see cref="GumRuntime.ElementSaveExtensions.Reset"/> and then Initialize.
        /// </remarks>
        public void Initialize()
        {
            //mPrimaryThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;

            Renderer = new Renderer();
            Renderer.Initialize(this);

            //SpriteManager = new SpriteManager();

            //ShapeManager = new ShapeManager();

            //TextManager = new TextManager();

            //SpriteManager.Managers = this;
            //ShapeManager.Managers = this;
            //Tex

            // Another runtime's GumService in the same process (MonoGame, raylib) assigns these hooks on
            // its Initialize and clears the registrations on its Uninitialize
            // (ElementSaveExtensions.ClearRegistrations), so they are assigned on every Initialize, as the
            // MonoGame/raylib SystemManagers do. Assigning a delegate does not stack.
            ElementSaveExtensions.CustomCreateGraphicalComponentFunc = HandleCreateGraphicalComponent;
            GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
            ElementSaveExtensions.ReportPropertyAssignmentError = CustomSetPropertyOnRenderable.RaisePropertyAssignmentError;
            GraphicalUiElement.UpdateFontFromProperties = UpdateFonts;
            GraphicalUiElement.ApplyCachedTextureFromPixelData = PixelDataTextureApplier.ApplyCached;
            GraphicalUiElement.ApplyPooledTextureFromPixelData = PixelDataTextureApplier.ApplyPooled;
            GraphicalUiElement.AddRenderableToManagers = AddRenderableToManagers;
            GraphicalUiElement.RemoveRenderableFromManagers = RemoveRenderableFromManagers;

            RegisterComponentRuntimeInstantiations(overwrite: false);

            if(!HasInitializedGlobal)
            {
                // If we don't do this, then multiple windows may initialize the same thing, causing events to stack,
                // and wiping customization of standard elements:
                HasInitializedGlobal = true;
                StandardElementsManager.Self.Initialize();
                // Once only: RegisterExtendedDefaultStates may wrap this handler later.
                StandardElementsManager.Self.CustomGetDefaultState = HandleCustomGetDefaultState;
                RenderingLibrary.Content.ContentLoader.MarkInitialized();
                LoaderManager.Self.ContentLoader = LoaderManager.Self.ContentLoader ?? new RenderingLibrary.Content.ContentLoader();

                // #3670/#3703: route RichTextKit's family-name resolution through GumFontMapper so a
                // custom .ttf/.otf (loaded via Font/CustomFontFile) resolves to its loaded SKTypeface
                // instead of only ever matching an installed system font by name.
                Topten.RichTextKit.FontMapper.Default = new SkiaGum.Content.Fonts.GumFontMapper();
            }

            // Same default as the MonoGame/raylib SystemManagers, so a loaded project's
            // localization files have a service to load into. ??= keeps a service the host
            // assigned before Initialize.
            CustomSetPropertyOnRenderable.LocalizationService ??= new Gum.Localization.LocalizationService();

            // Same default as the MonoGame/KNI/FNA and raylib SystemManagers (#6889).
            GraphicalUiElement.ApplyRuntimeMissingFileBehaviorDefault();

        }

        private void UpdateFonts(IText text, GraphicalUiElement element)
        {
            if(text is Text asText && element is TextRuntime textRuntime)
            {
                // #3670/#3703: resolve CustomFontFile/Font-as-path .ttf/.otf sources through
                // GumFontMapper instead of passing Font straight through as a system family name.
                string? resolvedFamily = SkiaGum.Content.Fonts.GumFontMapper.ResolveFontFamily(
                    textRuntime.UseCustomFont, textRuntime.CustomFontFile, textRuntime.Font);
                if (resolvedFamily == null)
                {
                    CustomSetPropertyOnRenderable.ReportUnresolvedFontFile(textRuntime);
                }
                asText.FontName = resolvedFamily ?? textRuntime.Font ?? "Arial";
                asText.IsItalic = textRuntime.IsItalic;
                // BoldWeight is an embolden multiplier (1.0 = normal). Do NOT set CSS weights (400/700)
                // here. Forward the stored value (not IsBold ? 1.5f : 1.0f) -- recomputing from the
                // derived bool lost any custom multiplier outside {1.0, 1.5} the next time an unrelated
                // font property changed and re-ran this bridge (issue #4077 follow-up).
                asText.BoldWeight = textRuntime.BoldWeight;
                asText.FontSize = textRuntime.FontSize;
                asText.UseFontSmoothing = textRuntime.UseFontSmoothing;
                // Push OutlineThickness/OutlineColor here too: this delegate is the code-property path
                // (GraphicalUiElement.OutlineThickness setter -> UpdateToFontValues -> this). #3675
                // only wired the string/SetProperty path (CustomSetPropertyOnRenderable.UpdateToFontValues),
                // so setting OutlineThickness in code silently rendered no halo (bug #3684). OutlineColor
                // (#3709) is Skia-only and follows the same code-property path for the same reason.
                asText.OutlineThickness = textRuntime.OutlineThickness;
                asText.OutlineColor = textRuntime.OutlineColor;

                // SkiaGum can't bake a KernSmith shadow atlas, so map the cross-backend baked-shadow API
                // (TextRuntime.HasDropshadow + params) onto the SkiaGum.Text renderable's standalone
                // ImageFilter drop shadow (#3674): the same user-facing API renders on Skia via a live
                // canvas effect instead of a baked atlas. DropshadowBlurX/Y (#3709) are independent axes
                // on TextRuntime itself now (seeded from DropshadowBlur, overridable per-axis), so read
                // them directly rather than duplicating the single DropshadowBlur scalar here. (The blur
                // magnitudes won't match the baked backends exactly — different blur conventions — but
                // the shadow renders and honors color/offset/blur.)
                asText.HasDropshadow = textRuntime.HasDropshadow;
                asText.DropshadowColor = textRuntime.DropshadowColor;
                asText.DropshadowOffsetX = textRuntime.DropshadowOffsetX;
                asText.DropshadowOffsetY = textRuntime.DropshadowOffsetY;
                asText.DropshadowBlurX = textRuntime.DropshadowBlurX;
                asText.DropshadowBlurY = textRuntime.DropshadowBlurY;
            }
        }

        // Overwrites the standard registrations when another backend (or nobody) registered them last in this
        // process, else fills only the missing ones so a host's replacements survive a repeat Initialize.
        private void RegisterComponentRuntimeInstantiations(bool overwrite)
        {
            overwrite = ElementSaveExtensions.ClaimStandardRuntimes(typeof(SystemManagers)) || overwrite;

            // Construct the SkiaGum.GueDeriving shim subclasses (not the new Gum.GueDeriving base
            // types). This file has `using Gum.GueDeriving;`, so an unqualified `new ContainerRuntime()`
            // resolves to the base type — but already-generated user code casts the loaded instance to
            // the deprecated shim namespace (`... as SkiaGum.GueDeriving.ContainerRuntime`), and that
            // cast only succeeds when the instance is the most-derived shim. Instantiating the base
            // yields null and a NullReferenceException downstream (issue #3380). Mirrors the same fix
            // in RenderingLibrary.SystemManagers (MonoGame) and AposShapeRuntime. Drop the
            // qualification once the SkiaGum.GueDeriving shims are removed.
#pragma warning disable CS0618 // Type or member is obsolete
            ElementSaveExtensions.RegisterGueInstantiation(
                "Arc",
                () => new global::SkiaGum.GueDeriving.ArcRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "Circle",
                () => new global::SkiaGum.GueDeriving.CircleRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "ColoredCircle",
                () => new global::SkiaGum.GueDeriving.ColoredCircleRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "ColoredRectangle",
                () => new global::SkiaGum.GueDeriving.ColoredRectangleRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "Container",
                () => new global::SkiaGum.GueDeriving.ContainerRuntime(), overwrite);

            // Issue #3324 — without this registration a "Line" standard type created no
            // renderable, so a Line was silently dropped from SVG export (the same #3259-class
            // gap that hit Rectangle). The XNALIKE/Apos backend registers the same runtime in
            // AposShapeRuntime. Pairs with the "Line" arm added to HandleCustomGetDefaultState.
            ElementSaveExtensions.RegisterGueInstantiation(
                "Line",
                () => new global::SkiaGum.GueDeriving.LineRuntime(), overwrite);

            // NineSliceRuntime has no SkiaGum.GueDeriving shim, so it stays the canonical base type.
            ElementSaveExtensions.RegisterGueInstantiation(
                "NineSlice",
                () => new NineSliceRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "Polygon",
                () => new global::SkiaGum.GueDeriving.PolygonRuntime(), overwrite);

            // Issue #3259 — the v3 "Rectangle" standard type (filled/rounded/stroked) renders
            // through RectangleRuntime, whose SKIA build wraps a RoundedRectangle fill+stroke
            // pair (#2814/#2818). Without this registration SkiaGum created no renderable for a
            // "Rectangle" base type, so the shape was silently dropped from SVG export (gumcli
            // svg / tool File ▸ Export) and any SkiaGum-hosted render — only Text/Container/etc.
            // drew. The XNALIKE/raylib backends register the same runtime in their SystemManagers.
            // RectangleRuntime has no SkiaGum.GueDeriving shim, so it stays the canonical base type.
            ElementSaveExtensions.RegisterGueInstantiation(
                "Rectangle",
                () => new RectangleRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "Sprite",
                () => new global::SkiaGum.GueDeriving.SpriteRuntime(), overwrite);

            ElementSaveExtensions.RegisterGueInstantiation(
                "Text",
                () => new global::SkiaGum.GueDeriving.TextRuntime(), overwrite);
#pragma warning restore CS0618
        }

        private IRenderable? HandleCreateGraphicalComponent(string type, ISystemManagers managers)
        {
            return type switch
            {
                "Arc" => new Arc(),
                "Canvas" => new CanvasRenderable(),
                // A component whose runtime is an InteractiveGue with no renderable (every Forms
                // DefaultFromFile*Runtime) gets its renderable here, by walking to its base type.
                // Without these arms a Container-based component had no renderable, so its
                // Children was the read-only empty collection and adding a child threw (#5406).
                // Mirrors FallbackRenderableFactory's Container/Component arm.
                "Container" => new InvisibleRenderable(),
                "Component" => new InvisibleRenderable(),
                "Circle" => new Circle(),
                "ColoredCircle" => new Circle(),
                "ColoredRectangle" => new SolidRectangle(),
                "LottieAnimation" => new LottieAnimation(),
                "NineSlice" => new NineSlice(),
                "Polygon" => new Polygon(),
                "RoundedRectangle" => new RoundedRectangle(),
                "Svg" => new VectorSprite(),
                "Sprite" => new Sprite(),
                "Text" => new Text(),
                _ => null,
            };
        }

        private StateSave? HandleCustomGetDefaultState(string arg)
        {
            return arg switch
            {
                "Arc" => StandardElementsManager.GetArcState(),
                "Canvas" => DefaultStateManager.GetCanvasState(),
                "ColoredCircle" => StandardElementsManager.GetColoredCircleState(),
                // Issue #3324 — Line was the one extended shape type missing here, so headless
                // SVG export (gumcli svg / File ▸ Export) threw "Could not get the default state
                // for type Line" during GumProjectSave.Initialize for any project containing one.
                "Line" => StandardElementsManager.GetLineState(),
                "LottieAnimation" => DefaultStateManager.GetLottieAnimationState(),
                "RoundedRectangle" => StandardElementsManager.GetRoundedRectangleState(),
                "Svg" => DefaultStateManager.GetSvgState(),
                _ => null,
            };
        }

        private void AddRenderableToManagers(IRenderableIpso renderable, ISystemManagers managers, Layer? layer)
        {
            (layer ?? managers.Renderer.Layers[0]).Add(renderable);
        }

        private void RemoveRenderableFromManagers(IRenderableIpso renderable, ISystemManagers managers)
        {
            if (renderable == null) return;
            foreach (var layer in managers.Renderer.Layers)
            {
                if (layer.Renderables.Contains(renderable))
                {
                    layer.Remove(renderable);
                    return;
                }
            }
        }

        public void InvalidateSurface()
        {

        }

        public void Draw()
        {
            Renderer.Draw(this);
        }

        /// <summary>
        /// Loads a texture into the Disposable cache from the Embedded Resource within the application.
        /// Mirrors MonoGame's/Raylib's LoadEmbeddedTexture2d (issue #3561) so
        /// Gum.Forms.FormsUtilities.InitializeDefaults can load the shared UISpriteSheet.png on Skia.
        /// </summary>
        /// <param name="embeddedTexture2dName"></param>
        /// <returns></returns>
        public Texture2D? LoadEmbeddedTexture2d(string embeddedTexture2dName)
        {
            var assembly = typeof(SystemManagers).Assembly;
            using var stream = ToolsUtilities.FileManager.GetStreamFromEmbeddedResource(assembly,
                $"{AssemblyPrefix}.{embeddedTexture2dName}");

            Texture2D texture = global::SkiaGum.Content.SharedTexture.MarkShared(Texture2D.Decode(stream));

            var resourceName = $"{AssemblyPrefix}.{embeddedTexture2dName}";
            Content.LoaderManager.Self.AddDisposable($"EmbeddedResource.{resourceName}", texture,
                // Mirrors MonoGame's LoadEmbeddedTexture2d: allows unit tests, and can avoid confusing errors
                Content.LoaderManager.ExistingContentBehavior.Replace);

            return texture;
        }

        /// <summary>
        /// Returns the embedded texture cached under <paramref name="embeddedTexture2dName"/>,
        /// loading and caching it via <see cref="LoadEmbeddedTexture2d"/> on the first call. Prefer
        /// this over <see cref="LoadEmbeddedTexture2d"/> anywhere the same texture may be requested
        /// more than once, so the callers share one bitmap instead of each decoding a fresh copy.
        /// </summary>
        public Texture2D GetOrLoadEmbeddedTexture2d(string embeddedTexture2dName)
        {
            var cacheName = $"EmbeddedResource.{AssemblyPrefix}.{embeddedTexture2dName}";

            if (Content.LoaderManager.Self.GetDisposable(cacheName) is Texture2D cached)
            {
                return cached;
            }

            return LoadEmbeddedTexture2d(embeddedTexture2dName)!;
        }
    }
}
