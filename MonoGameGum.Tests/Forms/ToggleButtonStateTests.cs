using System;
using System.Collections.Generic;
using System.Linq;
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
/// ToggleButton picks its ToggleCategory state the way CheckBox and RadioButton do, focus included,
/// and a visual made before the Focused states shows the matching non-focused state instead. A click
/// changes IsChecked in OnClick before Click is raised, so an override of OnClick can leave it alone.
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

    // Each change happens after focus, so a skipped Focused state would leave the visual on EnabledOff.
    [Theory]
    [InlineData(true, true, false, "EnabledOn")]
    [InlineData(false, true, true, "HighlightedOff")]
    [InlineData(false, false, false, "DisabledOff")]
    public void UpdateState_ShouldFallBackToNonFocusedState_WhenVisualLacksFocusedStates(bool isChecked, bool isEnabled, bool isHovered, string expected)
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", NonFocusedStates, applied));
        toggle.AddToRoot();
        toggle.AllowFocusWhenDisabled = true;
        toggle.IsFocused = true;

        toggle.IsChecked = isChecked;
        toggle.IsEnabled = isEnabled;
        if (isHovered)
        {
            MoveCursorOver(toggle.Visual);
        }

        applied[^1].ShouldBe(expected);
    }

    public static IEnumerable<object[]> ControlsWithFocusedStates()
    {
        yield return new object[] { (Func<InteractiveGue>)(() => new ComboBoxVisual()), "ComboBoxCategory" };
        yield return new object[] { (Func<InteractiveGue>)(() => new ListBoxVisual()), "ListBoxCategory" };
        yield return new object[] { (Func<InteractiveGue>)(() => new ItemsControlVisual()), "ScrollViewerCategory" };
        yield return new object[] { (Func<InteractiveGue>)(() => new ScrollViewerVisual()), "ScrollViewerCategory" };
        yield return new object[] { (Func<InteractiveGue>)(() => new SliderVisual()), "SliderCategory" };
    }

    [Theory]
    [MemberData(nameof(ControlsWithFocusedStates))]
    public void UpdateState_ShouldFallBackToDisabled_WhenControlVisualLacksFocusedStates(Func<InteractiveGue> createVisual, string categoryName)
    {
        InstallCursor();
        InteractiveGue visual = createVisual();
        StateSaveCategory category = visual.Categories[categoryName];
        category.States.RemoveAll(state => state.Name.Contains("Focused"));
        // The code-only ScrollViewer visuals have only Enabled and Focused.
        if (!category.States.Any(state => state.Name == "Disabled"))
        {
            category.States.Add(new StateSave { Name = "Disabled" });
        }
        FrameworkElement control = (FrameworkElement)visual.FormsControlAsObject;
        control.AddToRoot();
        control.AllowFocusWhenDisabled = true;
        control.IsFocused = true;

        control.IsEnabled = false;

        visual.GetAppliedState(categoryName).ShouldBe("Disabled");
    }

    [Fact]
    public void UpdateState_ShouldShowPushed_WhenFocusedAndGamepadAIsHeld()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", AllStates(), applied));
        toggle.AddToRoot();
        toggle.IsFocused = true;
        GamePad gamepad = new GamePad();
        gamepad.SetButtonState(GamepadButton.A, true);
        gamepad.Activity(1);
        FrameworkElement.GamePadsForUiControl.Add(gamepad);

        toggle.OnFocusUpdate();

        applied[^1].ShouldBe("PushedOn");
    }

    [Fact]
    public void UpdateState_ShouldShowEnabled_WhenHoveredWhileAnotherControlIsPushed()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", AllStates(), applied));
        toggle.AddToRoot();
        Button other = new Button();
        other.AddToRoot();
        _cursor.Object.WindowPushed = other.Visual;
        _cursor.Object.VisualOver = toggle.Visual;

        toggle.UpdateState();

        applied[^1].ShouldBe("EnabledOff");
    }

    [Fact]
    public void UpdateState_ShouldShowFocusedState_WhenHostHasNoCursor()
    {
        List<string> applied = new List<string>();
        ToggleButton toggle = new ToggleButton(CreateVisual("ToggleCategory", AllStates(), applied));
        toggle.AddToRoot();
        toggle.IsChecked = true;
        FormsUtilities.SetCursor(null!);

        toggle.IsFocused = true;

        applied[^1].ShouldBe("FocusedOn");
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

    #region Click order

    [Theory]
    [InlineData(typeof(CheckBox))]
    [InlineData(typeof(ToggleButton))]
    public void Click_HandlerSeesTheToggledValue(Type controlType)
    {
        ToggleButton control = (ToggleButton)Activator.CreateInstance(controlType)!;
        control.IsChecked = false;
        List<bool?> seen = new List<bool?>();
        control.Click += (_, _) => seen.Add(control.IsChecked);

        control.Visual.CallClick();
        control.Visual.CallClick();

        seen.ShouldBe(new bool?[] { true, false });
    }

    [Fact]
    public void Click_RadioButtonHandlerSeesItselfChecked()
    {
        StackPanel panel = new StackPanel();
        RadioButton first = new RadioButton();
        RadioButton second = new RadioButton();
        panel.AddChild(first);
        panel.AddChild(second);
        first.IsChecked = true;
        List<(bool? First, bool? Second)> seen = new List<(bool?, bool?)>();
        second.Click += (_, _) => seen.Add((first.IsChecked, second.IsChecked));

        second.Visual.CallClick();

        seen.ShouldBe(new (bool?, bool?)[] { (false, true) });
    }

    // A toggle whose game code decides IsChecked instead of the click.
    private class SetByCodeToggle : ToggleButton
    {
        public SetByCodeToggle(InteractiveGue visual) : base(visual) { }

        protected override void OnClick() { }
    }

    [Fact]
    public void OnClickOverriddenWithNothing_KeepsIsCheckedAndRaisesClickOnce()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        SetByCodeToggle toggle = new SetByCodeToggle(CreateVisual("ToggleCategory", NonFocusedStates, applied));
        toggle.AddToRoot();
        List<bool?> seen = new List<bool?>();
        toggle.Click += (_, _) => seen.Add(toggle.IsChecked);

        toggle.Visual.CallClick();

        seen.ShouldBe(new bool?[] { false });
        toggle.IsChecked.ShouldBe(false);
        applied[^1].ShouldBe("EnabledOff");
    }

    [Fact]
    public void OnClickOverriddenWithNothing_HandlerSetsIsChecked_ShowsOnState()
    {
        InstallCursor();
        List<string> applied = new List<string>();
        SetByCodeToggle toggle = new SetByCodeToggle(CreateVisual("ToggleCategory", NonFocusedStates, applied));
        toggle.AddToRoot();
        // Read inside the handler: the push ending after the click refreshes the state too.
        string? inHandler = null;
        toggle.Click += (_, _) =>
        {
            toggle.IsChecked = true;
            inHandler = applied[^1];
        };

        toggle.Visual.CallClick();
        inHandler.ShouldBe("EnabledOn");

        MoveCursorOver(toggle.Visual);
        applied[^1].ShouldBe("HighlightedOn");
    }

    #endregion
}
