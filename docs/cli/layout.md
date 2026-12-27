# layout

```
gumcli layout <project.gumj> <element> [--size <WxH>]... [--zoom] [--set <Name=Value>]... [--backend <name>] [--json]
```

Prints the final position and size of every instance in a Screen or Component, and names the ones that reach outside the canvas or their parent and the texts that don't fit. It runs the same layout as [`screenshot`](screenshot.md) and draws nothing.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Options

- `<project.gumj>`: Path to the `.gumj` or `.gumx` project file
- `<element>`: Name of the Screen or Component to lay out
- `--size <WxH>`: Canvas size, such as `1280x720`. Repeat it to check several. Defaults to the project canvas size.
- `--zoom`: Lays out as [`screenshot --zoom`](screenshot.md) draws a window of the given size. Positions and sizes are in the zoomed canvas, which the first line names. Needs `--size`.
- `--set <Name=Value>`: Sets a variable or a state for this run only, such as `--set ButtonCategoryState=Pushed`. See [`screenshot`](screenshot.md).
- `--backend <name>`: `monogame` (default), `raylib` or `skia`. Text can measure slightly differently in each.
- `--json`: Output the layout as a JSON document

## Output

```
gumcli layout MyProject/MyProject.gumj Hud --size 200x100
```

```
Hud on a 200x100 canvas
                  x   y  width  height
Hud               0   0    200     100
  HealthBar    -144  24    320      48
  BossBar      hidden
  ItemSlots     -67   0    334      76
    Slot1       -67   0     76      76
Outside the canvas or its parent:
  HealthBar: 144 past the left of the canvas
  ItemSlots: 67 past the left, 67 past the right of the canvas
  Slot1: 67 past the left of the canvas
Texts that don't fit:
  HealthBar.NameText: "Drachenschuppenschulterpanzer" is broken, needs a width of 503, has 500
  Quest: "back" is cut off, shows 2 of 3 lines, needs a height of 63 or a width of 415 for one line
  Bubble.Words: 58.5 past the top, 58.5 past the bottom of its box, out of "Bubble", needs a height of 147
  Hint: 24 past the bottom of its box, over "OkButton", needs a height of 42
  Note: 21 past the bottom of its box, into free room, needs a height of 63
  Sign.Label: 40 past the right of "Sign", which needs a width of 200
(A spill no larger than the empty space of a text's line is not listed.)
```

Positions are in pixels from the canvas's top left corner. A rotated instance shows the box around it, and a `Polygon` the box around its points. Being outside is not an error, because it can be intended, so the exit code stays `0`.

A text is listed when:

- A word continues on the next line.
- Its height or `MaxNumberOfLines` cuts off its end.
- It is drawn past its own box. The line says where it goes: out of its parent, off the canvas, or over another instance in the same parent. `into free room` means it covers nothing, which can be intended.
- It is larger than its parent. This finds a text whose box grows with it, such as in a speech bubble that doesn't grow. When the parent grows too, such as a stack in a list row, the line names the first parent further up that doesn't.

Texts inside component instances are included, such as `HealthBar.NameText`.

These are not listed, with `--json` either:

- A text that only wraps between words.
- A line that passes its box by no more than the empty space at its bottom, which is common for a label in a low box.
- A text that is smaller than its parent and was placed outside it.
- A text in a growing parent inside one that clips, because it scrolls.
- What a player types in a `TextBox` or `PasswordBox`, because it scrolls.

No line says that a text is over a `Polygon`, because the box around its points can have empty corners.

With `--json`, `layouts` has one entry per size. Each instance has `name`, `type`, `parent`, `visible` and, when visible, `x`, `y`, `width` and `height`. `outsideCanvas` and `outsideParent` are there only when it reaches outside, with the distance past each edge. `parent` is `null` for an instance directly in the element. `textProblems` lists the texts that don't fit, with `problem` as `brokenWord`, `cutOff`, `spillsOut` or `largerThanParent`. The last two have `outsideBox`, `outsideParent` and `outsideCanvas` when the text is past those edges, `over` with the covered instances, `inFreeRoom`, and `neededWidth` or `neededHeight`: what the box needs, or for `largerThanParent` the parent. With `--zoom`, `window` has the given size.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Layout printed |
| 1 | The element does not exist, or a `--set` cannot be applied |
| 2 | Project file not found, `--size`, `--set` or `--backend` is not valid, or `--zoom` has no `--size` |
