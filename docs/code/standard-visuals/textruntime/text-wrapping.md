# Text Wrapping

## Introduction

`TextRuntime` does not automatically wraps its displayed text, but line wrapping can be enabled by changing the `WidthUnits`.&#x20;

{% hint style="info" %}
Text wrapping behavior changed in the 2025 May 28 release. Previously, TextRuntime instances had WidthUnits set to Absolute, resulting in the text wrapping. This behavior was confusing for new users, so it has been changed. For more information, see [2025 May 28 release notes page](../../../gum-tool/upgrading/migrating-2025-april-27-to-may-28.md).
{% endhint %}

Text wrapping is determined based on the `Text` property and the size that is given to render the text based on the TextRuntime's `Width` and `WidthUnits`.

Text wrapping will not occur if the `TextRuntime`'s `WidthUnits` are set to `RelativeToChildren` (default behavior) since the instance automatically resizes itself to fit all letters. Otherwise, text wrapping may occur if the `Text` value is long enough.

For a more detailed discussion of WidthUnits see the [WidthUnits page](../../../gum-tool/gum-elements/general-properties/width-units.md).

## Code Example

The following code creates a Text instance which wraps its text. Since its `Width` is set to 100 absolute, the wrapped text must fit inside the `TextRuntime`'s absolute width.

```csharp
// Initialize
var text = new TextRuntime();
text.Text = "This text is long enough that it should wrap to multiple lines";
text.Width = 100;
text.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
mainPanel.AddChild(text);
```

<figure><img src="../../../.gitbook/assets/30_05 32 30.png" alt=""><figcaption><p>Text wrapping within the bounds of a TextRuntime</p></figcaption></figure>

TextRuntime treats its internal letters as children. If WidthUnits is changed to RelativeToChildren then the text no longer wraps since the TextRuntime sizes itself to contain all letters horizontally as shown in the following code block:

```csharp
// Initialize
var text = new TextRuntime();
text.Text = "This text is long, but it should no longer wrap because WidthUnits=RelativeToChildren";
text.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
// Width no longer affects wrapping, but it may still be needed to add padding
// if anything else depends on the Text instance's width
mainPanel.AddChild(text);
```

<figure><img src="../../../.gitbook/assets/30_05 36 27.png" alt=""><figcaption><p>Long text without wrapping</p></figcaption></figure>

## Where Lines Break

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

Gum breaks lines where the Unicode line breaking rules (Unicode 3.0) allow a break:

* After a space, or after a run of spaces as a whole. A space never starts a line.
* After a hyphen (`-`), a tab, `|`, an en dash (`–`), and before and after an em dash (`—`).
* After `/`, `!`, `?`, `,` and `)` when a letter follows, but not inside a number such as `1/2` or `1,000`.
* Between Chinese and Japanese characters, so text without spaces wraps too. A line never starts with a small kana or with `。`.
* After a zero-width space (U+200B).
* Always after a newline, and after U+2028, U+2029, a form feed or a lone `\r`.

A line never breaks before `!`, `?`, `,`, `.` or `)`, even after a space.

If a hyphenated word doesn't fit on a line, the line ends after the hyphen and the rest of the word starts the next line. For example, `Self-delivering items` in a text too narrow for `Self-delivering` wraps as:

```
Self-
delivering
items
```

The hyphen stays at the end of the first line. Breaking at a hyphen is tried before a word is broken mid-word.

A line never breaks after a hyphen followed by a digit, such as `-5`.

To keep a hyphenated word on one line, write it with a non-breaking hyphen (U+2011, `‑` in C#) instead of `-`. U+2011 is outside the default bitmap font character range, so add `8209` to the font's ranges (see [Character Ranges](../../../gum-tool/fonts.md#character-ranges)).

```csharp
text.Text = "Self‑delivering items";
```

## Text.IsMidWordLineBreakEnabled (XNA-likes only)

XNA-like environments (MonoGame, FNA, KNI, and FlatRedBall) control whether line wrapping takes place mid-word, or only at spaces and hyphens. By default a word too long to fit on one line is broken mid-word; setting the value to `false` wraps only at spaces and hyphens. For example, the following code shows a TextRuntime instance breaking apart a word when wrapping.

```csharp
// Initialize
var text = new TextRuntime();
// Set this value before changing width-related properties.
// This is a global value, so it is used by all TextRuntime
// instances:
RenderingLibrary.Graphics.Text.IsMidWordLineBreakEnabled = true;
text.Width = 100;
text.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
text.Text = "abcdefghijklmnopqrstuvwxyz";
stackPanel.AddChild(text);
```

<figure><img src="../../../.gitbook/assets/22_14 00 30.png" alt=""><figcaption><p>Text wrapping mid-word </p></figcaption></figure>

## Bulleted Lists with Hanging Indents

`TextRuntime` has no indent setting, so a bulleted list where wrapped lines start under the first word is built from layout. Each item is a row that stacks a fixed-width bullet next to a `TextRuntime` filling the rest of the row, and the rows stack vertically.

```csharp
// Initialize
string[] items =
{
    "Short item",
    "A longer item that wraps onto more lines, which line up under the first word",
    "Another short item",
};

var list = new ContainerRuntime();
list.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
list.StackSpacing = 4;
list.Width = 300;
list.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
list.Height = 0;
list.AddToRoot();

foreach (var item in items)
{
    var row = new ContainerRuntime();
    row.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
    row.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
    row.Width = 0;
    row.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
    row.Height = 0;
    list.AddChild(row);

    var bullet = new TextRuntime();
    bullet.Text = "-";
    bullet.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
    bullet.Width = 20;
    row.AddChild(bullet);

    var text = new TextRuntime();
    text.Text = item;
    // Fills the rest of the row, so wrapped lines start under the first word
    text.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
    text.Width = -20;
    row.AddChild(text);
}
```

<figure><img src="../../../.gitbook/assets/07_07 11 01.png" alt=""><figcaption><p>Wrapped lines line up under the first word of each item</p></figcaption></figure>

The bullet can also be a `SpriteRuntime` with the same width. A `•` bullet draws only if the font has that character, which [Automatic Glyph Growth](../../files-and-fonts/font-automatic-growth.md) adds at runtime.
