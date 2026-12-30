# Button

## Introduction

The Button control providing an event for handling clicks.

`Click`, not `Push`, is the primary event for reacting to button activation. Its timing depends on the input device:

* **Mouse or touch** - `Click` fires on release, after a matching push over the same button. The cursor can leave and return before releasing; see [Click](../gum-code-reference/interactivegue/click.md) for details. Scrolling a [ScrollViewer](scrollviewer/README.md) with a finger never clicks a button in it.
* **Keyboard or gamepad** - `Click` fires immediately when the activation key or button is pressed, with no release-based confirmation.

## Code Example: Adding a Button

The following code adds a button which increments every time it is clicked:

{% tabs %}
{% tab title="Separate Method" %}
```csharp
Button button;

void SomeInitializationFunction()
{
    ...
    button = new Button();
    button.AddToRoot();
    button.X = 50;
    button.Y = 50;
    button.Width = 100;
    button.Height = 50;
    button.Text = "Hello MonoGame!";
    int clickCount = 0;
    button.Click += HandleClick
}

void HandleClick(object sender, EventArgs args)
{
    clickCount++;
    button.Text = $"Clicked {clickCount} times";
}
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAACl2QP2vDMBDFd4O_w1V0SHAo6dClJkMaStyhSwm0BS22dSRqpRNYclpq_N2rP4aYaJB0Pz09vdOQZwDsxe57zR7BdT2uItGoG-ysZ-ypd84QNHEpOUly0CrZfu9M77cbWHvI6WykgKomoXAXThem-cLWgUUS2K3g-Yzktt3RQu2nJaeBE_hxsSqKMqH01N0Bf4P9LWfREAUMF_EITmq0nPk7I0uhJUknayX_MOROLt6A8AdSE4ulV0_uWyEO5s0YN4cfXv4Q-pnqz6v6XQp38ux-PYMVyuMpJJ0rp_CcVaiUgVdDZl9rvImBJ01sC4rN_NtKlmdjnv0DxahSepgBAAA)
{% endtab %}

{% tab title="Lambda" %}
```csharp
// Initialize
var button = new Button();
button.AddToRoot();
button.X = 50;
button.Y = 50;
button.Width = 100;
button.Height = 50;
button.Text = "Hello MonoGame!";
int clickCount = 0;
button.Click += (_, _) =>
{
    clickCount++;
    button.Text = $"Clicked {clickCount} times";
};
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAACl3NMYvCQBAF4D6Q__BuuUJJEK-wUSLcWaiFjQinsCDRDGa4ZBd0omLIf79NLBLdat_He0zpe4BaXuZFrsaQc0FhI2xYOM74QY7VNT7jUIhYgwiGbvhpQq8_0ebpg-8k2di1tdLFrauPhm3eveVfTiR19jXs4IL4lMpbc0P3mrRaUJZZrKyx8zinD61ch43gmPHxb2YL943QGc5qRxChtw-x7yOaalNqA_faSRC4QU2v1z61auaUoGzLFYRzujSXq4nyvcr3_gEi64GGRwEAAA)
{% endtab %}
{% endtabs %}

