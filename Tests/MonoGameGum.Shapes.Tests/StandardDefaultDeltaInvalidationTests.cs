#pragma warning disable CS0618 // obsolete MonoGameGum.GueDeriving runtimes are still the stock runtimes of their standards
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// Each way a cached cut of a standard default state (StandardDefaultDelta) can go stale, one test per path, plus
/// the setters whose effect a getter cannot show.
/// </summary>
public class StandardDefaultDeltaInvalidationTests : RegistrationIsolatedTest
{
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaInvalidationTests()
    {
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new global::MonoGameGum.GueDeriving.TextRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("NineSlice", () => new global::MonoGameGum.GueDeriving.NineSliceRuntime());
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
    }

    public override void Dispose()
    {
        StandardDefaultDelta.CheckFingerprint =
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

        SetX(circle.DefaultState!, 5);

        circle.ToGraphicalUiElement().X.ShouldBe(5);
    }

    [Fact]
    public void ProjectReplaced_NextBuildUsesNewProjectStandards()
    {
        StandardElementSave first = Standard(NewProject(), "Circle");
        first.ToGraphicalUiElement().X.ShouldBe(0);

        GumProjectSave second = NewProject();
        StandardElementSave circle = Standard(second, "Circle");
        SetX(circle.DefaultState!, 5);

        circle.ToGraphicalUiElement().X.ShouldBe(5);
    }

    [Fact]
    public void RuntimeTypeReRegistered_NextBuildAppliesWhatTheNewFactoryChanged()
    {
        StandardElementSave circle = Standard(NewProject(), "Circle");
        circle.ToGraphicalUiElement().X.ShouldBe(0);

        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime { X = 9 });

        // The whole default state used to reset X to the project's 0, so the delta must too.
        circle.ToGraphicalUiElement().X.ShouldBe(0);
    }

    [Fact]
    public void ConstructorStaticChanged_NextBuildStillAppliesProjectValue()
    {
        int previous = global::MonoGameGum.GueDeriving.NineSliceRuntime.DefaultTextureLeft;
        try
        {
            StandardElementSave nineSlice = Standard(NewProject(), "NineSlice");
            int projectLeft = (int)nineSlice.DefaultState!.GetValue("TextureLeft")!;
            global::MonoGameGum.GueDeriving.NineSliceRuntime.DefaultTextureLeft = projectLeft;
            ((global::MonoGameGum.GueDeriving.NineSliceRuntime)nineSlice.ToGraphicalUiElement()).TextureLeft.ShouldBe(projectLeft);

            global::MonoGameGum.GueDeriving.NineSliceRuntime.DefaultTextureLeft = projectLeft + 7;

            ((global::MonoGameGum.GueDeriving.NineSliceRuntime)nineSlice.ToGraphicalUiElement()).TextureLeft.ShouldBe(projectLeft);
        }
        finally
        {
            global::MonoGameGum.GueDeriving.NineSliceRuntime.DefaultTextureLeft = previous;
        }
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

    [Fact]
    public void Text_EqualToConstructorText_IsStillTranslated()
    {
        string constructorText = new global::MonoGameGum.GueDeriving.TextRuntime().Text!;
        StandardElementSave text = Standard(NewProject(), "Text");
        text.DefaultState!.GetVariableSave("Text")!.Value = constructorText;
        Gum.Localization.LocalizationService localization = new();
        localization.AddDatabase(new Dictionary<string, string[]> { { constructorText, new[] { constructorText, "Translated" } } },
            new List<string> { "English", "French" });
        localization.CurrentLanguage = 1;
        Gum.Localization.ILocalizationService? previous = CustomSetPropertyOnRenderable.LocalizationService;
        CustomSetPropertyOnRenderable.LocalizationService = localization;
        try
        {
            ((global::MonoGameGum.GueDeriving.TextRuntime)text.ToGraphicalUiElement()).Text.ShouldBe("Translated");
        }
        finally
        {
            CustomSetPropertyOnRenderable.LocalizationService = previous;
        }
    }
}
