using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A value fill on the Forms template's Slider (#8927): a FillInstance inside TrackInstance, Width in percent of
/// its parent, with the row <c>Width = ThumbInstance.X</c>. In a game the fill follows Slider.Value as it
/// changes, with or without Gum.Expressions, and ends at the thumb's center.
/// </summary>
public class SliderValueFillReferenceRuntimeTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static string LocateRepoRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory != null && !File.Exists(Path.Combine(directory, "GumFull.sln")))
        {
            directory = Path.GetDirectoryName(directory);
        }
        return directory ?? throw new InvalidOperationException("Repo root not found.");
    }

    private static GraphicalUiElement BuildSliderWithFill(bool useExpressions)
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        if (useExpressions)
        {
            GumExpressionService.Initialize();
        }
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _) ?? throw new InvalidOperationException("Forms template did not load.");
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave slider = project.Components.Single(item => item.Name == "Controls/Slider");
        StateSave sliderDefault = slider.DefaultState!;
        slider.Instances.Add(new InstanceSave { Name = "FillInstance", BaseType = "NineSlice", ParentContainer = slider });
        sliderDefault.Variables.Add(new VariableSave { Type = "string", Name = "FillInstance.Parent", Value = "TrackInstance", SetsValue = true });
        sliderDefault.Variables.Add(new VariableSave { Type = "DimensionUnitType", Name = "FillInstance.WidthUnits", Value = DimensionUnitType.PercentageOfParent, SetsValue = true });
        VariableListSave<string> list = new VariableListSave<string> { Name = "FillInstance.VariableReferences", Type = "string" };
        list.Value.Add("Width = ThumbInstance.X");
        sliderDefault.VariableLists.Add(list);

        project.ApplyAllVariableReferences();
        StandardRuntimeRegistrations.Register();
        // Circle, Rectangle and Polygon need a rendering SystemManagers a headless test lacks; the fill does not read them.
        foreach (string unrendered in new[] { "Circle", "Rectangle", "Polygon" })
        {
            ElementSaveExtensions.RegisterGueInstantiation(unrendered, () => new Gum.GueDeriving.ContainerRuntime());
        }
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        return slider.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Value_ChangedAtRuntime_FillEndsAtThumbCenter(bool useExpressions)
    {
        GraphicalUiElement visual = BuildSliderWithFill(useExpressions);
        Slider slider = (Slider)(((InteractiveGue)visual).FormsControlAsObject ?? throw new InvalidOperationException("No Forms control."));
        GraphicalUiElement fill = visual.GetGraphicalUiElementByName("FillInstance")!;
        GraphicalUiElement thumb = visual.GetGraphicalUiElementByName("ThumbInstance")!;
        GraphicalUiElement track = visual.GetGraphicalUiElementByName("TrackInstance")!;
        slider.Minimum = 10;
        slider.Maximum = 30;

        foreach ((double value, float percent) in new[] { (20.0, 50f), (30.0, 100f), (10.0, 0f), (15.0, 25f) })
        {
            slider.Value = value;

            fill.Width.ShouldBe(percent, 0.001f, $"Value {value}");
            fill.AbsoluteWidth.ShouldBe(track.AbsoluteWidth * percent / 100f, 0.01f, $"Value {value}");
            (fill.GetAbsoluteLeft() + fill.AbsoluteWidth).ShouldBe(thumb.GetAbsoluteCenterX(), 0.01f, $"Value {value}");
        }
    }
}
