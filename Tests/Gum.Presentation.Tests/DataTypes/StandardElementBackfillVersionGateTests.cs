using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Gum.Presentation.Tests.DataTypes;

/// <summary>
/// Pins the version-gated standard-element back-fill (FlatRedBall issue #1881). Opening a project
/// runs <see cref="GumProjectSaveExtensionMethods.Initialize"/>, which back-fills each standard
/// element with the tool's current default variables. That back-fill used to be version-unaware, so
/// opening an old project injected the v3 shape surface (gradient / dropshadow / blend / fill+stroke
/// channels) plus newer per-standard variables (RenderTargetTextureSource, SourceShaderFile,
/// IsTilingMiddleSections) into its standard <c>.gutx</c> files and re-saved them. Because FRB1
/// generates its own runtime classes from those standard elements, the regenerated runtime then
/// referenced properties the project's pinned (older) Gum runtime doesn't have — a wall of CS0246.
/// These tests assert a pre-v3 project is left byte-stable while a v3 project still gets the surface.
/// </summary>
public class StandardElementBackfillVersionGateTests : BaseTestClass
{
    private const int PreV3 = (int)GumProjectSave.GumxVersions.AttributeVersion;     // 2
    private const int V3 = (int)GumProjectSave.GumxVersions.ShapeVariableExpansion;  // 3
    private const int V4 = (int)GumProjectSave.GumxVersions.LocalizeTextExpansion;   // 4
    private const int V5 = (int)GumProjectSave.GumxVersions.ColorOperationExpansion; // 5

    // Variables added to the plain Circle / Rectangle in the v3 shape-variable expansion
    // (#2929/#2931/#2950). None existed on a pre-v3 shape, and none exist on the older FRB-pinned
    // runtime, so injecting any of them into a pre-v3 project breaks that project's generated code.
    private static readonly string[] V3ShapeVariables =
    {
        // Fill + stroke channels (AddFillAndStrokeVariables)
        "IsFilled", "FillRed", "FillGreen", "FillBlue", "FillAlpha",
        "StrokeWidth", "StrokeRed", "StrokeGreen", "StrokeBlue", "StrokeAlpha",
        // Gradient (AddGradientVariables)
        "UseGradient", "GradientType",
        "GradientX1", "GradientX1Units", "GradientY1", "GradientY1Units",
        "GradientX2", "GradientX2Units", "GradientY2", "GradientY2Units",
        "GradientInnerRadius", "GradientInnerRadiusUnits",
        "GradientOuterRadius", "GradientOuterRadiusUnits",
        "Red2", "Green2", "Blue2", "Alpha2",
        // Dropshadow (AddDropshadowVariables)
        "HasDropshadow", "DropshadowOffsetX", "DropshadowOffsetY", "DropshadowBlur",
        "DropshadowAlpha", "DropshadowRed", "DropshadowGreen", "DropshadowBlue",
        // Blend (AddBlendVariable)
        "Blend",
    };

    // A standard element as an older tool would have saved it: a Default state holding only the
    // pre-v3 surface for that type. The exact classic variables don't matter to these tests (the
    // back-fill adds the rest of the non-gated surface anyway) — what matters is that the gated
    // variables are absent to start, so we can assert the load-time back-fill does not add them.
    private static GumProjectSave MakeProjectWithBareStandard(string standardName, int version,
        params string[] classicVariableNames)
    {
        var variables = classicVariableNames
            .Select(name => new VariableSave { Name = name, Type = "float", Value = 0f, SetsValue = true })
            .ToList();

        var standard = new StandardElementSave
        {
            Name = standardName,
            States = new List<StateSave> { new StateSave { Name = "Default", Variables = variables } }
        };

        var project = new GumProjectSave { Version = version };
        project.StandardElements.Add(standard);
        return project;
    }

    private static StateSave DefaultStateAfterInitialize(GumProjectSave project, string standardName)
    {
        project.Initialize();
        return project.StandardElements.Single(e => e.Name == standardName).DefaultState;
    }

