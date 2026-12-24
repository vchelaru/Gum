# check

```
gumcli check <project.gumj> [--json] [--warn-missing-textures]
```

Loads a Gum project and reports all errors, including malformed XML in element files, missing referenced files, and semantic errors such as invalid base types and missing behavior instances. Code files left behind by deleted elements are reported as `GUM0005` warnings (see [Orphaned Code Files](../gum-tool/code-tab/orphaned-code-files.md)).

## Options

- `<project.gumj>` — Path to the `.gumj` or `.gumx` project file. An element file (such as `.gucj` or `.gusx`) is rejected with exit code 2 and a message naming the project file.
- `--json` — Output errors as a JSON array instead of human-readable text
- `--warn-missing-textures` — Also warn about visible Sprites and NineSlices with no `Source File` ([GUM0050](../gum-tool/project-files/README.md#visible-sprite-or-nineslice-with-no-texture-gum0050)). Off by default, since textures are often assigned in code.

## Examples

```
gumcli check MyProject/MyProject.gumj
gumcli check MyProject/MyProject.gumj --json
```

## Output

**No errors (human-readable):**

```
No errors found.
```

**Only warnings (human-readable):**

```
warning: SliderComponent: SliderComponent references "Textures/Thumb.png", which was not found on disk.

No errors found. 1 warning(s) found.
```

**Errors found (human-readable):**

```
error: ButtonComponent: ButtonComponent has a base type of ButtonBase which does not exist
warning: SliderComponent: SliderComponent references "Textures/Thumb.png", which was not found on disk.

1 error(s), 1 warning(s) found.
```

Each line follows the format: `<severity>: <element>: <message>`

**JSON output:**

```json
[
  {
    "element": "ButtonComponent",
    "message": "ButtonComponent has a base type of ButtonBase which does not exist",
    "severity": "Error",
    "code": "GUM0030",
    "details": null
  },
  {
    "element": "SliderComponent",
    "message": "SliderComponent references \"Textures/Thumb.png\", which was not found on disk.",
    "severity": "Warning",
    "code": "GUM0006",
    "details": {
      "referencedFrom": "SliderComponent",
      "referencedPath": "Textures/Thumb.png"
    }
  }
]
```

`code` is the error's stable code, such as `GUM0006`. `details` holds the values the error is about, with fields that depend on the code, or `null` when the code has none. Match on `code` and `details` rather than `message` in scripts, because message wording can change between releases.

If one of the checks itself fails, `check` reports [GUM0056](../gum-tool/project-files/README.md#check-that-failed-gum0056) as an error, prints the full exception to stderr, and still runs the other checks.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | No errors found |
| 1 | One or more errors found |
| 2 | Project file could not be loaded |

{% hint style="info" %}
Warnings are included in the output but do not cause a non-zero exit code. Only items with severity `Error` result in exit code 1.
{% endhint %}
