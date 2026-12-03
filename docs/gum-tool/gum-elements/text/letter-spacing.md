# Letter Spacing

## Introduction

{% hint style="info" %}
Letter Spacing is available in January 2027, or now if building Gum from source.
{% endhint %}

`Letter Spacing` adds pixels between each pair of letters on a line. Positive values spread the letters apart and negative values pull them together. The default value is 0.

<figure><img src="../../../.gitbook/assets/02_19 43 23.png" alt=""><figcaption><p>A <code>Letter Spacing</code> of 6 spreads the letters apart</p></figcaption></figure>

Gum adds the spacing on top of the font's own kerning, and multiplies it by `Font Scale`. Nothing is added after the last letter of a line, so the text's width and its alignment follow the letters you see.
