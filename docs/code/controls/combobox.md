# ComboBox

## Introduction

The ComboBox control provides a compact way for users to select from a list of options.

The Gum tool shows "(Sample Item)" in a ComboBox so you can style its text, and the game shows no text until an item is selected or `Text` is set.

## Code Example: Adding a ComboBox

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();
for(int i = 0; i < 10; i++)
{
    comboBox.Items.Add($"Item {i}");
}
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAACqvm5VJQUPIsdi_NVbJSKCkqTdUBi2TmZZZkJuZkVqUChZXKEosUkvNzk_Kd8isUbBXyUssVnKFcDU3rmDyYnJ5jSkpIflB-fglYOC2_SCMzr0QhE6jHwBpI2SgYgmhtbc2YvOqYPAUggGv1LEnNLQYZoKESowTiKFRn1sYogcypVeLlquXlAgAcjglhrAAAAA)

<figure><img src="../../.gitbook/assets/27_07 29 52.gif" alt=""><figcaption><p>ComboBox displaying a list of items</p></figcaption></figure>

{% hint style="info" %}
ComboBox's internal ListBox is hidden until the dropdown opens, so Gum automatically skips layout when adding items. This means adding hundreds of items to a ComboBox is fast without any extra code. If you are adding many items to a visible ListBox or other ItemsControl, see [Reducing Layout Calls](../performance-and-optimization/measuring-layout-calls.md#reducing-layout-calls) for how to suspend layout during bulk adds.
{% endhint %}

## Closing the Drop-Down

Pressing Escape closes an open drop-down and keeps the current selection. This works however the drop-down was opened. Escape pressed while the drop-down is closed is left for other controls to use.

## DropDownOpened and DropDownClosed

`DropDownOpened` is raised once each time the drop-down opens. `DropDownClosed` is raised once each time an open drop-down closes. Both are raised however the change happened, so a handler does not need to cover each route separately:

* `DropDownOpened`: mouse, keyboard, gamepad, or setting `IsDropDownOpen` to `true`
* `DropDownClosed`: picking an item, Escape, clicking away, losing focus, the `ComboBox` being disabled, hidden, or removed, or setting `IsDropDownOpen` to `false`

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();
comboBox.Items.Add("Item 1");
comboBox.Items.Add("Item 2");

var label = new Label();
label.AddToRoot();
label.Y = 40;

comboBox.DropDownOpened += (_, _) => label.Text = "Open";
comboBox.DropDownClosed += (_, _) => label.Text = "Closed";
```

## Adjusting the Drop-Down ListBox

`ComboBox` provides a `ListBox` property which can be used to customize the ListBox instance.

This can be modified, even if it hasn't yet been shown. The following code shows how to modify the default size of the ListBox:

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();
comboBox.Anchor(Gum.Wireframe.Anchor.Top);
comboBox.ListBox.Height = 400;

for(int i = 0; i < 40; i++)
{
    comboBox.Items.Add($"Item {i+1}");
}
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAAA12OPQ-CMBCG_0rTOEBiSEUniIMwKImTIXHpglDkEtuaUtRI-O9eBU30hvt43vvqadZuO0kjazoxp6DAQnGBp6ARvRWGlFqedKIfZE2UuJN0Kj0_5uqjBZuqyvVBa_uHVdlo4-H64AhG1KaQYoJBrq8_vXtorYs7AefG4rUVY6jXOA_KEkDCYgy8Y2yZooqFy8Nk9D5XPVcE7bsys0K27jdv9u4JHSD9NLYYRui-GOjwAqrqntIIAQAA)

<figure><img src="../../.gitbook/assets/25_07 59 59.png" alt=""><figcaption><p>ComboBox ListBox with custom Height</p></figcaption></figure>

The ListBox property returns a fully functional ListBox instance. For more information on how to customize the ListBox, see the [ListBox page](listbox.md).

### Sizing to Children

The drop-down can size itself to its items instead of using a fixed height. In code-only projects, cast `comboBox.ListBox.Visual` to `ListBoxVisual` and call `MakeHeightSizedToChildren`. Setting `ClipContainerInstance.MaxHeight` limits how tall the drop-down grows; past that height its items scroll.

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();

var listBoxVisual = (Gum.Forms.DefaultVisuals.V3.ListBoxVisual)comboBox.ListBox.Visual;
listBoxVisual.MakeHeightSizedToChildren();
listBoxVisual.ClipContainerInstance.MaxHeight = 200;

for(int i = 0; i < 5; i++)
{
    comboBox.Items.Add($"Item {i+1}");
}
```

