# GetCharacterIndexAtPosition

## Introduction

The `GetCharacterIndexAtPosition` method returns the character index at a position.

The last argument is a `TextHitMode`:

* `TextHitMode.CharacterUnderPoint` - returns the character drawn under the position, or `-1` if there is none. A space counts as a character, and so does the blank area above or below a letter within its line. The `...` that ends cut-off text returns `-1`.
* `TextHitMode.NearestCaretPosition` - returns the nearest gap between characters, which is where a caret goes. The result is between `0` and the length of the text, so it can be one past the last character. Leaving out the argument does the same.

The returned index is the index into a string obtained by combining all strings in `WrappedText`, so additional logic is needed to find the character if the text is not all displayed in one line.

Every backend counts a CRLF line break as one character, so `WrappedText` never contains the `\r`. If your own string uses CRLF line breaks, the index drifts by one character per line break when mapped back into it.

This method can also be used on text which includes BBCode, returning an index after BBCode has been removed.

The position is in the same units the text is drawn in, so the method accounts for `FontScale`.

To find which BBCode tag is under that index, pass it to `GetTagAtIndex`. See [Combining With GetTagAtIndex](#combining-with-gettagatindex).

## Code Example: Printing Character at Position

The following code shows how to use the Gum cursor to hover over a TextRuntime and display the character under the cursor.

```csharp
// Class scope
TextRuntime textRuntime;

// Initialize
textRuntime = new TextRuntime();
textRuntime.AddToRoot();

textRuntime.Text = 
    "I am a text runtime which should line wrap because my " +
    "width is set to an absolute 200 units";

textRuntime.Width = 200;
textRuntime.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

textRuntime.Anchor(Anchor.Center);

textRuntime.HorizontalAlignment = HorizontalAlignment.Left;
textRuntime.VerticalAlignment = VerticalAlignment.Top;

// Update
GumUI.Update(gameTime);

var cursor = GumUI.Cursor;
var x = cursor.XRespectingGumZoomAndBounds();
var y = cursor.YRespectingGumZoomAndBounds();

if(textRuntime.HasCursorOver(GumUI.Cursor))
{
    var innerText = (RenderingLibrary.Graphics.Text)textRuntime.RenderableComponent;

    int characterIndex = innerText.GetCharacterIndexAtPosition(x, y, TextHitMode.CharacterUnderPoint);

    if(characterIndex != -1)
    {
        int indexLeft = characterIndex;

        // We need to loop through the wrapped text to see which line we're on:
        foreach(var line in textRuntime.WrappedText)
        {
            if(line.Length > indexLeft)
            {
                Debug.WriteLine($"At character {characterIndex}");
                Debug.WriteLine($"Character is {line[indexLeft]}");
                break;
            }
            else
            {
                indexLeft -= line.Length;
            }
        }
    }
}
```

<figure><img src="../../../.gitbook/assets/25_07 13 42.gif" alt=""><figcaption><p>Cursor hovering over characters, and the character is printed out to the debug window</p></figcaption></figure>

## Combining With GetTagAtIndex

`TextRuntime.GetTagAtIndex(tagName, index)` returns the BBCode tag with the given name that contains a character index, or `null` if there is none. It uses the same index `GetCharacterIndexAtPosition` returns, so the two combine to find the tag under the cursor. This is how a [Link tag](bbcode.md#links) becomes clickable:

```csharp
// Update
var cursor = GumUI.Cursor;
if (textRuntime.HasCursorOver(cursor))
{
    int index = textRuntime.GetCharacterIndexAtPosition(
        cursor.XRespectingGumZoomAndBounds(),
        cursor.YRespectingGumZoomAndBounds(),
        TextHitMode.CharacterUnderPoint);

    TextTagSpan? link = textRuntime.GetTagAtIndex("Link", index);
    if (link != null)
    {
        // link.Value.Argument is the id, such as "shop" for [Link=shop]
    }
}
```
