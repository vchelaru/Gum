using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// A value fill on the Forms template's Slider (#8927): a FillInstance inside TrackInstance, Width in percent of
/// its parent, with the row <c>Width = ThumbInstance.X</c>. The thumb's X is the value's percent of the track, so
/// the canvas draws the fill up to the thumb's center for a Value set on an instance.
/// </summary>
public class SliderValueFillReferenceTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public SliderValueFillReferenceTests()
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

    [Theory]
    [InlineData(25.0, 25f)]
    [InlineData(50.0, 50f)]
    [InlineData(100.0, 100f)]
    public void Canvas_SliderValueOnInstance_FillEndsAtThumbCenter(double value, float expectedPercent)
    {
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), "FormsTemplate", "GumProject.gumx"));
        result.Success.ShouldBeTrue(result.ErrorMessage);
        GumProjectSave project = result.Project!;
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave slider = project.Components.Single(item => item.Name == "Controls/Slider");
        StateSave sliderDefault = slider.DefaultState!;
        slider.Instances.Add(new InstanceSave { Name = "FillInstance", BaseType = "NineSlice", ParentContainer = slider });
        sliderDefault.Variables.Add(new VariableSave { Type = "string", Name = "FillInstance.Parent", Value = "TrackInstance", SetsValue = true });
        sliderDefault.Variables.Add(new VariableSave { Type = "DimensionUnitType", Name = "FillInstance.WidthUnits", Value = DimensionUnitType.PercentageOfParent, SetsValue = true });
        StateSelectionCanvasHarness.AddReference(sliderDefault, "FillInstance", "Width = ThumbInstance.X");
        ElementSaveExtensions.ApplyVariableReferences(slider, sliderDefault);

        ScreenSave screen = new ScreenSave { Name = "FillScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Ctrl", BaseType = "Controls/Slider", ParentContainer = screen });
        state.Variables.Add(new VariableSave { Type = "double", Name = "Ctrl.Value", Value = value, SetsValue = true });
        project.Screens.Add(screen);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        GraphicalUiElement root = StateSelectionCanvasHarness.Show(screen, state);

        GraphicalUiElement control = root.GetGraphicalUiElementByName("Ctrl")!;
        GraphicalUiElement fill = control.GetGraphicalUiElementByName("FillInstance")!;
        GraphicalUiElement thumb = control.GetGraphicalUiElementByName("ThumbInstance")!;
        GraphicalUiElement track = control.GetGraphicalUiElementByName("TrackInstance")!;

        fill.Width.ShouldBe(expectedPercent);
        fill.AbsoluteWidth.ShouldBe(track.AbsoluteWidth * expectedPercent / 100f, 0.01f);
        (fill.GetAbsoluteLeft() + fill.AbsoluteWidth).ShouldBe(thumb.GetAbsoluteCenterX(), 0.01f);
    }
}