    // Arc/ColoredCircle/RoundedRectangle/Line are plugin-contributed legacy shapes never placed in
    // StandardElementsManager.DefaultStates (mDefaults) -- they're reached through
    // CustomGetDefaultState instead, so tests must go through RegisterExtendedDefaultStates() and
    // the individual Get*State() accessors rather than the DefaultStates indexer used for
    // Circle/Rectangle above.
    private static StateSave GetLegacyShapeDefaultState(string standardName) => standardName switch
    {
        "Arc" => StandardElementsManager.GetArcState(),
        "ColoredCircle" => StandardElementsManager.GetColoredCircleState(),
        "RoundedRectangle" => StandardElementsManager.GetRoundedRectangleState(),
        "Line" => StandardElementsManager.GetLineState(),
        _ => throw new System.ArgumentException($"Unknown legacy shape standard '{standardName}'", nameof(standardName)),
    };

    [Fact]
    public void Initialize_DoesNotInjectV3ShapeVariables_IntoPreV3CircleStandard()
    {
        var project = MakeProjectWithBareStandard("Circle", PreV3, "Width", "Height", "Visible", "Alpha", "Blue");

        var circleDefault = DefaultStateAfterInitialize(project, "Circle");

        foreach (var gatedVariable in V3ShapeVariables)
        {
            circleDefault.Variables.Any(v => v.Name == gatedVariable).ShouldBeFalse(
                $"A pre-v3 project must not have the v3 shape variable '{gatedVariable}' back-filled into its Circle standard.");
        }
    }

    [Fact]
    public void Initialize_DoesNotInjectV3ShapeVariables_IntoPreV3RectangleStandard()
    {
        var project = MakeProjectWithBareStandard("Rectangle", PreV3, "Width", "Height", "Visible");

        var rectangleDefault = DefaultStateAfterInitialize(project, "Rectangle");

        foreach (var gatedVariable in V3ShapeVariables.Append("CornerRadius"))
        {
            rectangleDefault.Variables.Any(v => v.Name == gatedVariable).ShouldBeFalse(
                $"A pre-v3 project must not have the v3 shape variable '{gatedVariable}' back-filled into its Rectangle standard.");
        }
    }

    [Fact]
    public void Initialize_InjectsV3ShapeVariables_IntoV3CircleStandard()
    {
        var project = MakeProjectWithBareStandard("Circle", V3, "Width", "Height", "Visible");

        var circleDefault = DefaultStateAfterInitialize(project, "Circle");

        foreach (var gatedVariable in V3ShapeVariables)
        {
            circleDefault.Variables.Any(v => v.Name == gatedVariable).ShouldBeTrue(
                $"A v3 project should still get the v3 shape variable '{gatedVariable}' on its Circle standard.");
        }
    }

    [Fact]
    public void Initialize_PreservesClassicVariables_OnPreV3CircleStandard()
    {
        var project = MakeProjectWithBareStandard("Circle", PreV3, "Width", "Height", "Visible", "Alpha", "Blue");

        var circleDefault = DefaultStateAfterInitialize(project, "Circle");

        // The classic surface the old runtime DOES support must survive the gated load untouched.
        circleDefault.Variables.Any(v => v.Name == "Width").ShouldBeTrue();
        circleDefault.Variables.Any(v => v.Name == "Visible").ShouldBeTrue();
        circleDefault.Variables.Any(v => v.Name == "Alpha").ShouldBeTrue();
    }

    // Dropshadow variables added to the Text standard element's own default state — pins the same
    // FRB #1881 back-fill gate the Circle/Rectangle dropshadow surface uses. Text's own gutx/runtime
    // is not FRB1-generated, but the mechanism (MinimumGumxVersion back-fill gating) is shared.
    private static readonly string[] TextDropshadowVariables =
    {
        "HasDropshadow", "DropshadowOffsetX", "DropshadowOffsetY", "DropshadowBlur",
        "DropshadowAlpha", "DropshadowRed", "DropshadowGreen", "DropshadowBlue",
    };

