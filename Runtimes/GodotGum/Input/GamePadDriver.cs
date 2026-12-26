#nullable enable

using Godot;
using System;

namespace Gum.Input;

/// <summary>Reads a Godot joypad and pushes it into Gum's <see cref="GamePad"/>.</summary>
internal static class GamePadDriver
{
    /// <summary>
    /// Pushes joypad <paramref name="device"/>'s state into <paramref name="gamepad"/>. The two queries are
    /// Godot's <c>Input.IsJoyButtonPressed</c> and <c>Input.GetJoyAxis</c>.
    /// </summary>
    public static void Apply(GamePad gamepad, int device, Func<int, JoyButton, bool> isPressed,
        Func<int, JoyAxis, float> getAxis, double time)
    {
        gamepad.SetState(new GamePadSnapshot
        {
            IsConnected = true,

            DPadUp = isPressed(device, JoyButton.DpadUp),
            DPadDown = isPressed(device, JoyButton.DpadDown),
            DPadLeft = isPressed(device, JoyButton.DpadLeft),
            DPadRight = isPressed(device, JoyButton.DpadRight),

            A = isPressed(device, JoyButton.A),
            B = isPressed(device, JoyButton.B),
            X = isPressed(device, JoyButton.X),
            Y = isPressed(device, JoyButton.Y),

            LeftShoulder = isPressed(device, JoyButton.LeftShoulder),
            RightShoulder = isPressed(device, JoyButton.RightShoulder),
            Start = isPressed(device, JoyButton.Start),
            Back = isPressed(device, JoyButton.Back),
            LeftStick = isPressed(device, JoyButton.LeftStick),
            RightStick = isPressed(device, JoyButton.RightStick),

            LeftTrigger = getAxis(device, JoyAxis.TriggerLeft),
            RightTrigger = getAxis(device, JoyAxis.TriggerRight),

            // Godot's Y axes are positive down, Gum's are positive up.
            LeftStickX = getAxis(device, JoyAxis.LeftX),
            LeftStickY = -getAxis(device, JoyAxis.LeftY),
            RightStickX = getAxis(device, JoyAxis.RightX),
            RightStickY = -getAxis(device, JoyAxis.RightY),
        });

        gamepad.Activity(time);
    }
}
