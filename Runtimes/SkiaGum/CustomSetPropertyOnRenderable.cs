using Gum.Converters;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Managers;
using Gum.RenderingLibrary;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

#if SKIA
using Gum.Graphics.Animation;
using HarfBuzzSharp;
using RenderingLibrary;
using RenderingLibrary.Graphics.Animation;
using SkiaGum.Content;
using SkiaGum.Helpers;
using Gum.GueDeriving;
using SkiaGum.Renderables;
using SkiaSharp;
using RenderableShapeBase = SkiaGum.Renderables.RenderableShapeBase;
using ShapeRuntimeBase = Gum.GueDeriving.SkiaShapeRuntime;
namespace SkiaGum;
#else
using Gum.Renderables;
using Gum.GueDeriving;
using ShapeRuntimeBase = Gum.GueDeriving.AposShapeRuntime;
namespace MonoGameGumShapes;

#endif


public partial class CustomSetPropertyOnRenderable
{
#if SKIA
    /// <summary>
    /// Parses the BBCode markup <paramref name="text"/> shows again and lays the element out, so tags whose value
    /// comes from outside the string (a design token) pick up a change. Hot reload calls it after a reload for text
    /// whose markup has a token. Mirrors Gum/Wireframe/CustomSetPropertyOnRenderable.cs.
    /// </summary>
    public static void ReparseTextMarkup(IText text, GraphicalUiElement graphicalUiElement)
    {
        if (text is not Text textRenderable || textRenderable.StoredMarkupText == null)
        {
            return;
        }

        graphicalUiElement.AssignTextAndUpdateLayout(textRenderable, textRenderable, static state => state.ReparseMarkup());
    }
#endif

    #region Localization

    // Mirrors Gum/Wireframe/CustomSetPropertyOnRenderable.cs. Nullable-oblivious so it stays valid in
    // consumers with no <Nullable> setting (SkiaGum.Wpf).
#nullable disable
    /// <summary>
    /// The active localization service used by the runtime. Assigning a new instance fires
    /// <see cref="LocalizationServiceChanged"/> so consumers (e.g. <c>GumService</c>) can re-wire
    /// <see cref="ILocalizationService.CurrentLanguageChanged"/> subscriptions for language switching.
    /// Backed by <see cref="LocalizationRuntimeState.Current"/>, the holder Forms controls and
    /// Gum.Expressions read, so they see the same service as text assignment.
    /// </summary>
    public static ILocalizationService LocalizationService
    {
        get => LocalizationRuntimeState.Current;
        set
        {
            if (ReferenceEquals(LocalizationRuntimeState.Current, value))
            {
                return;
            }
            ILocalizationService previous = LocalizationRuntimeState.Current;
            LocalizationRuntimeState.Current = value;
            LocalizationServiceChanged?.Invoke(previous, value);
        }
    }

    /// <summary>
    /// Raised when <see cref="LocalizationService"/> is replaced. Arguments are
    /// (previousService, newService) — either may be null.
    /// </summary>
    public static event Action<ILocalizationService, ILocalizationService> LocalizationServiceChanged;

    private static readonly ConditionalWeakTable<GraphicalUiElement, string> _localizationKeys = new();

    /// <summary>
    /// Returns the original (pre-translation) string assigned via the localization path on the given
    /// element, or null if no localizable text has been assigned (or it was overwritten via TextNoTranslate).
    /// </summary>
    public static string TryGetLocalizationKey(GraphicalUiElement element)
    {
        return _localizationKeys.TryGetValue(element, out string key) ? key : null;
    }
#nullable restore

    #endregion

    /// <summary>
    /// Additional logic to perform before falling back to reflection.
    /// This can be added by libraries adding additional runtime types.
    /// Mirrors the unified MonoGame/Raylib copy so SkiaGum consumers assigning this hook
    /// (e.g. the Apos.Shapes runtimes) are honored before the reflection fallback.
    /// </summary>
    public static Func<IRenderableIpso, GraphicalUiElement, string, object, bool>? AdditionalPropertyOnRenderable = null;

    /// <summary>
    /// Raised when a string-path property assignment fails and <see cref="GraphicalUiElement.MissingFileBehavior"/>
    /// is not <see cref="MissingFileBehavior.ThrowException"/>. Mirrors the MonoGame/raylib dispatcher's
    /// event of the same name (<c>Gum.Wireframe.CustomSetPropertyOnRenderable.PropertyAssignmentError</c>).
    /// </summary>
    public static event Action<string>? PropertyAssignmentError;

    /// <summary>
    /// Raises <see cref="PropertyAssignmentError"/>, after writing the message to <see cref="Console.Error"/> so a project
    /// that never subscribes still sees it, and catching a subscriber that throws. Same choke point as the MonoGame/raylib
    /// dispatcher.
    /// </summary>
    internal static void RaisePropertyAssignmentError(string message) =>
        GumRuntime.ElementSaveExtensions.RaisePropertyAssignmentError(PropertyAssignmentError, message);

#if SKIA
    // Skia-only: the GumShapes projects link this file but have no GumFontMapper and no GumCommon internals.
    /// <summary>
    /// Reports a font file a Skia text could not use, once per element and file, since the font is resolved again on
    /// every font property change: a missing file through <see cref="GraphicalUiElement.MissingFileBehavior"/>, and a
    /// file that is not a TrueType/OpenType font (a .fnt bitmap font, or one that does not parse) as unsupported.
    /// The text keeps drawing with its default font.
    /// </summary>
    internal static void ReportUnresolvedFontFile(TextRuntime element)
    {
        string variableName = element.UseCustomFont ? nameof(TextRuntime.CustomFontFile) : nameof(TextRuntime.Font);
        string? fontFile = element.UseCustomFont ? element.CustomFontFile : element.Font;
        if (string.IsNullOrEmpty(fontFile))
        {
            return;
        }

        bool isFontFile = global::RenderingLibrary.Graphics.Fonts.BmfcSave.IsFontFilePath(fontFile);
        if (isFontFile && !SkiaGum.Content.Fonts.GumFontMapper.FontFileExists(fontFile))
        {
            string message = $"Text {element.Name} uses {variableName} {fontFile}, which was not found; " +
                "this text draws with the default font instead." +
                "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory" +
                "\nThe current relative directory is:\n" + ToolsUtilities.FileManager.RelativeDirectory;
            if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
            {
                throw new System.IO.FileNotFoundException(message, fontFile);
            }
            if (GumRuntime.ElementSaveExtensions.IsFirstReport(element, fontFile, variableName))
            {
                RaisePropertyAssignmentError(message);
            }
            return;
        }

        // A Font that is not a file path is a family name, which falls back to a system font without a report.
        if ((isFontFile || element.UseCustomFont)
            && GumRuntime.ElementSaveExtensions.IsFirstReport(element, fontFile, variableName))
        {
            RaisePropertyAssignmentError(
                $"Text {element.Name} uses {variableName} {fontFile}, which is not a TrueType or OpenType font Skia can render. " +
                "Skia needs a .ttf or .otf custom font file; this text draws with the default font instead.");
        }
    }
#endif

