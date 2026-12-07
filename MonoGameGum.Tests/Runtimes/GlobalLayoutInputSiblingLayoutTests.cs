using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Localization;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Process-wide settings that change how elements measure (text wrapping, font scale, canvas size,
/// language). Changing one lays nothing out; the next layout that reaches an element applies it.
/// </summary>
public class GlobalLayoutInputSiblingLayoutTests : BaseTestClass
{
    static TextRuntime AddWrappedText(GraphicalUiElement parent, string text)
    {
        TextRuntime textRuntime = new() { Name = "Label" };
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Width = 60;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Height = 0;
        textRuntime.Text = text;
        parent.AddChild(textRuntime);
        return textRuntime;
    }

    [Fact(Skip = "Existing Text keeps its old wrapping, #8933")]
    public void MidWordLineBreakDisabled_ShouldRewrapText_WhenSiblingLaysOutStack()
    {
        try
        {
            SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
                rows => AddWrappedText(rows.Subject, "Supercalifragilistic"),
                rows => Text.IsMidWordLineBreakEnabled = false);
        }
        finally
        {
            Text.IsMidWordLineBreakEnabled = true;
        }
    }

    [Fact]
    public void GlobalFontScaleChanged_ShouldResizeText_WhenSiblingLaysOutStack()
    {
        float oldScale = GraphicalUiElement.GlobalFontScale;
        try
        {
            SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
                rows =>
                {
                    TextRuntime text = new() { Name = "Label" };
                    text.WidthUnits = DimensionUnitType.RelativeToChildren;
                    text.HeightUnits = DimensionUnitType.RelativeToChildren;
                    text.Width = 0;
                    text.Height = 0;
                    text.Text = "Label";
                    rows.Subject.AddChild(text);
                },
                rows => GraphicalUiElement.GlobalFontScale = 2);
        }
        finally
        {
            GraphicalUiElement.GlobalFontScale = oldScale;
        }
    }

    [Fact]
    public void CanvasWidthChanged_ShouldResizeCanvasRelativeSubtree_WhenSiblingLaysOutStack()
    {
        try
        {
            SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
                rows =>
                {
                    // The root has no parent, so a size relative to its parent reads the canvas.
                    rows.Root.WidthUnits = DimensionUnitType.RelativeToParent;
                    rows.Root.Width = 0;
                    rows.Subject.WidthUnits = DimensionUnitType.PercentageOfParent;
                    rows.Subject.Width = 50;
                    AddWrappedText(rows.Subject, "Some words that wrap").WidthUnits = DimensionUnitType.RelativeToParent;
                },
                rows => GraphicalUiElement.CanvasWidth = 300);
        }
        finally
        {
            GraphicalUiElement.CanvasWidth = 800;
        }
    }

    [Fact]
    public void LanguageChanged_ShouldResizeTranslatedText_WhenSiblingLaysOutStack()
    {
        LocalizationService localization = new();
        localization.AddDatabase(
            new Dictionary<string, string[]> { { "Greeting", new[] { "Hi", "A much longer greeting" } } },
            new List<string> { "English", "Other" });
        localization.CurrentLanguage = 0;
        ILocalizationService? oldService = CustomSetPropertyOnRenderable.LocalizationService;
        CustomSetPropertyOnRenderable.LocalizationService = localization;
        try
        {
            SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(
                rows =>
                {
                    rows.Root.AddToRoot();
                    TextRuntime text = new() { Name = "Label" };
                    text.WidthUnits = DimensionUnitType.RelativeToChildren;
                    text.HeightUnits = DimensionUnitType.RelativeToChildren;
                    text.Width = 0;
                    text.Height = 0;
                    text.Text = "Greeting";
                    rows.Subject.AddChild(text);
                },
                rows =>
                {
                    localization.CurrentLanguage = 1;
                    Gum.GumService.Default.RefreshLocalization();
                });
        }
        finally
        {
            localization.CurrentLanguage = 0;
            CustomSetPropertyOnRenderable.LocalizationService = oldService;
        }
    }
}