    [Fact]
    public void Initialize_DoesNotInjectDropshadowVariables_IntoPreV3TextStandard()
    {
        var project = MakeProjectWithBareStandard("Text", PreV3, "Width", "Height", "Visible");

        var textDefault = DefaultStateAfterInitialize(project, "Text");

        foreach (var gatedVariable in TextDropshadowVariables)
        {
            textDefault.Variables.Any(v => v.Name == gatedVariable).ShouldBeFalse(
                $"A pre-v3 project must not have the dropshadow variable '{gatedVariable}' back-filled into its Text standard.");
        }
    }

    [Fact]
    public void Initialize_InjectsDropshadowVariables_IntoV3TextStandard()
    {
        var project = MakeProjectWithBareStandard("Text", V3, "Width", "Height", "Visible");

        var textDefault = DefaultStateAfterInitialize(project, "Text");

        foreach (var gatedVariable in TextDropshadowVariables)
        {
            textDefault.Variables.Any(v => v.Name == gatedVariable).ShouldBeTrue(
                $"A v3 project should still get the dropshadow variable '{gatedVariable}' on its Text standard.");
        }
    }

    [Fact]
    public void Initialize_DoesNotInjectRenderTargetTextureSource_IntoPreV3SpriteStandard()
    {
        var project = MakeProjectWithBareStandard("Sprite", PreV3, "Visible");

        var spriteDefault = DefaultStateAfterInitialize(project, "Sprite");

        spriteDefault.Variables.Any(v => v.Name == "RenderTargetTextureSource").ShouldBeFalse();
        // A pre-v3 Sprite still gets the rest of its classic surface back-filled.
        spriteDefault.Variables.Any(v => v.Name == "SourceFile").ShouldBeTrue();
    }

    [Fact]
    public void Initialize_DoesNotInjectIsTilingMiddleSections_IntoPreV3NineSliceStandard()
    {
        var project = MakeProjectWithBareStandard("NineSlice", PreV3, "Visible");

        var nineSliceDefault = DefaultStateAfterInitialize(project, "NineSlice");

        nineSliceDefault.Variables.Any(v => v.Name == "IsTilingMiddleSections").ShouldBeFalse();
        nineSliceDefault.Variables.Any(v => v.Name == "SourceFile").ShouldBeTrue();
    }

    [Fact]
    public void Initialize_DoesNotInjectSourceShaderFile_IntoPreV3ContainerStandard()
    {
        var project = MakeProjectWithBareStandard("Container", PreV3, "Visible");

        var containerDefault = DefaultStateAfterInitialize(project, "Container");

        containerDefault.Variables.Any(v => v.Name == "SourceShaderFile").ShouldBeFalse();
    }

    [Theory]
    // The canonical default-state definitions tag their post-v2 variables with MinimumGumxVersion =
    // v3 so the back-fill can gate them. This pins the mechanism the behavior tests above rely on.
    [InlineData("Circle", "Blend")]
    [InlineData("Circle", "FillRed")]
    [InlineData("Circle", "StrokeWidth")]
    [InlineData("Circle", "HasDropshadow")]
    [InlineData("Circle", "UseGradient")]
    [InlineData("Text", "HasDropshadow")]
    [InlineData("Rectangle", "CornerRadius")]
    [InlineData("Sprite", "RenderTargetTextureSource")]
    [InlineData("NineSlice", "IsTilingMiddleSections")]
    [InlineData("Container", "SourceShaderFile")]
    public void DefaultState_TagsPostV2Variable_WithV3MinimumGumxVersion(string standardName, string variableName)
    {
        StateSave defaultState = StandardElementsManager.Self.DefaultStates[standardName];

        VariableSave variable = defaultState.Variables.First(v => v.Name == variableName);
        variable.MinimumGumxVersion.ShouldBe(V3);
    }