    // Issue #2956 follow-up — two-slot CircleRuntime / RectangleRuntime own a fill renderable
    // AND a stroke renderable. The runtime's typed setters (UseGradient, IsFilled,
    // gradient color channels, gradient endpoints, etc.) forward to BOTH slots; reflection
    // writes on the contained renderable hit only the fill slot. The dispatcher branches
    // below special-case the properties they know about, but every new runtime property is
    // a chance to forget — and forgetting silently leaves the stroke slot at its default
    // (typically white opaque, which renders as a solid outline regardless of what the user
    // configured).
    //
    // This helper closes the gap: when the GUE is the strongly-typed runtime and the
    // property name resolves to a runtime-declared setter, route through it. If not, return
    // false and let the renderable-side fallback take over. Cost is one PropertyInfo lookup
    // per unhandled property (reflection on the runtime's type, not the renderable's).
    //
    // Visible bug this fixes: UseGradient = true + IsFilled = false in the tool produced a
    // solid stroke instead of a gradient one, because `_stroke.UseGradient` never flipped.
    private static bool TrySetPropertyOnRuntime(GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        if (TrySetStandardRuntimeProperty(graphicalUiElement, propertyName, value))
        {
            return true;
        }
        GraphicalUiElement.ReflectionFallbackObserver?.Invoke(graphicalUiElement, propertyName);
        System.Reflection.PropertyInfo? pi = graphicalUiElement.GetType().GetProperty(propertyName);
        if (pi == null || !pi.CanWrite)
        {
            return false;
        }
        // Skip properties declared on GraphicalUiElement itself — those are size/position/
        // rotation/etc., already routed via TrySetValueOnThis earlier in the pipeline. We
        // only want to intercept properties added by the typed runtime subclasses (CircleRuntime
        // / RectangleRuntime / SkiaShapeRuntime / etc.).
        if (pi.DeclaringType == typeof(GraphicalUiElement))
        {
            return false;
        }
        Type valueType = value.GetType();
        if (valueType != pi.PropertyType)
        {
            if (valueType == typeof(PositionUnitType) && pi.PropertyType == typeof(GeneralUnitType))
            {
                value = UnitConverter.ConvertToGeneralUnit((PositionUnitType)value);
            }
            else
            {
                try
                {
                    value = System.Convert.ChangeType(value, pi.PropertyType);
                }
                catch
                {
                    return false;
                }
            }
        }
        try
        {
            pi.SetValue(graphicalUiElement, value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // The standard variables of the Skia and Apos.Shapes shape runtimes, which TrySetPropertyOnRuntime below used
    // to find by reflection (#8615). The conversions are the ones it made; a value it could not convert still falls through.
    private static bool TrySetStandardRuntimeProperty(GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete but still the stock runtime of its standard
        switch (graphicalUiElement)
        {
            case ShapeRuntimeBase shapeRuntime:
                return TrySetStandardShapeProperty(shapeRuntime, propertyName, value);
#if SKIA
            // On MonoGame/KNI a ColoredRectangle is a core runtime, set by the core dispatch.
            case ColoredRectangleRuntime coloredRectangle:
                try
                {
                    switch (propertyName)
                    {
                        case nameof(ColoredRectangleRuntime.Alpha): coloredRectangle.Alpha = System.Convert.ToInt32(value); return true;
                        case nameof(ColoredRectangleRuntime.Red): coloredRectangle.Red = System.Convert.ToInt32(value); return true;
                        case nameof(ColoredRectangleRuntime.Green): coloredRectangle.Green = System.Convert.ToInt32(value); return true;
                        case nameof(ColoredRectangleRuntime.Blue): coloredRectangle.Blue = System.Convert.ToInt32(value); return true;
                        // The Skia runtime has no Blend, so reflection wrote the renderable's.
                        case "Blend" when coloredRectangle.RenderableComponent is RenderableShapeBase coloredRectangleRenderable:
                            coloredRectangleRenderable.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value);
                            return true;
                    }
                }
                catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
                {
                    return false;
                }
                break;
#endif
        }
#pragma warning restore CS0618
        return false;
    }

    private static bool TrySetStandardShapeProperty(ShapeRuntimeBase runtime, string propertyName, object value)
    {
        try
        {
#pragma warning disable CS0618 // obsolete runtimes are still the stock runtimes of their standards
            switch (runtime)
            {
#if SKIA
                case ArcRuntime arc:
                    switch (propertyName)
                    {
                        case nameof(ArcRuntime.Thickness): arc.Thickness = System.Convert.ToSingle(value); return true;
                        case nameof(ArcRuntime.StartAngle): arc.StartAngle = System.Convert.ToSingle(value); return true;
                        case nameof(ArcRuntime.SweepAngle): arc.SweepAngle = System.Convert.ToSingle(value); return true;
                        case nameof(ArcRuntime.IsEndRounded): arc.IsEndRounded = System.Convert.ToBoolean(value); return true;
                        case nameof(ArcRuntime.DropshadowBlur): arc.DropshadowBlur = System.Convert.ToSingle(value); return true;
                        // ArcRuntime hides these; reflection found its own members, not the base's.
                        case nameof(ArcRuntime.Red1): arc.Red1 = System.Convert.ToInt32(value); return true;
                        case nameof(ArcRuntime.Green1): arc.Green1 = System.Convert.ToInt32(value); return true;
                        case nameof(ArcRuntime.Blue1): arc.Blue1 = System.Convert.ToInt32(value); return true;
                        case nameof(ArcRuntime.Alpha1): arc.Alpha1 = System.Convert.ToInt32(value); return true;
                    }
                    break;
                // RectangleRuntime and CircleRuntime hide the color channels with obsolete members that write the
                // stroke; reflection found those, not the base's fill members. Their Red1..Alpha1 are obsolete as errors and
                // not in any default state, so they still take the reflection below. On Apos.Shapes they are core
                // runtimes, not AposShapeRuntime, and the core dispatch writes the same obsolete members.
                case RectangleRuntime rectangle:
                    switch (propertyName)
                    {
                        case nameof(RectangleRuntime.Alpha): rectangle.Alpha = System.Convert.ToInt32(value); return true;
                        case nameof(RectangleRuntime.Red): rectangle.Red = System.Convert.ToInt32(value); return true;
                        case nameof(RectangleRuntime.Green): rectangle.Green = System.Convert.ToInt32(value); return true;
                        case nameof(RectangleRuntime.Blue): rectangle.Blue = System.Convert.ToInt32(value); return true;
                        case "Alpha1" or "Red1" or "Green1" or "Blue1": return false;
                    }
                    break;
                case CircleRuntime circle:
                    switch (propertyName)
                    {
                        case nameof(CircleRuntime.Alpha): circle.Alpha = System.Convert.ToInt32(value); return true;
                        case nameof(CircleRuntime.Red): circle.Red = System.Convert.ToInt32(value); return true;
                        case nameof(CircleRuntime.Green): circle.Green = System.Convert.ToInt32(value); return true;
                        case nameof(CircleRuntime.Blue): circle.Blue = System.Convert.ToInt32(value); return true;
                        case "Alpha1" or "Red1" or "Green1" or "Blue1": return false;
                    }
                    break;
                // #8605: the Polygon standard's fill channels (SkiaShapeRuntime members).
                case PolygonRuntime polygon:
                    switch (propertyName)
                    {
                        case nameof(PolygonRuntime.FillRed): polygon.FillRed = System.Convert.ToInt32(value); return true;
                        case nameof(PolygonRuntime.FillGreen): polygon.FillGreen = System.Convert.ToInt32(value); return true;
                        case nameof(PolygonRuntime.FillBlue): polygon.FillBlue = System.Convert.ToInt32(value); return true;
                        case nameof(PolygonRuntime.FillAlpha): polygon.FillAlpha = System.Convert.ToInt32(value); return true;
                    }
                    break;
#endif
                case LineRuntime line when propertyName == nameof(LineRuntime.IsRounded):
                    line.IsRounded = System.Convert.ToBoolean(value);
                    return true;
                case RoundedRectangleRuntime roundedRectangle when propertyName == nameof(RoundedRectangleRuntime.CornerRadius):
                    roundedRectangle.CornerRadius = System.Convert.ToSingle(value);
                    return true;
            }
#pragma warning restore CS0618
            switch (propertyName)
            {
                case nameof(ShapeRuntimeBase.Alpha): runtime.Alpha = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Red): runtime.Red = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Green): runtime.Green = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Blue): runtime.Blue = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Alpha1): runtime.Alpha1 = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Red1): runtime.Red1 = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Green1): runtime.Green1 = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Blue1): runtime.Blue1 = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.Blend): runtime.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value); return true;
                case nameof(ShapeRuntimeBase.IsFilled): runtime.IsFilled = System.Convert.ToBoolean(value); return true;
                case nameof(ShapeRuntimeBase.HasDropshadow): runtime.HasDropshadow = System.Convert.ToBoolean(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowOffsetX): runtime.DropshadowOffsetX = System.Convert.ToSingle(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowOffsetY): runtime.DropshadowOffsetY = System.Convert.ToSingle(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowAlpha): runtime.DropshadowAlpha = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowRed): runtime.DropshadowRed = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowGreen): runtime.DropshadowGreen = System.Convert.ToInt32(value); return true;
                case nameof(ShapeRuntimeBase.DropshadowBlue): runtime.DropshadowBlue = System.Convert.ToInt32(value); return true;
                // The runtime holds one blur per axis and no member takes the single variable, so it was dropped.
                case "DropshadowBlur":
                    float blur = System.Convert.ToSingle(value);
                    runtime.DropshadowBlurX = blur;
                    runtime.DropshadowBlurY = blur;
                    return true;
            }
        }
        catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
        {
            return false;
        }
        return ShapeGradientProperties.TrySetGradientProperty(runtime, propertyName, value);
    }

    private static bool TrySetPropertiesOnRenderableBase(RenderableShapeBase renderableBase, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch (propertyName)
        {
            case nameof(RenderableShapeBase.Alpha):
                renderableBase.Alpha = (int)value;
                return true;
            // Skia's Blend? is now handled by core SetPropertyThroughReflection, which converts
            // enum -> Nullable<enum> (issue #2924), so the former SKIA Blend arm here was removed.
            // The Apos.Shapes arm (MonoGameGumShapes / KniGumShapes, issue #2937) is kept: it's a
            // non-nullable Blend on a different renderable surface whose runtime does extra
            // forwarding/translation, so it's left explicit pending a separate audit.
#if !SKIA
            case nameof(RenderableShapeBase.Blend):
                renderableBase.Blend = (Gum.RenderingLibrary.Blend)value;
                return true;
#endif
            case nameof(RenderableShapeBase.Alpha1):
                renderableBase.Alpha1 = (int)value;
                return true;
            case nameof(RenderableShapeBase.Alpha2):
                renderableBase.Alpha2 = (int)value;
                return true;
            case nameof(RenderableShapeBase.Blue):
                renderableBase.Blue = (int)value;
                return true;
            case nameof(RenderableShapeBase.Blue1):
                renderableBase.Blue1 = (int)value;
                return true;
            case nameof(RenderableShapeBase.Blue2):
                renderableBase.Blue2 = (int)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowAlpha):
                renderableBase.DropshadowAlpha = (int)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowBlue):
                renderableBase.DropshadowBlue = (int)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowBlurX):
                renderableBase.DropshadowBlurX = (float)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowBlurY):
                renderableBase.DropshadowBlurY = (float)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowGreen):
                renderableBase.DropshadowGreen = (int)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowOffsetX):
                renderableBase.DropshadowOffsetX = (float)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowOffsetY):
                renderableBase.DropshadowOffsetY = (float)value;
                return true;
            case nameof(RenderableShapeBase.DropshadowRed):
                renderableBase.DropshadowRed = (int)value;
                return true;
            case nameof(RenderableShapeBase.GradientInnerRadius):
                renderableBase.GradientInnerRadius = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientInnerRadiusUnits):
                renderableBase.GradientInnerRadiusUnits = (DimensionUnitType)value;
                return true;
            case nameof(RenderableShapeBase.GradientOuterRadius):
                renderableBase.GradientOuterRadius = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientOuterRadiusUnits):
                renderableBase.GradientOuterRadiusUnits = (DimensionUnitType)value;
                return true;
            case nameof(RenderableShapeBase.GradientType):
                renderableBase.GradientType = (GradientType)value;
                return true;
            case nameof(RenderableShapeBase.GradientX1):
                renderableBase.GradientX1 = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientX1Units):
                {
                    if (value is PositionUnitType positionUnitType)
                    {
                        renderableBase.GradientX1Units = UnitConverter.ConvertToGeneralUnit(positionUnitType);
                    }
                    else
                    {
                        renderableBase.GradientX1Units = (GeneralUnitType)value;
                    }
                }
                return true;
            case nameof(RenderableShapeBase.GradientX2):
                renderableBase.GradientX2 = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientX2Units):
                {
                    if (value is PositionUnitType positionUnitType)
                    {
                        renderableBase.GradientX2Units = UnitConverter.ConvertToGeneralUnit(positionUnitType);
                    }
                    else
                    {
                        renderableBase.GradientX2Units = (GeneralUnitType)value;
                    }
                }
                return true;
            case nameof(RenderableShapeBase.GradientY1):
                renderableBase.GradientY1 = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientY1Units):
                {
                    if(value is PositionUnitType positionUnitType)
                    {
                        renderableBase.GradientY1Units = UnitConverter.ConvertToGeneralUnit(positionUnitType);
                    }
                    else
                    {
                        renderableBase.GradientY1Units = (GeneralUnitType)value;
                    }
                }
                return true;
            case nameof(RenderableShapeBase.GradientY2):
                renderableBase.GradientY2 = (float)value;
                return true;
            case nameof(RenderableShapeBase.GradientY2Units):
                {
                    if(value is PositionUnitType positionUnitType)
                    {
                        renderableBase.GradientY2Units = UnitConverter.ConvertToGeneralUnit(positionUnitType);
                    }
                    else
                    {
                        renderableBase.GradientY2Units = (GeneralUnitType)value;
                    }
                }

                return true;
            case nameof(RenderableShapeBase.Green):
                renderableBase.Green = (int)value;
                return true;
            case nameof(RenderableShapeBase.Green1):
                renderableBase.Green1 = (int)value;
                return true;
            case nameof(RenderableShapeBase.Green2):
                renderableBase.Green2 = (int)value;
                return true;
            case nameof(RenderableShapeBase.HasDropshadow):
                renderableBase.HasDropshadow = (bool)value;
                return true;
            case nameof(RenderableShapeBase.IsFilled):
                renderableBase.IsFilled = (bool)value;
                return true;
            case nameof(RenderableShapeBase.Red):
                renderableBase.Red = (int)value;
                return true;
            case nameof(RenderableShapeBase.Red1):
                renderableBase.Red1 = (int)value;
                return true;
            case nameof(RenderableShapeBase.Red2):
                renderableBase.Red2 = (int)value;
                return true;
            case nameof(RenderableShapeBase.StrokeWidth):
                renderableBase.StrokeWidth = (float)value;
                return true;
            case nameof(RenderableShapeBase.StrokeDashLength):
                renderableBase.StrokeDashLength = (float)value;
                return true;
            case nameof(RenderableShapeBase.StrokeGapLength):
                renderableBase.StrokeGapLength = (float)value;
                return true;
            case nameof(RenderableShapeBase.UseGradient):
                renderableBase.UseGradient = (bool)value;
                return true;
                // todo - more here...
        }
        return false;
    }

#if SKIA
    private static bool TrySetPropertyOnArc(Arc asArc, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch(propertyName)
        {
            case nameof(Arc.Thickness):
                if (graphicalUiElement is ArcRuntime arcRuntime)
                {
                    arcRuntime.Thickness = (float)value;
                }
                else
                {
                    asArc.Thickness = (float)value;
                }
                return true;
        }
        return false;
    }
