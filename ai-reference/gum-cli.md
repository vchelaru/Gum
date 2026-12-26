# Gum CLI Reference

`gumcli` is a cross-platform .NET command-line tool for creating, editing, validating, and generating code for Gum UI projects — no GUI required. Use it in CI pipelines, build scripts, or editor integrations. Every command that takes a project accepts a `.gumj` (JSON, what `gumcli new` creates) or `.gumx` (XML) project file. `gumcli --help` lists every command, and `gumcli <command> --help` its options.

## Commands

| Command | Syntax | Purpose |
|---------|--------|---------|
| `new` | `gumcli new <path> [--template forms\|empty] [--theme <name>] [--platform <name>] [--canvas WxH] [--demo]` | Create a new Gum project. `forms` (default) includes all Forms UI controls; `empty` is a minimal blank project. `--platform` creates a runnable game project with the Gum project inside it. |
| `describe` | `gumcli describe <project.gumj> [<element>] [--instance <name>] [--state <category/state>] [--short] [--json]` | List the variables `edit` can set (names, types, allowed values, current values) plus the element's states, categories, base type, behaviors and instances. `--state` lists what one state sets, `--short` only what the element itself sets, and a behavior name what a component needs to have it. Without an element, list the project's elements. |
| `edit` | `gumcli edit <project.gumj> <ops.json> [--json]` | Apply an operations file (add screens, components, instances, states; set variables; rename; remove) through the Gum tool's own code. Nothing is saved if an operation fails or adds an error. `gumcli edit --help` has a complete example file and explains the units, and `gumcli edit --schema --json` prints the operations format. Prefer this over writing element files by hand. |
| `check` | `gumcli check <project.gumj> [--json]` | Validate all element files that belong to the project. Outputs human-readable text or JSON. Run this after writing or editing any element file. |
| `codegen` | `gumcli codegen <project.gumj> [--element <name>...] [--prune]` | Generate C# code for screens and components. Requires `ProjectCodeSettings.codsj` to exist (or be auto-detectable). |
| `codegen-init` | `gumcli codegen-init <project.gumj> [--force] [--csproj <path>]` | Auto-detect the `.csproj`, derive namespace and output library, and write `ProjectCodeSettings.codsj`. Use `--csproj` when the Gum project is not inside the game project directory. |
| `screenshot` | `gumcli screenshot <project.gumj> <element> [--output <file.png>] [--size <WxH>]... [--zoom]` | Render a Screen or Component to a PNG. Repeat `--size` for one PNG per size; `--zoom` scales the UI to the size as `GumUI.EnableZoomToWindow()` does. |
| `layout` | `gumcli layout <project.gumj> <element> [--size <WxH>]... [--zoom] [--set <Name=Value>]... [--json]` | Print the final position and size of each instance, and name the ones that reach outside the canvas or their parent and the texts that don't fit. |
| `svg` | `gumcli svg <project.gumj> <element> [--output <file.svg>]` | Render a Screen or Component to an SVG. |
| `fonts` | `gumcli fonts <project.gumj>` | Generate missing bitmap font files (`.fnt` + `.png`). |
| `pack` | `gumcli pack <project.gumj> [-o <file.gumpkg>]` | Bundle a project into a single `.gumpkg` file. |

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Success |
| 1 | Errors found or code generation blocked by validation errors |
| 2 | Load failure or bad arguments |

## Codegen Flow

Before running `codegen`, run `codegen-init` once to create `ProjectCodeSettings.codsj`. This file records the output path, namespace, and target library for generated code.

- `codegen-init` walks up the directory tree from the project file to find the nearest `.csproj`. Use `--csproj <path>` to specify it explicitly when the Gum project is stored outside the game project.
- `ProjectCodeSettings.codsj` is written next to the project file. It stores the code project root, namespace, and output library (e.g. MonoGame).
- `codegen-init` exits with code 2 if `ProjectCodeSettings.codsj` already exists and `--force` is not passed.
- `codegen` will attempt auto-detection if `ProjectCodeSettings.codsj` is missing, and will write it before continuing. Exit code 2 only if auto-detection also fails.
- Only Screens and Components generate code; Standard Elements are intentionally excluded.
- Validation errors block code generation for the affected element. Warnings print to stderr but do not block.
- Use `--element <name>` to generate code for specific elements only.

## Font Naming Convention

Bitmap fonts follow the pattern `Font<size><name>.fnt` and `Font<size><name>_0.png`. For example, a Text element using `Font=Arial` at `FontSize=18` requires `Font18Arial.fnt` and `Font18Arial_0.png`.

Never create `.fnt` files manually. Run `gumcli fonts <project.gumj>` to generate all missing font files for the project.

## Validating AI-Written Files

Make changes with `gumcli edit` where possible. After an AI agent writes or modifies any element file by hand, always run:

```
gumcli check <project.gumj>
```

This catches issues like wrong element names that the loader silently ignores, invalid variable references, and missing base types. See `gum-xml-format.md` for common pitfalls in AI-generated Gum XML.