    [Theory]
    // Classic, always-supported variables stay untagged (MinimumGumxVersion 0) so they are always
    // back-filled, even into the oldest projects.
    [InlineData("Circle", "Width")]
    [InlineData("Circle", "Visible")]
    [InlineData("Sprite", "SourceFile")]
    public void DefaultState_LeavesClassicVariable_Untagged(string standardName, string variableName)
    {
        StateSave defaultState = StandardElementsManager.Self.DefaultStates[standardName];

        VariableSave variable = defaultState.Variables.First(v => v.Name == variableName);
        variable.MinimumGumxVersion.ShouldBe(0);
    }

    [Theory]
    // #2950 unified the legacy per-axis DropshadowBlurX/DropshadowBlurY into a single scalar
    // DropshadowBlur across every AddDropshadowVariables caller, including these four legacy
    // shapes. Their FRB1-generated runtime (frozen outside this repo -- see
    // SkiaGum.Renderables.RenderableArc and friends) predates that rename and never gained the
    // scalar name, so back-filling "DropshadowBlur" into an old FRB1 project broke the regenerated
    // runtime with CS0246 ('RenderableArc' does not contain a definition for 'DropshadowBlur').
    // These call sites were missed when Circle/Rectangle got the same gate for FRB #1881.
    [InlineData("Arc")]
    [InlineData("ColoredCircle")]
    [InlineData("RoundedRectangle")]
    [InlineData("Line")]
    public void DefaultState_TagsDropshadowVariables_WithV3MinimumGumxVersion_OnLegacyShapes(string standardName)
    {
        StateSave defaultState = GetLegacyShapeDefaultState(standardName);

        VariableSave variable = defaultState.Variables.First(v => v.Name == "DropshadowBlur");
        variable.MinimumGumxVersion.ShouldBe(V3);
    }

    [Theory]
    [InlineData("Arc")]
    [InlineData("ColoredCircle")]
    [InlineData("RoundedRectangle")]
    [InlineData("Line")]
    public void Initialize_DoesNotInjectDropshadowBlur_IntoPreV3LegacyShapeStandard(string standardName)
    {
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        GumProjectSave project = MakeProjectWithBareStandard(standardName, PreV3, "Visible", "Width", "Height");

        StateSave legacyShapeDefault = DefaultStateAfterInitialize(project, standardName);

        legacyShapeDefault.Variables.Any(v => v.Name == "DropshadowBlur").ShouldBeFalse(
            $"A pre-v3 project must not have DropshadowBlur back-filled into its {standardName} standard.");
    }

    [Theory]
    [InlineData("Arc")]
    [InlineData("ColoredCircle")]
    [InlineData("RoundedRectangle")]
    [InlineData("Line")]
    public void Initialize_InjectsDropshadowBlur_IntoV3LegacyShapeStandard(string standardName)
    {
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        GumProjectSave project = MakeProjectWithBareStandard(standardName, V3, "Visible", "Width", "Height");

        StateSave legacyShapeDefault = DefaultStateAfterInitialize(project, standardName);

        legacyShapeDefault.Variables.Any(v => v.Name == "DropshadowBlur").ShouldBeTrue(
            $"A v3 project should still get DropshadowBlur back-filled into its {standardName} standard.");
    }

    [Theory]
    // The gate only skips AUTO-injecting a gated variable into a pre-v3 standard. A value the user
    // explicitly set on a v2 project must survive the load untouched — the back-fill never removes
    // or rewrites a variable already present in the loaded element. (FRB #1881 maintainer call:
    // "they should, of course, still work if they were manually set before on V2".)
    [InlineData("Container", "SourceShaderFile", "Effects/Bloom.fx")]
    [InlineData("Sprite", "RenderTargetTextureSource", "BackgroundContainer")]
    public void Initialize_PreservesManuallySetGatedVariable_OnPreV3Project(
        string standardName, string variableName, string value)
    {
        GumProjectSave project = MakeProjectWithBareStandard(standardName, PreV3, "Visible");
        StateSave loadedDefault = project.StandardElements.Single(e => e.Name == standardName).DefaultState;
        loadedDefault.Variables.Add(new VariableSave { Name = variableName, Type = "string", Value = value, SetsValue = true });

        project.Initialize();

        VariableSave preserved = project.StandardElements.Single(e => e.Name == standardName).DefaultState
            .Variables.FirstOrDefault(v => v.Name == variableName);
        preserved.ShouldNotBeNull();
        preserved.Value.ShouldBe(value);
    }

