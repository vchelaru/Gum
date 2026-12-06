using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Localization;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Without Gum.Expressions a row that only reads a name from the running game (an Absolute* value, Index, the canvas
/// size or the current language) applies, and re-runs when that name changes.
/// </summary>
public class LiveNamesWithoutGumExpressionsTests : BaseTestClass
{
    private readonly float _oldCanvasWidth = GraphicalUiElement.CanvasWidth;
    private readonly float _oldCanvasHeight = GraphicalUiElement.CanvasHeight;

    public override void Dispose()
    {
        GraphicalUiElement.CanvasWidth = _oldCanvasWidth;
        GraphicalUiElement.CanvasHeight = _oldCanvasHeight;
        base.Dispose();
    }

    private static (GraphicalUiElement Root, GraphicalUiElement Source, GraphicalUiElement Target) Build(string row,
        params (string Name, object Value)[] stored)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(false);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, row);
        foreach ((string name, object value) in stored)
        {
            component.DefaultState!.Variables.Add(new VariableSave
            {
                Name = name, Type = value is int ? "int" : "float", Value = value, SetsValue = true
            });
        }
        GraphicalUiElement root = component.ToGraphicalUiElement();
        ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();
        return (root, root.GetGraphicalUiElementByName("Source")!, root.GetGraphicalUiElementByName("Target")!);
    }

    [Theory]
    [InlineData("X = Source.AbsoluteX")]
    [InlineData("X = Source.AbsoluteLeft")]
    public void AbsoluteValue_SourceMovedAndLaidOut_TargetFollows(string row)
    {
        var lay = Build(row, ("Target.X", 7f));
        lay.Source.X = 40;
        lay.Root.UpdateLayout();
        lay.Target.X.ShouldBe(40f);

        lay.Source.X = 55;
        lay.Root.UpdateLayout();

        lay.Target.X.ShouldBe(55f);
    }

    [Fact]
    public void AbsoluteWidth_OfTheElement_ElementResized_TargetFollows()
    {
        var lay = Build("Width = AbsoluteWidth");
        lay.Root.Width = 120;
        lay.Root.UpdateLayout();
        lay.Target.Width.ShouldBe(120f);

        lay.Root.Width = 300;
        lay.Root.UpdateLayout();

        lay.Target.Width.ShouldBe(300f);
    }

    [Theory]
    [InlineData("Width = GraphicalUiElement.CanvasWidth", true)]
    [InlineData("Height = GraphicalUiElement.CanvasHeight", false)]
    public void CanvasSize_Changed_TargetFollowsAfterLayout(string row, bool width)
    {
        var lay = Build(row);
        GraphicalUiElement.CanvasWidth = 500;
        GraphicalUiElement.CanvasHeight = 400;
        lay.Root.UpdateLayout();
        (width ? lay.Target.Width : lay.Target.Height).ShouldBe(width ? 500f : 400f);

        GraphicalUiElement.CanvasWidth = 640;
        GraphicalUiElement.CanvasHeight = 480;
        lay.Root.UpdateLayout();

        (width ? lay.Target.Width : lay.Target.Height).ShouldBe(width ? 640f : 480f);
    }

    [Fact]
    public void Index_SiblingInsertedAndRemoved_TargetFollows()
    {
        var lay = Build("AutoGridHorizontalCells = @Index");
        lay.Target.AutoGridHorizontalCells.ShouldBe(1);

        lay.Root.Children.Insert(0, new ContainerRuntime());
        lay.Target.AutoGridHorizontalCells.ShouldBe(2);

        lay.Root.Children.RemoveAt(0);
        lay.Target.AutoGridHorizontalCells.ShouldBe(1);
    }

    [Fact]
    public void Index_AuthoredIndexVariable_WinsOverThePosition()
    {
        var lay = Build("AutoGridHorizontalCells = @Index", ("Target.Index", 5));

        lay.Target.AutoGridHorizontalCells.ShouldBe(5);
    }

    [Fact]
    public void CurrentLanguage_Switched_TargetFollows()
    {
        LocalizationService localization = new LocalizationService();
        localization.AddDatabase(
            new Dictionary<string, string[]> { { "Greeting", new[] { "Hello", "Hola", "Bonjour" } } },
            new List<string> { "English", "Spanish", "French" });
        localization.CurrentLanguage = 1;
        CustomSetPropertyOnRenderable.LocalizationService = localization;
        var lay = Build("AutoGridHorizontalCells = global::Localization.CurrentLanguage");
        lay.Root.AddToRoot();
        lay.Target.AutoGridHorizontalCells.ShouldBe(1);

        localization.CurrentLanguage = 2;

        lay.Target.AutoGridHorizontalCells.ShouldBe(2);
    }

    // Arithmetic on a live name still needs the package: the row keeps its value.
    [Fact]
    public void ExpressionOnALiveName_KeepsTheStoredValue()
    {
        var lay = Build("X = Source.AbsoluteX * 2 + 1", ("Target.X", 7f));
        lay.Source.X = 40;
        lay.Root.UpdateLayout();

        lay.Target.X.ShouldBe(7f);
    }
}
