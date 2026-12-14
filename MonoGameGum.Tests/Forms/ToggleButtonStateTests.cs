using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// ToggleButton picks its ToggleCategory state the way CheckBox and RadioButton do, focus included,
/// and a visual made before the Focused states shows the matching non-focused state instead.
/// </summary>
public class ToggleButtonStateTests : BaseTestClass
{
    #region Helpers

    private Mock<ICursor> _cursor = null!;

    private static readonly string[] NonFocusedStates = { "Enabled", "Highlighted", "Pushed", "Disabled" };

    private static readonly string[] FocusedStates = { "Focused", "HighlightedFocused", "DisabledFocused" };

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

    // A visual whose category has each prefix with On and Off; each state records its name when applied.
    private static InteractiveGue CreateVisual(string categoryName, IEnumerable<string> prefixes, List<string> applied)
    {
        InteractiveGue visual = new InteractiveGue(new RenderingLibrary.Graphics.InvisibleRenderable());
        visual.HasEvents = true;
        visual.WidthUnits = DimensionUnitType.Absolute;
        visual.HeightUnits = DimensionUnitType.Absolute;
        visual.Width = 100;
        visual.Height = 30;

        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        foreach (string prefix in prefixes)
        {
            foreach (string suffix in new[] { "On", "Off" })
            {
                string name = prefix + suffix;
                StateSave state = new StateSave { Name = name };
                state.Apply = () => applied.Add(name);
                category.States.Add(state);
            }
        }
        visual.AddCategory(category);
        return visual;
    }

    private static IEnumerable<string> AllStates() => NonFocusedStates.Concat(FocusedStates);

    #endregion

    [Theory]
    [InlineData(true, true, false, "FocusedOn")]
    [InlineData(false, true, false, "FocusedOff")]
    [InlineData(true, true, true, "HighlightedFocusedOn")]
    [InlineData(false, true, true, "HighlightedFocusedOff")]
    [InlineData(true, false, false, "DisabledFocusedOn")]
    [InlineData(false, false, false, "DisabledFocusedOff")]
    public void UpdateState_ShouldSelectFocusedState_WhenFocused(bool isChecked, bool isEnabled, bool isHovered, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", AllStates(), applied));
        toggle.AddToRoot();
        toggle.AllowFocusWhenDisabled = true;
        toggle.IsChecked = isChecked;
        toggle.IsEnabled = isEnabled;

        toggle.IsFocused = true;
        if (isHovered)
        {
            MoveCursorOver(toggle.Visual);
        }

        applied[^1].ShouldBe(expected);
    }

    [Theory]
    [InlineData(true, true, false, "EnabledOn")]
    [InlineData(false, true, false, "EnabledOff")]
    [InlineData(true, true, true, "HighlightedOn")]
    [InlineData(false, false, false, "DisabledOff")]
    public void UpdateState_ShouldFallBackToNonFocusedState_WhenVisualLacksFocusedStates(bool isChecked, bool isEnabled, bool isHovered, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", NonFocusedStates, applied));
        toggle.AddToRoot();
        toggle.AllowFocusWhenDisabled = true;
        toggle.IsChecked = isChecked;
        toggle.IsEnabled = isEnabled;

        toggle.IsFocused = true;
        if (isHovered)
        {
            MoveCursorOver(toggle.Visual);
        }

        applied[^1].ShouldBe(expected);
    }

    [Fact]
    public void UpdateState_ShouldFallBackToNonFocusedState_WhenButtonVisualLacksFocusedStates()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        InteractiveGue visual = new InteractiveGue(new RenderingLibrary.Graphics.InvisibleRenderable());
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        foreach (string name in NonFocusedStates)
        {
            StateSave state = new StateSave { Name = name };
            state.Apply = () => applied.Add(name);
            category.States.Add(state);
        }
        visual.AddCategory(category);
        Button button = new Button(visual);
        button.AddToRoot();
        button.AllowFocusWhenDisabled = true;
        button.IsFocused = true;

        button.IsEnabled = false;

        applied[^1].ShouldBe("Disabled");
    }

    [Fact]
    public void UpdateState_ShouldShowOffState_WhenIndeterminate()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", AllStates(), applied));
        toggle.AddToRoot();
        toggle.IsThreeState = true;
        toggle.IsChecked = true;

        toggle.IsChecked = null;

        applied[^1].ShouldBe("EnabledOff");
    }
}
