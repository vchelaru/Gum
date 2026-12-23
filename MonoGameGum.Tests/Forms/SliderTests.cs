using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Wireframe;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Tests.Input;
using Gum.Input;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using GamePad = Gum.Input.GamePad;

namespace MonoGameGum.Tests.Forms;
public class SliderTests : BaseTestClass
{
    [Fact]
    public void UpdateState_ShouldNotThrow_WhenButtonTemplateIsNotButtonVisual()
    {
        // Mirrors a real crash: if an app overrides FrameworkElement.DefaultFormsTemplates[typeof(Button)]
        // with a visual that isn't a V3 ButtonVisual (e.g. a fully custom InteractiveGue - a documented
        // pattern for customizing button appearance), any composite control that builds an internal
        // Button sub-part - like Slider's thumb - ends up with a null ThumbInstance (the "as ButtonVisual"
        // cast in SliderVisual's constructor fails), and SetValuesForState used to NRE dereferencing it
        // unguarded whenever the slider's enabled/focused state changed.
        var previousSliderTemplate = FrameworkElement.DefaultFormsTemplates[typeof(Slider)];
        var previousButtonTemplate = FrameworkElement.DefaultFormsTemplates[typeof(Button)];
        try
        {
            FrameworkElement.DefaultFormsTemplates[typeof(Slider)] =
                new VisualTemplate((_, createForms) => new SliderVisual(tryCreateFormsObject: createForms));
            FrameworkElement.DefaultFormsTemplates[typeof(Button)] = new VisualTemplate((_, createForms) =>
            {
                var customButtonVisual = new InteractiveGue(new RenderingLibrary.Graphics.InvisibleRenderable());
                var textInstance = new TextRuntime { Name = "TextInstance" };
                customButtonVisual.Children.Add(textInstance);
                return customButtonVisual;
            });

            Slider slider = new();
            var visual = (SliderVisual)slider.Visual;
            visual.ThumbInstance.ShouldBeNull("because the overridden Button template isn't a ButtonVisual");

            Should.NotThrow(() => slider.IsEnabled = false);
        }
        finally
        {
            FrameworkElement.DefaultFormsTemplates[typeof(Slider)] = previousSliderTemplate;
            FrameworkElement.DefaultFormsTemplates[typeof(Button)] = previousButtonTemplate;
        }
    }

    static Slider CreateSliderWithoutThumb()
    {
        ContainerRuntime visual = new();
        visual.Children.Add(new ContainerRuntime { Name = "TrackInstance" });
        return new Slider(visual);
    }

    [Fact]
    public void Visual_ShouldBeReplaceable_WhenVisualHasNoThumb()
    {
        Slider slider = CreateSliderWithoutThumb();
        ContainerRuntime newVisual = new();
        newVisual.Children.Add(new ContainerRuntime { Name = "TrackInstance" });

        Should.NotThrow(() => slider.Visual = newVisual);
    }

    [Fact]
    public void RollOver_ShouldNotThrow_WhenVisualHasNoThumb()
    {
        Slider slider = CreateSliderWithoutThumb();

        Should.NotThrow(() => slider.Visual.TryCallRollOver());
    }

    [Fact]
    public void Children_Containers_ShouldNotHaveEvents()
    {
        Slider slider = new();
        InteractiveGue visual = slider.Visual;

        List<ContainerRuntime> children = visual.Descendants().OfType<ContainerRuntime>().ToList();

        foreach (var child in children)
        {
            if (child != slider.Track)
            {
                child.HasEvents.ShouldBeFalse(
                    $"Because child {child.Name} with parent {child.Parent?.Name} should not be clickable, but it is so it eats events");
            }
        }

        slider.Track!.HasEvents.ShouldBeTrue();
    }

    [Fact]
    public void Visual_HasEvents_ShouldBeTrue()
    {
        Slider sut = new();
        sut.Visual.HasEvents.ShouldBeTrue();
    }

    [Fact]
    public void Value_ShouldBeLimited_WhenOutsideOfMinimumAndMaximum()
    {
        Slider slider = new ()
        {
            Minimum = 0,
            Maximum = 100
        };
        slider.Value = -10;
        slider.Value.ShouldBe(0);
        slider.Value = 110;
        slider.Value.ShouldBe(100);
    }

    [Fact]
    public void Value_ShouldRaiseValueChangeCompleted_WhenSetInCode()
    {
        Slider slider = new();
        int completedCount = 0;
        slider.ValueChangeCompleted += (_, _) => completedCount++;

        slider.Value = 40;

        completedCount.ShouldBe(1);
    }

