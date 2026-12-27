# TabControl

## Introduction

TabControl shows a strip of tab headers and the page of the selected tab. It inherits from [ItemsControl](itemscontrol.md). Each entry in `Items` creates one `TabItem` header in the strip and one `TabPage` in the content area, paired by position.

TabControl is a `ScrollViewer` through `ItemsControl`, but it never scrolls and its scroll members do nothing, so exclude it from `is ScrollViewer` checks.

## Code Example: Adding Tabs

`AddTab` adds a tab with a header and the content shown when the tab is selected. Adding tabs does not select one, so the example sets `SelectedIndex`.

```csharp
// Initialize
var tabControl = new TabControl();
tabControl.AddToRoot();
tabControl.X = 50;
tabControl.Y = 50;
tabControl.Width = 400;
tabControl.Height = 200;

var playButton = new Button();
playButton.Text = "Play";
tabControl.AddTab("Game", playButton);

var volumeLabel = new Label();
volumeLabel.Text = "Volume";
tabControl.AddTab("Audio", volumeLabel);

tabControl.SelectedIndex = 0;
```

`AddTab` returns the new `TabItem`. Content can be a Forms control, a `GraphicalUiElement`, or a `TabPage`. When the TabControl has a `VisualTemplate` or `FrameworkElementTemplate`, `AddTab` builds the header from it.

## Items

`Items` is the only collection to edit. `TabItems` and `Pages` are read-only views of the tabs and pages that `Items` created.

An object added to `Items` makes a tab whose header shows the object's `ToString()`, unless the header's text is bound. `VisualTemplate` changes the header and `ContentTemplate` creates the page content. Both receive the item, which also becomes the `BindingContext` of the page.

```csharp
using Gum.Forms;
```

```csharp
// Initialize
var tabControl = new TabControl();
tabControl.AddToRoot();
tabControl.ContentTemplate = new VisualTemplate(item =>
{
    var label = new Label();
    label.Text = "Page for " + item;
    return label.Visual;
});

tabControl.Items.Add("Inventory");
tabControl.Items.Add("Map");
tabControl.SelectedIndex = 0;
```

As with [ListBox](listbox.md), assigning a bound collection to `Items` replaces tabs that were authored in the Gum tool.

Setting `TabItem.Header` in code, or passing a header to `AddTab`, translates the string when a `LocalizationService` is active. A header made from an item in `Items` is not translated. See [Localization](../localization.md).

## Selection

`SelectedIndex` and `SelectedObject` read and set the selected tab. A TabControl authored in the Gum tool with no `SelectedIndex` set selects the first tab. Tabs added from code start unselected, so `SelectedIndex` is `-1` until you set it. `SelectedIndex` is also `-1` when no tab is selected, and an out-of-range value is ignored. Removing the selected tab leaves nothing selected. `SelectionChanged` is raised whenever the selection changes, including when the user clicks a tab. A tab is selected when pressed, so moving off it before releasing does not cancel the selection.

```csharp
// Initialize, using the tabControl from above
var statusLabel = new Label();
statusLabel.AddToRoot();
statusLabel.Y = 300;

tabControl.SelectionChanged += (_, args) =>
{
    statusLabel.Text = "Selected tab " + tabControl.SelectedIndex;
};
```

`SelectionChangedByUi` is raised only when the user changes the tab by pressing or tapping it, with the keyboard, or with the gamepad. Setting `SelectedIndex` or `SelectedObject` in code does not raise it. It is raised right after `SelectionChanged`, with the same arguments.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

```csharp
// Initialize, using the tabControl and statusLabel from above
tabControl.SelectionChangedByUi += (_, _) =>
{
    statusLabel.Text = "Player picked tab " + tabControl.SelectedIndex;
};
```

### Deselecting the Selected Tab

`SelectedTabTogglesOff` allows deselecting the selected tab by clicking it again (or pressing confirm on it). It is `false` by default. Deselecting leaves `SelectedIndex` at `-1` and raises `SelectionChanged`. Setting `SelectedIndex` to `-1` in code works either way.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

```csharp
// Initialize, using the tabControl from above
tabControl.SelectedTabTogglesOff = true;
```

## Tabs Without Pages

`IsTabStripOnly` shows only the tabs, for a game that shows its own content for the selected tab, such as category tabs over one inventory list. When it is `true`, the TabControl creates no pages, draws no page area, and is only as tall as its tabs. Selection, `SelectionChanged`, and keyboard and gamepad tab switching work as usual, and moving focus down from the tabs goes to the next control instead of into a page. Setting it back to `false` creates the pages again from each tab's content.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

```csharp
// Initialize
var tabControl = new TabControl();
tabControl.AddToRoot();
tabControl.Width = 320;
tabControl.IsTabStripOnly = true;
tabControl.AddTab("Weapons");
tabControl.AddTab("Armor");
tabControl.AddTab("Items");

var categoryLabel = new Label();
categoryLabel.AddToRoot();
categoryLabel.Y = 40;

tabControl.SelectionChanged += (_, _) =>
{
    categoryLabel.Text = "Showing " + tabControl.TabItems[tabControl.SelectedIndex].Header;
};
tabControl.SelectedIndex = 0;
```

<figure><img src="../../.gitbook/assets/04_13 04 47.png" alt=""><figcaption><p>TabControl with IsTabStripOnly set, above a control the game fills</p></figcaption></figure>

## Keyboard and Gamepad

A focused TabControl selects the previous or next enabled tab with the left and right arrow keys, the gamepad DPad, or the left stick. Selection stops at the first and last tab unless `WrapsSelection` is `true`. For setup and the keys and buttons each device uses, see [Keyboard Support](../events-and-interactivity/keyboard-support.md) and [Gamepad Support](../events-and-interactivity/gamepad-support.md).

While the TabControl has focus, its selected tab shows its focused state. Down or the A button moves focus to the first control in the selected page, and Up from the top control of the page moves focus back to the tabs. Inside a page, the DPad belongs to the page's controls, so a focused `Slider` still uses left and right for its value.

The LB and RB buttons, Ctrl+Tab, and Ctrl+Shift+Tab switch tabs while the TabControl or any control in its pages has focus. When focus was in the page, it moves to the first control of the new page, or to the tabs if that page has nothing to focus.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

```csharp
// Initialize, using the tabControl from above
// Use the triggers instead of LB and RB. Setting either to null turns it off.
tabControl.PreviousTabGamepadButton = Gum.Input.GamepadButton.LeftTrigger;
tabControl.NextTabGamepadButton = Gum.Input.GamepadButton.RightTrigger;

// Pressing right on the last tab selects the first tab.
tabControl.WrapsSelection = true;

// Never stop on the tabs: focus stays in the pages, and LB and RB switch tabs.
tabControl.IsTabStripFocusable = false;
```

## Styling

TabControl, TabItem, and TabPage are styled by your theme, and the themes that ship with Gum style all three. To build tabs and pages in the Gum tool, see [TabControl](../../gum-tool/forms-controls/tabcontrol.md).
