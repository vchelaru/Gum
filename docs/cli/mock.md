# mock

```
gumcli mock <operations.json> [<element>] [--output <path>] [--keep <folder>] [--width <px>] [--height <px>] [--size <WxH>]... [--background <hex>]
```

Turns an operations file into a picture in one step. You need no project: the operations apply to a new one with the Forms controls, which is deleted afterwards.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

Save this as `ops.json`:

```json
{
  "version": 1,
  "operations": [
    { "op": "addScreen", "name": "Shop" },
    { "op": "addInstance", "element": "Shop", "name": "Buy", "type": "Controls/ButtonStandard", "anchor": "Center",
      "values": { "Text": "Buy" } }
  ]
}
```

Then run:

```
gumcli mock ops.json --output shop.png --background 1E2A38
```

To turn the mock into real UI, save its project with `--keep`:

```
gumcli mock ops.json --output shop.png --keep MyProject
```

## Options

- `<operations.json>`: Path to the operations file. See [edit](edit.md#the-operations-file).
- `<element>`: Name of the Screen or Component to draw. You can leave it out if the file adds exactly one Screen.
- `--keep`: Folder to save the project in. A folder that already has a project is refused.
- `--output`, `--width`, `--height`, `--size`, `--background`: Same as in [screenshot](screenshot.md#options).

Write the path of an image or font file in full, such as `C:/Art/Coin.png`. A relative path starts at the new project's folder.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Picture written |
| 1 | An operation could not apply or added an error, or fonts or the picture could not be made |
| 2 | Invalid operations file or options, no single Screen to draw, or the `--keep` folder already has a project |