    // LocalizeText (#4133/#4134) was added to the Text standard element's default state without a
    // MinimumGumxVersion tag, so it back-filled into every project regardless of version — including
    // v3 projects saved before LocalizeText existed, breaking their FRB1-generated runtime the same
    // way the v3 shape surface did pre-v3 projects (issue #4222).
    [Fact]
    public void Initialize_DoesNotInjectLocalizeText_IntoPreV4TextStandard()
    {
        var project = MakeProjectWithBareStandard("Text", V3, "Width", "Height", "Visible", "Text");

        var textDefault = DefaultStateAfterInitialize(project, "Text");

        textDefault.Variables.Any(v => v.Name == "LocalizeText").ShouldBeFalse(
            "A pre-v4 project (including one already at v3) must not have LocalizeText back-filled into its Text standard.");
    }

    [Fact]
    public void Initialize_InjectsLocalizeText_IntoV4TextStandard()
    {
        var project = MakeProjectWithBareStandard("Text", V4, "Width", "Height", "Visible", "Text");

        var textDefault = DefaultStateAfterInitialize(project, "Text");

        textDefault.Variables.Any(v => v.Name == "LocalizeText").ShouldBeTrue(
            "A v4 project should get LocalizeText back-filled into its Text standard.");
    }

    [Fact]
    public void DefaultState_TagsLocalizeText_WithV4MinimumGumxVersion()
    {
        StateSave defaultState = StandardElementsManager.Self.DefaultStates["Text"];

        VariableSave variable = defaultState.Variables.First(v => v.Name == "LocalizeText");
        variable.MinimumGumxVersion.ShouldBe(V4);
    }

    // ColorOperation (#4880) is absent from older runtimes' NineSliceRuntime/SpriteRuntime, so a
    // project saved before it existed must not have it back-filled (same FRB1 failure mode as above).
    [Theory]
    [InlineData("Sprite")]
    [InlineData("NineSlice")]
    public void Initialize_DoesNotInjectColorOperation_IntoPreV5Standard(string standardName)
    {
        GumProjectSave project = MakeProjectWithBareStandard(standardName, V4, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, standardName);

        defaultState.Variables.Any(v => v.Name == "ColorOperation").ShouldBeFalse(
            "A pre-v5 project must not have ColorOperation back-filled into its standard.");
    }

    [Theory]
    [InlineData("Sprite")]
    [InlineData("NineSlice")]
    public void Initialize_InjectsColorOperation_IntoV5Standard(string standardName)
    {
        GumProjectSave project = MakeProjectWithBareStandard(standardName, V5, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, standardName);

        defaultState.Variables.Any(v => v.Name == "ColorOperation").ShouldBeTrue(
            "A v5 project should get ColorOperation back-filled into its standard.");
    }

