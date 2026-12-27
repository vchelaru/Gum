using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Themes.Mainframe;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;
using Mainframe = Gum.Themes.Mainframe;
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Tests;

/// <summary>
/// The Mainframe theme draws every control with shapes, including the parts other themes leave on the sprite sheet.
/// </summary>
public class MainframeThemeTests : IDisposable
{
    private readonly Dictionary<Type, VisualTemplate> _previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
    private readonly VisualTemplate? _previousSubmenuTemplate = MenuItem.DefaultSubmenuPopupTemplate;

    public MainframeThemeTests()
    {
        MainframeTheme.ConfigureStyling();
        MainframeTheme.RegisterVisuals();
    }

    public void Dispose()
    {
        FrameworkElement.DefaultFormsTemplates.Clear();
        foreach (KeyValuePair<Type, VisualTemplate> pair in _previousTemplates)
        {
            FrameworkElement.DefaultFormsTemplates[pair.Key] = pair.Value;
        }
        MenuItem.DefaultSubmenuPopupTemplate = _previousSubmenuTemplate;
    }

    [Fact]
    public void RegisterVisuals_EveryControl_HasNoTexturedElement()
    {
        TexturedElements().ShouldBeEmpty();
    }

    [Fact]
    public void RegisterVisuals_ControlOnItsStockVisual_IsReportedAsTextured()
    {
        FrameworkElement.DefaultFormsTemplates[typeof(Splitter)] =
            new VisualTemplate((_, createForms) => new V3.SplitterVisual(tryCreateFormsObject: createForms));

        TexturedElements().ShouldHaveSingleItem().ShouldStartWith("Splitter");
    }

    // Goes through every control Gum has a default for, so one this theme forgets is found too.
    private static List<string> TexturedElements()
    {
        List<string> found = new();
        foreach (KeyValuePair<Type, VisualTemplate> pair in FrameworkElement.DefaultFormsTemplates.ToArray())
        {
            // Its hue and saturation areas are pictures of colors.
            if (pair.Key == typeof(ColorPicker))
            {
                continue;
            }
            GraphicalUiElement visual = (GraphicalUiElement)pair.Value.CreateContent(null, createFormsInternally: true);
            CollectTextured(visual, pair.Key.Name, found);
        }
        GraphicalUiElement popup = (GraphicalUiElement)MenuItem.DefaultSubmenuPopupTemplate!.CreateContent(null);
        CollectTextured(popup, "submenu popup", found);
        return found;
    }

    private static void CollectTextured(GraphicalUiElement element, string path, List<string> found)
    {
        if (element is NineSliceRuntime or SpriteRuntime)
        {
            found.Add(path);
        }
        foreach (GraphicalUiElement child in element.Children)
        {
            CollectTextured(child, path + "/" + child.Name, found);
        }
    }

    [Theory]
    [InlineData(876f, 26f, 40)]
    [InlineData(300f, 16f, 22)]
    [InlineData(5f, 16f, 1)]
    public void ProgressBar_CellCount_FollowsTheSize(float width, float height, int expectedCells)
    {
        ProgressBar progressBar = new();
        progressBar.Visual.Width = width;
        progressBar.Visual.Height = height;

        List<GraphicalUiElement> cells = VisibleSegments(progressBar, "ProgressBarCells");

        cells.Count.ShouldBe(expectedCells);
        cells[0].X.ShouldBe(0);
        (cells[^1].X + cells[^1].Width).ShouldBe(width);
    }

    // 40 cells, so each is 2.5%.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(64, 26)]
    [InlineData(100, 40)]
    public void ProgressBar_Value_LightsWholeCells(double value, int expectedLitCells)
    {
        ProgressBar progressBar = new();
        progressBar.Visual.Width = 876;
        progressBar.Visual.Height = 26;

        progressBar.Value = value;

        List<GraphicalUiElement> cells = VisibleSegments(progressBar, "ProgressBarCells");
        List<GraphicalUiElement> litCells = VisibleSegments(progressBar, "IndicatorInstance");
        litCells.Count.ShouldBe(expectedLitCells);
        for (int i = 0; i < litCells.Count; i++)
        {
            litCells[i].X.ShouldBe(cells[i].X);
            litCells[i].Width.ShouldBe(cells[i].Width);
        }
    }

    [Fact]
    public void ProgressBar_Resized_KeepsTheSameShareLit()
    {
        ProgressBar progressBar = new();
        progressBar.Visual.Width = 216;
        progressBar.Visual.Height = 26;
        progressBar.Value = 50;

        progressBar.Visual.Width = 876;

        VisibleSegments(progressBar, "IndicatorInstance").Count.ShouldBe(20);
    }

    [Fact]
    public void ProgressBar_MadeNarrower_HidesTheExtraCells()
    {
        ProgressBar progressBar = new();
        progressBar.Visual.Height = 26;
        progressBar.Visual.Width = 876;
        progressBar.Visual.Width = 216;

        VisibleSegments(progressBar, "ProgressBarCells").Count.ShouldBe(10);
    }

