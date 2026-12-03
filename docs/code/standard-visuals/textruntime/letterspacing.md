# LetterSpacing

## Introduction

{% hint style="info" %}
LetterSpacing is available in January 2027, or now if building Gum from source.
{% endhint %}

`LetterSpacing` is the number of pixels added between each pair of letters on a line, before `FontScale` is applied. Negative values tighten the text. The default is 0.

Measuring, wrapping, auto-sizing and alignment all include the spacing. Nothing is added after the last letter of a line.

On MonoGame, KNI and FNA, text drawn with the static `Text.TextRenderingMode` set to `TextRenderingMode.RenderTarget` ignores `LetterSpacing`. The default, `CharacterByCharacter`, draws the spacing.

## Example - Setting LetterSpacing

```csharp
// Initialize
var text = new TextRuntime();
text.Text = "Spaced out";
text.LetterSpacing = 4; // 4 pixels between each pair of letters
text.AddToRoot();
```
