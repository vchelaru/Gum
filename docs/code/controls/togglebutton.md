# ToggleButton

## Introduction

The ToggleButton control is a button which switches its `IsChecked` value each time it is clicked. It is the base class for [CheckBox](checkbox.md) and [RadioButton](radiobutton.md).

## Code Example: Controlling IsChecked in Code

A ToggleButton flips `IsChecked` in its `OnClick` method. A class which overrides `OnClick` with an empty body keeps `IsChecked` unchanged on click, still raises `Click`, and lets your code decide the checked state.

```csharp
public class ManualToggleButton : ToggleButton
{
    protected override void OnClick() { }
}
```

```csharp
// Initialize
var toggleButton = new ManualToggleButton();
toggleButton.AddToRoot();
toggleButton.Text = "Sound";
toggleButton.Click += (_, _) =>
{
    // replace this with your own logic, such as checking whether a setting can change
    toggleButton.IsChecked = !toggleButton.IsChecked;
};
```