By default, a button adds its `Height` to the height of its text, so this button is taller than 50. See [Button Height](#button-height) to set an exact height.

<figure><img src="../../.gitbook/assets/13_08 53 05.gif" alt=""><figcaption><p>Button responding to clicks by incrementing clickCount</p></figcaption></figure>

## Button Height

A button whose `HeightUnits` is `RelativeToChildren` grows with a label that wraps onto more lines, and with an empty `Text` it shrinks to its `Height` (the padding around the label). Set an explicit `Height` and `HeightUnits` of `Absolute` on an icon-only button.

## Clicking Programmatically

Clicking can be performed programmatically by calling `PerformClick`. `PerformClick` raises `Click` like a user click and does nothing while the button is disabled.

The following example shows how to click a button when the Enter key is pressed. The Click handler updates the button text with the current time:

```csharp
// Initialize
button.Click += HandleClick;

// ...

void HandleClick(object sender, EventArgs args)
{
    button.Text = $"Clicked at {DateTime.Now:T}";
}
```

```csharp
// Update
var keyboard = GumUI.Keyboard;
if(keyboard.KeyPushed(Gum.Forms.Input.Keys.Enter))
{
    button.PerformClick();
}
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAACCmVRUU_CMBD-K5fFhy0hzSTxBcIDCAoxGqJLxGQv3XqDytaS9jpUwn-3bFMJ9qHNXb_77vvuDsHC3rsqGJBx2AsqrDI0NhgEE0ekFWTNM0xVqmotBcy5EiXeljLfhjp7x5zAohJoejCrUdHYrC1wf0WpOqQK_GkpWIIfBCO4Sl0c9_sNAwrgBIcpJ0xkhexJ7wfJsQX4lsegF0glSfJSfqHX1DJ5EoV7aAWGkQd2HcZCJPpZazpPrjz8Jv6L3y7iVylo43PX8VlyjnK9oQtkZ6CVtzRoLcwUoQHSkJ_s_ArvChqPLX4yOp_c0BtzO-Fte1M1N7DFz0xzIzy9X8YLmlrmyKZYcFcSe-h-PbMswh_sKb10doMifJS50VYXxFaKszvDK9xrs2ULtXNNuWWN0ujfUpZoCm2qdp9RM_PjN-gHLUoTAgAA)

Optionally you can pass the input device to the `PerformClick` method. The input device is then available in the Click handler through `InputEventArgs`, which is useful to determine how the button was activated:

```csharp
// Initialize
button.Click += HandleClick;

// ...

void HandleClick(object sender, EventArgs args)
{
    var device = "Unknown";
    if (args is Gum.Wireframe.InputEventArgs inputEventArgs)
    {
        if (inputEventArgs.InputDevice is Gum.Input.Keyboard)
            device = "Keyboard";
        else if (inputEventArgs.InputDevice is Gum.Input.GamePad)
            device = "GamePad";
    }
    button.Text = $"Clicked at {DateTime.Now:T} via {device}";
}
```

```csharp
// Update
var keyboard = GumUI.Keyboard;
if(keyboard.KeyPushed(Gum.Forms.Input.Keys.Enter))
{
    button.PerformClick(keyboard);
}
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAACCp1TTWvjMBD9K4PpwYZg0sJeEnpom36xdAnblLbgi2KNG23sUZFkZ9vg_96R5dRJLgurg82Mn968mXneRvf2tq6iiTM1jqIKqyUaG02iy9o5TbDsXtOMMmq0knAnSJZ4Vap8HevlH8wdWCSJZgTXDZK7MG8WBD-SjLYZAZ9GGJDYqBzhHLJ6PD47e6I16Q2FYBpgqoDYXwRlgRWlz8pgYUSF6T29125gVwdhEm73tXZEh5jAMAsamP5Bk75lZl-m-5T-xI-lFkYmA40_R7J3qAPd_mBp8b_q-mgu_lG2Bx1UbcMrrCdd4F_H8JMA6baDEoSD7Uw4XCge4i-9mSxaaJSAbeBvvwnbaBQpUk6JUn0iLz_QMiPhBoIT4oSBfbkLKRf6t9ZuP_nC8B_jIX49ip-VdCvOnY73kneo3lbuCNl3E-TNDVoL1-TQgNOQ-96-hfcXuoYD_vJ836JTbqx-lzwDbsr7cN1vkOl5CY9o_CDSGRaiLgcXMLMq4h3Wp-e1XaGMH1RutNWFS19IpDfenRtt1oOJbNopTQb39xLnaAptqvDj7JiTbvbtFxjUizmEAwAA)

## Handling Every Button's Click in One Place

Some games react to every click the same way, such as playing a click sound. Subscribe to `Click` once per button type instead of on each button.

The samples below call a helper class you write yourself:

```csharp
public static class UiSounds
{
    public static void PlayClick()
    {
        // Play your click sound here
    }
}
```

### Projects With Generated Code

Each Button component in a Gum project has a generated class, such as `ButtonStandard`. Subscribing in its `CustomInitialize` covers every instance of that component, including instances placed in screens:

```csharp
// In CustomInitialize
Click += (_, _) => UiSounds.PlayClick();
```

Add the same line to the custom code of every component that should click, such as `ButtonConfirm`, `CheckBox`, and `RadioButton`. A button created in code with `new Button()` is a plain `Button` and does not run this code, so create it with the component's class instead (for example `new ButtonStandard()`).

### Code-Only Projects

Create a class that inherits from `Button` and subscribes in its constructor, then create buttons with that class:

```csharp
public class SoundButton : Button
{
    public SoundButton()
    {
        Click += (_, _) => UiSounds.PlayClick();
    }
}
```

```csharp
// Initialize
var button = new SoundButton();
button.AddToRoot();
button.Text = "Play";
```

## Animating on Hover

A button changes between its **Enabled**, **Highlighted**, **Pushed**, and **Disabled** states automatically and instantly. To play a keyframe animation when the button is highlighted (for example, growing or shrinking on hover), subscribe to the visual's `RollOn` and `RollOff` events and call `PlayAnimation`. See [Playing Animations on Hover or Highlight](../animationruntime.md#playing-animations-on-hover-or-highlight) for details.