#endif

    private static bool TrySetPropertyOnLine(Line asLine, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch (propertyName)
        {
            case nameof(Line.IsRounded):
                asLine.IsRounded = (bool)value;
                return true;
        }
        return false;
    }

    private static bool TrySetPropertyOnRoundedRectangle(RoundedRectangle asRoundedRectangle, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch (propertyName) 
        {
            case nameof(RoundedRectangle.CornerRadius):
                asRoundedRectangle.CornerRadius = (float)value;
                return true;
        }

        return false;
    }

    // todo - fill this out for the sake of performance...
    // If it's not filled out, then properties will be set by reflection
    // It would be nice to share this with MonoGame at some point too so 
    // we don't have to keep everything in duplicate
    // RoundedRectangleRuntime is obsolete and slated for removal (superseded by RectangleRuntime).
    // Its property dispatch is isolated here so the removal is a clean delete of this method and its
    // single call site in the RoundedRectangle branch, rather than unpicking arms interleaved with
    // RectangleRuntime inside that branch's switch.
    private static bool TrySetPropertyOnRoundedRectangleRuntime(GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
#pragma warning disable CS0618 // obsolete types and members still load from older projects
        if (graphicalUiElement is not RoundedRectangleRuntime asRoundedRectangleRuntime)
        {
            return false;
        }

        switch (propertyName)
        {
            case nameof(RoundedRectangleRuntime.StrokeWidth):
                asRoundedRectangleRuntime.StrokeWidth = (float)value;
                return true;
            case nameof(RoundedRectangleRuntime.StrokeDashLength):
                asRoundedRectangleRuntime.StrokeDashLength = (float)value;
                return true;
            case nameof(RoundedRectangleRuntime.StrokeGapLength):
#pragma warning restore CS0618
                asRoundedRectangleRuntime.StrokeGapLength = (float)value;
                return true;
        }

        return false;
    }

    // ColoredCircleRuntime is obsolete and slated for removal (superseded by CircleRuntime).
    // Its property dispatch is isolated here so the removal is a clean delete of this method and its
    // single call site in the Circle branch, rather than unpicking arms interleaved with
    // CircleRuntime inside that branch's switch.
    private static bool TrySetPropertyOnColoredCircleRuntime(GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
#pragma warning disable CS0618 // obsolete types and members still load from older projects
        if (graphicalUiElement is not ColoredCircleRuntime asColoredCircleRuntime)
        {
            return false;
        }

        switch (propertyName)
        {
            case nameof(ColoredCircleRuntime.StrokeWidth):
                asColoredCircleRuntime.StrokeWidth = (float)value;
                return true;
            case nameof(ColoredCircleRuntime.StrokeDashLength):
                asColoredCircleRuntime.StrokeDashLength = (float)value;
                return true;
            case nameof(ColoredCircleRuntime.StrokeGapLength):
#pragma warning restore CS0618
                asColoredCircleRuntime.StrokeGapLength = (float)value;
                return true;
        }

        return false;
    }

#if !SKIA
    // The Apos SvgRuntime has no color API (see its remarks), so these went to the renderable by reflection (#8615).
    // Same sets and conversions, typed.
    private static bool TrySetPropertyOnAposSvg(Svg asSvg, string propertyName, object value)
    {
        try
        {
            switch (propertyName)
            {
                case nameof(Svg.Alpha): asSvg.Alpha = System.Convert.ToInt32(value); return true;
                case nameof(Svg.Red): asSvg.Red = System.Convert.ToInt32(value); return true;
                case nameof(Svg.Green): asSvg.Green = System.Convert.ToInt32(value); return true;
                case nameof(Svg.Blue): asSvg.Blue = System.Convert.ToInt32(value); return true;
                case nameof(Svg.Blend): asSvg.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value); return true;
            }
        }
        catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
        {
            return false;
        }
        return false;
    }

    private static bool TrySetPropertyOnAposLottie(LottieAnimation asLottie, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch (propertyName)
        {
            // Through the runtime's own setter, as for SvgRuntime.
            case "SourceFile" when graphicalUiElement is LottieAnimationRuntime lottieRuntime:
                lottieRuntime.SourceFile = value as string;
                return true;
            case nameof(LottieAnimation.Blend):
                asLottie.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value);
                return true;
        }
        return false;
    }
