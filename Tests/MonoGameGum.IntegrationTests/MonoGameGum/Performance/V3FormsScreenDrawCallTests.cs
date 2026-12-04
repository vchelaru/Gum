using System.Collections.Generic;
using System.Linq;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Performance;

/// <summary>
/// Issue #8793: code-only V3 visuals draw frames and default-font text from one texture, the V3 sprite
/// sheet, so a typical screen does not pay a draw call per switch between text and frames.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class V3FormsScreenDrawCallTests : BaseTestClass
{
    [Fact]
    public void TenControlScreen_DrawsFromOneTexture_InFourDrawCalls()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        ContainerRuntime screen = BuildScreen();
        global::Gum.GumService.Default.Root.UpdateLayout();

        Renderer renderer = SystemManagers.Default.Renderer;
        int drawCalls = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            global::Gum.GumService.Default.Draw();
            drawCalls = renderer.RenderStateChangeStatistics.DrawCallCount;
        }

        List<Texture2D?> textures = renderer.SpriteRenderer.LastFrameDrawStates
            .Where(state => state.ChangeRecord != null)
            .SelectMany(state => state.ChangeRecord)
            .Select(change => change.Texture)
            .Distinct()
            .ToList();
        screen.RemoveFromRoot();

        textures.ShouldBe(new Texture2D?[] { Styling.ActiveStyle.SpriteSheet });
        // What remains comes from clipping: each clipping container (TextBox, ListBox) ends the batch on
        // entry and exit. Was 15 when text drew from its own font page.
        drawCalls.ShouldBe(4);
    }

    // Issue #8844: one begin for the layer and one per clip entry and exit (TextBox and ListBox clip),
    // with no repeat begin of an already-begun batch after each of them. Was 10 on the first frame (an
    // extra begin at the first text, whose color operation differed from the unset initial one) and 9 after.
    [Fact]
    public void TenControlScreen_BeginsOncePerRealStateChange()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        ContainerRuntime screen = BuildScreen();
        global::Gum.GumService.Default.Root.UpdateLayout();

        Renderer renderer = SystemManagers.Default.Renderer;
        List<int> beginsPerFrame = new();
        for (int frame = 0; frame < 2; frame++)
        {
            global::Gum.GumService.Default.Draw();
            DrawStateSummary summary = renderer.GetDrawStateSummary();
            summary.InitialBeginCount.ShouldBe(1);
            summary.ClipChangeBeginCount.ShouldBe(4);
            beginsPerFrame.Add(summary.BeginCount);
        }
        screen.RemoveFromRoot();

        beginsPerFrame.ShouldBe(new[] { 5, 5 });
    }

    [Fact]
    public void TenControlScreen_ListBoxBoundsClipThenGroupedOrderer_LeavesOnlyTextBoxClipBreaks()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        ContainerRuntime screen = BuildScreen(out ListBox listBox);
        global::Gum.GumService.Default.Root.UpdateLayout();
        IRenderableOrderer previousOrderer = Renderer.SiblingOrdering;

        (int scissorDrawCalls, int scissorBegins) = MeasureSteadyFrame();
        ((global::Gum.GueDeriving.ContainerRuntime)listBox.ClipContainer).ClipMode = ClipMode.Bounds;
        (int boundsDrawCalls, int boundsBegins) = MeasureSteadyFrame();
        int groupedDrawCalls;
        int groupedBegins;
        int hardBoundaries;
        try
        {
            Renderer.SiblingOrdering = BatchKeyGroupedOrderer.Instance;
            (groupedDrawCalls, groupedBegins) = MeasureSteadyFrame();
            hardBoundaries = BatchKeyGroupedOrderer.Instance.HardBoundaryTransitionCount;
        }
        finally
        {
            Renderer.SiblingOrdering = previousOrderer;
            screen.RemoveFromRoot();
        }

        // #8797: only the TextBox still clips with a scissor: one batch before it, one inside, one after,
        // and begins for the layer plus the TextBox clip entry and exit.
        scissorDrawCalls.ShouldBe(4);
        boundsDrawCalls.ShouldBe(3);
        scissorBegins.ShouldBe(5);
        boundsBegins.ShouldBe(3);
        // #8673: with every draw already on one texture the grouped orderer has nothing left to merge;
        // the two breaks it cannot cross are the TextBox clip entry and exit.
        groupedDrawCalls.ShouldBe(3);
        groupedBegins.ShouldBe(3);
        hardBoundaries.ShouldBe(2);
    }

    private static (int DrawCalls, int Begins) MeasureSteadyFrame()
    {
        Renderer renderer = SystemManagers.Default.Renderer;
        int drawCalls = 0;
        int begins = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            global::Gum.GumService.Default.Draw();
            drawCalls = renderer.RenderStateChangeStatistics.DrawCallCount;
            begins = renderer.GetDrawStateSummary().BeginCount;
        }
        return (drawCalls, begins);
    }

    private static ContainerRuntime BuildScreen() => BuildScreen(out _);

    private static ContainerRuntime BuildScreen(out ListBox listBox)
    {
        StackPanel panel = new();
        panel.Spacing = 4;
        panel.Visual.X = 10;
        panel.Visual.Y = 10;

        panel.AddChild(new Label { Text = "Settings" });
        panel.AddChild(new Button { Text = "OK" });
        panel.AddChild(new Button { Text = "Cancel" });
        panel.AddChild(new CheckBox { Text = "Fullscreen" });
        panel.AddChild(new RadioButton { Text = "Easy" });
        panel.AddChild(new RadioButton { Text = "Hard" });
        panel.AddChild(new Slider { Minimum = 0, Maximum = 100, Value = 40 });
        panel.AddChild(new TextBox { Text = "Player" });
        ComboBox comboBox = new();
        comboBox.Items.Add("Low");
        comboBox.Items.Add("High");
        panel.AddChild(comboBox);
        listBox = new();
        for (int i = 0; i < 8; i++)
        {
            listBox.Items.Add("Item " + i);
        }
        panel.AddChild(listBox);

        ContainerRuntime screen = new();
        screen.Width = 0;
        screen.Height = 0;
        screen.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        screen.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        screen.AddChild(panel.Visual);
        screen.AddToRoot();
        return screen;
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() => global::Gum.GumService.Default.Initialize(Game, global::Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (global::Gum.GumService.Default.IsInitialized)
            {
                global::Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
