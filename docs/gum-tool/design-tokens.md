# Design Tokens

## Introduction

A design token file (`.tokens.json`) holds named colors, sizes and fonts in the [DTCG](https://www.designtokens.org/) format, so one file can style Gum and other tools that read the format.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Using a Token

The screenshots on this page use the sample file [Brand.tokens.json](../.gitbook/assets/Brand.tokens.json). Download it to follow along.

<details>

<summary>Brand.tokens.json</summary>

```json
{
  "color": {
    "$type": "color",
    "primary": {
      "$value": { "colorSpace": "srgb", "components": [0.2, 0.4, 1], "hex": "#3366ff" },
      "$description": "Main brand color"
    },
    "danger": {
      "$value": { "colorSpace": "srgb", "components": [0.878, 0.188, 0.188], "hex": "#e03030" }
    },
    "white": {
      "$value": { "colorSpace": "srgb", "components": [1, 1, 1], "hex": "#ffffff" }
    },
    "black": {
      "$value": { "colorSpace": "srgb", "components": [0, 0, 0], "hex": "#000000" }
    },
    "overlay": {
      "$value": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.5, "hex": "#000000" },
      "$description": "Half-transparent black behind popups"
    }
  },
  "spacing": {
    "$type": "dimension",
    "md": {
      "$value": { "value": 16, "unit": "px" },
      "$description": "Medium gap"
    },
    "lg": {
      "$value": { "value": 24, "unit": "px" }
    }
  },
  "size": {
    "body": {
      "$type": "number",
      "$value": 18
    }
  },
  "type": {
    "body": {
      "$type": "typography",
      "$value": {
        "fontFamily": ["Arial", "sans-serif"],
        "fontSize": { "value": 18, "unit": "px" },
        "fontWeight": 400,
        "letterSpacing": { "value": 0, "unit": "px" },
        "lineHeight": 1.2
      },
      "$description": "Body text"
    }
  }
}
```

</details>

To set a variable from a token:

1. Put a `.tokens.json` file, such as the sample above, in the project folder or one of its subfolders.
2. Hover a row in the **Variables** tab. A token chip appears at the left of the row if a token file has a token that fits the variable.

    <figure><img src="../.gitbook/assets/08_05 57 00.png" alt=""><figcaption><p>Token chip on the hovered Font Size row</p></figcaption></figure>

3. Click the chip to open the token menu.
4. Pick a token. The menu lists tokens by path, with each value and a swatch for colors. Hovering a token shows its `$description`.

    <figure><img src="../.gitbook/assets/08_05 57 10.png" alt=""><figcaption><p>Token menu for the Color row</p></figcaption></figure>

{% hint style="info" %}
A project older than `.gumx` version 12 shows no token chip until it is upgraded. See [Upgrading File (GUMX) Version](upgrading/upgrading-file-gumx-version.md#version-12).
{% endhint %}

The variable now takes the token's value and becomes read-only, and its **Set by** caption names the token.

<figure><img src="../.gitbook/assets/08_05 57 20.png" alt=""><figcaption><p>Alpha and Color set by a color token</p></figcaption></figure>

The rest of the token menu:

* **No token** removes the row's token binding.
* **Used in this element** lists tokens other rows of this element already use.
* **Open \<file> in Editor** opens the token file in your system's default app for that file type.

Typing `{` in the **Variable References** box lists the project's token files, and typing `{Alias:` lists that file's tokens, with the ones that fit the variable first. With several instances selected, picking a token from the chip binds all of them at once.

## Saving a Value as a Token

To turn a value you already set into a token:

1. Right-click a row that takes tokens, such as **Color**, **X** or **Font**, and pick **Save as Token...**. The chip menu has the same item when the chip shows. A row already bound to a token does not offer it.
2. Type the token's name, such as `primary`, and click OK. The token goes in its type's top-level group, so a color named `primary` is saved as `colors.primary`. A name the group already has is refused.

    <figure><img src="../.gitbook/assets/save-color-as-token-menu.png" alt=""><figcaption><p>Save as Token on the Color row's right-click menu</p></figcaption></figure>

The token's type follows the row: `color` in the `colors` group, `number` in `numbers` for every number row whatever its unit, `string` in `strings` for text rows such as **Font**, and `boolean` in `booleans` for check box rows such as **Is Bold**. Gum creates a missing group with its `$type`, so the tokens in it carry no `$type` of their own. A token saved into an existing group with no `$type` or another type gets its own `$type`.

A color is saved as a hex string, with two more digits for alpha when the color is partly transparent:

```json
{
  "colors": {
    "$type": "color",
    "primary": { "$value": "#2255ff" },
    "overlay": { "$value": "#2255ff80" }
  }
}
```

Gum adds the token to the project's first token file and binds the row to it. A project with no token file gets a new `Design.tokens.json` beside the `.gumx`, listed under the alias `Design`. Undo removes the binding and the token. If the token file was edited outside Gum since, undo keeps the file as it is.

### Saving a Text Style

To save a Text's `Font`, `FontSize`, `IsBold`, `LetterSpacing` and `LineHeightMultiplier` as one `typography` token:

1. Right-click the **Font** row and pick **Save Text Style as Token...**. The Font row's chip menu has the same item.
2. Type the token's name, such as `body`, and click OK. Gum saves it as `typography.body`.

    <figure><img src="../.gitbook/assets/save-text-style-as-token-menu.png" alt=""><figcaption><p>Save Text Style as Token on the Font row's right-click menu</p></figcaption></figure>

Gum writes `FontSize` and `LetterSpacing` in pixels, `IsBold` as font weight 700 (or 400 when not bold), and `LineHeightMultiplier` as the line height. The element gets a `Typography = {Design:typography.body}` row, which sets all five variables. A font file in `Font` is saved as the token's font family. The item does not show when **Use Custom Font** is checked, when the Text already has a `Typography =` token row, or when its Font row is bound to a token.

## Token Types

Each token type sets these variables:

* `color` sets `Red`, `Green`, `Blue` and `Alpha` through a `Color =` row, or a prefixed row such as `DropshadowColor =`.
* `dimension` sets the number of pixels, whatever units the variable uses. A `rem` value is multiplied by the rem base.
* `number`, `string` and `boolean` set their value.
* `fontFamily` sets the first font in its list.
* `fontWeight` sets `IsBold`, which is true at 600 and above.
* `typography` sets `Font`, `FontSize`, `IsBold`, `LetterSpacing` and `LineHeightMultiplier` through a `Typography =` row.

The older string forms written by Tokens Studio, such as `"#ff0000"` and `"16px"`, work too.

Some values change on the way in, with no warning: a color outside sRGB is clipped, a font list keeps only its first font, a font weight becomes bold or not bold, and a number set on a whole-number variable is rounded.

## Typing Token Rows

Picking a token writes a [variable reference](gum-elements/general-properties/variable-references.md) row into the element's **Variable References**, such as `Color = {Brand:color.primary}`. `Brand` is the token file's alias and `color.primary` is the token's path in that file. A token row can also be typed by hand, including as part of an expression:

```csharp
Color = {Brand:color.primary}
Width = {Brand:spacing.md} * 2 + 10
Typography = {Brand:type.body}
```

## Composite Rows and Single Variables

A row that names one variable wins over a `Color =` or `Typography =` row that also sets it, whatever their order. These rows set `Red`, `Green` and `Blue` from the token and `Alpha` to 128:

```csharp
Alpha = 128
Color = {Brand:color.primary}
```

The **Set by** captions, the token menu's check mark and **No token** all follow the row that wins. Two rows that name the same variable are reported as [GUM0052](gum-elements/general-properties/variable-references.md#rows-that-set-the-same-variable-gum0052).

## Token Files in the .gumx

Picking or typing a token from a file in the project folder adds the file to the `.gumx` in the same undo step. The alias is the file name without `.tokens.json`, so `Brand.tokens.json` gets the alias `Brand`.

Editing the `.gumx` by hand is optional, and only needed for a token file outside the project folder, a different alias, or a different rem base. Each entry gives the alias and the path relative to the `.gumx`:

```xml
<DesignTokenFiles>
  <DesignTokenFileReference Alias="Brand" Path="../Shared/Brand.tokens.json" />
</DesignTokenFiles>
<DesignTokenRemBase>16</DesignTokenRemBase>
```

`DesignTokenRemBase` sets how many pixels one `rem` is. It is 16 when the `.gumx` leaves it out.

## When Values Update

Gum saves each token's value into the project like any other variable reference value. Gum reads the token files again and saves new values:

* when a project loads, in the Gum tool or in a `gumcli` command that loads and saves the project
* when a listed token file changes while Gum is open. This change can be undone in one step.

A game that loads the `.gumx` reads the listed token files itself, relative to the `.gumx`, so it shows a token file edit without saving the project in Gum. The game needs the `Gum.DesignTokens` NuGet package for this. A game without it stops when it loads a project that lists token files, with a message naming the package to add. When a token file is missing or cannot be read, the game uses the values Gum saved. With hot reload on, the game applies a token file edit while it runs.

A row that mixes a token with other math, such as `Width = {Brand:spacing.md} * 2`, needs the Gum.Expressions package in the game. Without it, the game uses the value Gum saved for that row.

{% hint style="info" %}
Games read token files in January 2027 and later, or now if building Gum from source. Before that, a game uses the values Gum saved.

The `Gum.DesignTokens` package is available in January 2027, or now if building Gum from source.
{% endhint %}

## Errors

### Design Token With No Value (GUM0051)

Gum reports a **GUM0051** warning in the **Errors** tab and in `gumcli check` when a token row gives no value. The variable keeps its current value. To fix it, correct the alias or path in the row, list the file in the `.gumx`, or fix the token file.

### Token File With a Problem (GUM0053)

Gum reports a **GUM0053** warning in the **Errors** tab and in `gumcli check` when a token file the `.gumx` lists is missing, does not parse, or has a token in error, such as an alias to a token the file no longer has. Click **Show in Tokens tab** to open the file at the problem, then fix the token or the file.

## Importing Elements That Use Tokens

[Importing elements](importing-elements.md) from another project adds the token files their rows read to this project's `.gumx`. The entry points at the source project's token file instead of copying it, so the imported elements keep following the shared file. An alias this project already uses for a different file is not changed; the import lists it as skipped.