#endif

    // bool return: whether the assignment was actually handled here, so GraphicalUiElement.SetProperty
    // can fall back to a Component's own custom variable when nothing in this dispatch claims the
    // name (issue #4891). SetPropertyOnRenderableFunc is kept as an alias - AposShapeRuntime wires
    // it directly into AdditionalPropertyOnRenderable by that name.
    public static bool SetPropertyOnRenderable(IRenderableIpso containedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object? value) =>
        SetPropertyOnRenderableFunc(containedObjectAsIpso, graphicalUiElement, propertyName, value!);

    public static bool SetPropertyOnRenderableFunc(IRenderableIpso containedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        // A component's own Radius variable is not the Circle's, so it does not resize it (#9955).
        if (propertyName == "Radius"
            && graphicalUiElement.TrySetDeclaredCustomVariable(propertyName, value, typeof(Gum.GueDeriving.CircleRuntime)))
        {
            return true;
        }

        bool handled = false;
#if SKIA
        // On Gum.Shapes the core dispatch sets every ArcRuntime property.
        if(containedObjectAsIpso is Arc asArc)
        {
            // Mirror RoundedRectangle/Line/ColoredCircle: stroke values must land on the runtime so
            // AposShapeRuntime.PreRender (which pushes the runtime values to the renderable each
            // frame, applying ScreenPixel zoom) does not clobber a value written straight to the
            // renderable. See issue #2629.
            switch (propertyName)
            {
#pragma warning disable CS0618 // obsolete types and members still load from older projects
                case nameof(ArcRuntime.StrokeWidth):
                    if (graphicalUiElement is ArcRuntime arcStrokeRuntime)
                    {
                        arcStrokeRuntime.StrokeWidth = (float)value;
#pragma warning restore CS0618
                    }
                    else
                    {
                        asArc.StrokeWidth = (float)value;
                    }
                    handled = true;
                    break;
                case nameof(ArcRuntime.StrokeDashLength):
                    if (graphicalUiElement is ArcRuntime arcDashRuntime)
                    {
                        arcDashRuntime.StrokeDashLength = (float)value;
                    }
                    else
                    {
                        asArc.StrokeDashLength = (float)value;
                    }
                    handled = true;
                    break;
                case nameof(ArcRuntime.StrokeGapLength):
                    if (graphicalUiElement is ArcRuntime arcGapRuntime)
                    {
                        arcGapRuntime.StrokeGapLength = (float)value;
                    }
                    else
                    {
                        asArc.StrokeGapLength = (float)value;
                    }
                    handled = true;
                    break;
                // #2949: the single isotropic DropshadowBlur variable must land on the runtime so
                // its DropshadowBlur setter fans out to both per-axis shims (which SkiaShapeRuntime
                // then pushes to the renderable in PreRender). Writing straight to the renderable
                // would be clobbered by that PreRender push.
                case nameof(ArcRuntime.DropshadowBlur):
                    if (graphicalUiElement is ArcRuntime arcDropshadowBlurRuntime)
                    {
                        arcDropshadowBlurRuntime.DropshadowBlur = (float)value;
                    }
                    else
                    {
                        asArc.DropshadowBlurX = (float)value;
                        asArc.DropshadowBlurY = (float)value;
                    }
                    handled = true;
                    break;
                // Issue #3009 — Arc maps the legacy gradient-start channels (Red1/Green1/Blue1/
                // Alpha1) onto the primary Color (the unified "gradient start = body color" model).
                // Old .gumx data set these independently; route them to the primary so they load
                // onto Color. Gum applies variables alphabetically, so the …1 channels apply after
                // the solid ones and win — the accepted lossy case (UseGradient = false with an
                // explicitly-different Color1) is pinned by ArcRuntimeTests. PreRender then mirrors
                // the primary into the renderable's gradient-start channels for the gradient pass.
                // An ArcRuntime maps them itself, in TrySetPropertyOnRuntime below.
                case nameof(RenderableShapeBase.Red1) when graphicalUiElement is not ArcRuntime:
                    asArc.Red = (int)value;
                    handled = true;
                    break;
                case nameof(RenderableShapeBase.Green1) when graphicalUiElement is not ArcRuntime:
                    asArc.Green = (int)value;
                    handled = true;
                    break;
                case nameof(RenderableShapeBase.Blue1) when graphicalUiElement is not ArcRuntime:
                    asArc.Blue = (int)value;
                    handled = true;
                    break;
                case nameof(RenderableShapeBase.Alpha1) when graphicalUiElement is not ArcRuntime:
                    asArc.Alpha = (int)value;
                    handled = true;
                    break;
            }
            // Same rationale as the Circle/RoundedRectangle branches (#2956): Dropshadow*, UseGradient and
            // the other runtime-held values must land on the runtime, not the renderable that PreRender
            // overwrites from the runtime each frame.
            if (!handled)
            {
                handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
            }
            if (!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asArc, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertyOnArc(asArc, graphicalUiElement, propertyName, value);
            }
        }
        else
#endif
        if(containedObjectAsIpso is RoundedRectangle asRoundedRectangle)
        {
            // RoundedRectangleRuntime is obsolete; its dispatch is isolated in a dedicated method,
            // checked first, so its eventual removal is a clean delete of that method + this call.
            handled = TrySetPropertyOnRoundedRectangleRuntime(graphicalUiElement, propertyName, value);

            // some properties have priority on the base shape itself:
            switch (propertyName)
            {
                // #2931: same as the Circle branch — IsFilled gates two-slot fill visibility
                // on the runtime; pushing to the renderable would flip Apos's shader mode on
                // the fill RoundedRectangle without actually hiding/showing the fill.
                case nameof(RectangleRuntime.IsFilled):
                    if (graphicalUiElement is RectangleRuntime rectIsFilled)
                    {
                        rectIsFilled.IsFilled = (bool)value;
                        handled = true;
                        break;
                    }
                    break;
                // #2931: same rationale as the Circle branch above.
                case nameof(RectangleRuntime.FillRed):
                    if (graphicalUiElement is RectangleRuntime rectFillRed)
                    {
                        rectFillRed.FillRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.FillGreen):
                    if (graphicalUiElement is RectangleRuntime rectFillGreen)
                    {
                        rectFillGreen.FillGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.FillBlue):
                    if (graphicalUiElement is RectangleRuntime rectFillBlue)
                    {
                        rectFillBlue.FillBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.FillAlpha):
                    if (graphicalUiElement is RectangleRuntime rectFillAlpha)
                    {
                        rectFillAlpha.FillAlpha = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeRed):
                    if (graphicalUiElement is RectangleRuntime rectStrokeRed)
                    {
                        rectStrokeRed.StrokeRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeGreen):
                    if (graphicalUiElement is RectangleRuntime rectStrokeGreen)
                    {
                        rectStrokeGreen.StrokeGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeBlue):
                    if (graphicalUiElement is RectangleRuntime rectStrokeBlue)
                    {
                        rectStrokeBlue.StrokeBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeAlpha):
                    if (graphicalUiElement is RectangleRuntime rectStrokeAlpha)
                    {
                        rectStrokeAlpha.StrokeAlpha = (int)value;
                        handled = true;
                    }
                    break;
                // Same rationale as the Circle branch above — see comment there.
                case nameof(RectangleRuntime.HasDropshadow):
                    if (graphicalUiElement is RectangleRuntime rectHasDs)
                    {
                        rectHasDs.HasDropshadow = (bool)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowOffsetX):
                    if (graphicalUiElement is RectangleRuntime rectDsOffX)
                    {
                        rectDsOffX.DropshadowOffsetX = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowOffsetY):
                    if (graphicalUiElement is RectangleRuntime rectDsOffY)
                    {
                        rectDsOffY.DropshadowOffsetY = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowBlur):
                    if (graphicalUiElement is RectangleRuntime rectDsBlur)
                    {
                        rectDsBlur.DropshadowBlur = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowAlpha):
                    if (graphicalUiElement is RectangleRuntime rectDsA)
                    {
                        rectDsA.DropshadowAlpha = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowRed):
                    if (graphicalUiElement is RectangleRuntime rectDsR)
                    {
                        rectDsR.DropshadowRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowGreen):
                    if (graphicalUiElement is RectangleRuntime rectDsG)
                    {
                        rectDsG.DropshadowGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.DropshadowBlue):
                    if (graphicalUiElement is RectangleRuntime rectDsB)
                    {
                        rectDsB.DropshadowBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeWidth):
                    if (graphicalUiElement is RectangleRuntime rectStrokeWidth)
                    {
                        // #2931: plain RectangleRuntime now owns StrokeWidth; route through the
                        // runtime so PreRender's ScreenPixel-zoom scaling resolves against the
                        // latest user value.
                        rectStrokeWidth.StrokeWidth = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asRoundedRectangle.StrokeWidth = (float)value;
                        handled = true;
                    }
                    break;
                // Mirror StrokeWidth routing: dashed-stroke values live on the runtime so the Apos
                // ScreenPixel-scaling pass in PreRender stays consistent with StrokeWidth. Skia's
                // runtime is a passthrough setter so this path produces the same end state there.
                case nameof(RectangleRuntime.StrokeDashLength):
                    if (graphicalUiElement is RectangleRuntime rectDash)
                    {
                        rectDash.StrokeDashLength = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asRoundedRectangle.StrokeDashLength = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.StrokeGapLength):
                    if (graphicalUiElement is RectangleRuntime rectGap)
                    {
                        rectGap.StrokeGapLength = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asRoundedRectangle.StrokeGapLength = (float)value;
                        handled = true;
                    }
                    break;
                // Issue #2720: route CornerRadius and per-corner radii to RectangleRuntime when
                // that's the GUE. RectangleRuntime stores these on the runtime and mirrors to
                // fill+stroke slots in its setter (plus Skia re-pushes them each frame in
                // PreRender for ScreenPixel scaling). Writing them straight to the renderable
                // would be clobbered the next time the runtime touched the property — or, on
                // Skia, on the very next frame. RoundedRectangleRuntime is frozen and does not
                // need its own arm (no new functionality lands on it).
                case nameof(RectangleRuntime.CornerRadius):
                    if (graphicalUiElement is RectangleRuntime rectCornerRuntime)
                    {
                        rectCornerRuntime.CornerRadius = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.CustomRadiusTopLeft):
                    if (graphicalUiElement is RectangleRuntime rectTLRuntime)
                    {
                        rectTLRuntime.CustomRadiusTopLeft = (float?)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.CustomRadiusTopRight):
                    if (graphicalUiElement is RectangleRuntime rectTRRuntime)
                    {
                        rectTRRuntime.CustomRadiusTopRight = (float?)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.CustomRadiusBottomLeft):
                    if (graphicalUiElement is RectangleRuntime rectBLRuntime)
                    {
                        rectBLRuntime.CustomRadiusBottomLeft = (float?)value;
                        handled = true;
                    }
                    break;
                case nameof(RectangleRuntime.CustomRadiusBottomRight):
                    if (graphicalUiElement is RectangleRuntime rectBRRuntime)
                    {
                        rectBRRuntime.CustomRadiusBottomRight = (float?)value;
                        handled = true;
                    }
                    break;
            }
            // Issue #2956 follow-up — see the Circle branch above for the rationale.
            if (!handled)
            {
                handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
            }
            if (!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asRoundedRectangle, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertyOnRoundedRectangle(asRoundedRectangle, graphicalUiElement, propertyName, value);
            }
        }
        else if (containedObjectAsIpso is Line asLine)
        {
            switch (propertyName)
            {
                case nameof(LineRuntime.StrokeWidth):
                    if (graphicalUiElement is LineRuntime asLineRuntime)
                    {
                        asLineRuntime.StrokeWidth = (float)value;
                    }
                    else
                    {
                        asLine.StrokeWidth = (float)value;
                    }
                    handled = true;
                    break;
                case nameof(LineRuntime.StrokeDashLength):
                    if (graphicalUiElement is LineRuntime lineDashRuntime)
                    {
                        lineDashRuntime.StrokeDashLength = (float)value;
                    }
                    else
                    {
                        asLine.StrokeDashLength = (float)value;
                    }
                    handled = true;
                    break;
                case nameof(LineRuntime.StrokeGapLength):
                    if (graphicalUiElement is LineRuntime lineGapRuntime)
                    {
                        lineGapRuntime.StrokeGapLength = (float)value;
                    }
                    else
                    {
                        asLine.StrokeGapLength = (float)value;
                    }
                    handled = true;
                    break;
            }
            // See the Arc branch: runtime-held values must not be written straight to the renderable.
            if (!handled)
            {
                handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
            }
            if (!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asLine, graphicalUiElement, propertyName, value);
            }
            if (!handled)
            {
                handled = TrySetPropertyOnLine(asLine, graphicalUiElement, propertyName, value);
            }
        }
        else if (containedObjectAsIpso is Circle asCircle)
        {
            handled = TrySetPropertyOnColoredCircleRuntime(graphicalUiElement, propertyName, value);

            if(graphicalUiElement is CircleRuntime circleRuntime)
            {
                switch (propertyName)
                {
                    case "Radius":
                        // CircleRuntime.Radius (obsolete, kept for back-compat) already proxies
                        // Width = Height = Radius * 2 and pushes to the renderable -- call it
                        // directly instead of duplicating that assignment here, matching core's
                        // TrySetPropertyOnCircleRuntime.
#pragma warning disable CS0618
                        circleRuntime.Radius = (float)value;
#pragma warning restore CS0618
                        handled = true;
                        break;
                }
            }

            // Stroke values must land on the runtime (not the renderable) so PreRender's
            // ScreenPixel-zoom scaling resolves against the latest user value. Plain
            // CircleRuntime joined ColoredCircleRuntime in exposing these in #2931, so
            // dispatch on the actual GUE type rather than hard-casting.
            switch(propertyName)
            {
                // #2931: IsFilled on plain CircleRuntime gates the runtime's two-slot fill
                // visibility (fires the FillColor-or-transparent push). Setting the fill
                // renderable's own IsFilled instead — what TrySetPropertiesOnRenderableBase
                // does — flips Apos's shader mode on the fill Circle, which is a different
                // axis and does NOT toggle fill visibility. Intercept here.
                case nameof(CircleRuntime.IsFilled):
                    if (graphicalUiElement is CircleRuntime cIsFilled)
                    {
                        cIsFilled.IsFilled = (bool)value;
                        handled = true;
                    }
                    break;
                // #2931: FillRed/Green/Blue/Alpha + StrokeRed/Green/Blue/Alpha live on the
                // runtime, not on the Apos Circle renderable. Without these arms the dispatcher
                // would fall through to SetPropertyThroughReflection on the renderable, find
                // no matching property, and silently leave the fill at (0,0,0,0).
                case nameof(CircleRuntime.FillRed):
                    if (graphicalUiElement is CircleRuntime cFillRed)
                    {
                        cFillRed.FillRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.FillGreen):
                    if (graphicalUiElement is CircleRuntime cFillGreen)
                    {
                        cFillGreen.FillGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.FillBlue):
                    if (graphicalUiElement is CircleRuntime cFillBlue)
                    {
                        cFillBlue.FillBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.FillAlpha):
                    if (graphicalUiElement is CircleRuntime cFillAlpha)
                    {
                        cFillAlpha.FillAlpha = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeRed):
                    if (graphicalUiElement is CircleRuntime cStrokeRed)
                    {
                        cStrokeRed.StrokeRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeGreen):
                    if (graphicalUiElement is CircleRuntime cStrokeGreen)
                    {
                        cStrokeGreen.StrokeGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeBlue):
                    if (graphicalUiElement is CircleRuntime cStrokeBlue)
                    {
                        cStrokeBlue.StrokeBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeAlpha):
                    if (graphicalUiElement is CircleRuntime cStrokeAlpha)
                    {
                        cStrokeAlpha.StrokeAlpha = (int)value;
                        handled = true;
                    }
                    break;
                // Dropshadow names must route through the runtime so SyncDropshadowToTarget
                // can place the shadow on the active slot (fill when IsFilled = true, stroke
                // otherwise). Without this routing, state-load writes straight to the fill
                // renderable via TrySetPropertiesOnRenderableBase and the shadow is stranded
                // on the gated-transparent fill slot — EffectiveDropshadowColor scales alpha
                // by Color.A so a transparent fill produces an invisible shadow.
                case nameof(CircleRuntime.HasDropshadow):
                    if (graphicalUiElement is CircleRuntime cHasDs)
                    {
                        cHasDs.HasDropshadow = (bool)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowOffsetX):
                    if (graphicalUiElement is CircleRuntime cDsOffX)
                    {
                        cDsOffX.DropshadowOffsetX = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowOffsetY):
                    if (graphicalUiElement is CircleRuntime cDsOffY)
                    {
                        cDsOffY.DropshadowOffsetY = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowBlur):
                    if (graphicalUiElement is CircleRuntime cDsBlur)
                    {
                        cDsBlur.DropshadowBlur = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowAlpha):
                    if (graphicalUiElement is CircleRuntime cDsA)
                    {
                        cDsA.DropshadowAlpha = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowRed):
                    if (graphicalUiElement is CircleRuntime cDsR)
                    {
                        cDsR.DropshadowRed = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowGreen):
                    if (graphicalUiElement is CircleRuntime cDsG)
                    {
                        cDsG.DropshadowGreen = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.DropshadowBlue):
                    if (graphicalUiElement is CircleRuntime cDsB)
                    {
                        cDsB.DropshadowBlue = (int)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeWidth):
                    if (graphicalUiElement is CircleRuntime cStrokeWidth)
                    {
                        cStrokeWidth.StrokeWidth = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asCircle.StrokeWidth = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeDashLength):
                    if (graphicalUiElement is CircleRuntime cDash)
                    {
                        cDash.StrokeDashLength = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asCircle.StrokeDashLength = (float)value;
                        handled = true;
                    }
                    break;
                case nameof(CircleRuntime.StrokeGapLength):
                    if (graphicalUiElement is CircleRuntime cGap)
                    {
                        cGap.StrokeGapLength = (float)value;
                        handled = true;
                    }
                    else if (!handled)
                    {
                        asCircle.StrokeGapLength = (float)value;
                        handled = true;
                    }
                    break;
            }

            // Issue #2956 follow-up — try the runtime first so any runtime-declared property
            // (UseGradient, gradient endpoints, gradient color channels, etc.) routes through
            // the runtime's typed setter, which forwards to both slots. Falling straight to
            // TrySetPropertiesOnRenderableBase would write to the fill slot only.
            if (!handled)
            {
                handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asCircle, graphicalUiElement, propertyName, value);
            }
            if (!handled)
            {
                // todo - if there end up being circle-specific properties, set them here
                //handled = TrySetPropertyOnRoundedRectangle(asRoundedRectangle, graphicalUiElement, propertyName, value);
            }
        }
        else if (containedObjectAsIpso is RenderingLibrary.Graphics.InvisibleRenderable asInvisibleRenderable)
        {
            // Backs a plain ContainerRuntime. Mirrors TrySetPropertyOnContainer in
            // Gum/Wireframe/CustomSetPropertyOnRenderable.cs (the XNA-like/raylib dispatcher's
            // equivalent branch), but that file lives in a separate assembly graph SkiaGum doesn't
            // reference, so SourceShaderFile resolution has its own lean copy here rather than a
            // shared call (issue #3998) -- same convention as this dispatcher's own
            // Sprite/NineSlice SourceFile handling above, which is also independent per backend.
            //
            // IsRenderTarget/Alpha route through ContainerRuntime (ADR 0011), matching core's
            // TrySetPropertyOnContainer, so the string path stays behind the same setter as
            // direct C# assignment (containerRuntime.Alpha = ...) if that setter ever grows logic.
            var containerRuntime = graphicalUiElement as ContainerRuntime;
            switch (propertyName)
            {
                case "IsRenderTarget":
                    if (containerRuntime != null)
                    {
                        containerRuntime.IsRenderTarget = value as bool? ?? false;
                    }
                    handled = true;
                    break;
#if SKIA
                case "SourceShaderFile":
                    // ContainerRuntime.SourceShaderFile only exists under XNALIKE/RAYLIB/SKIA, so
                    // this case is unreachable (never assigned) in the Apos.Shapes / non-SKIA
                    // build of this shared file -- guarded here purely so that build, which has no
                    // SkiaSharp reference, still compiles.
                    AssignSourceShaderFileOnContainer(asInvisibleRenderable, graphicalUiElement, value as string);
                    handled = true;
                    break;
#endif
                case "ShaderParameters":
                    {
                        string? error = RenderingLibrary.Graphics.ShaderParameterVariables.AssignText(asInvisibleRenderable, value as string);
                        if (error != null)
                        {
                            RaisePropertyAssignmentError("Error setting ShaderParameters on Container\n" + error);
                        }
                        handled = true;
                        break;
                    }
                case "Alpha":
                    if (containerRuntime != null)
                    {
                        containerRuntime.Alpha = InvisibleRenderable.NormalizeDispatchedAlpha(value);
                    }
                    handled = true;
                    break;
#if SKIA
                // Blend lives on the runtime only; a plain GraphicalUiElement still takes the fallback (#8615).
                case "Blend" when containerRuntime != null:
                    try
                    {
                        containerRuntime.Blend = GraphicalUiElement.ToEnum<Gum.RenderingLibrary.Blend>(value);
                        handled = true;
                    }
                    catch (System.Exception exception) when (exception is System.InvalidCastException or System.ArgumentException)
                    {
                    }
                    break;
#endif
                default:
                    // A saved shader parameter variable such as Outline_Thickness (#7010).
                    handled = RenderingLibrary.Graphics.ShaderParameterVariables.TrySetVariable(
                        asInvisibleRenderable, propertyName, value);
                    break;
            }
        }