For more information, see [Sizing to Children](listbox.md#sizing-to-children) on the ListBox page.

## Performance with Many Items

If all items in the ComboBox dropdown are the same height (no text wrapping or variable-sized icons), you can improve dropdown open performance by setting `UseFixedStackChildrenSize` on the ListBox's inner panel. This tells the layout engine to measure only the first child and assume all others are the same size, skipping per-child measurement.

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();
comboBox.ListBox.InnerPanel.UseFixedStackChildrenSize = true;

for(int i = 0; i < 800; i++)
{
    comboBox.Items.Add($"Item {i}");
}
```

{% hint style="warning" %}
Only use `UseFixedStackChildrenSize` when all items have the same height. If items have different heights (for example, from text wrapping or varying content), this setting produces incorrect layout.
{% endhint %}

## SelectedObject and SelectedIndex

Use `SelectedIndex` to select an item by its zero-based position in `Items`, or read it back to find which item is currently selected. Use `SelectedObject` to get or set the selected item directly as an object.

```csharp
// Initialize
var comboBox = new ComboBox();
comboBox.AddToRoot();
for(int i = 0; i < 5; i++)
{
    comboBox.Items.Add($"Item {i}");
}
comboBox.SelectedIndex = 2;
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAACqvm5VJQUPIsdi_NVbJSKCkqTdUBi2TmZZZkJuZkVqUChZXKEosUkvNzk_Kd8isUbBXyUssVnKFcDU3rmDyYnJ5jSkpIflB-fglYOC2_SCMzr0QhE6jHwBpI2SiYAiltbc2YvOqYPAUggOv0LEnNLQbp11CJUQJxFKoza2OUQMbUIlkQnJqTmlySmuKZl5IKcoqRtRIvVy0An04fSsYAAAA)

## SelectionChanged

The `SelectionChanged` event fires whenever the user picks a different item. The handler receives a `SelectionChangedEventArgs` with information about the previously and newly selected items. You can also read `SelectedObject` or `SelectedIndex` directly inside the handler.

```csharp
// Initialize
var label = new Label();
label.AddToRoot();

var comboBox = new ComboBox();
comboBox.AddToRoot();
comboBox.Y = 24;
for(int i = 0; i < 5; i++)
{
    comboBox.Items.Add($"Item {i}");
}
comboBox.SelectionChanged += (sender, args) =>
{
    // comboBox.SelectedObject holds the newly selected item
    label.Text = $"Selected: {comboBox.SelectedObject}";
};
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAAA3VQTWvDMAz9K8LskEBZQ7ZdEnJYQymFwWDrZZCLU2uNh2OD7WzdQv77bMcNozAfLOlJ7-ljJHuzG3pSWD3ginDJLaeC_yApyCfVIGiLAiqQ-AVP3k_SspEBvX1k7KBelLIB89VH1bdqo86RUMcw5C-5K9oCvzlSfu-Qd6UTLi1wB2SlM82QZXc1PDjfu_lm_tNGjo0E9xaNvcXe-AbJTajJPQAjn-bI95v-tHxFgUfLlaw7Kk_IYBauIDEoGeoVUH0yKVRhgu3Sb72GKw1kz-2Hs9ApwQzYDv0BxDeYmAbuJpnZ8_EOeLZuwTjnRaWA8R_luILfoCTTL8FPcWC3AQAA)

## SelectionChangedByUi

`SelectionChangedByUi` is raised only when the user picks an item from the drop-down with the mouse, touch, keyboard, or gamepad. Setting `SelectedIndex` or `SelectedObject` in code does not raise it. It is raised right after `SelectionChanged`, with the same arguments.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

```csharp
// Initialize, using the comboBox and label from above
comboBox.SelectionChangedByUi += (_, _) =>
{
    label.Text = $"Player picked: {comboBox.SelectedObject}";
};
```
