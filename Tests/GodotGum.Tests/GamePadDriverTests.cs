using Godot;
using Gum.Input;
using Shouldly;
using SkiaHostTests;

namespace GodotGum.Tests;

/// <summary>Pins the button, stick and trigger mapping of <see cref="GamePadDriver"/>.</summary>
public class GamePadDriverTests : GamePadDriverStickTestsBase
{
    private sealed class GodotGamePadRig : IHostStickGamePadRig
    {
        private const int Device = 3;
        private readonly Dictionary<JoyAxis, float> _axes = new();
        private JoyButton _pressed = JoyButton.Invalid;

        public GamePad GamePad { get; } = new GamePad();

        public void Press(GamepadButton button) => _pressed = button switch
        {
            GamepadButton.DPadUp => JoyButton.DpadUp,
            GamepadButton.DPadDown => JoyButton.DpadDown,
            GamepadButton.DPadLeft => JoyButton.DpadLeft,
            GamepadButton.DPadRight => JoyButton.DpadRight,
            _ => Enum.Parse<JoyButton>(button.ToString()),
        };

        public void SetTriggers(float left, float right) =>
            (_axes[JoyAxis.TriggerLeft], _axes[JoyAxis.TriggerRight]) = (left, right);

        // Godot's Y axes are positive down.
        public void SetLeftStick(float x, float y) => (_axes[JoyAxis.LeftX], _axes[JoyAxis.LeftY]) = (x, -y);

        public void SetRightStick(float x, float y) => (_axes[JoyAxis.RightX], _axes[JoyAxis.RightY]) = (x, -y);

        public void Apply(double time) => GamePadDriver.Apply(GamePad, Device,
            (device, button) => device == Device && button == _pressed,
            (device, axis) => device == Device ? _axes.GetValueOrDefault(axis) : 0,
            time);

        // The bootstrap has no Godot node, so it reports no joypads.
        public void RemoveDevice()
        {
        }
    }

    protected override IHostStickGamePadRig CreateStickRig() => new GodotGamePadRig();

    [Fact]
    public void Apply_SetsConnectedTrue()
    {
        GodotGamePadRig rig = new GodotGamePadRig();

        rig.Apply(1);

        rig.GamePad.IsConnected.ShouldBeTrue();
    }
}
