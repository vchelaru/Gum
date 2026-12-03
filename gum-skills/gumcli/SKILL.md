---
name: gumcli
description: Driving the gumcli command-line tool to scaffold, edit, describe, generate code, validate, and screenshot a Gum project (.gumj or .gumx). Triggers: gumcli, gumcli edit, gumcli describe, codegen, gumcli check, screenshot, svg, verifying generated UI, edit-validate-verify loop.
---

# gumcli

`gumcli` is a cross-platform .NET tool for working with Gum projects **without**
the editor. It is the primary way an AI assistant acts on a Gum project and
verifies its own work: machine-readable output on stdout, meaningful exit codes,
fully headless. Full reference: <https://docs.flatredball.com/gum/cli>.

Every command takes a `.gumj` (JSON, what `gumcli new` creates) or `.gumx` (XML)
project file.

## Install

```
dotnet tool install -g GumCli
```

## The edit → validate → verify loop

After **any** change to a Gum project, run this loop. Skipping validation is the
most common way agent-authored UI breaks silently.

### 1. Edit with `edit`, not by hand

```
gumcli describe MyProject.gumj             # the project's elements
gumcli describe MyProject.gumj MyScreen    # variables, instances, states with types
gumcli edit MyProject.gumj ops.json        # nothing is saved if an operation fails
gumcli edit --schema --json                # the operations file format
```

Prefer `edit` over writing element files by hand: it runs the same code as the
Gum tool, so a misspelled variable fails instead of writing a file Gum cannot
use. `describe` gives the exact names, types and allowed values `setVariable`
accepts, and reads an element back after an edit.

### 2. Generate code (project + codegen mode only)

```
gumcli codegen-init  MyProject.gumj     # once: writes code-gen settings
gumcli codegen       MyProject.gumj     # after any element edit: emits typed C#
```

Regenerate after editing elements so the generated classes match the project.
`--prune` deletes generated files left behind by deleted or renamed elements.

### 3. Validate — always

```
gumcli check MyProject.gumj            # human-readable
gumcli check MyProject.gumj --json     # machine-readable
```

`check` catches the mistakes that are easy to make and invisible otherwise —
most importantly **misspelled element names that Gum drops without error**
(see **gum-file-format**). Exit code `0` = clean, `1` = errors found, `2` =
project could not be loaded / bad arguments. Branch on the exit code; do not
parse prose. Run `check` after every hand edit before trusting the file.

### 4. Verify visually

Compiling is not proof the UI looks right. Render it and inspect:

```
gumcli screenshot MyProject.gumj ScreenOrComponentName --output out.png
gumcli svg        MyProject.gumj ScreenOrComponentName --output out.svg
```

Open the image to confirm layout matches intent. With a multimodal model, the
assistant can look at the PNG directly.

## Other commands

| Command | Purpose |
|---------|---------|
| `gumcli new <path> [--template forms\|empty]` | Scaffold a new project. `forms` (default) includes the built-in Forms controls. |
| `gumcli fonts <project.gumj>` | Generate missing bitmap font files (`.fnt`+`.png`). |
| `gumcli pack <project.gumj>` | Bundle a project into a single `.gumpkg` file. |

`gumcli --help` lists every command.

## Notes

- **stdout is data, stderr is chatter.** Consume results (`--json`, paths) from
  stdout; banners and progress go to stderr.
- Pair `gumcli` with the MCP documentation server so the assistant can look up a
  property while it drives the project. See
  <https://docs.flatredball.com/gum/ai/gumcli-for-agents>.
