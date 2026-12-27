using Gum;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// <see cref="Gum.GumService.IsRedrawNeeded"/> (#9119): true when a fingerprint of what Draw would show differs
/// from the one read before the last Draw. Hidden and culled renderables never count. Tracked per service.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceRedrawTests : BaseTestClass
{
    private const double FrameSeconds = 1.0 / 60.0;

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_OnIdleFrameAfterDraw()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddRectangle(game.A);
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterLayoutChange()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);

        rectangle.Width = 123;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterStateChangesOnlyColor()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        rectangle.ApplyState(dim);

        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore, "the state must change appearance only");
        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldStayFalse_OnOtherService_WhenFirstServiceChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 2);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangleA = game.AddRectangle(game.A);
        game.AddRectangle(game.B!);
        game.Settle(game.A);
        game.Settle(game.B!);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });
        RenderingLibrary.IGumService.Default = game.A;

        rectangleA.Width = 123;
        rectangleA.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeTrue();
        game.B!.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeSetOnOwningService_WhenOtherServiceIsDefault()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 2);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangleA = game.AddRectangle(game.A);
        game.AddRectangle(game.B!);
        game.Settle(game.A);
        game.Settle(game.B!);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });
        RenderingLibrary.IGumService.Default = game.B;

        rectangleA.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeTrue();
        game.B!.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterStateOnGrandchildAddedAfterParent()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ContainerRuntime parent = new ContainerRuntime();
        game.A.Root.Children.Add(parent);
        ColoredRectangleRuntime child = new ColoredRectangleRuntime();
        parent.Children.Add(child);
        game.Settle(game.A);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });

        child.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterStateOnPopupRootChild()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime child = new ColoredRectangleRuntime();
        game.A.PopupRoot.Children.Add(child);
        game.Settle(game.A);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });

        child.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterModalRootChildResized()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime child = new ColoredRectangleRuntime();
        game.A.ModalRoot.Children.Add(child);
        game.Settle(game.A);

        child.Width = 77;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterTextChangesOnFixedSizeText()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        TextRuntime text = new TextRuntime { Width = 200, Height = 50, WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute, HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute, Text = "a" };
        game.A.Root.Children.Add(text);
        game.Settle(game.A);

        text.Text = "b";

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterElementHidden()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);

        rectangle.Visible = false;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterChildRemoved()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);

        game.A.Root.Children.Remove(rectangle);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterElementRemovedFromManagers()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        ColoredRectangleRuntime rectangle = new ColoredRectangleRuntime { Width = 50, Height = 50 };
        rectangle.AddToManagers(game.A.SystemManagers, null);
        game.Settle(game.A);

        rectangle.RemoveFromManagers();

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterElementMovedToLayer()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        ColoredRectangleRuntime rectangle = new ColoredRectangleRuntime { Width = 50, Height = 50 };
        rectangle.AddToManagers(game.A.SystemManagers, null);
        Layer layer = game.A.SystemManagers.Renderer.AddLayer();
        game.Settle(game.A);

        rectangle.MoveToLayer(layer);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_WhenDialogBoxIsNotTyping()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddDialogBox(game.A);
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_WhileDialogBoxTypes()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        DialogBox dialogBox = game.AddDialogBox(game.A);
        // Two letters a frame, so the next tick shows more text.
        dialogBox.LettersPerSecond = 120;
        game.Settle(game.A);
        game.Settle(game.A);
        dialogBox.Show("hello there");
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_WhenSameStateReappliedOnHoveredItem()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        ListBox listBox = new ListBox();
        listBox.Items.Add("one");
        listBox.Items.Add("two");
        game.A.Root.Children.Add(listBox.Visual);
        game.Settle(game.A);
        game.Settle(game.A);
        ListBoxItem item = (ListBoxItem)listBox.ListBoxItems[0];

        // What every mouse move over an item does: the item applies the state it already shows.
        item.UpdateState();

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_WhenComboBoxOpenAndIdle()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        ComboBox comboBox = new ComboBox();
        comboBox.Items.Add("one");
        comboBox.Items.Add("two");
        game.A.Root.Children.Add(comboBox.Visual);
        game.Settle(game.A);
        comboBox.IsDropDownOpen = true;
        game.Settle(game.A);
        game.Settle(game.A);

        game.Tick(game.A);

        comboBox.IsDropDownOpen.ShouldBeTrue();
        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterWindowMovedByDrag()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        Window window = new Window();
        game.A.Root.Children.Add(window.Visual);
        game.Settle(game.A);
        game.Settle(game.A);

        // What Window's drag handler does each frame of a drag.
        window.Visual.X += 40;
        window.Visual.Y += 25;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_AfterHiddenElementChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        rectangle.Visible = false;
        game.Settle(game.A);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });

        rectangle.Width = 123;
        rectangle.Color = Color.Red;
        rectangle.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterColorSetInCode()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        rectangle.Color = Color.Red;

        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore, "a color change runs no layout");
        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_AfterDrawWithoutRead()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);

        // A game that draws for its own reasons skips the read; the draw records what it showed.
        rectangle.Color = Color.Red;
        game.A.Draw();

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_BeforeFirstDraw()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddRectangle(game.A);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_OnFrameAfterLabelTextChangeWasDrawn()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        Label label = new Label();
        label.Text = "Count: 0";
        game.A.Root.Children.Add(label.Visual);
        game.Settle(game.A);
        game.Settle(game.A);

        // An idle frame: read, nothing to draw.
        game.Tick(game.A);
        game.A.IsRedrawNeeded.ShouldBeFalse();
        // The sample's order: Update, then the game's own change, then a draw with no read.
        game.Tick(game.A);
        label.Text = "Count: 1";
        game.A.Draw();
        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_OnIdleFrameWithRoundedRectangle()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        game.A.Root.Children.Add(new RoundedRectangleRuntime { Width = 80, Height = 40, CornerRadius = 6 });
        game.Settle(game.A);
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterRoundedRectangleStrokeWidthChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        RoundedRectangleRuntime shape = new RoundedRectangleRuntime { Width = 80, Height = 40, IsFilled = false, StrokeWidth = 2 };
        game.A.Root.Children.Add(shape);
        game.Settle(game.A);
        game.Settle(game.A);

        // Reaches the renderable only in PreRender, during Draw.
        shape.StrokeWidth = 5;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterRoundedRectangleCornerRadiusChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        RoundedRectangleRuntime shape = new RoundedRectangleRuntime { Width = 80, Height = 40, CornerRadius = 6 };
        game.A.Root.Children.Add(shape);
        game.Settle(game.A);
        game.Settle(game.A);

        shape.CornerRadius = 12;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    // PreRender, which runs during Draw, resolves these against the camera zoom (200% here).
    [Theory]
    [InlineData("in the root", true)]
    [InlineData("in the root", false)]
    [InlineData("in a render target", true)]
    [InlineData("on a layer", true)]
    public void IsRedrawNeeded_ShouldBeTrue_AfterEachCirclePreRenderValueChanges(string where, bool isFilled)
    {
        FindMissedRedraws(where, () => new CircleRuntime
        {
            Width = 80, Height = 80, IsFilled = isFilled, StrokeWidth = 4, StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            StrokeDashLength = 5, StrokeGapLength = 5,
        },
            (nameof(CircleRuntime.Width), circle => circle.Width = 120),
            (nameof(CircleRuntime.Height), circle => circle.Height = 120),
            (nameof(CircleRuntime.StrokeWidth), circle => circle.StrokeWidth = 7),
            ("stroke hidden", circle => circle.StrokeWidth = 0),
            ("stroke shown", circle => circle.StrokeWidth = 4),
            ("dash off", circle => circle.StrokeDashLength = 0),
            ("dash on", circle => circle.StrokeDashLength = 5),
            (nameof(CircleRuntime.StrokeWidthUnits), circle => circle.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute),
            (nameof(CircleRuntime.StrokeDashLength), circle => circle.StrokeDashLength = 9),
            (nameof(CircleRuntime.StrokeGapLength), circle => circle.StrokeGapLength = 9),
            (nameof(CircleRuntime.IsAntialiased), circle => circle.IsAntialiased = false)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("in the root", true)]
    [InlineData("in the root", false)]
    [InlineData("in a render target", true)]
    [InlineData("on a layer", true)]
    public void IsRedrawNeeded_ShouldBeTrue_AfterEachRectanglePreRenderValueChanges(string where, bool isFilled)
    {
        // Each corner's second value is the first one halved, which is what the last Draw left on the renderable.
        FindMissedRedraws(where, () => new RectangleRuntime
        {
            Width = 80, Height = 80, IsFilled = isFilled, StrokeWidth = 4, StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            StrokeDashLength = 5, StrokeGapLength = 5, CornerRadius = 12, CornerRadiusUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            CustomRadiusTopLeft = 20, CustomRadiusTopRight = 20, CustomRadiusBottomLeft = 20, CustomRadiusBottomRight = 20,
        },
            (nameof(RectangleRuntime.Width), rectangle => rectangle.Width = 120),
            (nameof(RectangleRuntime.Height), rectangle => rectangle.Height = 120),
            (nameof(RectangleRuntime.StrokeWidth), rectangle => rectangle.StrokeWidth = 7),
            ("stroke hidden", rectangle => rectangle.StrokeWidth = 0),
            ("stroke shown", rectangle => rectangle.StrokeWidth = 4),
            ("dash off", rectangle => rectangle.StrokeDashLength = 0),
            ("dash on", rectangle => rectangle.StrokeDashLength = 5),
            (nameof(RectangleRuntime.StrokeWidthUnits), rectangle => rectangle.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute),
            (nameof(RectangleRuntime.StrokeDashLength), rectangle => rectangle.StrokeDashLength = 9),
            (nameof(RectangleRuntime.StrokeGapLength), rectangle => rectangle.StrokeGapLength = 9),
            (nameof(RectangleRuntime.IsAntialiased), rectangle => rectangle.IsAntialiased = false),
            (nameof(RectangleRuntime.CornerRadius), rectangle => rectangle.CornerRadius = 6),
            (nameof(RectangleRuntime.CustomRadiusTopLeft), rectangle => rectangle.CustomRadiusTopLeft = 10),
            (nameof(RectangleRuntime.CustomRadiusTopRight), rectangle => rectangle.CustomRadiusTopRight = 10),
            (nameof(RectangleRuntime.CustomRadiusBottomLeft), rectangle => rectangle.CustomRadiusBottomLeft = 10),
            (nameof(RectangleRuntime.CustomRadiusBottomRight), rectangle => rectangle.CustomRadiusBottomRight = 10),
            (nameof(RectangleRuntime.CornerRadiusUnits), rectangle => rectangle.CornerRadiusUnits = Gum.DataTypes.DimensionUnitType.Absolute)).ShouldBeEmpty();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterEachPolygonPreRenderValueChanges()
    {
        FindMissedRedraws("in the root", () =>
        {
            PolygonRuntime polygon = new PolygonRuntime { StrokeWidth = 4, StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel };
            polygon.SetPoints(new System.Numerics.Vector2[] { new(0, 0), new(60, 0), new(30, 50), new(0, 0) });
            return polygon;
        },
            (nameof(PolygonRuntime.StrokeWidth), polygon => polygon.StrokeWidth = 7),
            (nameof(PolygonRuntime.StrokeWidthUnits), polygon => polygon.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("in the root")]
    [InlineData("on a layer")]
    public void IsRedrawNeeded_ShouldBeTrue_AfterStrokeWidthChangesOnRectangleWithoutGumShapes(string where)
    {
        FindMissedRedraws(where, () =>
        {
            // With no factory registered the rectangle uses the renderables core ships.
            RenderableRegistry.Reset();
            RectangleRuntime rectangle = new RectangleRuntime { Width = 80, Height = 80, StrokeWidth = 4 };
            rectangle.RenderableComponent.ShouldBeOfType<Gum.Renderables.DefaultFilledRectangleRenderable>();
            return rectangle;
        },
            (nameof(RectangleRuntime.StrokeWidth), rectangle => rectangle.StrokeWidth = 7)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("in the root", true)]
    [InlineData("in the root", false)]
    [InlineData("in a render target", false)]
    [InlineData("on a layer", true)]
    [InlineData("on a layer", false)]
    public void IsRedrawNeeded_ShouldBeTrue_AfterEachPreRenderValueChangesOnGumShapesShapes(string where, bool isFilled)
    {
#pragma warning disable CS0618 // The older shapes are obsolete, and games still use them.
        Func<CoreShapeRuntime>[] createShapes =
        {
            () => new RoundedRectangleRuntime(), () => new ColoredCircleRuntime(), () => new ArcRuntime(), () => new GameShapeRuntime(),
        };
#pragma warning restore CS0618
        List<string> missed = new List<string>();
        foreach (Func<CoreShapeRuntime> createShape in createShapes)
        {
            string shapeName = "";
            List<string> missedByShape = FindMissedRedraws(where, () =>
            {
                CoreShapeRuntime shape = createShape();
                shapeName = shape.GetType().Name;
                shape.Width = 80;
                shape.Height = 80;
                shape.IsFilled = isFilled;
                shape.StrokeWidth = 4;
                shape.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel;
                shape.StrokeDashLength = 5;
                shape.StrokeGapLength = 5;
                return shape;
            },
                (nameof(CoreShapeRuntime.Width), shape => shape.Width = 120),
                (nameof(CoreShapeRuntime.Height), shape => shape.Height = 120),
                (nameof(CoreShapeRuntime.StrokeWidth), shape => shape.StrokeWidth = 7),
                ("stroke hidden", shape => shape.StrokeWidth = 0),
                ("stroke shown", shape => shape.StrokeWidth = 4),
                ("dash off", shape => shape.StrokeDashLength = 0),
                ("dash on", shape => shape.StrokeDashLength = 5),
                (nameof(CoreShapeRuntime.StrokeWidthUnits), shape => shape.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute),
                (nameof(CoreShapeRuntime.StrokeDashLength), shape => shape.StrokeDashLength = 9),
                (nameof(CoreShapeRuntime.StrokeGapLength), shape => shape.StrokeGapLength = 9),
                (nameof(CoreShapeRuntime.IsAntialiased), shape => shape.IsAntialiased = false));
            foreach (string value in missedByShape)
            {
                missed.Add($"{shapeName}: {value}");
            }
        }

        missed.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("in the root")]
    [InlineData("on a layer")]
    public void IsRedrawNeeded_ShouldBeTrue_AfterThicknessOrSizeChangesOnArcWithoutGumShapes(string where)
    {
        FindMissedRedraws(where, () =>
        {
            RenderableRegistry.Reset();
            ArcRuntime arc = new ArcRuntime { Width = 80, Height = 80, Thickness = 4 };
            arc.RenderableComponent.ShouldBeOfType<Gum.Renderables.DefaultArcRenderable>();
            return arc;
        },
            (nameof(ArcRuntime.Width), arc => arc.Width = 120),
            (nameof(ArcRuntime.Height), arc => arc.Height = 120),
            ("stroke hidden", arc => arc.Thickness = 0),
            ("stroke shown", arc => arc.Thickness = 4)).ShouldBeEmpty();
    }

    // The parent draws nothing itself, so only the outline can report the new size.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IsRedrawNeeded_ShouldBeTrue_AfterAParentResizesAnOutlinedShape(bool isClone)
    {
        Func<GraphicalUiElement>[] createShapes = { () => new CircleRuntime(), () => new RectangleRuntime() };
        foreach (Func<GraphicalUiElement> createShape in createShapes)
        {
            FindMissedRedraws("in the root", () =>
            {
                GraphicalUiElement child = isClone ? createShape().Clone() : createShape();
                child.WidthUnits = Gum.DataTypes.DimensionUnitType.PercentageOfParent;
                child.Width = 100;
                ContainerRuntime parent = new ContainerRuntime { Width = 80, Height = 80 };
                parent.Children.Add(child);
                return parent;
            },
                (nameof(ContainerRuntime.Width), parent => parent.Width = 120)).ShouldBeEmpty();
        }
    }

    // ScreenPixel at 200% zoom: the renderables hold half of what was set.
    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_AfterSettingTheValueAShapeAlreadyHas()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        CircleRuntime circle = new CircleRuntime();
        RectangleRuntime rectangle = new RectangleRuntime();
        PolygonRuntime polygon = new PolygonRuntime();
        polygon.SetPoints(new System.Numerics.Vector2[] { new(0, 0), new(60, 0), new(30, 50), new(0, 0) });
        game.A.Root.Children.Add(circle);
        game.A.Root.Children.Add(rectangle);
        game.A.Root.Children.Add(polygon);
        game.A.SystemManagers.Renderer.Camera.Zoom = 2;
        Action[] setters =
        {
            () => circle.Width = 80,
            () => circle.Height = 80,
            () => circle.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            () => circle.StrokeWidth = 4,
            () => circle.StrokeDashLength = 5,
            () => circle.StrokeGapLength = 5,
            () => circle.IsAntialiased = true,
            () => rectangle.Width = 80,
            () => rectangle.Height = 80,
            () => rectangle.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            () => rectangle.StrokeWidth = 4,
            () => rectangle.StrokeDashLength = 5,
            () => rectangle.StrokeGapLength = 5,
            () => rectangle.IsAntialiased = true,
            () => rectangle.CornerRadiusUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            () => rectangle.CornerRadius = 12,
            () => rectangle.CustomRadiusTopLeft = 20,
            () => rectangle.CustomRadiusTopRight = 20,
            () => rectangle.CustomRadiusBottomLeft = 20,
            () => rectangle.CustomRadiusBottomRight = 20,
            () => polygon.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            () => polygon.StrokeWidth = 4,
        };
        foreach (Action set in setters)
        {
            set();
        }
        game.Settle(game.A);
        game.Settle(game.A);

        List<int> redrew = new List<int>();
        for (int i = 0; i < setters.Length; i++)
        {
            game.Tick(game.A);
            game.A.IsRedrawNeeded.ShouldBeFalse();
            setters[i]();
            if (game.A.IsRedrawNeeded)
            {
                redrew.Add(i);
            }
            game.Settle(game.A);
        }

        redrew.ShouldBeEmpty("indexes into setters");
    }

    // Nothing calls PreRender for a core renderable placed straight on a layer, so only the setters can
    // apply the stroke width and the size.
    [Fact]
    public void Draw_ShouldUseStrokeWidthAndSize_OnShapesWithoutGumShapesPlacedOnALayer()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        RenderableRegistry.Reset();
        RectangleRuntime rectangle = new RectangleRuntime { StrokeWidth = 4, Width = 80, Height = 90 };
        PolygonRuntime polygon = new PolygonRuntime { StrokeWidth = 4 };
        rectangle.AddToManagers(game.A.SystemManagers, null);
        polygon.AddToManagers(game.A.SystemManagers, null);

        game.Settle(game.A);

        Gum.Renderables.DefaultStrokedRectangleRenderable stroke = ((IRenderableIpso)rectangle.RenderableComponent!).Children[0]
            .ShouldBeOfType<Gum.Renderables.DefaultStrokedRectangleRenderable>();
        (stroke.LinePixelWidth, stroke.Width, stroke.Height).ShouldBe((4f, 80f, 90f));
        polygon.OutlinePolygon.LinePixelWidth.ShouldBe(4);
    }

    // The setter resolves against the zoom of the moment, so the draw has to resolve again.
    [Fact]
    public void Draw_ShouldResolveScreenPixelValuesAgainstTheZoomItDrawsWith_WhenTheyWereSetAtAnotherZoom()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        // The first values are set before the shape is added anywhere.
        RectangleRuntime rectangle = new RectangleRuntime
        {
            Width = 80, Height = 80, IsAntialiased = false, StrokeWidth = 4, StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
            CornerRadius = 12, CornerRadiusUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
        };
        game.A.Root.Children.Add(rectangle);
        Gum.Renderables.RoundedRectangle stroke = ((IRenderableIpso)rectangle.RenderableComponent!).Children[0]
            .ShouldBeOfType<Gum.Renderables.RoundedRectangle>();
        RenderingLibrary.Camera camera = game.A.SystemManagers.Renderer.Camera;

        camera.Zoom = 2;
        game.Settle(game.A);
        (stroke.StrokeWidth, stroke.CornerRadius).ShouldBe((2f, 6f));

        rectangle.StrokeWidth = 8;
        rectangle.CornerRadius = 20;
        camera.Zoom = 4;
        game.Settle(game.A);
        (stroke.StrokeWidth, stroke.CornerRadius).ShouldBe((2f, 5f));
    }

    [Fact]
    public void Draw_ShouldResolveScreenPixelStrokeAgainstTheZoomItDrawsWith_OnAGameShapeSetAtAnotherZoom()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        GameShapeRuntime shape = new GameShapeRuntime
        {
            Width = 80, Height = 80, IsAntialiased = false, StrokeWidth = 4, StrokeDashLength = 10,
            StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.ScreenPixel,
        };
        game.A.Root.Children.Add(shape);
        Gum.Renderables.Circle circle = shape.RenderableComponent.ShouldBeOfType<Gum.Renderables.Circle>();
        RenderingLibrary.Camera camera = game.A.SystemManagers.Renderer.Camera;

        camera.Zoom = 2;
        game.Settle(game.A);
        (circle.StrokeWidth, circle.StrokeDashLength).ShouldBe((2f, 5f));

        shape.StrokeWidth = 8;
        shape.StrokeDashLength = 40;
        camera.Zoom = 4;
        game.Settle(game.A);
        (circle.StrokeWidth, circle.StrokeDashLength).ShouldBe((2f, 10f));
    }

    [Fact]
    public void PreRenderValueSetters_ShouldNotThrow_OnShapesWithoutRenderables()
    {
        Should.NotThrow(() => new CircleRuntime(fullInstantiation: false) { StrokeWidth = 4 });
        Should.NotThrow(() => new RectangleRuntime(fullInstantiation: false) { StrokeWidth = 4 });
        Should.NotThrow(() => new PolygonRuntime(fullInstantiation: false) { StrokeWidth = 4 });
#pragma warning disable CS0618 // Obsolete, and games still use it.
        Should.NotThrow(() => new RoundedRectangleRuntime(fullInstantiation: false) { StrokeWidth = 4 });
#pragma warning restore CS0618
        Should.NotThrow(() => new ArcRuntime(fullInstantiation: false) { Thickness = 4 });
    }

    // States and animations set these every frame.
    [Fact]
    public void PreRenderValueSetters_ShouldRunNoLayoutAndAllocateNothing()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        CircleRuntime circle = new CircleRuntime();
        RectangleRuntime rectangle = new RectangleRuntime();
        PolygonRuntime polygon = new PolygonRuntime();
        ArcRuntime arc = new ArcRuntime();
        game.A.Root.Children.Add(circle);
        game.A.Root.Children.Add(rectangle);
        game.A.Root.Children.Add(polygon);
        game.A.Root.Children.Add(arc);
        game.Settle(game.A);
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;
        float value = 1;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                value++;
                circle.StrokeWidth = value;
                circle.StrokeDashLength = value;
                rectangle.StrokeWidth = value;
                rectangle.CornerRadius = value;
                polygon.StrokeWidth = value;
                arc.Thickness = value;
                arc.StrokeDashLength = value;
            },
            warmupIterations: 30,
            measuredIterations: 20);

        result.TotalBytes.ShouldBe(0, $"measured {result.BytesPerIteration:N0} bytes/iteration");
        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore);
    }

    /// <summary>Changes one value at a time and lists the ones IsRedrawNeeded does not report. Before the first change
    /// and after each one is drawn it has to go back to false.</summary>
    private static List<string> FindMissedRedraws<T>(string where, Func<T> create, params (string Name, Action<T> Change)[] changes)
        where T : GraphicalUiElement
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        T shape = create();
        if (where == "on a layer")
        {
            shape.AddToManagers(game.A.SystemManagers, null);
        }
        else if (where == "in a render target")
        {
            ContainerRuntime container = new ContainerRuntime { IsRenderTarget = true, Width = 200, Height = 200 };
            container.Children.Add(shape);
            game.A.Root.Children.Add(container);
        }
        else
        {
            game.A.Root.Children.Add(shape);
        }
        game.A.SystemManagers.Renderer.Camera.Zoom = 2;
        List<string> missed = new List<string>();
        string lastDrawn = "the first frame";
        foreach ((string name, Action<T> change) in changes)
        {
            SettleAndCheckIdle();
            change(shape);
            if (!game.A.IsRedrawNeeded)
            {
                missed.Add(name);
            }
            lastDrawn = name;
        }
        SettleAndCheckIdle();
        return missed;

        void SettleAndCheckIdle()
        {
            // Two draws: the values a draw puts on the renderables count as one more change.
            game.Settle(game.A);
            game.Settle(game.A);
            game.Tick(game.A);
            game.A.IsRedrawNeeded.ShouldBeFalse($"nothing changed after {lastDrawn}");
        }
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrueOnce_AfterHotReloadReplacesAnImagesPixels()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        bool cacheTextures = RenderingLibrary.Content.LoaderManager.Self.CacheTextures;
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GumRedrawReplacedImage_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        try
        {
            RenderingLibrary.Content.LoaderManager.Self.CacheTextures = true;
            string path = System.IO.Path.Combine(directory, "art.png");
            WritePng(game, path, Color.Red);
            RenderingLibrary.IGumService.Default = game.A;
            game.A.Root.Children.Add(new SpriteRuntime { SourceFileName = path });
            game.Settle(game.A);
            game.Tick(game.A);
            WritePng(game, path, Color.Blue);

            game.A.ReplaceCachedImageForHotReload(path).ShouldBe(CachedImageReplacement.Replaced);

            game.A.IsRedrawNeeded.ShouldBeTrue();
            game.A.Draw();
            game.Tick(game.A);
            game.A.IsRedrawNeeded.ShouldBeFalse();
        }
        finally
        {
            RenderingLibrary.Content.LoaderManager.Self.CacheTextures = cacheTextures;
            try { System.IO.Directory.Delete(directory, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterHotReloadReparsesTextMarkup()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        TextRuntime text = new TextRuntime { Text = "[Color=Red]a[/Color]" };
        game.A.Root.Children.Add(text);
        game.Settle(game.A);
        game.Tick(game.A);

        game.A.ReparseTextMarkupForHotReload((RenderingLibrary.Graphics.IText)text.RenderableComponent, text);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("[Color=Red]abc[/Color]", "[Color=Blue]abc[/Color]")]
    [InlineData("[Color=Red]ab[/Color]c", "a[Color=Red]bc[/Color]")]
    public void IsRedrawNeeded_ShouldBeTrue_AfterMarkupChangeKeepingTextAndTagCount(string before, string after)
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        TextRuntime text = game.AddFixedSizeText(game.A, before);
        game.Settle(game.A);

        text.Text = after;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_OnIdleFrameWithTimeDrivenTextEffect()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddFixedSizeText(game.A, "[Wave]abc[/Wave]");
        game.Settle(game.A);

        // Only the effect clock moves.
        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_OnIdleFrameWithRegisteredCustomTextFunction()
    {
        Text.Customizations["Redraw9130"] = (index, block) => new LetterCustomization();
        try
        {
            using RedrawGame game = new RedrawGame(serviceCount: 1);
            game.RunOneFrame();
            game.AddFixedSizeText(game.A, "[Custom=Redraw9130]abc[/Custom]");
            game.Settle(game.A);

            game.Tick(game.A);

            game.A.IsRedrawNeeded.ShouldBeTrue();
        }
        finally
        {
            Text.Customizations.Remove("Redraw9130");
        }
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterWrapWidthOverrideRewrapsText()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        TextRuntime text = game.AddFixedSizeText(game.A, "one two three four five");
        game.Settle(game.A);
        Text renderable = (Text)text.RenderableComponent;
        int linesBefore = renderable.WrappedText.Count;

        renderable.WrapWidthOverride = 40;

        renderable.WrappedText.Count.ShouldBeGreaterThan(linesBefore);
        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterTextOverlapDirectionChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        TextRuntime text = game.AddFixedSizeText(game.A, "abc");
        game.Settle(game.A);
        Text renderable = (Text)text.RenderableComponent;

        renderable.OverlapDirection = renderable.OverlapDirection == Gum.Graphics.OverlapDirection.RightOnTop
            ? Gum.Graphics.OverlapDirection.LeftOnTop
            : Gum.Graphics.OverlapDirection.RightOnTop;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterSpriteAnimationMovesToFrameWithOtherOffset()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        using Microsoft.Xna.Framework.Graphics.Texture2D texture = new(game.GraphicsDevice, 4, 4);
        // Same texture and source, so only the frame offset moves the drawn sprite.
        Gum.Graphics.Animation.AnimationChain chain = new() { Name = "Bob" };
        chain.Add(new Gum.Graphics.Animation.AnimationFrame { Texture = texture, FrameLength = 1, RelativeX = 0 });
        chain.Add(new Gum.Graphics.Animation.AnimationFrame { Texture = texture, FrameLength = 1, RelativeX = 10 });
        SpriteRuntime sprite = new SpriteRuntime { Width = 40, Height = 40, WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute, HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute };
        sprite.AnimationChains = new Gum.Graphics.Animation.AnimationChainList { chain };
        sprite.CurrentChainName = "Bob";
        game.A.Root.Children.Add(sprite);
        game.Settle(game.A);
        Sprite renderable = (Sprite)sprite.RenderableComponent;
        renderable.CurrentFrameIndex.ShouldBe(0);

        renderable.CurrentFrameIndex = 1;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterNonPowerOfTwoSpriteWrapChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.IGumService.Default = game.A;
        using Microsoft.Xna.Framework.Graphics.Texture2D texture = new(game.GraphicsDevice, 3, 3);
        SpriteRuntime sprite = new SpriteRuntime { Texture = texture, Width = 30, Height = 30, WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute, HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute };
        game.A.Root.Children.Add(sprite);
        game.Settle(game.A);
        Sprite renderable = (Sprite)sprite.RenderableComponent;

        // A non-power-of-two texture tiles with several draws, so the renderer-facing Wrap stays false.
        renderable.Wrap = true;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterLineGridCellSizeChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        RenderingLibrary.Math.Geometry.LineGrid grid = new(game.A.SystemManagers) { RowCount = 3, ColumnCount = 3, RowWidth = 10, ColumnWidth = 10 };
        game.A.SystemManagers.Renderer.MainLayer.Add(grid);
        game.Settle(game.A);

        grid.RowWidth = 20;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterCameraCenterOnScreenChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddRectangle(game.A);
        game.Settle(game.A);
        RenderingLibrary.Camera camera = game.A.SystemManagers.Renderer.Camera;

        camera.CameraCenterOnScreen = camera.CameraCenterOnScreen == RenderingLibrary.CameraCenterOnScreen.Center
            ? RenderingLibrary.CameraCenterOnScreen.TopLeft
            : RenderingLibrary.CameraCenterOnScreen.Center;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(nameof(Renderer.TextureFilter))]
    [InlineData(nameof(Renderer.ApplyCameraZoomOnWorldTranslation))]
    [InlineData(nameof(RenderingLibrary.Camera.PixelPerfectOffsetX))]
    [InlineData(nameof(Text.TextRenderingPositionMode))]
    [InlineData(nameof(Text.TextRenderingMode))]
    public void IsRedrawNeeded_ShouldBeTrue_AfterGlobalDrawSettingChanges(string setting)
    {
        Microsoft.Xna.Framework.Graphics.TextureFilter filter = Renderer.TextureFilter;
        bool applyZoom = Renderer.ApplyCameraZoomOnWorldTranslation;
        float pixelOffsetX = RenderingLibrary.Camera.PixelPerfectOffsetX;
        TextRenderingPositionMode positionMode = Text.TextRenderingPositionMode;
        TextRenderingMode renderingMode = Text.TextRenderingMode;
        try
        {
            using RedrawGame game = new RedrawGame(serviceCount: 1);
            game.RunOneFrame();
            game.AddFixedSizeText(game.A, "abc");
            game.Settle(game.A);

            switch (setting)
            {
                case nameof(Renderer.TextureFilter):
                    Renderer.TextureFilter = filter == Microsoft.Xna.Framework.Graphics.TextureFilter.Point
                        ? Microsoft.Xna.Framework.Graphics.TextureFilter.Linear
                        : Microsoft.Xna.Framework.Graphics.TextureFilter.Point;
                    break;
                case nameof(Renderer.ApplyCameraZoomOnWorldTranslation):
                    Renderer.ApplyCameraZoomOnWorldTranslation = !applyZoom;
                    break;
                case nameof(RenderingLibrary.Camera.PixelPerfectOffsetX):
                    RenderingLibrary.Camera.PixelPerfectOffsetX = pixelOffsetX + 0.5f;
                    break;
                case nameof(Text.TextRenderingPositionMode):
                    Text.TextRenderingPositionMode = positionMode == TextRenderingPositionMode.SnapToPixel
                        ? TextRenderingPositionMode.FreeFloating
                        : TextRenderingPositionMode.SnapToPixel;
                    break;
                case nameof(Text.TextRenderingMode):
                    Text.TextRenderingMode = renderingMode == TextRenderingMode.CharacterByCharacter
                        ? TextRenderingMode.RenderTarget
                        : TextRenderingMode.CharacterByCharacter;
                    break;
            }

            game.A.IsRedrawNeeded.ShouldBeTrue();
        }
        finally
        {
            Renderer.TextureFilter = filter;
            Renderer.ApplyCameraZoomOnWorldTranslation = applyZoom;
            RenderingLibrary.Camera.PixelPerfectOffsetX = pixelOffsetX;
            Text.TextRenderingPositionMode = positionMode;
            Text.TextRenderingMode = renderingMode;
        }
    }

    [Fact]
    public void ComputeRedrawFingerprint_ShouldAllocateNothing_WithMarkupEffectsAndAnimatedSprite()
    {
        Text.Customizations["Redraw9130Alloc"] = (index, block) => new LetterCustomization();
        try
        {
            using RedrawGame game = new RedrawGame(serviceCount: 1);
            game.RunOneFrame();
            using Microsoft.Xna.Framework.Graphics.Texture2D texture = new(game.GraphicsDevice, 4, 4);
            game.AddFixedSizeText(game.A, "a [Color=Red]b[/Color] [Wave]c[/Wave] [Custom=Redraw9130Alloc]d[/Custom] [IsBold=true]e[/IsBold]");
            Gum.Graphics.Animation.AnimationChain chain = new() { Name = "Bob" };
            chain.Add(new Gum.Graphics.Animation.AnimationFrame { Texture = texture, FrameLength = 1, RelativeX = 0 });
            chain.Add(new Gum.Graphics.Animation.AnimationFrame { Texture = texture, FrameLength = 1, RelativeX = 10 });
            SpriteRuntime sprite = new SpriteRuntime { Width = 40, Height = 40, WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute, HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute };
            sprite.AnimationChains = new Gum.Graphics.Animation.AnimationChainList { chain };
            sprite.CurrentChainName = "Bob";
            game.A.Root.Children.Add(sprite);
            game.A.Root.Children.Add(new NineSliceRuntime { Width = 40, Height = 40 });
            game.Settle(game.A);
            Renderer renderer = game.A.SystemManagers.Renderer;

            AllocationResult result = AllocationMeasurer.Measure(
                () => renderer.ComputeRedrawFingerprint(),
                warmupIterations: 30,
                measuredIterations: 20);

            result.TotalBytes.ShouldBe(0, $"measured {result.BytesPerIteration:N0} bytes/read");
        }
        finally
        {
            Text.Customizations.Remove("Redraw9130Alloc");
        }
    }

    [Theory]
    [InlineData("on its own")]
    [InlineData("in a render target")]
    [InlineData("in a render target too big for Manual")]
    public void IsRedrawNeeded_ShouldBeTrue_UntilASettledZoomHasItsFont(string where)
    {
        (float compensation, int draws) = ZoomAndDrawOnDemand((game, text) =>
        {
            if (where == "on its own")
            {
                game.A.Root.Children.Add(text);
                return null;
            }
            ContainerRuntime container = AddRenderTarget(game, text, isManual: where.Contains("Manual"));
            if (where.Contains("Manual"))
            {
                container.Width = 5000;
            }
            return null;
        });

        compensation.ShouldBe(0.5f);
        // The zoom, the rebuild once it has settled, and the frame that sees the new font.
        draws.ShouldBeLessThanOrEqualTo(3);
    }

    // The second step is drawn after the first one's wait is over, and so is the frame after it.
    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_UntilTheLastZoomStepHasItsFont_OnSlowFrames()
    {
        (float compensation, int draws) = ZoomAndDrawOnDemand((game, text) =>
        {
            game.A.Root.Children.Add(text);
            return () => game.A.SystemManagers.Renderer.Camera.Zoom = 4;
        }, frameMilliseconds: 300);

        compensation.ShouldBe(0.25f);
        draws.ShouldBeLessThanOrEqualTo(4);
    }

    // The game redraws a Manual container, so a text baked in one never asks for a draw.
    [Theory]
    [InlineData("plain", 100)]
    [InlineData("refreshed while waiting", 100)]
    [InlineData("nested", 100)]
    [InlineData("sprite source", 100)]
    [InlineData("plain", 300)]
    [InlineData("nested", 300)]
    [InlineData("sprite source", 300)]
    public void IsRedrawNeeded_ShouldBeFalse_AfterAZoomedTextIsBakedInAManualContainer(string variant, int frameMilliseconds)
    {
        (float compensation, int draws) = ZoomAndDrawOnDemand((game, text) =>
        {
            ContainerRuntime container = AddRenderTarget(game, text, isManual: true);
            if (variant == "nested")
            {
                container.Children.Clear();
                ContainerRuntime inner = AddRenderTarget(game, text, isManual: false);
                container.Children.Add(inner);
            }
            else if (variant == "sprite source")
            {
                container.Visible = false;
                game.A.Root.Children.Add(new SpriteRuntime { RenderTargetTextureSource = container });
            }
            return variant == "refreshed while waiting" ? container.RefreshRenderTarget : null;
        }, frameMilliseconds);

        compensation.ShouldBe(1f);
        draws.ShouldBe(variant == "refreshed while waiting" ? 2 : 1);
    }

    private static ContainerRuntime AddRenderTarget(RedrawGame game, TextRuntime text, bool isManual)
    {
        ContainerRuntime container = new()
        {
            Width = 100,
            Height = 50,
            WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            IsRenderTarget = true,
            RenderTargetRefreshMode = isManual ? RenderTargetRefreshMode.Manual : RenderTargetRefreshMode.EveryFrame,
        };
        container.Children.Add(text);
        game.A.Root.Children.Add(container);
        return container;
    }

    /// <summary>
    /// Zooms to 200% and runs 20 frames of a game that draws only when IsRedrawNeeded says so, which has to end idle.
    /// The function <paramref name="add"/> returns, if any, runs one frame after the zoom.
    /// </summary>
    private static (float Compensation, int Draws) ZoomAndDrawOnDemand(Func<RedrawGame, TextRuntime, Action?> add, int frameMilliseconds = 100)
    {
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        DateTime now = new(2026, 1, 1);
        try
        {
            TextRuntime.OversamplingClock = () => now;
            TextRuntime.UseFontOversampling = true;
            using RedrawGame game = new RedrawGame(serviceCount: 1);
            game.RunOneFrame();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmith.Gum.KernSmithFontCreator(game.GraphicsDevice);
            RenderingLibrary.IGumService.Default = game.A;
            TextRuntime text = new() { Font = "Arial", FontSize = 20, Text = "abc" };
            Action? runWhileWaiting = add(game, text);
            game.Settle(game.A);
            game.Settle(game.A);

            game.A.SystemManagers.Renderer.Camera.Zoom = 2;
            int draws = 0;
            for (int frame = 0; frame < 20; frame++)
            {
                if (frame == 1)
                {
                    runWhileWaiting?.Invoke();
                }
                if (game.A.IsRedrawNeeded)
                {
                    game.A.Draw();
                    draws++;
                }
                now = now.AddMilliseconds(frameMilliseconds);
            }

            game.A.IsRedrawNeeded.ShouldBeFalse();
            return (((Text)text.RenderableComponent!).OversampleCompensationScale, draws);
        }
        finally
        {
            TextRuntime.OversamplingClock = savedClock;
            TextRuntime.UseFontOversamplingFromCode = null;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private static void WritePng(RedrawGame game, string path, Color color)
    {
        using Microsoft.Xna.Framework.Graphics.Texture2D source = new(game.GraphicsDevice, 4, 4, false, Microsoft.Xna.Framework.Graphics.SurfaceFormat.Color);
        Color[] pixels = new Color[16];
        Array.Fill(pixels, color);
        source.SetData(pixels);
        using System.IO.FileStream stream = System.IO.File.Create(path);
        source.SaveAsPng(stream, 4, 4);
    }

    /// <summary>A shape as a game writes it, on one of Gum.Shapes' renderables.</summary>
    private sealed class GameShapeRuntime : AposShapeRuntime
    {
        private readonly Gum.Renderables.Circle _circle;

        protected override Gum.Renderables.RenderableShapeBase ContainedRenderable => _circle;

        public GameShapeRuntime()
        {
            _circle = new Gum.Renderables.Circle();
            SetContainedShape(_circle);
        }
    }

    private sealed class RedrawGame : SharedGameLease
    {
        private readonly int _serviceCount;
        private double _seconds;

        public Gum.GumService A { get; } = new Gum.GumService();
        public Gum.GumService? B { get; private set; }

        public RedrawGame(int serviceCount)
        {
            _serviceCount = serviceCount;
        }

        protected override void OnInitialize()
        {
            A.Initialize(Game, DefaultVisualsVersion.V3);
            // Every shape test here sets up its own lease; the renderer is shared on the device.
            Gum.Renderables.ShapeRenderer.Self.Initialize(GraphicsDevice, Content);
            if (_serviceCount > 1)
            {
                B = new Gum.GumService();
                B.Initialize(Game, DefaultVisualsVersion.V3);
            }
        }

        public ColoredRectangleRuntime AddRectangle(Gum.GumService service)
        {
            // Elements are built under the service that will own them.
            RenderingLibrary.IGumService.Default = service;
            ColoredRectangleRuntime rectangle = new ColoredRectangleRuntime { Width = 50, Height = 50 };
            service.Root.Children.Add(rectangle);
            return rectangle;
        }

        public TextRuntime AddFixedSizeText(Gum.GumService service, string text)
        {
            RenderingLibrary.IGumService.Default = service;
            TextRuntime textRuntime = new TextRuntime
            {
                Width = 200,
                Height = 50,
                WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute,
                HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute,
                Text = text
            };
            service.Root.Children.Add(textRuntime);
            return textRuntime;
        }

        public DialogBox AddDialogBox(Gum.GumService service)
        {
            RenderingLibrary.IGumService.Default = service;
            DialogBox dialogBox = new DialogBox();
            service.Root.Children.Add(dialogBox.Visual);
            return dialogBox;
        }

        /// <summary>Updates, reads IsRedrawNeeded (which records the fingerprint), then draws, so the next frame
        /// starts with nothing undrawn.</summary>
        public void Settle(Gum.GumService service)
        {
            Tick(service);
            _ = service.IsRedrawNeeded;
            service.Draw();
        }

        public void Tick(Gum.GumService service)
        {
            _seconds += FrameSeconds;
            service.Update(new GameTime(TimeSpan.FromSeconds(_seconds), TimeSpan.FromSeconds(FrameSeconds)));
        }

        protected override void OnDispose()
        {
            if (B?.IsInitialized == true)
            {
                B.Uninitialize();
            }
            if (A.IsInitialized)
            {
                A.Uninitialize();
            }
        }
    }
}