    [Fact]
    public void Value_ShouldBeAdjusted_WhenMinimumAndMaximumChange()
    {
        Slider slider = new ()
        {
            Minimum = 0,
            Maximum = 100,
            Value = 50
        };

        slider.Value = 10;
        slider.Minimum = 25;
        slider.Value.ShouldBe(25);

        slider.Value = 90;
        slider.Maximum = 75;
        slider.Maximum.ShouldBe(75);
    }

    [Fact]
    public void IsFocused_ShouldUpdateState()
    {
        Slider slider = new();

        var visual = slider.Visual;

        var focusedState = visual.Categories[Slider.SliderCategoryName]
            .States.First(item => item.Name == FrameworkElement.FocusedStateName);

        focusedState.Clear();
        bool wasSet = false;
        focusedState.Apply = () =>
        {
            wasSet = true;
        };

        slider.IsFocused = true;

        wasSet.ShouldBeTrue();
    }

    [Fact]
    public void Slider_RightArrowPressed_IncreasesValue()
    {
        Slider slider = new()
        {
            Minimum = 0,
            Maximum = 100,
            SmallChange = 5,
            Value = 50
        };

        Mock<IInputReceiverKeyboardMonoGame> keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeyTyped(Gum.Forms.Input.Keys.Right)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeysTyped).Returns(new List<Gum.Forms.Input.Keys>());
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        slider.OnFocusUpdate();

        slider.Value.ShouldBe(55);
    }

    // A range that is invalid for a moment and then wider brings back the value last asked for, which must not
    // be the 110 or -10 that the key press would have reached.
    [Theory]
    [InlineData(Gum.Forms.Input.Keys.Right, 100.0)]
    [InlineData(Gum.Forms.Input.Keys.Left, 0.0)]
    public void ArrowPressedAtTheEnd_RangeThenWidens_ValueStaysAtTheOldEnd(Gum.Forms.Input.Keys key, double end)
    {
        Slider slider = new() { Minimum = 0, Maximum = 100, SmallChange = 10, Value = end };
        Mock<IInputReceiverKeyboardMonoGame> keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeyTyped(key)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeysTyped).Returns(new List<Gum.Forms.Input.Keys>());
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        slider.OnFocusUpdate();
        if (key == Gum.Forms.Input.Keys.Right)
        {
            slider.Maximum = -1;
            slider.Maximum = 200;
        }
        else
        {
            slider.Minimum = 101;
            slider.Minimum = -200;
        }

        slider.Value.ShouldBe(end);
    }

    [Fact]
    public void Slider_RightArrowPressed_RaisesValueChangedByUi()
    {
        Slider slider = new()
        {
            Minimum = 0,
            Maximum = 100,
            SmallChange = 5,
            Value = 50
        };

        Mock<IInputReceiverKeyboardMonoGame> keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeyTyped(Gum.Forms.Input.Keys.Right)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeysTyped).Returns(new List<Gum.Forms.Input.Keys>());
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        bool wasRaised = false;
        slider.ValueChangedByUi += (_, _) => wasRaised = true;

        slider.OnFocusUpdate();

        wasRaised.ShouldBeTrue();
    }

#if !SKIA_LINKED_TESTS // uses Microsoft.Xna GamePadState; Skia twin in GamepadLinkedGapTests
    [Fact]
    public void Slider_DPadRightPressed_RaisesValueChangedByUi()
    {
        Slider slider = new()
        {
            Minimum = 0,
            Maximum = 100,
            SmallChange = 5,
            Value = 50
        };
        slider.IsFocused = true;

        GamePad gamepad = new();
        GamePadState pressedState = new GamePadState(
            new GamePadThumbSticks(new Microsoft.Xna.Framework.Vector2(0, 0), new Microsoft.Xna.Framework.Vector2(0, 0)),
            new GamePadTriggers(0, 0),
            new GamePadButtons(0),
            new GamePadDPad(
                ButtonState.Released,
                ButtonState.Released,
                ButtonState.Released,
                ButtonState.Pressed));

        InteractiveGue.CurrentGameTime = 0;
        gamepad.Activity(new GamePadState(), 0);
        FrameworkElement.GamePadsForUiControl.Add(gamepad);

        bool wasRaised = false;
        slider.ValueChangedByUi += (_, _) => wasRaised = true;

        InteractiveGue.CurrentGameTime = 1;
        gamepad.Activity(pressedState, 1);
        slider.OnFocusUpdate();

        slider.Value.ShouldBe(55);
        wasRaised.ShouldBeTrue();
    }
