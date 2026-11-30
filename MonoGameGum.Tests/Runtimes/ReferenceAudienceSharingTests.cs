using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// One set asks once whether a reference reads what it wrote (#8615): a color assigned in code
/// checks its four channels against one lookup of the container's graph, and SetProperty reuses the
/// answer its typed setter already found. References still update, in the same order, as before.
/// </summary>
public class ReferenceAudienceSharingTests : BaseTestClass
{
    private readonly Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> _originalSetOnRenderable;

    public ReferenceAudienceSharingTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        _originalSetOnRenderable = GraphicalUiElement.SetPropertyOnRenderable;
    }

    public override void Dispose()
    {
        GraphicalUiElement.SetPropertyOnRenderable = _originalSetOnRenderable;
        ElementSaveExtensions.Reset();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // Panel holds Box (a Text, the instance written to), Target (a ColoredRectangle) and Label (a Text),
    // whose rows read Box.
    private static GraphicalUiElement BuildPanel(string[] targetRows, string[] labelRows)
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string standard in new[] { "Container", "Text", "ColoredRectangle" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!);
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
        }
        ObjectFinder.Self.GumProjectSave = project;
        StandardRuntimeRegistrations.Register();

        ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = panel };
        panel.States.Add(state);
        panel.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Text", ParentContainer = panel });
        panel.Instances.Add(new InstanceSave { Name = "Target", BaseType = "ColoredRectangle", ParentContainer = panel });
        panel.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = panel });
        VariableListSave<string> targetList = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        targetList.Value.AddRange(targetRows);
        state.VariableLists.Add(targetList);
        VariableListSave<string> labelList = new VariableListSave<string> { Type = "string", Name = "Label.VariableReferences" };
        labelList.Value.AddRange(labelRows);
        state.VariableLists.Add(labelList);
        project.Components.Add(panel);

        return panel.ToGraphicalUiElement();
    }

    // Every write a reference makes to Target's renderable, in order.
    private List<string> LogTargetWrites(GraphicalUiElement panel)
    {
        GraphicalUiElement target = panel.GetGraphicalUiElementByName("Target")!;
        List<string> log = new List<string>();
        Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> original = _originalSetOnRenderable;
        GraphicalUiElement.SetPropertyOnRenderable = (renderable, gue, name, value) =>
        {
            if (gue == target)
            {
                log.Add(name + "=" + value);
            }
            return original(renderable, gue, name, value);
        };
        return log;
    }

    [Fact]
    public void ColorAssignedInCode_ChecksTheContainerGraphOnce()
    {
        GraphicalUiElement panel = BuildPanel(new[] { "X = Box.X" }, new[] { "X = Box.X" });
        TextRuntime box = (TextRuntime)panel.GetGraphicalUiElementByName("Box")!;

        int before = GraphicalUiElement.ReferenceGraphValidations;
        box.Color = new Color(10, 20, 30, 40);

        (GraphicalUiElement.ReferenceGraphValidations - before).ShouldBe(1);
    }

    [Fact]
    public void ColorAssignedInCode_RowsReadingSomeChannels_UpdateInChannelOrder()
    {
        GraphicalUiElement panel = BuildPanel(new[] { "Alpha = Box.Alpha", "Green = Box.Green", "Red = Box.Red" }, new[] { "X = Box.X" });
        TextRuntime box = (TextRuntime)panel.GetGraphicalUiElementByName("Box")!;
        List<string> log = LogTargetWrites(panel);

        box.Color = new Color(10, 20, 30, 40);

        log.ShouldBe(new[] { "Red=10", "Green=20", "Alpha=40" });
    }

    [Fact]
    public void ColorAssignedInCode_HandlerAddsARowReadingALaterChannel_TheLaterChannelReportsToIt()
    {
        GumExpressionService.Initialize();
        GraphicalUiElement panel = BuildPanel(new[] { "Red = Box.Red" }, new[] { "Text = Box.Red" });
        TextRuntime box = (TextRuntime)panel.GetGraphicalUiElementByName("Box")!;
        ColoredRectangleRuntime target = (ColoredRectangleRuntime)panel.GetGraphicalUiElementByName("Target")!;
        TextRuntime label = (TextRuntime)panel.GetGraphicalUiElementByName("Label")!;
        VariableListSave targetList = panel.ElementSave!.DefaultState.VariableLists[0];
        label.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == "Text" && targetList.ValueAsIList.Count == 1)
            {
                targetList.ValueAsIList.Add("Blue = Box.Blue");
            }
        };

        box.Color = new Color(10, 20, 30, 40);

        target.Blue.ShouldBe(30);
    }

    [Fact]
    public void SetProperty_VariableNoRowReads_ChecksTheContainerGraphOnce()
    {
        GraphicalUiElement panel = BuildPanel(new[] { "X = Box.X" }, new[] { "X = Box.X" });
        GraphicalUiElement box = panel.GetGraphicalUiElementByName("Box")!;

        int before = GraphicalUiElement.ReferenceGraphValidations;
        box.SetProperty("Red", 50);

        (GraphicalUiElement.ReferenceGraphValidations - before).ShouldBe(1);
    }

    [Fact]
    public void SetProperty_VariableARowReads_TheRowUpdatesFromBothReports()
    {
        GraphicalUiElement panel = BuildPanel(new[] { "Red = Box.Red", "Blue = Box.Green" }, new[] { "X = Box.X" });
        GraphicalUiElement box = panel.GetGraphicalUiElementByName("Box")!;
        List<string> log = LogTargetWrites(panel);

        box.SetProperty("Red", 50);

        // The setter reports Red, then SetProperty reports it again.
        log.ShouldBe(new[] { "Red=50", "Red=50" });
    }

    [Fact]
    public void SetProperty_HandlerAddsARowReadingTheVariable_SetPropertyReportsToTheNewRow()
    {
        GraphicalUiElement panel = BuildPanel(new[] { "X = Box.X" }, new[] { "X = Box.X" });
        GraphicalUiElement box = panel.GetGraphicalUiElementByName("Box")!;
        TextRuntime label = (TextRuntime)panel.GetGraphicalUiElementByName("Label")!;
        VariableListSave labelList = panel.ElementSave!.DefaultState.VariableLists[1];
        box.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == "Text" && labelList.ValueAsIList.Count == 1)
            {
                labelList.ValueAsIList.Add("Text = Box.Text");
            }
        };

        box.SetProperty("Text", "hello");

        label.Text.ShouldBe("hello");
    }
}
