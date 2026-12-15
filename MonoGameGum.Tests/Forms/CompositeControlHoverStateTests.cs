using System.Collections.Generic;
using Gum.DataTypes;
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
/// A control whose visual contains interactive children (a slider's track and thumb, a list box's items)
/// shows its own Highlighted state while the cursor is over it or any of those children, and returns to
/// Enabled once the cursor leaves all of them. These drive the real GumService.Update walk with a
/// scripted cursor.
/// </summary>
public class CompositeControlHoverStateTests : BaseTestClass
{
    #region Helpers

    private Mock<ICursor> _cursor = null!;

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
    }

    private void MoveCursorTo(float x, float y)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());
    }

    private void MoveCursorOver(GraphicalUiElement visual)
    {
        MoveCursorTo(
            visual.GetAbsoluteX() + visual.AbsoluteWidth / 2,
            visual.GetAbsoluteY() + visual.AbsoluteHeight / 2);
    }

    private void MoveCursorOutside() => MoveCursorTo(700, 500);

    private static T Place<T>(T control, float width, float height)
        where T : FrameworkElement
    {
        control.AddToRoot();
        control.Visual.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Left;
        control.Visual.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Top;
        control.Visual.XUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall;
        control.Visual.YUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall;
        control.Visual.X = 0;
        control.Visual.Y = 0;
        control.Visual.WidthUnits = DimensionUnitType.Absolute;
        control.Visual.HeightUnits = DimensionUnitType.Absolute;
        control.Visual.Width = width;
        control.Visual.Height = height;
        control.Visual.UpdateLayout();
        return control;
    }

    // Returns a list that receives the name of each hover related state the control's own category applies.
    private static List<string> RecordStates(FrameworkElement control)
    {
        List<string> log = new();
        string[] states =
        {
            FrameworkElement.EnabledStateName,
            FrameworkElement.HighlightedStateName,
            FrameworkElement.FocusedStateName,
            FrameworkElement.HighlightedFocusedStateName,
        };
        foreach (Gum.DataTypes.Variables.StateSaveCategory category in control.Visual.Categories.Values)
        {
            foreach (Gum.DataTypes.Variables.StateSave save in category.States)
            {
                if (System.Array.IndexOf(states, save.Name) >= 0)
                {
                    string captured = save.Name;
                    save.Apply = () => log.Add(captured);
                }
            }
        }
        return log;
    }

    private static string? Last(List<string> log) => log.Count == 0 ? null : log[^1];

    #endregion

    #region Slider

    private static Slider PlaceSlider()
    {
        Slider slider = Place(new Slider(), width: 300, height: 30);
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.Value = 0;
        slider.Visual.UpdateLayout();
        return slider;
    }

    private static GraphicalUiElement SliderThumb(Slider slider) =>
        slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!;

    [Fact]
    public void Slider_ShouldBeHighlighted_WhenCursorMovesFromOutsideOntoTrack()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        List<string> states = RecordStates(slider);
        MoveCursorOutside();

        MoveCursorTo(250, 15);

        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void Slider_ShouldBeHighlighted_WhenCursorMovesFromOutsideOntoThumb()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        List<string> states = RecordStates(slider);
        MoveCursorOutside();

        MoveCursorOver(SliderThumb(slider));

        _cursor.Object.VisualOver.ShouldBe(SliderThumb(slider));
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void Slider_ShouldApplyEachStateOnce_WhenCursorMovesOntoThumbThenLeaves()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        List<string> states = RecordStates(slider);
        MoveCursorOutside();
        states.Clear();

        MoveCursorOver(SliderThumb(slider));
        MoveCursorOutside();

        states.ShouldBe(new[] { FrameworkElement.HighlightedStateName, FrameworkElement.EnabledStateName });
    }

    [Fact]
    public void Slider_ShouldStayHighlighted_WhenCursorMovesBetweenThumbAndTrack()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        List<string> states = RecordStates(slider);
        MoveCursorOver(SliderThumb(slider));

        MoveCursorTo(250, 15);
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);

        MoveCursorOver(SliderThumb(slider));
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void Slider_ShouldReturnToEnabled_WhenCursorLeavesFromThumbOrTrack()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        List<string> states = RecordStates(slider);

        MoveCursorOver(SliderThumb(slider));
        MoveCursorOutside();
        Last(states).ShouldBe(FrameworkElement.EnabledStateName);

        MoveCursorTo(250, 15);
        MoveCursorOutside();
        Last(states).ShouldBe(FrameworkElement.EnabledStateName);
    }

    [Fact]
    public void Slider_ShouldBeHighlightedFocused_WhenFocusedAndCursorMovesOntoThumb()
    {
        InstallCursor();
        Slider slider = PlaceSlider();
        slider.IsFocused = true;
        List<string> states = RecordStates(slider);
        MoveCursorOutside();

        MoveCursorOver(SliderThumb(slider));

        Last(states).ShouldBe(FrameworkElement.HighlightedFocusedStateName);
    }

    #endregion

    #region ListBox

    private static ListBox PlaceListBoxWithScrollBar()
    {
        ListBox listBox = Place(new ListBox(), width: 200, height: 150);
        for (int i = 0; i < 20; i++)
        {
            listBox.Items!.Add("Item " + i);
        }
        listBox.Visual.UpdateLayout();
        return listBox;
    }

    private static GraphicalUiElement ListBoxScrollThumb(ListBox listBox) =>
        listBox.Visual.GetGraphicalUiElementByName("VerticalScrollBarInstance")!
            .GetGraphicalUiElementByName("ThumbInstance")!;

    private static GraphicalUiElement ListBoxScrollDownButton(ListBox listBox) =>
        listBox.Visual.GetGraphicalUiElementByName("VerticalScrollBarInstance")!
            .GetGraphicalUiElementByName("DownButtonInstance")!;

    [Fact]
    public void ListBox_ShouldBeHighlighted_WhenCursorMovesFromOutsideOntoItem()
    {
        InstallCursor();
        ListBox listBox = PlaceListBoxWithScrollBar();
        List<string> states = RecordStates(listBox);
        MoveCursorOutside();

        MoveCursorOver(listBox.ListBoxItems[0].Visual);

        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void ListBox_ShouldBeHighlighted_WhenCursorMovesFromOutsideOntoScrollBarThumbOrButton()
    {
        InstallCursor();
        ListBox listBox = PlaceListBoxWithScrollBar();
        List<string> states = RecordStates(listBox);
        MoveCursorOutside();

        MoveCursorOver(ListBoxScrollThumb(listBox));
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);

        MoveCursorOutside();
        MoveCursorOver(ListBoxScrollDownButton(listBox));
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void ListBox_ShouldStayHighlighted_WhenCursorMovesFromItemToScrollBar()
    {
        InstallCursor();
        ListBox listBox = PlaceListBoxWithScrollBar();
        List<string> states = RecordStates(listBox);
        MoveCursorOver(listBox.ListBoxItems[0].Visual);

        MoveCursorOver(ListBoxScrollThumb(listBox));

        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    [Fact]
    public void ListBox_ShouldReturnToEnabled_WhenCursorLeavesFromItem()
    {
        InstallCursor();
        ListBox listBox = PlaceListBoxWithScrollBar();
        List<string> states = RecordStates(listBox);
        MoveCursorOver(listBox.ListBoxItems[0].Visual);

        MoveCursorOutside();

        Last(states).ShouldBe(FrameworkElement.EnabledStateName);
    }

    [Fact]
    public void ListBox_ShouldBeHighlightedFocused_WhenFocusedAndCursorMovesOntoItem()
    {
        InstallCursor();
        ListBox listBox = PlaceListBoxWithScrollBar();
        listBox.IsFocused = true;
        List<string> states = RecordStates(listBox);
        MoveCursorOutside();

        MoveCursorOver(listBox.ListBoxItems[0].Visual);

        Last(states).ShouldBe(FrameworkElement.HighlightedFocusedStateName);
    }

    #endregion

    #region ComboBox

    [Fact]
    public void ComboBox_ShouldBeHighlightedThenEnabled_WhenCursorMovesOntoThenOffIt()
    {
        InstallCursor();
        ComboBox comboBox = Place(new ComboBox(), width: 200, height: 30);
        List<string> states = RecordStates(comboBox);
        MoveCursorOutside();

        MoveCursorOver(comboBox.Visual);
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);

        MoveCursorOutside();
        Last(states).ShouldBe(FrameworkElement.EnabledStateName);
    }

    [Fact]
    public void ComboBox_ShouldBeHighlightedFocused_WhenFocusedAndCursorMovesOntoIt()
    {
        InstallCursor();
        ComboBox comboBox = Place(new ComboBox(), width: 200, height: 30);
        comboBox.IsFocused = true;
        List<string> states = RecordStates(comboBox);
        MoveCursorOutside();

        MoveCursorOver(comboBox.Visual);

        Last(states).ShouldBe(FrameworkElement.HighlightedFocusedStateName);
    }

    #endregion

    #region TextBox

    [Fact]
    public void TextBox_ShouldBeHighlightedThenEnabled_WhenCursorMovesOntoThenOffIt()
    {
        InstallCursor();
        TextBox textBox = Place(new TextBox(), width: 200, height: 30);
        List<string> states = RecordStates(textBox);
        MoveCursorOutside();

        MoveCursorOver(textBox.Visual);
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);

        MoveCursorOutside();
        Last(states).ShouldBe(FrameworkElement.EnabledStateName);
    }

    [Fact]
    public void TextBox_ShouldBeHighlighted_WhenCursorMovesOntoAnInteractiveChildOfItsVisual()
    {
        InstallCursor();
        TextBox textBox = Place(new TextBox(), width: 200, height: 30);
        Gum.GueDeriving.ContainerRuntime child = new()
        {
            HasEvents = true,
            WidthUnits = DimensionUnitType.RelativeToParent,
            HeightUnits = DimensionUnitType.RelativeToParent,
            Width = 0,
            Height = 0,
        };
        textBox.Visual.AddChild(child);
        textBox.Visual.UpdateLayout();
        List<string> states = RecordStates(textBox);
        MoveCursorOutside();

        MoveCursorOver(textBox.Visual);

        _cursor.Object.VisualOver.ShouldBe(child);
        Last(states).ShouldBe(FrameworkElement.HighlightedStateName);
    }

    #endregion

    #region Stateful controls when VisualOver requires event subscribers

    [Fact]
    public void ListBox_ShouldHighlightOnBodyAndStillSelectClickedItem_WhenVisualOverRequiresEventSubscribers()
    {
        VisualOverBehavior before = ICursor.VisualOverBehavior;
        try
        {
            ICursor.VisualOverBehavior = VisualOverBehavior.OnlyIfEventsAreNotNullAndHasEventsIsTrue;
            InstallCursor();
            ListBox listBox = Place(new ListBox(), width: 200, height: 150);
            listBox.Items!.Add("Zero");
            listBox.Items.Add("One");
            listBox.Visual.UpdateLayout();
            List<string> states = RecordStates(listBox);
            MoveCursorOutside();

            // Below the two items: only the list box's own visual is under the cursor.
            MoveCursorTo(100, 140);
            Last(states).ShouldBe(FrameworkElement.HighlightedStateName);

            ListBoxItem second = listBox.ListBoxItems[1];
            _cursor.Setup(c => c.LastPrimaryPushTime).Returns(1);
            _cursor.Setup(c => c.PrimaryPush).Returns(true);
            _cursor.Setup(c => c.PrimaryDown).Returns(true);
            MoveCursorOver(second.Visual);
            _cursor.Setup(c => c.PrimaryPush).Returns(false);
            _cursor.Setup(c => c.PrimaryDown).Returns(false);
            _cursor.Setup(c => c.PrimaryClick).Returns(true);
            MoveCursorOver(second.Visual);
            _cursor.Setup(c => c.PrimaryClick).Returns(false);

            _cursor.Object.VisualOver.ShouldBe(second.Visual);
            listBox.SelectedIndex.ShouldBe(1);
        }
        finally
        {
            ICursor.VisualOverBehavior = before;
        }
    }

    #endregion

    #region Stateless controls

    [Fact]
    public void StackPanel_ShouldNotTakeTheCursor_WhenVisualOverRequiresEventSubscribers()
    {
        VisualOverBehavior before = ICursor.VisualOverBehavior;
        try
        {
            ICursor.VisualOverBehavior = VisualOverBehavior.OnlyIfEventsAreNotNullAndHasEventsIsTrue;
            InstallCursor();
            StackPanel panel = Place(new StackPanel(), width: 200, height: 200);

            MoveCursorOver(panel.Visual);

            _cursor.Object.VisualOver.ShouldBeNull();
        }
        finally
        {
            ICursor.VisualOverBehavior = before;
        }
    }

    #endregion
}
