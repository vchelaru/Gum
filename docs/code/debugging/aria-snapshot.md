# Accessibility Snapshot

## Introduction

`GetAriaSnapshot` returns your live UI as an accessibility tree: each Forms control as a [WAI-ARIA](https://www.w3.org/TR/wai-aria-1.2/) role with its name and state, and each Text as text. The output is [Playwright's ARIA snapshot](https://playwright.dev/docs/aria-snapshots) format, so test tools and AI agents can read the UI by role and name instead of by pixels.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Getting a Snapshot

Call `GetAriaSnapshot` whenever you want the current tree:

```csharp
// Update
if (GumUI.Keyboard.KeyPushed(Gum.Forms.Input.Keys.F11))
{
    System.Diagnostics.Debug.WriteLine(GumUI.GetAriaSnapshot());
}
```

A screen with a few controls produces:

```yaml
- text: Options
- button "Start"
- button "Online" [disabled]
- checkbox "Music" [checked]
- textbox "Player name": Victor
- slider "Volume": "50"
- listbox:
  - option "Slot 1"
  - option "Slot 2" [selected]
```

The tree is built from the live UI on each call. It covers `Root`, then `PopupRoot` (open drop-downs) and `ModalRoot` (dialogs).

## What the Snapshot Contains

| Gum | Role | Name and state |
|---|---|---|
| `Button` | `button` | Its text; `[disabled]` |
| `ToggleButton` | `button` | `[pressed]` when checked |
| `CheckBox`, `RadioButton` | `checkbox`, `radio` | Its text; `[checked]`, `[checked=mixed]` |
| `TextBox`, `PasswordBox` | `textbox` | Named by `Placeholder`; the text is the value (never for `PasswordBox`) |
| `ComboBox` | `combobox` | The selected text is the value; `[expanded]` while open |
| `ListBox`, `ListBoxItem` | `listbox`, `option` | `[selected]` |
| `Slider`, `ProgressBar` | `slider`, `progressbar` | `Value` is the value |
| `Menu`, `MenuItem` | `menubar`, `menuitem` (an open submenu is a `menu`) | Named by `Header` |
| `TabItem`, `TabPage` | `tab` (inside a `tablist`), `tabpanel` | `[selected]` |
| `Expander` | `group` | Named by `Header`; `[expanded]` |
| `Window`, `DialogBox` | `dialog` | |
| `Tooltip`, `Image` | `tooltip`, `img` | |
| `Label`, Text | text | Adjacent text joins into one line |

A control with no text of its own is named by its `ToolTip` when that is a string. Invisible elements, scroll bars and layout-only elements (`StackPanel`, `Panel`, `ScrollViewer`, containers) are left out, and their visible children appear in their place.

## Using It From a Test

The snapshot is a valid template for Playwright's `toMatchAriaSnapshot`. In a browser build, expose it to the page and read it with `page.evaluate`; the `KniGumInCode` sample's automation bridge does this with `window.gumAutomation.ariaSnapshot()`. In a headless unit test, compare `GetAriaSnapshot()` to the expected YAML directly.

{% hint style="warning" %}
Playwright's standard clicks and key presses (`page.Mouse.ClickAsync`, `locator.ClickAsync`, `page.Keyboard.PressAsync`) work in a KNI or MonoGame browser build starting with Gum January 2027, available now if building Gum from source. In earlier versions they do nothing, because they press and release between two frames. There, hold the button or key down until Gum reports it pressed, then release it.
{% endhint %}
