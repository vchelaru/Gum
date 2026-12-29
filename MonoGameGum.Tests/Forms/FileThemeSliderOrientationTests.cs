using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Issue #10024: a vertical Slider built from a project's files. A project made before the packaged themes had
/// orientation states keeps a slider whose thumb alone follows the Orientation.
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
        Slider slider = Place<Slider>(LoadThemeWithoutOrientationStates(theme), "Slider");
        slider.Orientation = Orientation.Vertical;
        Resize(slider.Visual, 40, 200);

        slider.Value = 0;
        AssertThumbAt(slider, 1f, theme + " at 0");
        slider.Value = 75;
        AssertThumbAt(slider, 0.25f, theme + " at 75");

        slider.Visual.RefreshStyles();
        AssertThumbAt(slider, 0.25f, theme + " after RefreshStyles");
    }

    // The canvas has the same cases in ThemeRangePreviewTests.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Vertical_OfAnOlderComponent_MovesTheThumbUpTheMiddleOfTheTrack(bool hasEmptyStates)
    {
        GumProjectSave project = LoadStandardUnshared(component =>
        {
            StateSaveCategory category = component.Categories.Single(item => item.Name == "OrientationCategory");
            category.States.ForEach(state => state.Variables.Clear());
            if (!hasEmptyStates)
            {
                component.Categories.Remove(category);
            }
        });
        Slider slider = Place<Slider>(project, "Slider");
        slider.Orientation = Orientation.Vertical;

        foreach ((int value, float ratioFromTop) in new[] { (0, 1f), (30, 0.7f), (100, 0f) })
        {
            slider.Value = value;
            GraphicalUiElement track = Part(slider, "TrackInstance");
            (track.AbsoluteWidth, track.AbsoluteHeight).ShouldBe((96f, 24f));
            AssertThumbAt(slider, ratioFromTop, "at " + value);
        }
    }

    /// <summary>
    /// A vertical slider is the horizontal one turned a quarter counterclockwise: each part is as far from the bottom as it
    /// was from the left. Off by half a pixel at most, where a part is centered on a half pixel.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void Vertical_TurnsEveryPart(string theme)
    {
        GumProjectSave project = LoadTheme(theme);
        Slider horizontal = Place<Slider>(project, "Slider");
        Slider vertical = Place<Slider>(project, "Slider");
        vertical.Orientation = Orientation.Vertical;
        (horizontal.Visual.AbsoluteWidth, horizontal.Visual.AbsoluteHeight).ShouldBe((128f, 24f), theme);
        (vertical.Visual.AbsoluteWidth, vertical.Visual.AbsoluteHeight).ShouldBe((24f, 128f), theme);

        foreach (int value in new[] { 0, 30, 50, 100 })
        {
            horizontal.Value = value;
            vertical.Value = value;

            foreach (string name in new[] { "TrackInstance", "ThumbInstance", "TrackBackground", "TrackFill", "TrackBevelInstance", "FillInstance" })
            {
                if (horizontal.Visual.GetGraphicalUiElementByName(name) is not { } part)
                {
                    continue;
                }
                GraphicalUiElement turned = Part(vertical, name);
                string label = $"{theme} {name} at {value}";
                turned.AbsoluteHeight.ShouldBe(part.AbsoluteWidth, 0.01f, label);
                turned.AbsoluteWidth.ShouldBe(part.AbsoluteHeight, 0.01f, label);
                (vertical.Visual.AbsoluteTop + 128 - turned.AbsoluteTop - turned.AbsoluteHeight)
                    .ShouldBe(part.AbsoluteLeft - horizontal.Visual.AbsoluteLeft, 0.51f, label);
                (turned.AbsoluteLeft - vertical.Visual.AbsoluteLeft).ShouldBe(part.AbsoluteTop - horizontal.Visual.AbsoluteTop, 0.51f, label);
            }
        }
    }

    // The canvas has the same cases in ThemeRangePreviewTests.
    [Theory]
    [InlineData("")]
    [InlineData("EmptyStates")]
    [InlineData("NoCategory")]
    public void VerticalSliderComponent_LooksLikeAVerticalInstance(string older)
    {
        foreach (double value in new[] { 0.0, 30.0, 100.0 })
        {
            List<string> horizontal = Show(null, null, null, value);
            List<string> vertical = Show(null, null, "Vertical", value);
            vertical.ShouldNotBe(horizontal);

            Show("Vertical", value, null, null).ShouldBe(vertical, older + " with the component's Value " + value);
            Show("Vertical", 50, null, value).ShouldBe(vertical, older + " with its own Value " + value);
            Show("Vertical", 50, "Horizontal", value).ShouldBe(horizontal, older + " set back to Horizontal at " + value);
        }

        List<string> Show(string? componentOrientation, double? componentValue, string? orientation, double? value)
        {
            GumProjectSave project = LoadStandardUnshared(component =>
            {
                StateSaveCategory category = component.Categories.Single(item => item.Name == "OrientationCategory");
                if (older == "EmptyStates")
                {
                    category.States.ForEach(state => state.Variables.Clear());
                }
                else if (older == "NoCategory")
                {
                    component.Categories.Remove(category);
                }
                Set(component.DefaultState!, "", componentOrientation, componentValue);
                if (componentOrientation == "Vertical")
                {
                    // What the tool stores beside it.
                    component.DefaultState!.SetValue("OrientationCategoryState", "Vertical", "OrientationCategory");
                    component.DefaultState.SetValue("ThumbInstance.X", 0f, "float");
                }
            });
            Slider slider = Place<Slider>(project, "Slider", (screen, _) => Set(screen.DefaultState!, "Box.", orientation, value));
            return slider.Visual.Children.SelectMany(DescribeLayout).ToList();
        }

        static void Set(StateSave state, string owner, string? orientation, double? value)
        {
            if (orientation != null)
            {
                state.SetValue(owner + "Orientation", orientation, "Orientation");
            }
            if (value != null)
            {
                state.SetValue(owner + "Value", value.Value, "double");
            }
        }
    }

    // The canvas has the same case in ThemeRangePreviewTests.
    [Theory]
    [InlineData(Orientation.Horizontal, 200f, 40f)]
    [InlineData(Orientation.Vertical, 24f, 128f)]
    public void ComponentWithItsOwnSize_KeepsItUnlessVertical(Orientation orientation, float width, float height)
    {
        GumProjectSave project = LoadStandardUnshared(component =>
        {
            component.DefaultState!.SetValue("Width", 200f, "float");
            component.DefaultState.SetValue("Height", 40f, "float");
        });

        Slider slider = Place<Slider>(project, "Slider");
        slider.Orientation = orientation;

        (slider.Visual.AbsoluteWidth, slider.Visual.AbsoluteHeight).ShouldBe((width, height));
    }

    // The canvas has the same case in ThemeRangePreviewTests.
    [Fact]
    public void ComponentWithItsOwnThumbY_KeepsItWhenHorizontal()
    {
        GumProjectSave project = LoadStandardUnshared(component => component.DefaultState!.SetValue("ThumbInstance.Y", 3f, "float"));

        Slider slider = Place<Slider>(project, "Slider");
        slider.Value = 30;

        Part(slider, "ThumbInstance").Y.ShouldBe(3f);
    }

    // The canvas has the same cases in ThemeRangePreviewTests.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HorizontalInstanceWithItsOwnThumbY_KeepsItBesideAValue(bool isFromState)
    {
        GumProjectSave project = LoadStandardUnshared(component =>
        {
            component.Categories.RemoveAll(item => item.Name == "OrientationCategory");
            component.DefaultState!.Variables.Add(new VariableSave { Type = "float", Name = "ThumbInstance.Y", Value = 2f, SetsValue = true, ExposedAsName = "ThumbOffset" });
            StateSave raised = new StateSave { Name = "Raised", ParentContainer = component };
            raised.SetValue("ThumbInstance.Y", 5f, "float");
            StateSaveCategory look = new StateSaveCategory { Name = "Look" };
            look.States.Add(raised);
            component.Categories.Add(look);
        });
        Slider slider = Place<Slider>(project, "Slider", (screen, _) =>
        {
            if (isFromState)
            {
                screen.DefaultState!.SetValue("Box.LookState", "Raised", "Look");
            }
            else
            {
                screen.DefaultState!.SetValue("Box.ThumbOffset", 5f, "float");
            }
            screen.DefaultState!.SetValue("Box.Value", 30.0, "double");
        });

        slider.Value.ShouldBe(30);
        Part(slider, "ThumbInstance").Y.ShouldBe(5f);
    }

    /// <summary>
    /// The tool stores the place of the thumb that a line computed. A slider turned the other way must not take it as an
    /// offset across the track.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void StoredThumbPlace_IsNotAnOffsetAcrossTheTrack(string theme)
    {
        GumProjectSave project = LoadUnshared(theme, component =>
        {
            component.DefaultState!.SetValue("Value", 30.0, "double");
            component.DefaultState.SetValue("ThumbInstance.X", 30f, "float");
        });
        Slider slider = Place<Slider>(project, "Slider", (screen, instance) =>
        {
            screen.DefaultState!.SetValue("Box.ThumbInstance.Y", 70f, "float");
            screen.DefaultState.SetValue("Box.Orientation", "Vertical", "Orientation");
        });

        GraphicalUiElement thumb = Part(slider, "ThumbInstance");
        thumb.Y.ShouldBe(70f, 0.01f, theme);
        (thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2).ShouldBe(slider.Visual.AbsoluteLeft + 12, 0.51f, theme);

        slider.Orientation = Orientation.Horizontal;

        thumb.X.ShouldBe(30f, 0.01f, theme);
        (thumb.AbsoluteTop + thumb.AbsoluteHeight / 2).ShouldBe(slider.Visual.AbsoluteTop + 12, 0.51f, theme);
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

    private static GumProjectSave LoadTemplateWithOrientationStates() => LoadStandardUnshared(component =>
    {
        component.Categories.RemoveAll(item => item.Name == "OrientationCategory");
        StateSaveCategory category = new StateSaveCategory { Name = "OrientationCategory" };
        category.States.Add(CreateSizeState("Horizontal", 180, 30, component));
        category.States.Add(CreateSizeState("Vertical", 30, 180, component));
        component.Categories.Add(category);
    });

    private static GumProjectSave LoadThemeWithoutOrientationStates(string theme) => LoadUnshared(theme, component =>
        component.Categories.RemoveAll(item => item.Name == "OrientationCategory"));

    private static GumProjectSave LoadStandardUnshared(Action<ComponentSave> changeSlider) => LoadUnshared("", changeSlider);

    // Not LoadTheme, whose project is shared between the tests.
    private static GumProjectSave LoadUnshared(string theme, Action<ComponentSave> changeSlider)
    {
        string folder = theme.Length == 0 ? "FormsTemplate" : Path.Combine("FormsThemes", theme);
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", folder, "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        changeSlider(project.Components.Single(item => item.Name.EndsWith("/Slider")));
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