    private static List<GraphicalUiElement> VisibleSegments(ProgressBar progressBar, string rowName) =>
        progressBar.Visual.GetGraphicalUiElementByName(rowName)!.Children.Where(segment => segment.Visible).ToList();

    [Fact]
    public void TextBox_SelectionAcrossLines_HighlightsEachLineInTheThemesColor()
    {
        TextBox textBox = new() { AcceptsReturn = true, TextWrapping = Gum.Forms.TextWrapping.Wrap };
        textBox.Width = 300;
        textBox.Height = 120;
        textBox.Text = "first line\nsecond line";
        textBox.IsFocused = true;
        textBox.SelectionStart = 2;
        textBox.SelectionLength = 14;

        List<RectangleRuntime> highlights = ((V3.TextBoxBaseVisual)textBox.Visual).ClipContainer.Children
            .OfType<RectangleRuntime>().Where(shape => shape.Name == "SelectionInstance" && shape.Visible).ToList();

        highlights.Count.ShouldBe(2);
        highlights.ShouldAllBe(shape => shape.FillColor == MainframeStyling.ActiveStyle.Colors.TextSelection);
        highlights.ShouldAllBe(shape => shape.IsFilled && shape.Width > 0);
        highlights[1].AbsoluteTop.ShouldBeGreaterThan(highlights[0].AbsoluteTop);
        textBox.IsFocused = false;
    }

    [Fact]
    public void Slider_ValueChanged_FillsTheTrackUpToTheThumb()
    {
        Slider slider = new() { Minimum = 0, Maximum = 50 };

        slider.Value = 20;

        slider.Visual.GetGraphicalUiElementByName("SliderFill")!.Width.ShouldBe(40);
    }

    [Theory]
    [InlineData(0, 50, 20, 40)]
    [InlineData(10, 100, 55, 50)]
    [InlineData(10, 50, 20, 25)]
    [InlineData(30, 50, 30, 0)]
    public void Slider_RangeSetAfterValue_FillsTheTrackUpToTheThumb(double minimum, double maximum, double value, float expected)
    {
        Slider slider = new() { Value = value };

        slider.Maximum = maximum;
        slider.Minimum = minimum;

        slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!.X.ShouldBe(expected, 0.001f);
        slider.Visual.GetGraphicalUiElementByName("SliderFill")!.Width.ShouldBe(expected, 0.001f);
    }

    [Fact]
    public void ScrollBar_ShowFrame_DrawsTheFrameAndKeepsTheSize()
    {
        Mainframe.ScrollBarVisual visual = new() { Height = 300 };
        float travelTopBefore = visual.ThumbContainer.AbsoluteTop;

        visual.ShowFrame = true;

        visual.GetGraphicalUiElementByName("ScrollBarFrameFill")!.Visible.ShouldBeTrue();
        visual.GetGraphicalUiElementByName("ScrollBarFrameBorder")!.Visible.ShouldBeTrue();
        visual.Height.ShouldBe(300);
        visual.ThumbContainer.AbsoluteTop.ShouldBe(travelTopBefore + 1);
        // 14 wide, less 4 on each side.
        visual.GetGraphicalUiElementByName("ThumbInstance")!.GetAbsoluteWidth().ShouldBe(6);
    }

    [Fact]
    public void ListBoxItem_Selected_IsASolidRowWithInverseText()
    {
        ListBox listBox = new();
        listBox.Items.Add("one");

        listBox.SelectedIndex = 0;

        Mainframe.ListBoxItemVisual row = (Mainframe.ListBoxItemVisual)listBox.ListBoxItems[0].Visual;
        RectangleRuntime fill = (RectangleRuntime)row.GetGraphicalUiElementByName("ListItemFill")!;
        fill.Visible.ShouldBeTrue();
        fill.FillColor.ShouldBe(MainframeStyling.ActiveStyle.Colors.Accent);
        row.TextInstance.Color.ShouldBe(MainframeStyling.ActiveStyle.Colors.InverseText);
    }

    [Fact]
    public void Colors_DimShades_FollowTheMainColors()
    {
        MainframeColors colors = new()
        {
            Background = new Color(0, 14, 4),
            Border = new Color(0, 104, 0),
            Accent = new Color(0, 246, 0),
            Text = new Color(0, 246, 0),
        };

        colors.DisabledFill.ShouldBe(colors.Background);
        foreach (Color shade in new[] { colors.Placeholder, colors.TextSelection, colors.DisabledBorder, colors.DisabledText })
        {
            shade.R.ShouldBe((byte)0);
            shade.B.ShouldBe((byte)0);
            shade.G.ShouldBeInRange((byte)40, (byte)200);
        }
    }
}
