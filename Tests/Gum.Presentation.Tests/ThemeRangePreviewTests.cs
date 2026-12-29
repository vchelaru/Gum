using Gum.ProjectServices.Editing;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// A ProgressBar or Slider authored from a shipped theme previews its Value in the tool the way the runtime
/// control draws it (#8735): the ProgressBar's IndicatorInstance width and the Slider's ThumbInstance X are a
/// percentage of the way from Minimum to Maximum.
/// </summary>
public class ThemeRangePreviewTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public ThemeRangePreviewTests()
    {
        GumExpressionService.Initialize();
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new StateSelectionCanvasHarness.RecordingRenderable()
                : null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        base.Dispose();
    }

    public static IEnumerable<object[]> Themes => new[]
    {
        new object[] { "FormsTemplate", "Controls/" },
        new object[] { "FormsThemes/Base", "Base/" },
        new object[] { "FormsThemes/Bubblegum", "Bubblegum/" },
        new object[] { "FormsThemes/DarkPro", "DarkPro/" },
        new object[] { "FormsThemes/Meadow", "Meadow/" },
        new object[] { "FormsThemes/Editor", "Editor/" },
        new object[] { "FormsThemes/Retro95", "Retro95/" },
        new object[] { "FormsThemes/ForestGlade", "ForestGlade/" },
        new object[] { "FormsThemes/Hazard", "Hazard/" },
        new object[] { "FormsThemes/Neon", "Neon/" },
    };

    [Theory]
    [MemberData(nameof(Themes))]
    public void Wireframe_ThemeProgressBar_FillsToValue(string template, string prefix)
    {
        (ScreenSave screen, StateSave state) = CreateScreen(template, prefix + "ProgressBar", minimum: 20, maximum: 70, value: 45);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement indicator = root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName("IndicatorInstance")!;
        indicator.WidthUnits.ShouldBe(DimensionUnitType.PercentageOfParent);
        indicator.Width.ShouldBe(50);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Wireframe_ThemeSlider_PlacesThumbAtValue(string template, string prefix)
    {
        (ScreenSave screen, StateSave state) = CreateScreen(template, prefix + "Slider", minimum: 20, maximum: 70, value: 45);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement thumb = root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName("ThumbInstance")!;
        thumb.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.Percentage);
        thumb.X.ShouldBe(50);
    }

    /// <summary>
    /// A vertical Slider previews as the horizontal one turned a quarter counterclockwise, with the maximum at the top, as
    /// FileThemeSliderOrientationTests shows for a game (#10024).
    /// </summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void Wireframe_VerticalThemeSlider_IsTheHorizontalOneTurned(string template, string prefix)
    {
        (ScreenSave screen, StateSave state) = CreateScreen(template, prefix + "Slider", minimum: 20, maximum: 70, value: 30);
        InstanceSave turnedInstance = new InstanceSave { Name = "Turned", BaseType = prefix + "Slider", ParentContainer = screen };
        screen.Instances.Add(turnedInstance);
        foreach (VariableSave variable in state.Variables.ToList())
        {
            state.Variables.Add(new VariableSave { Type = variable.Type, Name = "Turned." + variable.GetRootName(), Value = variable.Value, SetsValue = true });
        }
        state.Variables.Add(new VariableSave { Type = "Orientation", Name = "Turned.Orientation", Value = Gum.Forms.Controls.Orientation.Vertical, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement horizontal = root.GetGraphicalUiElementByName("Range")!;
        GraphicalUiElement vertical = root.GetGraphicalUiElementByName("Turned")!;
        (horizontal.AbsoluteWidth, horizontal.AbsoluteHeight).ShouldBe((128f, 24f));
        (vertical.AbsoluteWidth, vertical.AbsoluteHeight).ShouldBe((24f, 128f));
        List<string> parts = new List<string> { "TrackInstance", "ThumbInstance", "TrackBackground", "TrackFill", "TrackBevelInstance", "FillInstance" }
            .Where(name => horizontal.GetGraphicalUiElementByName(name) != null).ToList();
        parts.Count.ShouldBeGreaterThan(2);
        foreach (string name in parts)
        {
            GraphicalUiElement part = horizontal.GetGraphicalUiElementByName(name)!;
            GraphicalUiElement turned = vertical.GetGraphicalUiElementByName(name)!;
            turned.AbsoluteHeight.ShouldBe(part.AbsoluteWidth, 0.01f, name);
            turned.AbsoluteWidth.ShouldBe(part.AbsoluteHeight, 0.01f, name);
            (vertical.AbsoluteTop + 128 - turned.AbsoluteTop - turned.AbsoluteHeight).ShouldBe(part.AbsoluteLeft - horizontal.AbsoluteLeft, 0.51f, name);
            (turned.AbsoluteLeft - vertical.AbsoluteLeft).ShouldBe(part.AbsoluteTop - horizontal.AbsoluteTop, 0.51f, name);
        }
    }

    /// <summary>
    /// A game's Slider applies its orientation state only for a vertical one (Slider.ReactToVisualChanged), so a size set on
    /// the component shows on a horizontal slider. FileThemeSliderOrientationTests has the same case in a game.
    /// </summary>
    [Theory]
    [InlineData(null, 200f, 40f)]
    [InlineData("Horizontal", 200f, 40f)]
    [InlineData("Vertical", 24f, 128f)]
    public void Wireframe_SliderComponentWithItsOwnSize_KeepsItUnlessVertical(string? orientation, float width, float height)
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 30);
        StateSave slider = ObjectFinder.Self.GetComponent("Controls/Slider")!.DefaultState!;
        slider.SetValue("Width", 200f, "float");
        slider.SetValue("Height", 40f, "float");
        if (orientation != null)
        {
            state.Variables.Add(new VariableSave { Type = "Orientation", Name = "Range.Orientation", Value = Enum.Parse<Gum.Forms.Controls.Orientation>(orientation), SetsValue = true });
        }

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement range = StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Range")!;

        (range.AbsoluteWidth, range.AbsoluteHeight).ShouldBe((width, height));
    }

    // FileThemeSliderOrientationTests has the same case in a game.
    [Fact]
    public void Wireframe_SliderComponentWithItsOwnThumbY_KeepsItWhenHorizontal()
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 30);
        ComponentSave slider = ObjectFinder.Self.GetComponent("Controls/Slider")!;
        slider.DefaultState!.SetValue("ThumbInstance.Y", 3f, "float");

        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);
        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        slider.DefaultState.GetValue("ThumbInstance.Y").ShouldBe(3f);
        root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName("ThumbInstance")!.Y.ShouldBe(3f);
    }

    [Fact]
    public void Wireframe_VerticalSliderOfAComponentWithAValue_CentersTheThumbAcrossTheTrack()
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 40);
        ComponentSave slider = ObjectFinder.Self.GetComponent("Controls/Slider")!;
        slider.DefaultState!.SetValue("Value", 30.0, "double");
        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);
        slider.DefaultState.GetValue("ThumbInstance.X").ShouldBe(30f);
        state.Variables.Add(new VariableSave { Type = "Orientation", Name = "Range.Orientation", Value = Gum.Forms.Controls.Orientation.Vertical, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement thumb = StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Range")!
            .GetGraphicalUiElementByName("ThumbInstance")!;

        (thumb.X, thumb.Y).ShouldBe((0f, 60f));
    }

    /// <summary>
    /// A Slider component made before the Orientation has no OrientationCategory, or the empty states add-forms
    /// --behaviors-only --overwrite-behaviors adds. A game moves only its thumb, up the middle of the track.
    /// FileThemeSliderOrientationTests has the same cases in a game.
    /// </summary>
    [Theory]
    [InlineData(false, 0, 1f)]
    [InlineData(false, 30, 0.7f)]
    [InlineData(false, 100, 0f)]
    [InlineData(true, 0, 1f)]
    [InlineData(true, 30, 0.7f)]
    [InlineData(true, 100, 0f)]
    public void Wireframe_VerticalSliderOfAnOlderComponent_MovesTheThumbUpTheMiddleOfTheTrack(bool hasEmptyStates, double value, float ratioFromTop)
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: value);
        MakeOlder(ObjectFinder.Self.GetComponent("Controls/Slider")!, hasEmptyStates);
        state.Variables.Add(new VariableSave { Type = "Orientation", Name = "Range.Orientation", Value = Gum.Forms.Controls.Orientation.Vertical, SetsValue = true });

        ShouldPlaceThumb("before an edit");
        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        ShouldPlaceThumb("after an edit");

        void ShouldPlaceThumb(string label)
        {
            GraphicalUiElement range = StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Range")!;
            GraphicalUiElement track = range.GetGraphicalUiElementByName("TrackInstance")!;
            GraphicalUiElement thumb = range.GetGraphicalUiElementByName("ThumbInstance")!;
            (track.AbsoluteWidth, track.AbsoluteHeight).ShouldBe((96f, 24f), label);
            (thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2 - track.AbsoluteLeft).ShouldBe(48f, 0.01f, label);
            (thumb.AbsoluteTop + thumb.AbsoluteHeight / 2 - track.AbsoluteTop).ShouldBe(24f * ratioFromTop, 0.01f, label);
        }
    }

    /// <summary>The units the component sets are the author's, so turning it vertical and back leaves them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Apply_SliderComponentTurnedVerticalAndBack_KeepsItsThumbUnits(bool isOlder)
    {
        CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 40);
        ComponentSave slider = ObjectFinder.Self.GetComponent("Controls/Slider")!;
        if (isOlder)
        {
            MakeOlder(slider, hasEmptyStates: true);
        }
        string[] names = { "ThumbInstance.XOrigin", "ThumbInstance.XUnits", "ThumbInstance.YUnits" };
        List<object?> before = names.Select(name => slider.DefaultState!.GetValue(name)).ToList();
        before.ShouldNotContain((object?)null);

        slider.DefaultState!.SetValue("Orientation", Gum.Forms.Controls.Orientation.Vertical, "Orientation");
        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);
        slider.DefaultState.SetValue("Orientation", Gum.Forms.Controls.Orientation.Horizontal, "Orientation");
        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);

        names.Select(name => slider.DefaultState.GetValue(name)).ShouldBe(before);
    }

    private static void MakeOlder(ComponentSave slider, bool hasEmptyStates)
    {
        StateSaveCategory category = slider.Categories.Single(item => item.Name == "OrientationCategory");
        if (hasEmptyStates)
        {
            category.States.ForEach(item => item.Variables.Clear());
        }
        else
        {
            slider.Categories.Remove(category);
        }
    }

    /// <summary>A vertical slider inside a component previews at its Value where the component is used.</summary>
    [Fact]
    public void Wireframe_VerticalSliderInsideAComponent_PlacesThumbAtValue()
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 40);
        ComponentSave row = new ComponentSave { Name = "Row", BaseType = "Container" };
        StateSave rowState = new StateSave { Name = "Default", ParentContainer = row };
        row.States.Add(rowState);
        row.Instances.Add(new InstanceSave { Name = "Volume", BaseType = "Controls/Slider", ParentContainer = row });
        rowState.Variables.Add(new VariableSave { Type = "double", Name = "Volume.Value", Value = 30.0, SetsValue = true });
        rowState.Variables.Add(new VariableSave { Type = "Orientation", Name = "Volume.Orientation", Value = Gum.Forms.Controls.Orientation.Vertical, SetsValue = true });
        ObjectFinder.Self.GumProjectSave!.Components.Add(row);
        screen.Instances.Add(new InstanceSave { Name = "Row1", BaseType = "Row", ParentContainer = screen });

        BehaviorToolOnlyReferencesApplier.Apply(row, rowState);
        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement volume = StateSelectionCanvasHarness.Show(screen, state).GetGraphicalUiElementByName("Row1")!
            .GetGraphicalUiElementByName("Volume")!;

        GraphicalUiElement thumb = volume.GetGraphicalUiElementByName("ThumbInstance")!;
        (volume.AbsoluteWidth, volume.AbsoluteHeight).ShouldBe((24f, 128f));
        (thumb.X, thumb.Y).ShouldBe((0f, 70f));
    }

    /// <summary>A Slider component turned vertical and back stores what it did before: a game would read a leftover Y as pixels.</summary>
    [Fact]
    public void Apply_SliderComponentTurnedVerticalAndBack_LeavesNoThumbY()
    {
        CreateScreen("FormsTemplate", "Controls/Slider", minimum: 0, maximum: 100, value: 40);
        ComponentSave slider = ObjectFinder.Self.GetComponent("Controls/Slider")!;
        slider.DefaultState!.SetValue("Value", 30.0, "double");
        slider.DefaultState.SetValue("Orientation", Gum.Forms.Controls.Orientation.Vertical, "Orientation");
        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);
        slider.DefaultState.GetValue("ThumbInstance.Y").ShouldBe(70f);

        slider.DefaultState.SetValue("Orientation", Gum.Forms.Controls.Orientation.Horizontal, "Orientation");
        BehaviorToolOnlyReferencesApplier.Apply(slider, slider.DefaultState);

        slider.DefaultState.GetValue("ThumbInstance.Y").ShouldBeNull();
        slider.DefaultState.GetValue("ThumbInstance.X").ShouldBe(30f);
    }

    /// <summary>
    /// A project saved before the fill line existed holds Value but no materialized fill width: the canvas derives
    /// it when it shows the screen, in Default and in another selected state, without an edit.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Wireframe_ProgressBarValueNotMaterialized_FillsOnShow(bool selectCategoryState)
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsThemes/Neon", "Neon/ProgressBar", minimum: 0, maximum: 100, value: 88);
        StateSave shown = state;
        if (selectCategoryState)
        {
            StateSaveCategory category = new StateSaveCategory { Name = "Look" };
            shown = new StateSave { Name = "Other", ParentContainer = screen };
            shown.Variables.Add(new VariableSave { Type = "float", Name = "Range.X", Value = 5f, SetsValue = true });
            category.States.Add(shown);
            screen.Categories.Add(category);
        }

        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, shown);

        state.Variables.ShouldNotContain(variable => variable.Name == "Range.IndicatorInstance.Width");
        root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName("IndicatorInstance")!.Width.ShouldBe(88);
    }

    [Fact]
    public void Wireframe_ProgressBarWithMaximumNotAboveMinimum_DrawsNoFill()
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", "Controls/ProgressBar", minimum: 50, maximum: 50, value: 50);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName("IndicatorInstance")!.Width.ShouldBe(0);
    }

    /// <summary>
    /// The runtime clamps Value to Minimum..Maximum (RangeBase.Value), so a Value outside the range previews a
    /// full or empty bar, never one past the track (#8743).
    /// </summary>
    [Theory]
    [InlineData("Controls/ProgressBar", "IndicatorInstance", 150, 100)]
    [InlineData("Controls/ProgressBar", "IndicatorInstance", -30, 0)]
    [InlineData("Controls/Slider", "ThumbInstance", 150, 100)]
    [InlineData("Controls/Slider", "ThumbInstance", -30, 0)]
    public void Wireframe_ValueOutsideRange_PreviewsClamped(string baseType, string drivenInstance, double value, float expectedPercent)
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", baseType, minimum: 0, maximum: 100, value: value);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement driven = root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName(drivenInstance)!;
        float actual = drivenInstance == "IndicatorInstance" ? driven.Width : driven.X;
        actual.ShouldBe(expectedPercent);
    }

    /// <summary>
    /// Maximum not above Minimum previews an empty bar or a thumb at the start, as ProgressBar.UpdateIndicatorWidth
    /// (ProgressBar.cs:70) and Slider.UpdateThumbPositionAccordingToValue (Slider.cs:405) do. The formula's
    /// Maximum > Minimum guard keeps Clamp from seeing an inverted range.
    /// </summary>
    [Theory]
    [InlineData("Controls/ProgressBar", "IndicatorInstance", 80, 20)]
    [InlineData("Controls/Slider", "ThumbInstance", 80, 20)]
    [InlineData("Controls/Slider", "ThumbInstance", 50, 50)]
    public void Wireframe_MaximumNotAboveMinimum_PreviewsAtStart(string baseType, string drivenInstance, double minimum, double maximum)
    {
        (ScreenSave screen, StateSave state) = CreateScreen("FormsTemplate", baseType, minimum: minimum, maximum: maximum, value: 50);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement driven = root.GetGraphicalUiElementByName("Range")!.GetGraphicalUiElementByName(drivenInstance)!;
        float actual = drivenInstance == "IndicatorInstance" ? driven.Width : driven.X;
        actual.ShouldBe(0);
    }

    private static (ScreenSave, StateSave) CreateScreen(string template, string baseType, double minimum, double maximum, double value)
    {
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), template, "GumProject.gumx"));
        result.Success.ShouldBeTrue(result.ErrorMessage);
        GumProjectSave project = result.Project!;
        ObjectFinder.Self.GumProjectSave = project;

        ScreenSave screen = new ScreenSave { Name = "RangeScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Range", BaseType = baseType, ParentContainer = screen });
        state.Variables.Add(new VariableSave { Type = "double", Name = "Range.Minimum", Value = minimum, SetsValue = true });
        state.Variables.Add(new VariableSave { Type = "double", Name = "Range.Maximum", Value = maximum, SetsValue = true });
        state.Variables.Add(new VariableSave { Type = "double", Name = "Range.Value", Value = value, SetsValue = true });
        project.Screens.Add(screen);
        return (screen, state);
    }
}
