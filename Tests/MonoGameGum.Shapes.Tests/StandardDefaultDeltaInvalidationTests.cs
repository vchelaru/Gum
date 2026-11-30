using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

// #8615 stddelta spike: each cached standard-default delta invalidation, one test per path.
public class StandardDefaultDeltaInvalidationTests : RegistrationIsolatedTest
{
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaInvalidationTests()
    {
#pragma warning disable CS0618
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new global::MonoGameGum.GueDeriving.TextRuntime());
#pragma warning restore CS0618
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
        // Spike mutation switch: drop one invalidation to see which test catches it.
        switch (Environment.GetEnvironmentVariable("GUM_STD_DELTA_DROP"))
        {
            case "project": StandardDefaultDelta.CheckProject = false; break;
            case "fingerprint": StandardDefaultDelta.CheckFingerprint = false; break;
            case "registrations": StandardDefaultDelta.CheckRegistrations = false; break;
            case "inputs": StandardDefaultDelta.CheckConstructorInputs = false; break;
        }
    }

    public override void Dispose()
    {
        StandardDefaultDelta.CheckProject = StandardDefaultDelta.CheckFingerprint =
            StandardDefaultDelta.CheckRegistrations = StandardDefaultDelta.CheckConstructorInputs = true;
        StandardDefaultDelta.Invalidate();
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    private static GumProjectSave NewProject()
    {
        var project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static StandardElementSave Standard(GumProjectSave project, string name) =>
        project.StandardElements.First(item => item.Name == name);

    private static void SetX(StateSave state, float x)
    {
        VariableSave? existing = state.GetVariableSave("X");
        if (existing != null) existing.Value = x;
        else state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = x, SetsValue = true });
    }

    [Fact]
    public void InPlaceEditOfStandardDefaultState_AppliesToNextBuild()
    {
        GumProjectSave project = NewProject();
        StandardElementSave circle = Standard(project, "Circle");
        circle.ToGraphicalUiElement().X.ShouldBe(0);

        SetX(circle.DefaultState, 5);

        circle.ToGraphicalUiElement().X.ShouldBe(5);
    }

    [Fact]
    public void ProjectReplaced_NextBuildUsesNewProjectStandards()
    {
        StandardElementSave first = Standard(NewProject(), "Circle");
        first.ToGraphicalUiElement().X.ShouldBe(0);

        GumProjectSave second = NewProject();
        StandardElementSave circle = Standard(second, "Circle");
        SetX(circle.DefaultState, 5);

        circle.ToGraphicalUiElement().X.ShouldBe(5);
    }

    [Fact]
    public void RuntimeTypeReRegistered_NextBuildAppliesWhatTheNewFactoryChanged()
    {
        StandardElementSave circle = Standard(NewProject(), "Circle");
        circle.ToGraphicalUiElement().X.ShouldBe(0);

#pragma warning disable CS0618
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime { X = 9 });
#pragma warning restore CS0618

        // The whole default state used to reset X to the project's 0, so the delta must too.
        circle.ToGraphicalUiElement().X.ShouldBe(0);
    }

    [Fact]
    public void ConstructorStaticChanged_NextBuildStillAppliesProjectValue()
    {
#pragma warning disable CS0618
        int previous = global::MonoGameGum.GueDeriving.TextRuntime.DefaultFontSize;
        try
        {
            StandardElementSave text = Standard(NewProject(), "Text");
            int projectSize = (int)text.DefaultState.GetValue("FontSize")!;
            global::MonoGameGum.GueDeriving.TextRuntime.DefaultFontSize = projectSize;
            ((global::MonoGameGum.GueDeriving.TextRuntime)text.ToGraphicalUiElement()).FontSize.ShouldBe(projectSize);

            global::MonoGameGum.GueDeriving.TextRuntime.DefaultFontSize = projectSize + 7;

            ((global::MonoGameGum.GueDeriving.TextRuntime)text.ToGraphicalUiElement()).FontSize.ShouldBe(projectSize);
        }
        finally
        {
            global::MonoGameGum.GueDeriving.TextRuntime.DefaultFontSize = previous;
        }
#pragma warning restore CS0618
    }

    [Fact]
    public void RefreshStyles_ResetsCodeChangesAsBefore()
    {
        StandardElementSave circle = Standard(NewProject(), "Circle");
        GraphicalUiElement built = circle.ToGraphicalUiElement();
        built.X = 40;

        built.RefreshStyles();

        built.X.ShouldBe(0);
    }
}
