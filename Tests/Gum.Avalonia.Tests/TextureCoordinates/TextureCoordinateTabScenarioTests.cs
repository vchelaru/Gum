using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Avalonia.Shell;
using Gum.Dialogs;
using Gum.Managers;
using Gum.Plugins.PropertiesWindowPlugin;
using Gum.SettingsWindow;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;

namespace Gum.Avalonia.Tests.TextureCoordinates;

/// <summary>
/// End-to-end scenarios on the Texture Coordinates tab (inventory area TEX): the head's own tab on a
/// graphics device, with selection made through the Project tree so the tab gets the visual and the
/// plugin events it gets in the tool.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class TextureCoordinateTabScenarioTests
{
    [Fact]
    [Trait("Feature", "TEX-001")]
    [Trait("Feature", "TEX-002")]
    public void SelectingASprite_ShowsItsTextureAndRegion_AndDraggingTheRegionSavesTheNewCoordinates()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            ComponentSave panel = tab.Project.AddComponent("Panel");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(panel);
            tab.Tab.IsVisible.ShouldBeFalse("a Container has no texture coordinates");

            tab.Select(icon);

            tab.Tab.IsVisible.ShouldBeTrue(tab.Describe());
            tab.Canvas.CurrentTexture.ShouldNotBeNull(tab.Describe());
            tab.Canvas.CurrentTexture.Width.ShouldBe(256);
            tab.Canvas.RectangleSelectors.Count.ShouldBe(1, tab.Describe());
            tab.Canvas.RectangleSelector!.Left.ShouldBe(32);
            tab.Canvas.RectangleSelector.Width.ShouldBe(64);

            // Drag the region's body 40 texture pixels right and 20 down.
            Point from = tab.WindowPointOf(64, 64);
            Point to = tab.WindowPointOf(104, 84);
            tab.Drag(from, to);

            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(72, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureTop").ShouldBe(52, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureWidth").ShouldBe(64);

            tab.Undo();
            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(32, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureTop").ShouldBe(32);
            tab.Canvas.RectangleSelector!.Left.ShouldBe(32, "the region follows the undo");

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    public void DraggingADimensionsBasedRegion_SavesTheSameSizeWithAndWithoutWholePixelLayout()
    {
        OnTab(tab =>
        {
            string atlas = tab.AddTextureFile("Atlas.png");

            object? unsnapped = SavedWidthAfterDrag("Unsnapped", snap: false);
            object? snapped = SavedWidthAfterDrag("Snapped", snap: true);

            unsnapped.ShouldBe(161);
            snapped.ShouldBe(unsnapped);

            object? SavedWidthAfterDrag(string componentName, bool snap)
            {
                tab.Project.Project.SnapLayoutToWholePixels = snap;
                ComponentSave component = tab.Project.AddComponent(componentName);
                InstanceSave icon = tab.AddSprite(component, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
                StateSave state = component.DefaultState!;
                state.SetValue("Icon.TextureAddress", TextureAddress.DimensionsBased, nameof(TextureAddress));
                state.SetValue("Icon.TextureWidthScale", .5f, "float");
                state.SetValue("Icon.TextureHeightScale", .5f, "float");
                state.SetValue("Icon.WidthUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
                state.SetValue("Icon.HeightUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
                state.SetValue("Icon.Width", 80.4f, "float");
                state.SetValue("Icon.Height", 80.4f, "float");
                tab.Editor.Wireframe.RefreshAll(forceLayout: true);
                tab.Select(icon);

                tab.Drag(tab.WindowPointOf(64, 64), tab.WindowPointOf(84, 64));

                tab.Editor.SavedValue(component, "Icon.TextureLeft").ShouldBe(52, tab.Describe());
                return tab.Editor.SavedValue(component, "Icon.TextureWidth");
            }
        });
    }

    [Fact]
    [Trait("Feature", "TEX-001")]
    public void TurningThePluginOffAndOn_LeavesTheTabWorking()
    {
        // #5310: turning the plugin off removed its tab and disposed its canvas background, and
        // turning it back on rebuilt neither.
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            tab.Tab.IsVisible.ShouldBeTrue(tab.Describe());

            tab.TurnPluginOffAndOn(whileOff: () =>
                tab.IsTabInShell.ShouldBeFalse("the tab of a plugin that is off is hidden"));            tab.Select(button);
            tab.Select(icon);

            tab.IsTabInShell.ShouldBeTrue(tab.Describe());
            tab.Canvas.RectangleSelectors.Count.ShouldBe(1, tab.Describe());
            tab.Drag(tab.WindowPointOf(64, 64), tab.WindowPointOf(104, 64));
            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(72, tab.Describe());

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-003")]
    public void DraggingTheCornerHandle_ResizesTheRegion_AndKeepsItsTopLeft()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);

            tab.Drag(tab.WindowPointOf(96, 96), tab.WindowPointOf(112, 104));

            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(32, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureTop").ShouldBe(32);
            tab.Editor.SavedValue(button, "Icon.TextureWidth").ShouldBe(80, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureHeight").ShouldBe(72);

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-004")]
    public void SnapToGrid_MovesTheRegionInGridSteps_AndIsSavedWithTheProject()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);

            tab.Input.Click(tab.SnapToGridCheckBox);
            tab.ViewModel.IsSnapToGridChecked.ShouldBeTrue();
            tab.ViewModel.SelectedSnapToGridValue.ShouldBe(16);
            // 21 pixels right, 5 down: to the nearest 16 that is one step right and none down.
            tab.Drag(tab.WindowPointOf(64, 64), tab.WindowPointOf(85, 69));

            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(48, tab.Describe());
            tab.Editor.SavedValue(button, "Icon.TextureTop").ShouldBe(32, tab.Describe());
            File.ReadAllText(Path.Combine(tab.Project.ProjectFolder, "TextureCoordinateSettings.tcsj"))
                .ShouldContain("\"IsSnapToGridChecked\": true");

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-005")]
    public void ZoomingIn_ShowsTheTextureLarger_AndADragMovesTheRegionByTexturePixels()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            float zoomBefore = tab.Camera.Zoom;

            tab.Input.Click(tab.ZoomInButton);
            tab.Frame();

            tab.Camera.Zoom.ShouldBeGreaterThan(zoomBefore, tab.Describe());
            Point from = tab.WindowPointOf(64, 64);
            Point to = tab.WindowPointOf(84, 64);
            (to.X - from.X).ShouldBe(20 * tab.Camera.Zoom, tolerance: 0.5);
            tab.Drag(from, to);
            tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(52, tab.Describe());

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-006")]
    public void AnInstanceExposingItsSpritesCoordinates_ShowsThatRegion_AndADragSetsTheExposedVariables()
    {
        OnTab(tab =>
        {
            ComponentSave icon = tab.Project.AddComponent("Icon");
            string atlas = tab.AddTextureFile("Atlas.png");
            tab.AddSprite(icon, "Sprite", atlas, left: 32, top: 32, width: 64, height: 64);
            using (tab.Project.UndoManager.RequestLock(icon))
            {
                foreach (string name in new[] { "Left", "Top", "Width", "Height" })
                {
                    icon.DefaultState!.GetVariableSave($"Sprite.Texture{name}")!.ExposedAsName = $"Icon{name}";
                }
            }
            ComponentSave button = tab.Project.AddComponent("Button");
            InstanceSave myIcon = tab.Project.AddInstance(button, "MyIcon", "Icon");
            tab.Tree.SaveAll();

            tab.Select(myIcon);

            tab.Tab.IsVisible.ShouldBeTrue(tab.Describe());
            tab.Canvas.RectangleSelectors.Count.ShouldBe(1, tab.Describe());
            tab.Canvas.RectangleSelector!.Left.ShouldBe(32);
            tab.Drag(tab.WindowPointOf(64, 64), tab.WindowPointOf(104, 84));

            tab.Editor.SavedValue(button, "MyIcon.IconLeft").ShouldBe(72, tab.Describe());
            tab.Editor.SavedValue(button, "MyIcon.IconTop").ShouldBe(52);
            tab.Editor.SavedValue(icon, "Sprite.TextureLeft").ShouldBe(32, "the drag changes the instance, not the component");
            // The edit refreshes the exposed sources, which must not drop the region.
            tab.Canvas.RectangleSelectors.Count.ShouldBe(1, tab.Describe());
            tab.Canvas.RectangleSelector!.Left.ShouldBe(72);

            tab.Editor.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-001")]
    public void ResizingTheTab_SizesTheScrollBarsToTheCanvas()
    {
        // #5493: the tab is laid out before its canvas draws, so the scroll bars were sized to the
        // camera's size from before the resize (1x1 when the tab first opens) and stayed that way.
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);

            tab.Input.Window.Width = 800;
            tab.Input.Window.Height = 700;
            tab.Frame();

            // At 100% one canvas pixel shows one texture pixel.
            tab.View.HorizontalScrollBar.ViewportSize.ShouldBe(tab.CanvasControl.Bounds.Width, tolerance: 1, tab.Describe());
            tab.View.VerticalScrollBar.ViewportSize.ShouldBe(tab.CanvasControl.Bounds.Height, tolerance: 1, tab.Describe());
        });
    }

    [Fact]
    [Trait("Feature", "TEX-001")]
    public void ASpriteWithNoTexture_ShowsANoTextureMessage_InsteadOfAnEmptyCanvas()
    {
        // #5493: a sprite with no Source File left the tab blank, with scroll bars over nothing.
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            InstanceSave plain = tab.Project.AddInstance(button, "Plain", "Sprite");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);

            tab.Select(plain);

            tab.Tab.IsVisible.ShouldBeTrue(tab.Describe());
            tab.View.NoTextureMessage.IsEffectivelyVisible.ShouldBeTrue(tab.Describe());
            tab.View.HorizontalScrollBarControl.IsVisible.ShouldBeFalse();
            tab.View.VerticalScrollBarControl.IsVisible.ShouldBeFalse();

            tab.Select(icon);

            tab.View.NoTextureMessage.IsVisible.ShouldBeFalse(tab.Describe());
            tab.View.HorizontalScrollBarControl.IsVisible.ShouldBeTrue();
            tab.View.VerticalScrollBarControl.IsVisible.ShouldBeTrue();
        });
    }

    [Fact]
    [Trait("Feature", "TEX-007")]
    public void Background_FollowsTheThemesCheckerColors_AndTheProjectsCheckerSetting()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            IThemingService theming = TestAppBuilder.Services.GetRequiredService<IThemingService>();
            System.Drawing.Color? originalCheckerA = theming.CheckerA;
            ProjectPropertiesViewModel properties = ProjectProperties();
            bool originalChecker = properties.ShowCheckerBackground;
            SolidRectangle solid = tab.Canvas.SystemManagers.ShapeManager.SolidRectangles.Single(shape => shape.Name == "Background Solid Color");
            Sprite checker = tab.Canvas.SystemManagers.SpriteManager.Sprites.Single(sprite => sprite.Name == "Background checkerboard Sprite");
            System.Drawing.Color picked = System.Drawing.Color.FromArgb(255, 12, 34, 56);
            try
            {
                checker.Visible.ShouldBe(properties.ShowCheckerBackground, tab.Describe());
                solid.Color.ShouldBe(theming.EffectiveSettings.CheckerA);

                // The Settings window's Appearance page applies a color as it is picked.
                System.Drawing.Color? whileOpen = null;
                tab.Project.Dialogs.AnswerNextSettingsPage<ThemingDialogViewModel>(SettingsPageIds.Appearance, page =>
                {
                    page.CheckerAColor = picked;
                    tab.Frame();
                    whileOpen = solid.Color;
                    return true;
                });
                tab.Tree.PickMainMenu("Edit", "Settings...");
                tab.Frame();
                whileOpen.ShouldBe(picked, "the tab's background takes the theme's checker color");
                solid.Color.ShouldBe(picked, "closing the window keeps the color");

                properties.ShowCheckerBackground = !originalChecker;
                tab.Frame();
                checker.Visible.ShouldBe(!originalChecker, "the project's checker setting shows or hides the checkerboard here too");
            }
            finally
            {
                properties.ShowCheckerBackground = originalChecker;
                theming.CheckerA = originalCheckerA;
            }

            checker.Visible.ShouldBe(originalChecker);
            tab.Editor.AssertOracles();
        });
    }

    // #5540: a Space released while focus was elsewhere never reached the canvas, so its next
    // left drag panned the camera instead of moving the region.
    [Fact]
    [Trait("Feature", "TEX-002")]
    public void SpaceReleasedAfterFocusLeftTheCanvas_DoesNotTurnTheNextDragIntoAPan()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            tab.CanvasControl.Focus();
            tab.Input.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            tab.Frame();
            try
            {
                tab.SnapToGridCheckBox.Focus();
                tab.Frame();
                tab.Drag(tab.WindowPointOf(64, 64), tab.WindowPointOf(104, 64));

                tab.Editor.SavedValue(button, "Icon.TextureLeft").ShouldBe(72, tab.Describe());
            }
            finally
            {
                // The tab is shared by every scenario; a Space it still holds after a failure
                // would turn the next scenario's drags into pans.
                tab.CanvasControl.Focus();
                tab.Input.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
                tab.Frame();
            }
        });
    }

    // While the camera pans, the canvas ignores its regions, so a pan that outlived its button would eat the next drag.
    [Fact]
    [Trait("Feature", "TEX-002")]
    public void MiddleButtonPan_EndsWhenTheCanvasLosesThePointerCapture()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            tab.Select(tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64));
            Point point = tab.WindowPointOf(64, 64);
            tab.MoveTo(point);
            tab.Input.Window.MouseDown(point, MouseButton.Middle, RawInputModifiers.None);
            tab.Frame();
            tab.Canvas.IsCameraPanning.ShouldBeTrue();

            tab.Input.LosePointerCapture();
            tab.Frame();

            tab.Canvas.IsCameraPanning.ShouldBeFalse();
            tab.Input.Window.MouseUp(point, MouseButton.Middle, RawInputModifiers.None);
        });
    }

    // #5540: the double click that replaces the region with an auto-detected one follows the
    // canvas cursor's rules, where a release that ended a drag is not a click (#5286).
    [Fact]
    [Trait("Feature", "TEX-002")]
    public void AQuickClickAfterADrag_IsNotADoubleClick_ButTwoQuickClicksAre()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            int doubleClicks = 0;
            tab.Canvas.DoubleClick += (_, _) => doubleClicks++;
            Point press = tab.WindowPointOf(64, 64);

            tab.Drag(press, tab.WindowPointOf(104, 64));
            tab.Drag(press, press);

            doubleClicks.ShouldBe(0, "the first release ended a drag");

            tab.Drag(press, press);

            doubleClicks.ShouldBe(1, tab.Describe());
        });
    }

    private static ProjectPropertiesViewModel ProjectProperties() => Gum.Avalonia.Tests.EndToEnd.SettingsPagesForTests.ProjectProperties();

    // The tab is created hidden when the render surface comes up, after the startup project has
    // loaded and possibly selected a sprite; its catch-up shows the tab for that selection. The
    // surface comes up once per process, so this hides the tab and repeats the catch-up.
    [Fact]
    public void CatchUpWithLoadedProject_ShowsTheTabForASpriteSelectedBeforeTheSurfaceWasReady()
    {
        OnTab(tab =>
        {
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            InstanceSave icon = tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64);
            tab.Select(icon);
            tab.Tab.Hide();

            tab.Plugin.CatchUpWithLoadedProject();

            tab.Tab.IsVisible.ShouldBeTrue(tab.Describe());
            tab.Canvas.CurrentTexture.ShouldNotBeNull(tab.Describe());
        });
    }

    private static void OnTab(Action<TextureCoordinateTabHarness> scenario)
    {
        Assert.SkipUnless(TextureCoordinateTabHarness.CanRun, TextureCoordinateTabHarness.SkipReason);
        TextureCoordinateTabHarness.OnUiThread(() =>
        {
            using TextureCoordinateTabHarness tab = new TextureCoordinateTabHarness();
            scenario(tab);
        });
    }
}
