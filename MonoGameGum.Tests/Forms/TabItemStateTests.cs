using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// TabItem sets the RadioButton-style interaction states (EnabledOn, HighlightedOff, ...) when its
/// visual's TabItemCategory has them, and the older Selected/Unselected states when it doesn't.
/// </summary>
public class TabItemStateTests : BaseTestClass
{
    #region Helpers

    private Mock<ICursor> _cursor = null!;

    private static readonly string[] InteractionStates =
    {
        "Enabled", "Highlighted", "Pushed", "Disabled", "Focused", "HighlightedFocused", "DisabledFocused",
    };

    // A cursor with no buttons down that sits away from every control until moved.
    private void InstallCursor()
    {
        _cursor = new Mock<ICursor>();
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.SetupProperty(c => c.CustomCursor);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        _cursor.Setup(c => c.XChange).Returns(1);
        _cursor.Setup(c => c.YChange).Returns(0);
        FormsUtilities.SetCursor(_cursor.Object);
        MoveCursorTo(-500, -500);
    }

    private void MoveCursorTo(float x, float y)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());
    }

    private void MoveCursorOver(GraphicalUiElement visual) =>
        MoveCursorTo(
            visual.GetAbsoluteX() + visual.AbsoluteWidth / 2,
            visual.GetAbsoluteY() + visual.AbsoluteHeight / 2);

    // A tab visual whose TabItemCategory has the given states; each records its name when applied.
    private static TabItem CreateTab(IEnumerable<string> stateNames, List<string> applied)
    {
        InteractiveGue visual = new InteractiveGue(new RenderingLibrary.Graphics.InvisibleRenderable());
        visual.HasEvents = true;
        visual.WidthUnits = DimensionUnitType.Absolute;
        visual.HeightUnits = DimensionUnitType.Absolute;
        visual.Width = 100;
        visual.Height = 30;

        StateSaveCategory category = new StateSaveCategory { Name = "TabItemCategory" };
        foreach (string name in stateNames)
        {
            StateSave state = new StateSave { Name = name };
            string captured = name;
            state.Apply = () => applied.Add(captured);
            category.States.Add(state);
        }
        visual.AddCategory(category);

        TabItem tab = new TabItem(visual);
        tab.AddToRoot();
        visual.UpdateLayout();
        return tab;
    }

    private static List<string> AllNewStatesPlusOld()
    {
        List<string> names = new List<string> { "Selected", "Unselected" };
        foreach (string state in InteractionStates)
        {
            names.Add(state + "On");
            names.Add(state + "Off");
        }
        return names;
    }

    #endregion

    [Theory]
    [InlineData(true, "EnabledOn")]
    [InlineData(false, "EnabledOff")]
    public void UpdateState_ShouldSetEnabledOnOrOff_WhenIdle(bool isSelected, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);

        tab.IsSelected = isSelected;
        tab.UpdateState();

        applied[^1].ShouldBe(expected);
    }

    [Fact]
    public void UpdateState_ShouldSetHighlightedOff_WhenCursorHoversUnselectedTab()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);

        MoveCursorOver(tab.Visual);

        applied[^1].ShouldBe("HighlightedOff");

        MoveCursorTo(-500, -500);

        applied[^1].ShouldBe("EnabledOff");
    }

    [Fact]
    public void UpdateState_ShouldSetPushedOn_WhenPushIsHeldOnTab()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);
        MoveCursorOver(tab.Visual);

        _cursor.Setup(c => c.LastPrimaryPushTime).Returns(1);
        _cursor.Setup(c => c.PrimaryPush).Returns(true);
        _cursor.Setup(c => c.PrimaryDown).Returns(true);
        MoveCursorOver(tab.Visual);
        _cursor.Setup(c => c.PrimaryPush).Returns(false);
        MoveCursorOver(tab.Visual);

        tab.IsSelected.ShouldBeTrue();
        applied[^1].ShouldBe("PushedOn");
    }

    [Theory]
    [InlineData(true, "DisabledOn")]
    [InlineData(false, "DisabledOff")]
    public void UpdateState_ShouldSetDisabledOnOrOff_WhenNotEnabled(bool isSelected, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);
        tab.IsSelected = isSelected;

        tab.IsEnabled = false;

        applied[^1].ShouldBe(expected);
    }

    [Theory]
    [InlineData(true, "FocusedOn")]
    [InlineData(false, "FocusedOff")]
    public void UpdateState_ShouldSetFocusedOnOrOff_WhenFocused(bool isSelected, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);
        tab.IsSelected = isSelected;

        tab.IsFocused = true;

        applied[^1].ShouldBe(expected);
    }

    [Fact]
    public void UpdateState_ShouldSetHighlightedFocusedOn_WhenFocusedSelectedTabIsHovered()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(AllNewStatesPlusOld(), applied);
        tab.IsSelected = true;
        tab.IsFocused = true;

        MoveCursorOver(tab.Visual);

        applied[^1].ShouldBe("HighlightedFocusedOn");
    }

    [Theory]
    [InlineData(true, false, "Selected")]
    [InlineData(false, false, "Unselected")]
    [InlineData(true, true, "Selected")]
    [InlineData(false, true, "Unselected")]
    public void UpdateState_ShouldFallBackToSelectedOrUnselected_WhenVisualHasOnlyOldStates(
        bool isSelected, bool isEnabled, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        TabItem tab = CreateTab(new[] { "Selected", "Unselected" }, applied);
        tab.IsSelected = isSelected;
        tab.IsEnabled = isEnabled;

        MoveCursorOver(tab.Visual);
        tab.UpdateState();

        applied.ShouldAllBe(name => name == "Selected" || name == "Unselected");
        applied[^1].ShouldBe(expected);
    }

    [Fact]
    public void TabItemVisual_ShouldLightenBackground_WhenHovered()
    {
        InstallCursor();
        Gum.Forms.DefaultVisuals.V3.TabItemVisual visual = new Gum.Forms.DefaultVisuals.V3.TabItemVisual();
        visual.WidthUnits = DimensionUnitType.Absolute;
        visual.HeightUnits = DimensionUnitType.Absolute;
        visual.Width = 100;
        visual.Height = 30;
        visual.FormsControl.AddToRoot();
        visual.UpdateLayout();
        visual.Background.Color.ShouldBe(visual.UnselectedBackgroundColor);

        MoveCursorOver(visual);

        visual.Background.Color.ShouldNotBe(visual.UnselectedBackgroundColor);
        visual.Background.Color.ShouldBe(visual.UnselectedBackgroundColor.Adjust(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Colors.PercentLighten));
    }

    [Fact]
    public void TabItemVisual_ShouldKeepSelectedTabDistinct_WhenDisabled()
    {
        TabItemVisual unselected = new TabItemVisual();
        TabItemVisual selected = new TabItemVisual();
        selected.FormsControl.IsSelected = true;

        unselected.FormsControl.IsEnabled = false;
        selected.FormsControl.IsEnabled = false;

        selected.Background.Color.ShouldNotBe(unselected.Background.Color);
    }

    [Theory]
    [InlineData("EnabledOn", false)]
    [InlineData("EnabledOff", false)]
    [InlineData("HighlightedOn", false)]
    [InlineData("DisabledOff", false)]
    [InlineData("FocusedOn", true)]
    [InlineData("FocusedOff", true)]
    [InlineData("HighlightedFocusedOn", true)]
    [InlineData("DisabledFocusedOff", true)]
    public void TabItemVisual_ShouldShowFocusedIndicator_OnlyInFocusedStates(string stateName, bool expectedVisible)
    {
        TabItemVisual visual = new TabItemVisual();

        visual.SetProperty("TabItemCategoryState", stateName);

        visual.FocusedIndicator.Visible.ShouldBe(expectedVisible);
    }

    [Fact]
    public void TabItemVisual_DisabledOnText_ShouldContrastAtLeastAsMuchAsDisabledOff()
    {
        TabItemVisual visual = new TabItemVisual();

        visual.SetProperty("TabItemCategoryState", "DisabledOff");
        double offContrast = ContrastRatio(visual.TextInstance.Color, visual.Background.Color);
        visual.SetProperty("TabItemCategoryState", "DisabledOn");
        double onContrast = ContrastRatio(visual.TextInstance.Color, visual.Background.Color);

        onContrast.ShouldBeGreaterThanOrEqualTo(offContrast);
    }

    private static double ContrastRatio(Microsoft.Xna.Framework.Color a, Microsoft.Xna.Framework.Color b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Microsoft.Xna.Framework.Color color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