#endif

    [Fact]
    public void ApplyValueConsideringSnapping_ShouldSnap_WhenCalledThroughRangeBase()
    {
        RangeBaseCallingSlider slider = new RangeBaseCallingSlider();
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.TicksFrequency = 10;
        slider.IsSnapToTickEnabled = true;

        slider.ApplyThroughRangeBase(23);

        slider.Value.ShouldBe(20);
    }

    class RangeBaseCallingSlider : Slider
    {
        // Binds to ThumbRangeBase's virtual, the same call ThumbRangeBase's track-repeat path makes.
        public void ApplyThroughRangeBase(double value) => ApplyValueConsideringSnapping(value);
    }

    [Fact]
    public void CreatedWhileLayoutSuspended_PlacesThumbAtTrackEndForMaximumValue()
    {
        Slider slider;
        ContainerRuntime parent = new();
        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            slider = new Slider();
            slider.Minimum = 0;
            slider.Maximum = 100;
            slider.Value = 100;
            parent.AddChild(slider);
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        parent.UpdateLayout();

        GraphicalUiElement track = slider.Track!;
        GraphicalUiElement thumb = ((SliderVisual)slider.Visual).ThumbInstance!;
        track.AbsoluteWidth.ShouldBeGreaterThan(0);
        thumb.AbsoluteX.ShouldBe(track.AbsoluteLeft + track.AbsoluteWidth, 0.01f);
    }

    [Fact]
    public void Value_SetFromCode_DoesNotRaiseValueChangedByUi()
    {
        Slider slider = new Slider();
        slider.Maximum = 1;
        int changedCount = 0;
        int byUiCount = 0;
        slider.ValueChanged += (_, _) => changedCount++;
        slider.ValueChangedByUi += (_, _) => byUiCount++;

        slider.Value = 0.4;

        changedCount.ShouldBe(1);
        byUiCount.ShouldBe(0);
    }

    // Finds its part after base.ReactToVisualChanged, the way generated code does.
    class RecordingSlider : Slider
    {
        public readonly List<(string Method, double Minimum, double Maximum, double Value, bool HasPart)> Calls = new();
        GraphicalUiElement? _part;

        protected override void ReactToVisualChanged()
        {
            base.ReactToVisualChanged();
            _part = Visual.GetGraphicalUiElementByName("TrackInstance");
        }

        protected override void OnValueChanged(double oldValue, double newValue)
        {
            base.OnValueChanged(oldValue, newValue);
            Record(nameof(OnValueChanged));
        }

        protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
        {
            base.OnMinimumChanged(oldMinimum, newMinimum);
            Record(nameof(OnMinimumChanged));
        }

        protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
        {
            base.OnMaximumChanged(oldMaximum, newMaximum);
            Record(nameof(OnMaximumChanged));
        }

        void Record(string method) => Calls.Add((method, Minimum, Maximum, Value, _part != null));
    }

    [Fact]
    public void RangeOverrides_InASubclass_AreCalledBeforeItFindsItsParts()
    {
        RecordingSlider slider = new RecordingSlider();

        slider.Calls.ShouldNotBeEmpty();
        slider.Calls.ShouldAllBe(call => !call.HasPart);
    }

    [Fact]
    public void RangeOverrides_InASubclass_SeeTheFinalRangeOnEveryLaterChange()
    {
        RecordingSlider slider = new RecordingSlider();
        slider.Calls.Clear();

        slider.Maximum = 1;
        slider.Value = 0.4;
        slider.Maximum = 0.25;
        slider.Minimum = 0.1;
        slider.Maximum = 1;
        slider.Minimum = 0.3;

        // base.OnMaximumChanged and base.OnMinimumChanged move Value into the range, so OnValueChanged comes first.
        slider.Calls.ShouldBe(new[]
        {
            ("OnMaximumChanged", 0, 1, 0, true),
            ("OnValueChanged", 0, 1, 0.4, true),
            ("OnValueChanged", 0, 0.25, 0.25, true),
            ("OnMaximumChanged", 0, 0.25, 0.25, true),
            ("OnMinimumChanged", 0.1, 0.25, 0.25, true),
            ("OnMaximumChanged", 0.1, 1, 0.25, true),
            ("OnValueChanged", 0.3, 1, 0.3, true),
            ("OnMinimumChanged", 0.3, 1, 0.3, true),
        });
    }
}