#if !SKIA
        else if (containedObjectAsIpso is Svg asSvg)
        {
            // An SvgRuntime takes SourceFile through its own setter. Left to the reflection fallback it would
            // surface a load failure as a TargetInvocationException instead of the FileNotFoundException a
            // Sprite throws (#6917).
            if (propertyName == "SourceFile" && graphicalUiElement is SvgRuntime svgRuntime)
            {
                svgRuntime.SourceFile = value as string;
                handled = true;
            }
            else
            {
                handled = TrySetPropertyOnAposSvg(asSvg, propertyName, value);
            }
        }
        else if (containedObjectAsIpso is LottieAnimation asLottie)
        {
            handled = TrySetPropertyOnAposLottie(asLottie, graphicalUiElement, propertyName, value);
        }
#endif
#if SKIA
        else if (containedObjectAsIpso is Text asText)
        {
            handled = TrySetPropertyOnText(asText, graphicalUiElement, propertyName, value);
        }
        else if(containedObjectAsIpso is VectorSprite asSvg)
        {
            // VectorSprite is not a RenderableShapeBase, so it stays on its dedicated handler
            // plus the reflection fallback. No shared shape-base properties (Blend, etc.) apply.
            // A SvgRuntime takes SourceFile through its own setter, which a variable reference
            // reads back; writing the renderable directly would leave it stale (#6422). A project
            // instance is a plain GraphicalUiElement (Skia registers no SvgRuntime for "Svg"), so
            // the handler below still serves it. A missing file throws on both paths.
            if(!handled && propertyName == "SourceFile" && graphicalUiElement is SvgRuntime svgRuntime)
            {
                svgRuntime.SourceFile = value as string;
                handled = true;
            }
            if(!handled)
            {
                handled = TrySetPropertyOnSvg(asSvg, graphicalUiElement, propertyName, value);
            }
        }
        else if(containedObjectAsIpso is LottieAnimation && propertyName == "SourceFile" && graphicalUiElement is LottieAnimationRuntime lottieRuntime)
        {
            // Through the runtime's own setter, as for SvgRuntime above. The reflection fallback below would wrap a
            // missing file's FileNotFoundException in a TargetInvocationException (#6903).
            lottieRuntime.SourceFile = value as string;
            handled = true;
        }
        else if(containedObjectAsIpso is Sprite asSprite)
        {
            // Route through SpriteRuntime first (ADR 0011) so mechanical properties
            // (Alpha/Red/Green/Blue/Color/Blend/Animate/CurrentChainName) pick up the runtime's
            // NotifyPropertyChanged side effect, matching core's TrySetPropertyOnSprite. Falling
            // straight to TrySetPropertiesOnRenderableBase would write the renderable directly and
            // skip that notification, and Animate/CurrentChainName have no equivalent on the
            // renderable at all (only on SpriteRuntime.AnimationLogic).
            if(!handled)
            {
                handled = TrySetPropertyOnSprite(asSprite, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asSprite, graphicalUiElement, propertyName, value);
            }
        }
        else if(containedObjectAsIpso is NineSlice asNineSlice)
        {
            // Route through NineSliceRuntime first (ADR 0011), same reasoning as the Sprite branch
            // above: mechanical properties need the runtime's NotifyPropertyChanged side effect.
            if(!handled)
            {
                handled = TrySetPropertyOnNineSlice(asNineSlice, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asNineSlice, graphicalUiElement, propertyName, value);
            }
        }
        else if(containedObjectAsIpso is Polygon asPolygon)
        {
            // Route through the runtime first (ADR 0011), same as the Circle/Rectangle branches
            // above -- PolygonRuntime inherits SkiaShapeRuntime, the same runtime family, and some
            // of its properties (e.g. StrokeWidth) are backed by a runtime-only field applied at
            // pre-render, not a pass-through to the renderable. Falling straight to
            // TrySetPropertiesOnRenderableBase would write the renderable's own StrokeWidth, which
            // the runtime never reads.
            // No runtime member holds Points, so it skips the runtime's reflection lookup (#8615).
            if(!handled && propertyName == "Points")
            {
                handled = TrySetPropertyOnPolygon(asPolygon, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertiesOnRenderableBase(asPolygon, graphicalUiElement, propertyName, value);
            }
            if(!handled)
            {
                handled = TrySetPropertyOnPolygon(asPolygon, graphicalUiElement, propertyName, value);
            }
        }
#if SKIA
        else if (containedObjectAsIpso is LineGrid)
        {
            // Through the runtime, as for the other shapes: it holds the colors and stroke.
            handled = TrySetPropertyOnRuntime(graphicalUiElement, propertyName, value);
        }
#endif
        if (!handled)
        {
            handled = TrySetRenderableOnlyProperty(containedObjectAsIpso, graphicalUiElement, propertyName, value);
        }
        // RenderableShapeBase derivatives with no dedicated branch above (SolidRectangle,
        // LineRectangle, etc.) fall through to the reflection helper below. Core
        // SetPropertyThroughReflection now converts enum -> Nullable<enum> (issue #2924), so the
        // #2923 catch-all that routed them through TrySetPropertiesOnRenderableBase purely to
        // handle Blend? is no longer needed.
        if (!handled && AdditionalPropertyOnRenderable != null)
        {
            handled = AdditionalPropertyOnRenderable(containedObjectAsIpso, graphicalUiElement, propertyName, value);
        }

        if (!handled)
        {
            handled = GraphicalUiElement.SetPropertyThroughReflection(containedObjectAsIpso, graphicalUiElement, propertyName, value);
            //SetPropertyOnRenderable(mContainedObjectAsIpso, propertyName, value);
        }
#endif

        return handled;
    }

