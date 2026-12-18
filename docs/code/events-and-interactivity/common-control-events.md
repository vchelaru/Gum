# Common Control Events

## Introduction

Controls provide events for actions. This page introduces and provides code samples for the most common events. Many controls provide additional events for more advanced scenarios but this page covers the more common events.

## Focus Events (All Controls)

Every control raises GotFocus when its `IsFocused` changes from false to true, and LostFocus when it changes from true to false. These events are raised for every way focus changes:

* Setting `IsFocused` in code. Setting it to the value it already has raises nothing.
* Clicking a TextBox or PasswordBox gives it focus, and clicking somewhere else takes focus away. Clicking a Button with the cursor does not give it focus.
* Tabbing, and moving focus with a gamepad or the keyboard.
* Hiding the focused control or one of its parents, or removing it from the root, raises LostFocus.
* Disabling a focused TextBox or PasswordBox raises LostFocus. Other controls keep focus when disabled.

When focus moves from one control to another, the old control raises LostFocus first and the new control raises GotFocus second. Inside the LostFocus handler, the new control's `IsFocused` is already true.

The following code shows a description while a shop item has focus:

```csharp
// Initialize
SwordButton.GotFocus += (_, _) =>
    DescriptionLabel.Text = "An iron sword. Costs 50 gold.";
SwordButton.LostFocus += (_, _) =>
    DescriptionLabel.Text = "";
```

To set focus in code and for the rules on disabled and hidden controls, see [IsFocused](../controls/frameworkelement/isfocused.md). For how tabbing and gamepads choose the next control, see [Tabbing (Moving Focus)](tabbing-moving-focus.md).

## Button

Click is raised when a button is clicked with the cursor, touch screen, keyboard, or gamepad. A click is defined as the input device was down last frame, but is not down this frame:

```csharp
// Initialize
button.Click += (_,_) =>
    button.Text = "Clicked at " + DateTime.Now.ToString();
```

Push is raised when a button is pushed with the cursor, touch screen, keyboard, or gamepad. A push is defined as the input device was not down last frame, but is down this frame:

```csharp
// Initialize
button.Push += (_,_) =>
    button.Text = "Pushed at " + DateTime.Now.ToString();
```

To react to every button's click in one place, such as for a click sound, see [Handling Every Button's Click in One Place](../controls/button.md#handling-every-buttons-click-in-one-place).

## CheckBox

Checked and Unchecked are raised when the CheckBox is checked or unchecked, either programmatically or by the user.

```csharp
// Initialize
checkbox.Checked += (_,_) =>
    checkbox.Text = $"Checked at {DateTime.Now}";
checkbox.Unchecked += (_,_) =>
    checkbox.Text = $"Unchecked at {DateTime.Now}";
```

Click is raised when a checkbox is clicked with the cursor, touch screen, keyboard, or gamepad. This requires a click from an input device, so changing the IsChecked property does not raise the Click event.

```csharp
// Initialize
checkbox.Click += (_, _) =>
    checkbox.Text = $"Clicked at {DateTime.Now}";
```

## ComboBox

SelectionChanged is raised whenever the selection changes, either through input hardware or programmatically. SelectionChangedByUi is raised only for changes from input hardware.

```csharp
// Initialize
comboBox.SelectionChanged += (_, _) =>
    System.Diagnostics.Debug.WriteLine($"Selection is: {comboBox.SelectedObject}");
```

## ListBox

SelectionChanged is raised whenever the selection changes, either through input hardware or programmatically. SelectionChangedByUi is raised only for changes from input hardware.

```csharp
// Initialize
listBox.SelectionChanged += (_, _) =>
    System.Diagnostics.Debug.WriteLine($"Selection is: {listBox.SelectedObject}");
```

## MenuItem

Click is raised whenever the MenuItem is clicked with the cursor, touch screen, keyboard, or gamepad.

```csharp
// Initialize
menuItem.Click += (_, _) =>
    menuItem.Text = $"Clicked at {DateTime.Now}";
```

## Slider

ValueChanged is raised whenever the value is changed either through input hardware or programmatically.

```csharp
// Initialize
slider.ValueChanged += (_,_) =>
    System.Diagnostics.Debug.WriteLine($"Value is now {slider.Value}");
```

ValueChangedByUi is only raised when the value changes from input hardware. Changing the Value property programmatically does not raise this event.

```csharp
// Initialize
slider.ValueChangedByUi += (_,_) =>
    System.Diagnostics.Debug.WriteLine($"Value is now {slider.Value}");
```

## TextBox

TextChanged is raised whenever the Text property changes, either through input hardware (such as typing in a TextBox) or programmatically.

```csharp
// Initialize
textBox.TextChanged += (_,_) =>
    System.Diagnostics.Debug.WriteLine($"Text is now {textBox.Text}");
```
