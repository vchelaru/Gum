#pragma warning disable CS0618 // obsolete MonoGameGum.GueDeriving runtimes are still the stock runtimes of their standards
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// Building with the cut standard default state (StandardDefaultDelta) gives the same tree as applying the whole
/// state: every value-typed public property of every runtime, renderable and renderable child, after layout.
/// </summary>
public class StandardDefaultDeltaEquivalenceTests : RegistrationIsolatedTest
{
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaEquivalenceTests()
    {
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new global::MonoGameGum.GueDeriving.ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Rectangle", () => new global::MonoGameGum.GueDeriving.RectangleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () => new global::MonoGameGum.GueDeriving.SpriteRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("NineSlice", () => new global::MonoGameGum.GueDeriving.NineSliceRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new global::MonoGameGum.GueDeriving.TextRuntime());
        StandardDefaultDelta.Invalidate();
    }

    public override void Dispose()
    {
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    [Fact]
    public void RandomComponents_StockAndEditedStandards_MatchWholeStateApply()
    {
        (List<string> differences, int deltaApplies) = StandardDefaultDeltaEquivalence.RandomComponents();

        deltaApplies.ShouldBeGreaterThan(0);
        differences.ShouldBeEmpty(string.Join("\n", differences.Take(20)));
    }

    [Fact]
    public async Task ConcurrentBuilds_WhileAStandardIsEdited_EndOnTheEditedValue()
    {
        GumProjectSave project = StandardDefaultDeltaEquivalence.MakeProject(new Random(1), editStandards: false);
        var rng = new Random(2);
        ComponentSave first = StandardDefaultDeltaEquivalence.MakeComponent(rng, project, "First", null);
        ComponentSave second = StandardDefaultDeltaEquivalence.MakeComponent(rng, project, "Second", first);
        StandardElementSave circle = project.StandardElements.First(item => item.Name == "Circle");
        VariableSave x = circle.DefaultState!.GetVariableSave("X")!;

        Task Build(ComponentSave component) => Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                component.ToGraphicalUiElement();
                circle.ToGraphicalUiElement();
            }
        });
        Task edit = Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                x.Value = (float)(i % 7);
            }
            x.Value = 3f;
        });

        await Task.WhenAll(Build(first), Build(second), Build(first), edit).WaitAsync(TimeSpan.FromSeconds(30));

        circle.ToGraphicalUiElement().X.ShouldBe(3);
        StandardDefaultDeltaEquivalence.Differences(() => second.ToGraphicalUiElement()).ShouldBeEmpty();
    }
    // #8615: FullyInCode code skips these values on standard children, trusting the constructor to hold them.
    [Fact]
    public void ConstructorBaseline_EveryNameIsAValueTheConstructorProduces()
    {
        List<string> violations = StandardDefaultDeltaEquivalence.ConstructorBaselineViolations();

        violations.ShouldBeEmpty(string.Join("\n", violations));
    }
}
