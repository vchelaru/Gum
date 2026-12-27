using Gum.GueDeriving;
using Gum.Renderables;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using System.Reflection;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// #9977: a game compiled when ArcRuntime was in Gum.Shapes and derived from AposShapeRuntime still runs. The
/// game here is compiled against a stand-in for that Gum.Shapes, then runs against the real one.
/// </summary>
public class OldGameCompatibilityTests : RegistrationIsolatedTest
{
    // Only the shape of the old API matters; none of these bodies run.
    private const string OldShapesSource = """
        using Gum.Wireframe;
        using Microsoft.Xna.Framework;
        namespace Gum.Renderables
        {
            public abstract class RenderableShapeBase : global::RenderingLibrary.Graphics.RenderableBase { }
            public class Circle : RenderableShapeBase { public override void Render(global::RenderingLibrary.ISystemManagers managers) { } }
        }
        namespace Gum.GueDeriving
        {
            public abstract class AposShapeRuntime : GraphicalUiElement
            {
                protected abstract Gum.Renderables.RenderableShapeBase ContainedRenderable { get; }
                protected void SetContainedShape(Gum.Renderables.RenderableShapeBase shape) { }
                public Color Color { get; set; }
                public int Red { get; set; }
                public bool UseGradient { get; set; }
                public float DropshadowOffsetX { get; set; }
                public bool IsAntialiased { get; set; }
            }
            public class ArcRuntime : AposShapeRuntime
            {
                public ArcRuntime(bool fullInstantiation = true) { }
                protected override Gum.Renderables.RenderableShapeBase ContainedRenderable => null!;
                public float Thickness { get; set; }
            }
        }
        namespace MonoGameGum.GueDeriving
        {
            public class ArcRuntime : Gum.GueDeriving.ArcRuntime { public ArcRuntime(bool fullInstantiation = true) { } }
        }
        """;

    private const string GameSource = """
        using Microsoft.Xna.Framework;
        public class GameShape : Gum.GueDeriving.AposShapeRuntime
        {
            private readonly Gum.Renderables.Circle _circle = new Gum.Renderables.Circle();
            public GameShape() { SetContainedShape(_circle); }
            protected override Gum.Renderables.RenderableShapeBase ContainedRenderable => _circle;
        }
        public static class Game
        {
            public static object UseArc()
            {
                Gum.GueDeriving.ArcRuntime arc = new Gum.GueDeriving.ArcRuntime { Thickness = 7 };
                arc.Color = Color.Lime;
                arc.Red = 40;
                arc.UseGradient = true;
                arc.DropshadowOffsetX = 5;
                arc.IsAntialiased = false;
                return arc;
            }
            public static object UseOldNamespace() => new MonoGameGum.GueDeriving.ArcRuntime { Red = 41 };
            public static object UseGameShape() => new GameShape { Red = 42, UseGradient = true };
        }
        """;

    public OldGameCompatibilityTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Fact]
    public void OldGame_SettingOwnAndInheritedArcMembers_SetsThem()
    {
        ArcRuntime arc = RunOldGame("UseArc").ShouldBeOfType<ArcRuntime>();

        arc.Thickness.ShouldBe(7);
        arc.Color.ShouldBe(new Microsoft.Xna.Framework.Color(40, 255, 0, 255));
        arc.UseGradient.ShouldBeTrue();
        arc.DropshadowOffsetX.ShouldBe(5);
        arc.IsAntialiased.ShouldBeFalse();
    }

    [Fact]
    public void OldGame_UsingTheObsoleteNamespace_GetsTheObsoleteType()
    {
#pragma warning disable CS0618 // the obsolete type is the subject
        RunOldGame("UseOldNamespace").ShouldBeOfType<global::MonoGameGum.GueDeriving.ArcRuntime>().Red.ShouldBe(41);
#pragma warning restore CS0618
    }

    [Fact]
    public void OldGame_DerivingFromAposShapeRuntime_SetsInheritedMembers()
    {
        AposShapeRuntime shape = RunOldGame("UseGameShape").ShouldBeAssignableTo<AposShapeRuntime>()!;

        shape.Red.ShouldBe(42);
        shape.RenderableComponent.ShouldBeOfType<Circle>().UseGradient.ShouldBeTrue();
    }

    private static object RunOldGame(string method)
    {
        // Without the core runtime, so the compiler doesn't find its ArcRuntime.
        List<MetadataReference> references = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!.ToString()!
            .Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is not ("MonoGameGum.dll" or "MonoGameGumShapes.dll"))
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
        references.Add(MetadataReference.CreateFromImage(Compile("MonoGameGumShapes", OldShapesSource, references)));

        Assembly game = Assembly.Load(Compile("OldGame" + method, GameSource, references));
        return game.GetType("Game")!.GetMethod(method)!.Invoke(null, null)!;
    }

    private static byte[] Compile(string name, string source, IEnumerable<MetadataReference> references)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(name, new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream stream = new MemoryStream();
        compilation.Emit(stream).Diagnostics.Where(item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return stream.ToArray();
    }
}