#if SKIA

    /// <summary>
    /// Resolves a <see cref="Gum.GueDeriving.ContainerRuntime.SourceShaderFile"/> reference into a
    /// compiled <see cref="SKRuntimeEffect"/>. Defaults to <see cref="SkiaGum.Content.SkSlRuntimeEffectLoader.Load"/>,
    /// which compiles <c>.sksl</c> files. Assign a different resolver to load other formats (the
    /// Gum.SkiaSharp.ShadowDusk package adds <c>.fx</c> and <c>.slang</c>), or assign null to turn
    /// <c>SourceShaderFile</c> into a graceful no-op (issue #3998). A resolver that returns null for a
    /// file is a load failure that names the package (#7053).
    /// </summary>
    public static Func<string, SKRuntimeEffect?>? RenderTargetEffectResolver
    {
        get => _renderTargetEffectResolvers.PathResolver;
        set => _renderTargetEffectResolvers.PathResolver = value;
    }

    /// <summary>
    /// The same resolver as <see cref="RenderTargetEffectResolver"/>, but handed a <see cref="Gum.ShaderSource"/> (the
    /// logical name plus a way to open the bytes) instead of a path, so a shader served from a stream or a
    /// <c>.gumpkg</c> bundle resolves like a loose file. Return null to decline. The last of the two properties
    /// assigned wins, and each reads back as an adapter of the other.
    /// </summary>
    public static Func<Gum.ShaderSource, SKRuntimeEffect?>? RenderTargetEffectSourceResolver
    {
        get => _renderTargetEffectResolvers.SourceResolver;
        set => _renderTargetEffectResolvers.SourceResolver = value;
    }

    /// <summary>
    /// The resolver the Gum.SkiaSharp.ShadowDusk package installs. It runs before <see cref="RenderTargetEffectResolver"/>
    /// and is handed that resolver to fall back to, so assigning <see cref="RenderTargetEffectResolver"/> before or after
    /// <c>GumService.Initialize</c> neither replaces ShadowDusk nor is replaced by it. Game code does not assign it.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Func<Gum.ShaderSource, Func<Gum.ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?>? RenderTargetEffectAddOnResolver
    {
        get => _renderTargetEffectResolvers.AddOnResolver;
        set => _renderTargetEffectResolvers.AddOnResolver = value;
    }

    /// <summary>
    /// Resolves <paramref name="source"/> the way <c>SourceShaderFile</c> does: through the ShadowDusk package's resolver
    /// when it is installed, then <see cref="RenderTargetEffectResolver"/>. Null when no resolver is registered or every
    /// one declined. A resolver that fails throws.
    /// </summary>
    public static SKRuntimeEffect? ResolveRenderTargetEffect(Gum.ShaderSource source) => _renderTargetEffectResolvers.Resolve(source);

    private static readonly Gum.ShaderResolverSlot<SKRuntimeEffect> _renderTargetEffectResolvers =
        new Gum.ShaderResolverSlot<SKRuntimeEffect> { SourceResolver = SkiaGum.Content.SkSlRuntimeEffectLoader.Load };

    private const string ShadowDuskPackageId = "Gum.SkiaSharp.ShadowDusk";

    /// <summary>
    /// Resolves <see cref="RenderTargetEffectResolver"/> and stores the result in the container's
    /// <see cref="RenderingLibrary.Graphics.IRenderTargetRenderable.RenderTargetEffect"/> slot. Mirrors
    /// <c>Gum.Wireframe.CustomSetPropertyOnRenderable.AssignSourceShaderFileOnContainer</c>: the
    /// resolved effect is cached in <see cref="global::RenderingLibrary.Content.LoaderManager"/> by
    /// normalized path so a shader referenced by multiple containers compiles once, and a failed
    /// resolve honors <see cref="GraphicalUiElement.MissingFileBehavior"/>. That XNA-like/raylib
    /// dispatcher lives in a separate assembly graph SkiaGum doesn't reference, so it can't be called
    /// directly -- this is a parallel copy, not a shared call. With the resolver set to null, this is a
    /// graceful no-op (the container renders unshaded).
    /// </summary>
    private static void AssignSourceShaderFileOnContainer(
        RenderingLibrary.Graphics.InvisibleRenderable effectOwner, GraphicalUiElement graphicalUiElement, string? value)
    {
        // First, so the container's shader variables follow the file whatever happens below (#7010).
        RenderingLibrary.Graphics.ShaderParameterVariables.SetShaderFile(effectOwner, value);

        if (string.IsNullOrEmpty(value))
        {
            effectOwner.RenderTargetEffect = null;
            return;
        }

        // Unlike the other runtimes, null here is a choice, not a missing package: the default resolver
        // compiles .sksl, so the game that clears it opted out of SourceShaderFile (issue #3998).
        if (!_renderTargetEffectResolvers.HasResolver)
        {
            return;
        }

        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;

        if (ToolsUtilities.FileManager.IsRelative(value) && ToolsUtilities.FileManager.IsUrl(value) == false)
        {
            string prefixed = ToolsUtilities.FileManager.RemoveDotDotSlash(ToolsUtilities.FileManager.RelativeDirectory + value);

            // Prefer the path relative to the loaded project's directory. When that misses, try a
            // loose shader shipped next to the executable (#4001), which holds whatever the working
            // directory is (#9384), then the working directory itself, which `dotnet run` and IDEs
            // may set to a source folder. FileExists also probes FileManager.CustomGetStreamFromFile,
            // so a bundled shader counts as existing. The fallbacks are absolute because ShaderSource
            // opens a relative path against RelativeDirectory, which would miss the file again.
            string nextToExecutable = System.IO.Path.Combine(AppContext.BaseDirectory, value);
            if (ToolsUtilities.FileManager.FileExists(prefixed))
            {
                value = prefixed;
            }
            else if (System.IO.File.Exists(nextToExecutable))
            {
                value = System.IO.Path.GetFullPath(nextToExecutable);
            }
            else if (System.IO.File.Exists(value))
            {
                value = System.IO.Path.GetFullPath(value);
            }
        }

        // LoaderManager caches disposables by normalized path (same convention as the texture cache)
        // so a shader referenced by multiple containers compiles once.
        if (loaderManager.CacheTextures)
        {
            var cachedEffect = loaderManager.GetDisposable(value);
            if (cachedEffect is SKRuntimeEffect cachedSkRuntimeEffect)
            {
                effectOwner.RenderTargetEffect = cachedSkRuntimeEffect;
                return;
            }
        }

        SKRuntimeEffect? resolvedEffect = null;
        Exception? resolveException = null;
        try
        {
            resolvedEffect = _renderTargetEffectResolvers.Resolve(Gum.ShaderSource.FromFile(value));
        }
        catch (Exception ex)
        {
            resolveException = ex;
        }

        if (resolvedEffect == null)
        {
            // Resolver registered but couldn't produce an effect (missing file or compile error).
            // Mirror Sprite source-file handling: honor MissingFileBehavior, else report the error.
            if (RenderingLibrary.Graphics.ShaderResolverRequirement.IsCompileFailure(resolveException))
            {
                // The file was read and the compiler rejected it, so "check if the file exists" would mislead.
                string compileMessage = RenderingLibrary.Graphics.ShaderResolverRequirement.BuildCompileFailureMessage(value, graphicalUiElement.Tag, resolveException!);
                if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
                {
                    throw new System.IO.FileNotFoundException(compileMessage, resolveException);
                }
                effectOwner.RenderTargetEffect = null;
                RaisePropertyAssignmentError(compileMessage);
                return;
            }

            string message = "Error setting SourceShaderFile on Container";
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
                message += "\n" + RenderingLibrary.Graphics.ShaderResolverRequirement.BuildDeclinedHint(ShadowDuskPackageId);
            }
            if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
            {
                throw new System.IO.FileNotFoundException(message, resolveException);
            }
            effectOwner.RenderTargetEffect = null;
            RaisePropertyAssignmentError(resolveException != null ? message + "\n" + resolveException : message);
            return;
        }

        if (loaderManager.CacheTextures)
        {
            loaderManager.AddDisposable(value, resolvedEffect);
        }

        effectOwner.RenderTargetEffect = resolvedEffect;
    }

    // Standard variables of renderables with no dedicated branch above. Reflection used to find them (#8615);
    // the conversions are the ones it made. Through the runtime when there is one, so its PropertyChanged fires.
    private static bool TrySetRenderableOnlyProperty(IRenderableIpso renderable, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        try
        {
            switch (renderable)
            {
                case VectorSprite vectorSprite:
                    SvgRuntime? svgRuntime = graphicalUiElement as SvgRuntime;
                    switch (propertyName)
                    {
                        case nameof(VectorSprite.Alpha):
                            int alpha = System.Convert.ToInt32(value);
                            if (svgRuntime != null) svgRuntime.Alpha = alpha; else vectorSprite.Alpha = alpha;
                            return true;
                        case nameof(VectorSprite.Red):
                            int red = System.Convert.ToInt32(value);
                            if (svgRuntime != null) svgRuntime.Red = red; else vectorSprite.Red = red;
                            return true;
                        case nameof(VectorSprite.Green):
                            int green = System.Convert.ToInt32(value);
                            if (svgRuntime != null) svgRuntime.Green = green; else vectorSprite.Green = green;
                            return true;
                        case nameof(VectorSprite.Blue):
                            int blue = System.Convert.ToInt32(value);
                            if (svgRuntime != null) svgRuntime.Blue = blue; else vectorSprite.Blue = blue;
                            return true;
                        // Nothing on Skia draws an Svg's blend.
                        case "Blend":
                            graphicalUiElement.RecordVariableWithoutMember(propertyName, value);
                            return true;
                    }
                    break;
                // Nothing on Skia draws a LottieAnimation's blend.
                case LottieAnimation when propertyName == "Blend":
                    graphicalUiElement.RecordVariableWithoutMember(propertyName, value);
                    return true;
            }
        }
        catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
        {
            return false;
        }
        return false;
    }

    private static bool TrySetPropertyOnPolygon(Polygon asPolygon, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch(propertyName)
        {
            case "Points":
                if(value is List<System.Numerics.Vector2> vector2s)
                {
                    var toAssign = new List<SKPoint>();
                    toAssign.AddRange(vector2s.Select(item => new SKPoint(item.X, item.Y)));
                    asPolygon.Points = toAssign;
                    return true;
                }
                //asPolygon.Points = ;
                break;
        }
        return false;
    }

    // Converts as the reflection fallback did; false for a value it could not convert, which it skipped.
    private static bool TryConvert<T>(object value, Func<object, T> convert, out T result)
    {
        try
        {
            result = convert(value);
            return true;
        }
        catch (System.Exception exception) when (exception is System.FormatException or System.InvalidCastException or System.OverflowException or System.ArgumentException)
        {
            result = default!;
            return false;
        }
    }

    private static bool TrySetPropertyOnNineSlice(NineSlice asNineSlice, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        var nineSliceRuntime = graphicalUiElement as NineSliceRuntime;

        switch(propertyName)
        {
            case "SourceFile":
                graphicalUiElement.ChangeRenderableAndUpdateLayout((value: value as string, asNineSlice, graphicalUiElement),
                    static state => AssignSourceFileOnNineSlice(state.value, state.asNineSlice, state.graphicalUiElement));
                return true;
            // Through the runtime when there is one, so its PropertyChanged fires; else (a Forms-behavior root, which
            // builds as a DefaultFromFile*Runtime, #8720) straight to the renderable.
            case nameof(NineSlice.Alpha): if (nineSliceRuntime != null) { nineSliceRuntime.Alpha = (int)value; } else { asNineSlice.Alpha = (int)value; } return true;
            case nameof(NineSlice.Red): if (nineSliceRuntime != null) { nineSliceRuntime.Red = (int)value; } else { asNineSlice.Red = (int)value; } return true;
            case nameof(NineSlice.Green): if (nineSliceRuntime != null) { nineSliceRuntime.Green = (int)value; } else { asNineSlice.Green = (int)value; } return true;
            case nameof(NineSlice.Blue): if (nineSliceRuntime != null) { nineSliceRuntime.Blue = (int)value; } else { asNineSlice.Blue = (int)value; } return true;
            case nameof(NineSlice.Color):
                SKColor? nineSliceColor = value switch { System.Drawing.Color drawingColor => drawingColor.ToSkia(), SKColor skColor => skColor, _ => null };
                if (nineSliceColor == null)
                {
                    break;
                }
                if (nineSliceRuntime != null) { nineSliceRuntime.Color = nineSliceColor.Value; } else { asNineSlice.Color = nineSliceColor.Value; }
                return true;
            case "Blend": if (nineSliceRuntime != null) { nineSliceRuntime.Blend = (Gum.RenderingLibrary.Blend)value; } else { asNineSlice.Blend = (Gum.RenderingLibrary.Blend)value; } return true;
            // Reflection reached these only through the runtime or the renderable (#8615). Through the runtime
            // when there is one, so its PropertyChanged fires.
            // A value that does not convert falls through and is skipped, as reflection skipped it.
            case nameof(NineSliceRuntime.Animate):
                if (!TryConvert(value, System.Convert.ToBoolean, out bool animate))
                {
                    break;
                }
                if (nineSliceRuntime != null)
                {
                    nineSliceRuntime.Animate = animate;
                }
                else
                {
                    asNineSlice.AnimationLogic.Animate = animate;
                }
                return true;
            case nameof(NineSliceRuntime.CurrentChainName):
                if (nineSliceRuntime != null) { nineSliceRuntime.CurrentChainName = (string)value; }
                else
                {
                    asNineSlice.AnimationLogic.CurrentChainName = (string)value;
                    graphicalUiElement.UpdateTextureValuesAfterChainChange(asNineSlice, asNineSlice.AnimationLogic.UpdateToCurrentAnimationFrame());
                    graphicalUiElement.UpdateLayout();
                }
                return true;
            case nameof(NineSliceRuntime.ColorOperation):
                if (!TryConvert(value, GraphicalUiElement.ToEnum<ColorOperation>, out ColorOperation nineSliceColorOperation))
                {
                    break;
                }
                if (nineSliceRuntime != null)
                {
                    nineSliceRuntime.ColorOperation = nineSliceColorOperation;
                }
                else
                {
                    asNineSlice.ColorOperation = nineSliceColorOperation;
                }
                return true;
            case nameof(NineSliceRuntime.BorderScale): if (nineSliceRuntime != null) { nineSliceRuntime.BorderScale = (float)value; } else { asNineSlice.BorderScale = (float)value; } return true;
            case nameof(NineSliceRuntime.CustomBorderScaleLeft): if (nineSliceRuntime != null) { nineSliceRuntime.CustomBorderScaleLeft = (float?)value; } else { asNineSlice.CustomBorderScaleLeft = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomBorderScaleTop): if (nineSliceRuntime != null) { nineSliceRuntime.CustomBorderScaleTop = (float?)value; } else { asNineSlice.CustomBorderScaleTop = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomBorderScaleRight): if (nineSliceRuntime != null) { nineSliceRuntime.CustomBorderScaleRight = (float?)value; } else { asNineSlice.CustomBorderScaleRight = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomBorderScaleBottom): if (nineSliceRuntime != null) { nineSliceRuntime.CustomBorderScaleBottom = (float?)value; } else { asNineSlice.CustomBorderScaleBottom = (float?)value; } return true;
            case nameof(NineSliceRuntime.IsTilingMiddleSections): if (nineSliceRuntime != null) { nineSliceRuntime.IsTilingMiddleSections = (bool)value; } else { asNineSlice.IsTilingMiddleSections = (bool)value; } return true;
            case nameof(NineSliceRuntime.CustomFrameTextureCoordinateWidth): if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateWidth = (float?)value; } else { asNineSlice.CustomFrameTextureCoordinateWidth = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomFrameTextureCoordinateLeft): if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateLeft = (float?)value; } else { asNineSlice.CustomFrameTextureCoordinateLeft = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomFrameTextureCoordinateTop): if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateTop = (float?)value; } else { asNineSlice.CustomFrameTextureCoordinateTop = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomFrameTextureCoordinateRight): if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateRight = (float?)value; } else { asNineSlice.CustomFrameTextureCoordinateRight = (float?)value; } return true;
            case nameof(NineSliceRuntime.CustomFrameTextureCoordinateBottom): if (nineSliceRuntime != null) { nineSliceRuntime.CustomFrameTextureCoordinateBottom = (float?)value; } else { asNineSlice.CustomFrameTextureCoordinateBottom = (float?)value; } return true;
        }
        return false;
    }

    private static void AssignSourceFileOnNineSlice(string? value, NineSlice asNineSlice, GraphicalUiElement graphicalUiElement)
    {
        if (string.IsNullOrEmpty(value))
        {
            asNineSlice.Texture = null;
        }
        else if (AnimationChainListFileLoader.IsAnimationChainFile(value))
        {
            AssignAnimationChainSourceFile(value, asNineSlice.AnimationLogic, asNineSlice, graphicalUiElement);
        }
        else
        {
            // The MonoGame/raylib NineSlice falls back to a placeholder or no texture and raises no event, so none here either.
            asNineSlice.Texture = SourceFileLoading.Load<SKBitmap>(value, graphicalUiElement, nameof(NineSlice), raiseError: false);
        }
    }

    // An .achx/.achj SourceFile loads animation chains instead of a texture, the same as the
    // MonoGame/raylib dispatcher (issue #5226). The first frame supplies the texture.
    private static void AssignAnimationChainSourceFile(string value, AnimationChainLogic animationLogic,
        ITextureCoordinate renderable, GraphicalUiElement graphicalUiElement)
    {
        var loaderManager = global::RenderingLibrary.Content.LoaderManager.Self;
        try
        {
            animationLogic.AnimationChains = AnimationChainListFileLoader.Load(ref value, loaderManager);
        }
        catch (Exception ex)
        {
            // Honor MissingFileBehavior, else report the error, as the MonoGame/raylib dispatcher does.
            string message = $"Error setting SourceFile";
            if (graphicalUiElement.Tag != null)
            {
                message += $" in {graphicalUiElement.Tag}";
            }
            message += $"\n{value}";
            message += "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory";
            message += "\nThe current relative directory is:\n" + ToolsUtilities.FileManager.RelativeDirectory;
            if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
            {
                throw new System.IO.FileNotFoundException(message, ex);
            }
            animationLogic.AnimationChains = null;
            RaisePropertyAssignmentError(message + "\n" + ex);
        }
        animationLogic.RefreshCurrentChainToDesiredName();
        graphicalUiElement.UpdateTextureValuesAfterChainChange(renderable, animationLogic.UpdateToCurrentAnimationFrame());
    }

    private static bool TrySetPropertyOnSprite(Sprite asSprite, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        var spriteRuntime = graphicalUiElement as SpriteRuntime;

        switch(propertyName)
        {
            case "SourceFile":
                var asString = value as string;
                SKBitmap? image = null;
                if (!string.IsNullOrEmpty(asString))
                {
                    if (AnimationChainListFileLoader.IsAnimationChainFile(asString))
                    {
                        AssignAnimationChainSourceFile(asString, asSprite.AnimationLogic, asSprite, graphicalUiElement);
                        return true;
                    }
                    image = SourceFileLoading.Load<SKBitmap>(asString, graphicalUiElement, nameof(Sprite));
                }
                // Through the runtime when there is one. Either way a size read from the texture is laid out again.
                if (spriteRuntime != null)
                {
                    spriteRuntime.Texture = image;
                }
                else
                {
                    graphicalUiElement.ChangeRenderableAndUpdateLayout((asSprite, image), static state => state.asSprite.Texture = state.image);
                }
                return true;
            // Through the runtime when there is one, so its PropertyChanged fires; else (a Forms-behavior root, which
            // builds as a DefaultFromFile*Runtime, #8720) straight to the renderable.
            case nameof(Sprite.Alpha): if (spriteRuntime != null) { spriteRuntime.Alpha = (int)value; } else { asSprite.Alpha = (int)value; } return true;
            case nameof(Sprite.Red): if (spriteRuntime != null) { spriteRuntime.Red = (int)value; } else { asSprite.Red = (int)value; } return true;
            case nameof(Sprite.Green): if (spriteRuntime != null) { spriteRuntime.Green = (int)value; } else { asSprite.Green = (int)value; } return true;
            case nameof(Sprite.Blue): if (spriteRuntime != null) { spriteRuntime.Blue = (int)value; } else { asSprite.Blue = (int)value; } return true;
            case nameof(Sprite.Color):
                SKColor? spriteColor = value switch { System.Drawing.Color drawingColor => drawingColor.ToSkia(), SKColor skColor => skColor, _ => null };
                if (spriteColor == null)
                {
                    break;
                }
                if (spriteRuntime != null) { spriteRuntime.Color = spriteColor.Value; } else { asSprite.Color = spriteColor.Value; }
                return true;
            case "Blend": if (spriteRuntime != null) { spriteRuntime.Blend = (Gum.RenderingLibrary.Blend)value; } else { asSprite.Blend = (Gum.RenderingLibrary.Blend)value; } return true;
            // Reflection used to write these to the renderable (#8615). Through the runtime when there is one,
            // so its PropertyChanged fires.
            // A value that does not convert falls through and is skipped, as reflection skipped it.
            case nameof(SpriteRuntime.FlipVertical):
                if (!TryConvert(value, System.Convert.ToBoolean, out bool flipVertical))
                {
                    break;
                }
                if (spriteRuntime != null)
                {
                    spriteRuntime.FlipVertical = flipVertical;
                }
                else
                {
                    asSprite.FlipVertical = flipVertical;
                }
                return true;
            case nameof(SpriteRuntime.ColorOperation):
                if (!TryConvert(value, GraphicalUiElement.ToEnum<ColorOperation>, out ColorOperation spriteColorOperation))
                {
                    break;
                }
                if (spriteRuntime != null)
                {
                    spriteRuntime.ColorOperation = spriteColorOperation;
                }
                else
                {
                    asSprite.ColorOperation = spriteColorOperation;
                }
                return true;
            case "Animate": if (spriteRuntime != null) { spriteRuntime.Animate = (bool)value; } else { asSprite.AnimationLogic.Animate = (bool)value; } return true;
            case "CurrentChainName":
                if (spriteRuntime != null) { spriteRuntime.CurrentChainName = (string)value; } else { asSprite.AnimationLogic.CurrentChainName = (string)value; }
                graphicalUiElement.UpdateTextureValuesAfterChainChange(asSprite, asSprite.AnimationLogic.UpdateToCurrentAnimationFrame());
                graphicalUiElement.UpdateLayout();
                return true;
            case nameof(SpriteRuntime.RenderTargetTextureSource):
                if (spriteRuntime != null)
                {
                    if (value == null)
                    {
                        spriteRuntime.RenderTargetTextureSource = null;
                    }
                    else if (value is IRenderableIpso renderableIpso)
                    {
                        spriteRuntime.RenderTargetTextureSource = renderableIpso;
                    }
                    else if (value is string sourceName)
                    {
                        spriteRuntime.RenderTargetTextureSource =
                            (graphicalUiElement.GetTopParent() as GraphicalUiElement)?.FindByName(sourceName);
                    }
                    return true;
                }
                break;
        }
        return false;
    }

    private static bool TrySetPropertyOnSvg(VectorSprite asSvg, GraphicalUiElement graphicalUiElement, string propertyName, object value)
    {
        switch(propertyName) 
        {
            case "SourceFile":
                asSvg.Texture = SourceFileLoading.Load<Svg.Skia.SKSvg>(value as string, graphicalUiElement, "Svg");
                graphicalUiElement.UpdateLayout();
                return true;
        }
        return false;
    }

    private static bool TrySetPropertyOnText(Text text, GraphicalUiElement gue, string propertyName, object value)
    {
        bool handled = false;

        var gueAsTextRuntime = gue as TextRuntime;

        void ReactToFontValueChange()
        {
            // Lays out too when the text's measured size changed.
            gue.UpdateToFontValues();
            handled = true;
        }

        if (propertyName == "Text" || propertyName == "TextNoTranslate")
        {
            if (gue.WidthUnits == DimensionUnitType.RelativeToChildren ||
                // If height is relative to children, it could be in a stack
                gue.HeightUnits == DimensionUnitType.RelativeToChildren)
            {
                // make it have no line wrap width before assignign the text:
                text.Width = 0;
            }

            var valueAsString = value as string;

            // Track the original (untranslated) value so a language switch can re-translate this
            // element via TryGetLocalizationKey; "TextNoTranslate" always clears the tracked key so
            // user input / explicit literals aren't re-translated later. Mirrors the MonoGame/Raylib
            // copies (Gum/Wireframe/CustomSetPropertyOnRenderable.cs).
            if (propertyName == "TextNoTranslate")
            {
                _localizationKeys.Remove(gue);
            }
            else if (LocalizationService != null && valueAsString != null)
            {
                _localizationKeys.AddOrUpdate(gue, valueAsString);
            }
            else
            {
                _localizationKeys.Remove(gue);
            }

            var rawText = valueAsString;
            var shouldTranslate = gue is not Gum.GueDeriving.TextRuntime textRuntimeForLocalization
                || textRuntimeForLocalization.LocalizeText;
            if (LocalizationService != null && rawText != null && propertyName == "Text" && shouldTranslate)
            {
                rawText = LocalizationService.Translate(rawText);
            }

            // SkiaGum honors BBCode inline styling too (issue #3679), but unlike the MonoGame copy
            // (which strips tags here via SetBbCodeText and stores the markup in StoredMarkupText),
            // the Skia Text renderable parses the markup lazily when it builds its RichTextKit
            // TextBlock. So the raw (possibly translated) value flows straight through; a value
            // containing [Color=..]/[FontSize=..]/bold/italic tags renders as mixed per-run styling.
            text.RawText = rawText;
            // we want to update if the text's size is based on its "children" (the letters it contains)
            if (gue.WidthUnits == DimensionUnitType.RelativeToChildren ||
                // If height is relative to children, it could be in a stack
                gue.HeightUnits == DimensionUnitType.RelativeToChildren)
            {
                gue.UpdateLayout();
            }
            // The MonoGame/Raylib dispatcher delegates "Text"/"TextNoTranslate" to
            // TextRuntime.Text/SetTextNoTranslate, which each explicitly notify. This method sets
            // RawText directly instead (can't delegate there without re-entering SetProperty and
            // recursing), so it must notify itself -- otherwise TextBoxBase.OnTextChanged (and the
            // placeholder-visibility/TextChangedByUi behavior it drives) never runs when a Skia-family
            // host's Text changes via SetProperty, e.g. every character a TextBox user types.
            gueAsTextRuntime?.NotifyTextChanged();
            handled = true;
        }
        else if (propertyName == "LocalizeText")
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.LocalizeText = (bool)value;
            }
            handled = true;
        }
        else if (propertyName == "IsBbCodeEnabled")
        {
            // TextRuntime owns the re-parse and re-layout (#8329).
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.IsBbCodeEnabled = (bool)value;
            }
            handled = true;
        }
        else if (propertyName == "Font Scale" || propertyName == "FontScale")
        {
            // TextRuntime.FontScale's own setter lays out; the renderable branch (a Text root that is
            // not a TextRuntime, #8713) lays out when the size depends on the letters, as the core
            // dispatcher's renderable branch does.
            if (gueAsTextRuntime != null) { gueAsTextRuntime.FontScale = (float)value; }
            else
            {
                text.FontScale = (float)value;
                if (gue.WidthUnits == DimensionUnitType.RelativeToChildren ||
                    gue.HeightUnits == DimensionUnitType.RelativeToChildren)
                {
                    gue.UpdateLayout();
                }
            }
            handled = true;
        }
        else if (propertyName == "Font")
        {
            if(gueAsTextRuntime != null)
            {
                gueAsTextRuntime.Font = value as string;
            }

            ReactToFontValueChange();
        }
        // #3670/#3703: these had no dispatch arm at all, so setting either by the SetProperty/string
        // path (state application, codegen, BBCode) was a silent no-op on Skia -- unlike XNA-like/raylib,
        // which have had this arm since CustomFontFile existed.
        else if (propertyName == nameof(gueAsTextRuntime.UseCustomFont))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.UseCustomFont = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(gueAsTextRuntime.CustomFontFile))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.CustomFontFile = value as string;
            }
            ReactToFontValueChange();
        }
        // Typeface (#3708): an explicit SKTypeface override. Unlike UseCustomFont/CustomFontFile
        // above, this does NOT call ReactToFontValueChange() -- that re-resolves via
        // UpdateToFontValues() (the normal FontName/FontSize path), which would immediately stomp
        // an explicit override. The property setter lays out.
        else if (propertyName == nameof(gueAsTextRuntime.Typeface))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.Typeface = value as SkiaSharp.SKTypeface;
            }
            handled = true;
        }


        else if (propertyName == nameof(gueAsTextRuntime.FontSize))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.FontSize = Convert.ToSingle(value);
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(gueAsTextRuntime.OutlineThickness))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.OutlineThickness = (int)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(gueAsTextRuntime.IsItalic))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.IsItalic = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(gueAsTextRuntime.IsBold))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.IsBold = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(gueAsTextRuntime.UseFontSmoothing))
        {
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.UseFontSmoothing = (bool)value;
            }
            ReactToFontValueChange();
        }
        else if (propertyName == nameof(Blend))
        {
#if SKIA
            // Mirror of the XNALIKE Blend arm in Gum/Wireframe/CustomSetPropertyOnRenderable.cs,
            // which sets textRenderable.BlendState. Skia has no BlendState; it applies the Gum
            // Blend as an SKPaint.BlendMode at render time (see Text.GetRenderPaint), so the same
            // dispatch just assigns the nullable Blend property. (issue #3676)
            // Redispatched onto TextRuntime (issue #3706/ADR 0010): TextRuntime.Blend already
            // forwards to ContainedText.Blend, so this is a structural no-op, not a behavior change.
            if (gueAsTextRuntime != null) { gueAsTextRuntime.Blend = (Gum.RenderingLibrary.Blend)value; } else { text.Blend = (Gum.RenderingLibrary.Blend)value; }
            handled = true;
#endif
        }
        else if (propertyName == "Alpha")
        {
#if MONOGAME || XNA4
            int valueAsInt = (int)value;
            ((Text)mContainedObjectAsIpso).Alpha = valueAsInt;
            handled = true;
#endif
            // Issue #3706/ADR 0010: previously had no live dispatch arm at all (the block above is
            // dead -- this method only compiles under SKIA). Worked by accident via the reflection
            // fallback (SkiaGum.Renderables.Text.Alpha is `int`, an exact type match), so this is a
            // consistency/perf fix, not a behavior change.
            if (gueAsTextRuntime != null) { gueAsTextRuntime.Alpha = (int)value; } else { text.Alpha = (int)value; }
            handled = true;
        }
        else if (propertyName == "Red")
        {
            int valueAsInt = (int)value;
            if (gueAsTextRuntime != null) { gueAsTextRuntime.Red = valueAsInt; } else { text.Red = valueAsInt; }
            handled = true;
        }
        else if (propertyName == "Green")
        {
            int valueAsInt = (int)value;
            if (gueAsTextRuntime != null) { gueAsTextRuntime.Green = valueAsInt; } else { text.Green = valueAsInt; }
            handled = true;
        }
        else if (propertyName == "Blue")
        {
            int valueAsInt = (int)value;
            if (gueAsTextRuntime != null) { gueAsTextRuntime.Blue = valueAsInt; } else { text.Blue = valueAsInt; }
            handled = true;
        }
        else if (propertyName == "Color")
        {
#if MONOGAME || XNA4
            var valueAsColor = (Color)value;
            ((Text)mContainedObjectAsIpso).Color = valueAsColor;
            handled = true;
#endif
            // Issue #3706/ADR 0010: this dispatch arm was dead (see the Alpha comment above), and
            // unlike Alpha, Color was a genuine bug -- SkiaGum.Renderables.Text.Color is SKColor, and
            // SetProperty("Color", ...) passes a boxed System.Drawing.Color, so the reflection
            // fallback's Convert.ChangeType threw internally and silently swallowed the assignment.
            if (value is System.Drawing.Color drawingColor)
            {
                if (gueAsTextRuntime != null) { gueAsTextRuntime.Color = drawingColor.ToSkia(); } else { text.Color = drawingColor.ToSkia(); }
            }
            handled = true;
        }

        else if (propertyName == "HorizontalAlignment")
        {
            if (gueAsTextRuntime != null) { gueAsTextRuntime.HorizontalAlignment = (RenderingLibrary.Graphics.HorizontalAlignment)value; } else { text.HorizontalAlignment = (RenderingLibrary.Graphics.HorizontalAlignment)value; }
            handled = true;
        }
        else if (propertyName == "VerticalAlignment")
        {
            if (gueAsTextRuntime != null) { gueAsTextRuntime.VerticalAlignment = (VerticalAlignment)value; } else { text.VerticalAlignment = (VerticalAlignment)value; }
            handled = true;
        }
        else if (propertyName == "MaxLettersToShow")
        {
#if SKIA
            // Mirror of the XNALIKE MaxLettersToShow arm in Gum/Wireframe/CustomSetPropertyOnRenderable.cs.
            // Skia honors this as a paint-only typewriter reveal on the renderable (see Text.Render /
            // Text.GetVisibleWrappedText); the assignment is otherwise identical. (issue #3678)
            // Redispatched onto TextRuntime (issue #3706/ADR 0010) for consistency with core.
            if (gueAsTextRuntime != null) { gueAsTextRuntime.MaxLettersToShow = (int?)value; } else { text.MaxLettersToShow = (int?)value; }
            handled = true;
#endif
        }
        else if (propertyName == nameof(gueAsTextRuntime.LineHeightMultiplier))
        {
            // Issue #3706/ADR 0010: had no dispatch arm at all. Worked by accident via the
            // reflection fallback (SkiaGum.Renderables.Text.LineHeightMultiplier is `float`, an
            // exact type match), so this is a consistency/perf fix, not a behavior change.
            if (gueAsTextRuntime != null) { gueAsTextRuntime.LineHeightMultiplier = (float)value; }
            else if (text.LineHeightMultiplier != (float)value)
            {
                text.LineHeightMultiplier = (float)value;
                gue.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == nameof(gueAsTextRuntime.LetterSpacing))
        {
            if (gueAsTextRuntime != null) { gueAsTextRuntime.LetterSpacing = (float)value; }
            else if (text.LetterSpacing != (float)value)
            {
                text.LetterSpacing = (float)value;
                gue.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == nameof(gueAsTextRuntime.MaxNumberOfLines))
        {
            // Issue #3706/ADR 0010: same as LineHeightMultiplier above -- worked by accident via
            // the reflection fallback (SkiaGum.Renderables.Text.MaxNumberOfLines is `int?`, an
            // exact type match).
            if (gueAsTextRuntime != null) { gueAsTextRuntime.MaxNumberOfLines = (int?)value; }
            else if (text.MaxNumberOfLines != (int?)value)
            {
                text.MaxNumberOfLines = (int?)value;
                gue.UpdateLayout();
            }
            handled = true;
        }

        else if (propertyName == nameof(TextOverflowHorizontalMode))
        {
            // Issue #3706/ADR 0010: this arm never set handled = true (the same incidental bug
            // ADR 0009 fixed in the core dispatcher's copy of this property), so every assignment
            // redundantly fell through to reflection afterward. Redispatched onto TextRuntime, which
            // already implements the identical enum-to-bool mapping this used to duplicate.
            bool isEllipsis = (TextOverflowHorizontalMode)value == TextOverflowHorizontalMode.EllipsisLetter;
            if (gueAsTextRuntime != null) { gueAsTextRuntime.TextOverflowHorizontalMode = (TextOverflowHorizontalMode)value; }
            else if (text.IsTruncatingWithEllipsisOnLastLine != isEllipsis)
            {
                text.IsTruncatingWithEllipsisOnLastLine = isEllipsis;
                gue.UpdateLayout();
            }
            handled = true;
        }
        else if (propertyName == nameof(TextOverflowVerticalMode))
        {
            // Through the GraphicalUiElement property so its backing field (read by layout coordination and
            // DialogBox pagination) follows, then Refresh applies the RelativeToChildren-forces-SpillOver
            // rule. Identical to the core dispatcher (#6403).
            gue.TextOverflowVerticalMode = (TextOverflowVerticalMode)value;
            gue.RefreshTextOverflowVerticalMode();
            handled = true;
        }
        // Standalone drop shadow (issue #3674, #6403). Set on the TextRuntime, whose setters keep the runtime
        // property current and push every dropshadow field to the renderable through
        // SystemManagers.UpdateFonts, exactly like the core dispatcher. Writing only the renderable left
        // TextRuntime.HasDropshadow etc. stale. A GraphicalUiElement that holds a Text but is not a TextRuntime
        // has no runtime property to keep, so the renderable is written directly.
        else if (propertyName == nameof(TextRuntime.HasDropshadow))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.HasDropshadow = (bool)value;
            else text.HasDropshadow = (bool)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowOffsetX))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowOffsetX = (float)value;
            else text.DropshadowOffsetX = (float)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowOffsetY))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowOffsetY = (float)value;
            else text.DropshadowOffsetY = (float)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowBlur))
        {
            // The scalar seeds both Skia per-axis blurs on the runtime, which pushes them to the renderable.
            if (gueAsTextRuntime != null)
            {
                gueAsTextRuntime.DropshadowBlur = (float)value;
            }
            else
            {
                text.DropshadowBlurX = (float)value;
                text.DropshadowBlurY = (float)value;
            }
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowBlurX))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowBlurX = (float)value;
            else text.DropshadowBlurX = (float)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowBlurY))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowBlurY = (float)value;
            else text.DropshadowBlurY = (float)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowRed))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowRed = (int)value;
            else text.DropshadowRed = (int)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowGreen))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowGreen = (int)value;
            else text.DropshadowGreen = (int)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowBlue))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowBlue = (int)value;
            else text.DropshadowBlue = (int)value;
            handled = true;
        }
        else if (propertyName == nameof(TextRuntime.DropshadowAlpha))
        {
            if (gueAsTextRuntime != null) gueAsTextRuntime.DropshadowAlpha = (int)value;
            else text.DropshadowAlpha = (int)value;
            handled = true;
        }

        return handled;
    }

#endif

}
