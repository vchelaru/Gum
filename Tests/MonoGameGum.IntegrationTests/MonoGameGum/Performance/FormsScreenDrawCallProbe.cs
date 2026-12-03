using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Gum;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Performance;

/// <summary>
/// Spike probe for #8673 / #8749: draw calls, SpriteBatch begins (and clip begins) and distinct textures
/// of a 10-control V3 Forms screen under several batching setups. Writes a table to the file named by
/// GUM_8673_PROBE_OUT (or the test output). Measures only; asserts nothing.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class FormsScreenDrawCallProbe : BaseTestClass
{
    private readonly ITestOutputHelper _output;
    private static ListBox? _listBox;

    public FormsScreenDrawCallProbe(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Probe_TenControlV3Screen_DrawCallsPerVariant()
    {
        if (Environment.GetEnvironmentVariable("GUM_8673_PROBE_OUT") is not string outPath)
        {
            return;
        }

        using MinimalGame game = new();
        game.RunOneFrame();

        StringBuilder report = new();
        report.AppendLine("variant | draw calls | Begins | of which clip | texture sets | distinct textures");

        Texture2D sheet = SystemManagers.Default.GetOrLoadEmbeddedTexture2d("UISpriteSheet.png")!;
        report.AppendLine($"sheet {sheet.Width}x{sheet.Height}, Styling sheet same instance: {ReferenceEquals(sheet, global::Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.SpriteSheet)}");

        BitmapFont? originalDefaultFont = Text.DefaultBitmapFont;
        try
        {
            Measure(report, "1 default", null, _ => { });

            // Free space of the embedded sheet (measured alpha): x 512-1023, y 0-767.
            IncrementalAtlas atlas = IncrementalAtlas.ForRegion(1024, 1024, x: 512, y: 0, width: 512, height: 768);
            global::Gum.GumService.Default.UseKernSmith(atlas, sheet);
            KernSmithFontCreator creator = (KernSmithFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!;

            Measure(report, "2a UseKernSmith(region) only", null, _ => { });

            BitmapFont arial18 = creator.TryCreateFont(new BmfcSave { FontName = "Arial", FontSize = 18 })!;
            report.AppendLine($"KernSmith Arial18 page is the sheet: {ReferenceEquals(arial18.Textures[0], sheet)}");
            Text.DefaultBitmapFont = arial18;

            Action<GraphicalUiElement> useSheetFont = root =>
            {
                foreach (TextRuntime text in AllOf<TextRuntime>(root))
                {
                    text.BitmapFont = arial18;
                }
            };

            Measure(report, "2 fonts on sheet", null, useSheetFont);
            Measure(report, "3 = 2 + grouped orderer", BatchKeyGroupedOrderer.Instance, useSheetFont);
            Measure(report, "4 = 3 + all clips off", BatchKeyGroupedOrderer.Instance, root =>
            {
                useSheetFont(root);
                foreach (GraphicalUiElement element in AllOf<GraphicalUiElement>(root))
                {
                    element.ClipsChildren = false;
                }
            });
            Measure(report, "5 = 3 + ListBox clip off", BatchKeyGroupedOrderer.Instance, root =>
            {
                useSheetFont(root);
                GraphicalUiElement listBoxVisual = _listBox!.Visual;
                foreach (GraphicalUiElement element in AllOf<GraphicalUiElement>(listBoxVisual).Append(listBoxVisual))
                {
                    element.ClipsChildren = false;
                }
            });
        }
        finally
        {
            Renderer.SiblingOrdering = HierarchicalOrderer.Instance;
            Text.DefaultBitmapFont = originalDefaultFont;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            TextRuntime.UseAutomaticFontGrowth = false;
        }

        File.WriteAllText(outPath, report.ToString());
        _output.WriteLine(report.ToString());
    }

    private static void Measure(StringBuilder report, string name, IRenderableOrderer? orderer, Action<GraphicalUiElement> adjust)
    {
        Renderer.SiblingOrdering = orderer ?? HierarchicalOrderer.Instance;
        ContainerRuntime screen = BuildScreen();
        adjust(screen);
        global::Gum.GumService.Default.Root.UpdateLayout();

        Renderer renderer = SystemManagers.Default.Renderer;
        int drawCalls = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            global::Gum.GumService.Default.Draw();
            drawCalls = renderer.RenderStateChangeStatistics.DrawCallCount;
        }

        DrawStateSummary summary = renderer.GetDrawStateSummary();
        List<Texture2D?> textures = renderer.SpriteRenderer.LastFrameDrawStates
            .Where(s => s.ChangeRecord != null)
            .SelectMany(s => s.ChangeRecord)
            .Select(c => c.Texture)
            .ToList();
        string textureNames = string.Join(", ", textures.Distinct().Select(t => $"{t?.Name ?? "?"}({t?.Width}x{t?.Height})"));
        List<string> clipNames = AllOf<GraphicalUiElement>(screen).Where(e => e.ClipsChildren && e.Visible).Select(e => e.Name ?? "?").ToList();

        report.AppendLine($"{name} | {drawCalls} | {summary.BeginCount} | {summary.ClipChangeBeginCount} | {summary.TextureSetCount} | {textures.Distinct().Count()}");
        report.AppendLine($"    textures: {textureNames}");
        report.AppendLine($"    clipping elements: {string.Join(", ", clipNames)}");
        report.AppendLine($"    shape begins: {summary.ShapeBatchBeginCount}, initial: {summary.InitialBeginCount}, state: {summary.StateChangeBeginCount}");

        screen.RemoveFromRoot();
    }

    private static IEnumerable<T> AllOf<T>(GraphicalUiElement root) where T : GraphicalUiElement
        => root.Descendants().OfType<T>().ToList();

    private static ContainerRuntime BuildScreen()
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
        ListBox listBox = new();
        _listBox = listBox;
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
