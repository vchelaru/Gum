using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Issue #10024: a vertical Slider built from a project's files. The packaged themes have no orientation states, so
/// only the thumb follows the Orientation there.
/// </summary>
public class FileThemeSliderOrientationTests : FileThemeInputTestBase
{
    private static GraphicalUiElement Part(Slider slider, string name) => slider.Visual.GetGraphicalUiElementByName(name)!;

    private static void AssertThumbAt(Slider slider, float ratioFromTop, string label)
    {
        GraphicalUiElement track = Part(slider, "TrackInstance");
        GraphicalUiElement thumb = Part(slider, "ThumbInstance");
        track.AbsoluteHeight.ShouldBeGreaterThan(0, label);
        (thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2).ShouldBe(track.AbsoluteLeft + track.AbsoluteWidth / 2, 0.01f, label);
        (thumb.AbsoluteTop + thumb.AbsoluteHeight / 2).ShouldBe(track.AbsoluteTop + track.AbsoluteHeight * ratioFromTop, 0.01f, label);
    }

    private static List<string> DescribeLayout(GraphicalUiElement root)
    {
        List<string> lines = new List<string>
        {
            $"{root.Name} {root.AbsoluteLeft} {root.AbsoluteTop} {root.AbsoluteWidth} {root.AbsoluteHeight}"
        };
        foreach (GraphicalUiElement child in root.Children)
        {
            lines.AddRange(DescribeLayout(child));
        }
        return lines;
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void Vertical_InAThemeWithoutOrientationStates_MovesTheThumbUpTheMiddleOfTheTrack(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Orientation = Orientation.Vertical;
        Resize(slider.Visual, 40, 200);

        slider.Value = 0;
        AssertThumbAt(slider, 1f, theme + " at 0");
        slider.Value = 75;
        AssertThumbAt(slider, 0.25f, theme + " at 75");

        slider.Visual.RefreshStyles();
        AssertThumbAt(slider, 0.25f, theme + " after RefreshStyles");
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void Orientation_ChangedBackAndForth_RestoresTheTheme(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Value = 30;
        Driver.Step(2);
        List<string> before = DescribeLayout(slider.Visual);

        slider.Orientation = Orientation.Vertical;
        Driver.Step(2);
        slider.Orientation = Orientation.Horizontal;
        Driver.Step(2);

        DescribeLayout(slider.Visual).ShouldBe(before);
    }

    [Fact]
    public void Vertical_InAProjectWithOrientationStates_KeepsTheStateAcrossRefreshStyles()
    {
        Slider slider = Place<Slider>(LoadTemplateWithOrientationStates(), "Slider");

        slider.Orientation = Orientation.Vertical;
        slider.Value = 75;
        (slider.Visual.AbsoluteWidth, slider.Visual.AbsoluteHeight).ShouldBe((30f, 180f));

        slider.Visual.RefreshStyles();

        (slider.Visual.AbsoluteWidth, slider.Visual.AbsoluteHeight).ShouldBe((30f, 180f));
        AssertThumbAt(slider, 0.25f, "after RefreshStyles");
    }

    // Not LoadTheme, whose project is shared between the tests.
    private static GumProjectSave LoadTemplateWithOrientationStates()
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = project.Components.Single(item => item.Name == "Controls/Slider");
        StateSaveCategory category = new StateSaveCategory { Name = "OrientationCategory" };
        category.States.Add(CreateSizeState("Horizontal", 180, 30, component));
        category.States.Add(CreateSizeState("Vertical", 30, 180, component));
        component.Categories.Add(category);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        StandardRuntimeRegistrations.Register();
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        return project;
    }

    private static StateSave CreateSizeState(string name, float width, float height, ElementSave container)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = container };
        state.SetValue("Width", width, "float");
        state.SetValue("WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
        state.SetValue("Height", height, "float");
        state.SetValue("HeightUnits", DimensionUnitType.Absolute, "DimensionUnitType");
        return state;
    }
}