    [Fact]
    public void Initialize_DoesNotInjectRaiseChildrenEventsOutsideOfBounds_IntoV7Container()
    {
        // Version 7 shipped in the November 2026 release without this variable, so a v7 project must not get it.
        GumProjectSave project = MakeProjectWithBareStandard(
            "Container", (int)GumProjectSave.GumxVersions.ShaderParametersExpansion, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Container");

        defaultState.Variables.Any(v => v.Name == "RaiseChildrenEventsOutsideOfBounds").ShouldBeFalse();
    }

    [Fact]
    public void Initialize_InjectsRaiseChildrenEventsOutsideOfBounds_IntoV8Container()
    {
        GumProjectSave project = MakeProjectWithBareStandard(
            "Container", (int)GumProjectSave.GumxVersions.RaiseChildrenEventsExpansion, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Container");

        defaultState.Variables.Any(v => v.Name == "RaiseChildrenEventsOutsideOfBounds").ShouldBeTrue();
    }

    [Theory]
    [InlineData((int)GumProjectSave.GumxVersions.RaiseChildrenEventsExpansion, false)]
    [InlineData((int)GumProjectSave.GumxVersions.BbCodeTextEffects, true)]
    public void Initialize_InjectsIgnoredByParentLayout_OnlyFromV9(int version, bool expected)
    {
        // #8410: runtimes before v9 lack IgnoredByParentLayout, so an older project must not get it.
        GumProjectSave project = MakeProjectWithBareStandard("Container", version, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Container");

        defaultState.Variables.Any(v => v.Name == "IgnoredByParentLayout").ShouldBe(expected);
    }

    [Theory]
    [InlineData((int)GumProjectSave.GumxVersions.BbCodeTextEffects, false)]
    [InlineData((int)GumProjectSave.GumxVersions.PolygonFillExpansion, true)]
    public void Initialize_InjectsPolygonFillVariables_OnlyFromV10(int version, bool expected)
    {
        // #8605: runtimes before v10 lack PolygonRuntime.FillRed/FillGreen/FillBlue/FillAlpha.
        GumProjectSave project = MakeProjectWithBareStandard("Polygon", version, "X", "Y", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Polygon");

        foreach (string name in new[] { "IsFilled", "FillRed", "FillGreen", "FillBlue", "FillAlpha" })
        {
            defaultState.Variables.Any(v => v.Name == name).ShouldBe(expected, name);
        }
    }

    [Theory]
    [InlineData((int)GumProjectSave.GumxVersions.BbCodeTextEffects, false)]
    [InlineData((int)GumProjectSave.GumxVersions.PolygonFillExpansion, true)]
    public void Initialize_InjectsLetterSpacing_OnlyFromV10(int version, bool expected)
    {
        // #8587: runtimes before v10 lack TextRuntime.LetterSpacing.
        GumProjectSave project = MakeProjectWithBareStandard("Text", version, "X", "Y", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Text");

        defaultState.Variables.Any(v => v.Name == "LetterSpacing").ShouldBe(expected);
    }

    // ShaderParameters (#6988) is absent from older runtimes, so a project saved before it existed
    // must not have it back-filled into its Container standard.
    [Fact]
    public void Initialize_DoesNotInjectShaderParameters_IntoPreV7Container()
    {
        GumProjectSave project = MakeProjectWithBareStandard(
            "Container", (int)GumProjectSave.GumxVersions.FontCachePathHash, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Container");

        defaultState.Variables.Any(v => v.Name == "ShaderParameters").ShouldBeFalse(
            "A pre-v7 project must not have ShaderParameters back-filled into its Container.");
    }

    [Fact]
    public void Initialize_InjectsShaderParameters_IntoV7Container()
    {
        GumProjectSave project = MakeProjectWithBareStandard(
            "Container", (int)GumProjectSave.GumxVersions.ShaderParametersExpansion, "Width", "Height", "Visible");

        StateSave defaultState = DefaultStateAfterInitialize(project, "Container");

        defaultState.Variables.Any(v => v.Name == "ShaderParameters").ShouldBeTrue(
            "A v7 project should get ShaderParameters back-filled into its Container.");
    }

    [Fact]
    public void FixStandardVariables_DoesNotThrow_WhenGatedVariablesAreAbsent_OnPreV3Project()
    {
        // After the gated back-fill the loaded Circle lacks the v3 variables, but the canonical
        // default state still lists them. FixStandardVariables reconciles per-variable metadata by
        // looking each default variable up on the loaded element — it must tolerate the misses.
        var project = MakeProjectWithBareStandard("Circle", PreV3, "Width", "Height", "Visible");
        project.Initialize();

        Should.NotThrow(() => project.FixStandardVariables());
    }
}
