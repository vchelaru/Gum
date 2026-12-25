using System.Reflection;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// A cut standard default state (StandardDefaultDelta) is only right while every static value a runtime's
/// constructor reads is watched. This lists every writable public static on the standard runtimes, so a new one
/// fails here until it is classified: read by the constructor (and registered with RegisterConstructorInputs) or not.
/// </summary>
public class StandardDefaultDeltaConstructorInputsTests
{
#pragma warning disable CS0618 // obsolete runtimes are still the stock runtimes of their standards
    private static readonly Type[] StandardRuntimes =
    {
        typeof(global::MonoGameGum.GueDeriving.ContainerRuntime), typeof(Gum.GueDeriving.ContainerRuntime),
        typeof(global::MonoGameGum.GueDeriving.ColoredRectangleRuntime),
        typeof(global::MonoGameGum.GueDeriving.NineSliceRuntime),
        typeof(global::MonoGameGum.GueDeriving.SpriteRuntime),
        typeof(global::MonoGameGum.GueDeriving.TextRuntime),
        typeof(global::MonoGameGum.GueDeriving.PolygonRuntime),
        typeof(global::MonoGameGum.GueDeriving.CircleRuntime), typeof(Gum.GueDeriving.CircleRuntime),
        typeof(global::MonoGameGum.GueDeriving.RectangleRuntime), typeof(Gum.GueDeriving.RectangleRuntime),
        typeof(Gum.GueDeriving.ArcRuntime), typeof(Gum.GueDeriving.LineRuntime), typeof(Gum.GueDeriving.SvgRuntime),
    };
#pragma warning restore CS0618

    // Statics the constructors read; each declaring type registers them with StandardDefaultDelta.
    private static readonly HashSet<string> ReadByConstructor = new()
    {
        "ColoredRectangleRuntime.DefaultWidth", "ColoredRectangleRuntime.DefaultHeight",
        "NineSliceRuntime.DefaultTextureLeft", "NineSliceRuntime.DefaultTextureTop",
        "NineSliceRuntime.DefaultTextureWidth", "NineSliceRuntime.DefaultTextureHeight",
        "NineSliceRuntime.DefaultTextureAddress",
        "TextRuntime.DefaultFont", "TextRuntime.DefaultFontSize", "TextRuntime.DefaultTypeface",
        "TextRuntime.DefaultCustomFont", "TextRuntime.AssignFontInConstructor",
    };

    // Statics no constructor reads.
    private static readonly HashSet<string> NotReadByConstructor = new()
    {
        // Chooses which runtime types get registered, not what a constructor sets.
        "AposShapeRuntime.IsSvgRuntimeEnabled",
        "AposShapeRuntime.IsLottieAnimationRuntimeEnabled",
        // Marked not functional; nothing reads it.
        "NineSliceRuntime.DefaultSourceFile",
        // Read when a font is built or drawn, not by the constructor. Text font variables are always applied.
        "TextRuntime.MaxInMemoryFontAtlasSize", "TextRuntime.MissingCharacterBehavior",
        "TextRuntime.OversamplingRegenerateThresholdPixels", "TextRuntime.UseAutomaticFontGrowth",
        "TextRuntime.UseFontOversampling",
    };

    private static IEnumerable<string> WritableStatics(Type type)
    {
        for (Type? t = type; t != null && t != typeof(GraphicalUiElement) && t != typeof(InteractiveGue); t = t.BaseType)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (FieldInfo field in t.GetFields(flags))
            {
                if (!field.IsInitOnly && !field.IsLiteral && !typeof(Delegate).IsAssignableFrom(field.FieldType))
                {
                    yield return t.Name + "." + field.Name;
                }
            }
            foreach (PropertyInfo property in t.GetProperties(flags))
            {
                if (property.SetMethod?.IsPublic == true && !typeof(Delegate).IsAssignableFrom(property.PropertyType))
                {
                    yield return t.Name + "." + property.Name;
                }
            }
        }
    }

    [Fact]
    public void EveryWritableStaticOnAStandardRuntime_IsClassified()
    {
        List<string> unclassified = StandardRuntimes.SelectMany(WritableStatics).Distinct()
            .Where(name => !ReadByConstructor.Contains(name) && !NotReadByConstructor.Contains(name))
            .OrderBy(name => name).ToList();

        unclassified.ShouldBeEmpty(string.Join(", ", unclassified));
    }

    [Fact]
    public void EveryTypeWithAStaticReadByItsConstructor_IsWatched()
    {
        foreach (Type type in StandardRuntimes)
        {
            bool readsAStatic = WritableStatics(type).Any(ReadByConstructor.Contains);
            if (readsAStatic)
            {
                // Touching the type runs its static constructor, which registers its inputs.
                for (Type? t = type; t != null; t = t.BaseType)
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                }
                StandardDefaultDelta.WatchesConstructorInputsOf(type).ShouldBeTrue(type.FullName);
            }
        }
    }
}
