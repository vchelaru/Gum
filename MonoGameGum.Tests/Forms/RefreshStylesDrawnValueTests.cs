using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Primitives;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.Tests.Hot;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A control that draws its value on its parts (thumb, indicator, color texture) still shows that value after
/// RefreshStyles or a hot reload put the authored values back on them. Uses the controls of the Forms template.
/// </summary>
public class RefreshStylesDrawnValueTests : BaseTestClass
{
    public override void Dispose()
    {
        GraphicalUiElement.ApplyCachedTextureFromPixelData = null;
        GraphicalUiElement.ApplyPooledTextureFromPixelData = null;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static T LoadControl<T>(out GraphicalUiElement screen) where T : FrameworkElement
    {
        screen = HotReloadEventsTests.Load(HotReloadEventsTests.Project(isChanged: false));
        screen.UpdateLayout();
        return HotReloadEventsTests.Controls(screen).OfType<T>().First(control => control.GetType() == typeof(T));
    }

    private static GraphicalUiElement Part(FrameworkElement control, string name) =>
        control.Visual.GetGraphicalUiElementByName(name)!;

    // An edit of the layout the control overwrites, so the reload writes the authored values on the part.
    private static GumProjectSave ProjectWithEditedPart(string component, string part)
    {
        GumProjectSave project = HotReloadEventsTests.Project(isChanged: false);
        ComponentSave edited = project.Components.Single(item => item.Name == component);
        foreach (string variable in new[] { "X", "Y", "Width", "Height" })
        {
            PreviewAccuracyWorld.Set(edited, part + "." + variable, "float", 7f);
        }
        return project;
    }

    private static GraphicalUiElement LoadProgressBar(
        double minimum, double maximum, double value, out GraphicalUiElement screen)
    {
        ProgressBar progressBar = LoadControl<ProgressBar>(out screen);
        progressBar.Minimum = minimum;
        progressBar.Maximum = maximum;
        progressBar.Value = value;
        return Part(progressBar, "IndicatorInstance");
    }

    [Theory]
    [InlineData(0, 100, 40, 40)]
    [InlineData(20, 220, 70, 25)]
    [InlineData(-50, 50, 50, 100)]
    public void ProgressBar_KeepsItsFill_AfterRefreshStyles(double minimum, double maximum, double value, float expectedWidth)
    {
        GraphicalUiElement indicator = LoadProgressBar(minimum, maximum, value, out GraphicalUiElement screen);
        indicator.Width.ShouldBe(expectedWidth);

        screen.RefreshStyles();

        indicator.Width.ShouldBe(expectedWidth);
        indicator.WidthUnits.ShouldBe(DimensionUnitType.PercentageOfParent);
    }

    [Theory]
    [InlineData(0, 100, 40, 40)]
    [InlineData(20, 220, 70, 25)]
    public void ProgressBar_KeepsItsFill_AfterHotReload(double minimum, double maximum, double value, float expectedWidth)
    {
        GraphicalUiElement indicator = LoadProgressBar(minimum, maximum, value, out GraphicalUiElement screen);

        HotReloadFormsProjects.Reload(screen, ProjectWithEditedPart("Controls/ProgressBar", "IndicatorInstance"));

        indicator.Width.ShouldBe(expectedWidth);
        indicator.Height.ShouldBe(7, "the control does not set the height, so the edit arrives");

        screen.RefreshStyles();

        indicator.Width.ShouldBe(expectedWidth, "after RefreshStyles on the reloaded screen");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ColorPicker_KeepsItsIndicatorsAndTextures(bool isHotReload)
    {
        Texture2D texture = (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        GraphicalUiElement.ApplyCachedTextureFromPixelData = (target, _, _, _, _) => ((Sprite)target.RenderableComponent!).Texture = texture;
        GraphicalUiElement.ApplyPooledTextureFromPixelData = (target, _, _, _, _) => ((Sprite)target.RenderableComponent!).Texture = texture;
        ColorPicker picker = LoadControl<ColorPicker>(out GraphicalUiElement screen);
        picker.SelectedColor = System.Drawing.Color.FromArgb(40, 90, 160);
        GraphicalUiElement square = Part(picker, "SaturationValueIndicator");
        GraphicalUiElement hue = Part(picker, "HueIndicator");
        (float X, float Y, float Hue) placed = (square.X, square.Y, hue.Y);
        placed.X.ShouldBeGreaterThan(10);
        placed.Y.ShouldBeGreaterThan(10);
        placed.Hue.ShouldBeGreaterThan(10);

        if (isHotReload)
        {
            HotReloadFormsProjects.Reload(screen, ProjectWithEditedPart("Controls/ColorPickerStandard", "SaturationValueIndicator"));
        }
        else
        {
            screen.RefreshStyles();
        }

        (square.X, square.Y, hue.Y).ShouldBe(placed);
        ((Sprite)Part(picker, "SaturationValueDisplay").RenderableComponent!).Texture.ShouldBeSameAs(texture);
        ((Sprite)Part(picker, "HueDisplay").RenderableComponent!).Texture.ShouldBeSameAs(texture);
    }

    [Theory]
    [InlineData(typeof(Slider), "Controls/Slider")]
    [InlineData(typeof(ScrollBar), "Controls/ScrollBar")]
    public void ThumbRange_KeepsItsThumb(Type type, string component)
    {
        GraphicalUiElement screen = HotReloadEventsTests.Load(HotReloadEventsTests.Project(isChanged: false));
        screen.UpdateLayout();
        RangeBase range = (RangeBase)HotReloadEventsTests.Controls(screen).First(control => control.GetType() == type);
        range.Minimum = 20;
        range.Maximum = 220;
        range.Value = 70;
        GraphicalUiElement thumb = Part(range, "ThumbInstance");
        (float, float, float, float) placed = (thumb.AbsoluteX, thumb.AbsoluteY, thumb.AbsoluteWidth, thumb.AbsoluteHeight);
        float along = type == typeof(Slider) ? thumb.X : thumb.Y;
        along.ShouldBeGreaterThan(0);

        screen.RefreshStyles();

        (thumb.AbsoluteX, thumb.AbsoluteY, thumb.AbsoluteWidth, thumb.AbsoluteHeight).ShouldBe(placed);

        HotReloadFormsProjects.Reload(screen, ProjectWithEditedPart(component, "ThumbInstance"));

        range.Value.ShouldBe(70);
        (type == typeof(Slider) ? thumb.X : thumb.Y).ShouldBe(along);
    }

    [Fact]
    public void MenuItem_KeepsItsSubmenuIndicatorHidden_WithoutSubItems()
    {
        MenuItem menuItem = LoadControl<MenuItem>(out GraphicalUiElement screen);
        GraphicalUiElement indicator = Part(menuItem, "SubmenuIndicatorInstance");
        indicator.Visible.ShouldBeFalse();

        screen.RefreshStyles();

        indicator.Visible.ShouldBeFalse();
    }
}
