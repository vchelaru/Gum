# codegen

```
gumcli codegen <project.gumj> [--element <name>...] [--prune]
```

Generates C# code for elements in a Gum project. Runs error checks before generating each element — elements with errors are skipped; elements with only warnings are still generated.

## Options

- `<project.gumj>` — Path to the `.gumj` or `.gumx` project file
- `--element <name>` — Generate code only for the named element and every element that derives from it. Can be specified multiple times. Supports folder-qualified names.
- `--prune` — After generating, delete `.Generated.cs` files under the code output folder (`CodeProjectRoot`, plus `GeneratedCodeFolder` when set; custom `.cs` files go to `CustomCodeFolder` when set; `GeneratedCodeFolderPrefix` changes the Screens and Components folders inside it) that no element in the project accounts for.

## Examples

```
gumcli codegen MyProject/MyProject.gumj
gumcli codegen MyProject/MyProject.gumj --element Button
gumcli codegen MyProject/MyProject.gumj --element Button --element Slider
gumcli codegen MyProject/MyProject.gumj --element Controls/Button
```

**Output on success:**

```
Generated code for 12 element(s).
```

**Output with blocked elements:**

```
error: ButtonComponent: Base type 'ButtonBase' not found.
Generated code for 11 element(s).
1 element(s) skipped due to errors.
```

## Notes

- `codegen` uses the same settings as the Gum tool, read from `ProjectCodeSettings.codsj`: the Output Library, Code Project Root, Generated Code Folder, Custom Code Folder, Folder Prefix and namespace options. Edit them on the **Code generation** page of **Edit > Settings...** in the tool, or in the file. See the [Code tab](../gum-tool/code-tab/README.md) for what each does.
- When **Mark Generated Folder** is on, `codegen` writes the `.editorconfig` into the Generated Code Folder, and reports it if an existing `.editorconfig` that Gum did not write is left alone.
- Unlike the tool, `codegen` never asks before writing. It does not move files after a folder setting changes; run it with `--prune` to remove generated files left at the old location.
- `codegen` writes a custom code file only when it is missing, so it never changes the file's namespace. When a custom file declares a different namespace than its element's generated code, for example after an element's Namespace changed in its `.codsj`, `codegen` prints a warning naming the file and both namespaces, because the two halves of the class no longer compile together. Change the file's `namespace` line, or change the Namespace in the tool, which offers to update the file.
- Requires `ProjectCodeSettings.codsj` with `CodeProjectRoot` configured. If the file is missing, `codegen` attempts auto-detection first and writes it before continuing. Exit code 2 only if auto-detection also fails — in that case, run [`codegen-init`](codegen-init.md) first.
- Only Screens and Components are generated. StandardElements are excluded.
- Elements marked `NeverGenerate` in their per-element settings are silently skipped.
- When `--element` is specified, `codegen` also auto-generates code for any referenced elements whose code files do not yet exist, except those marked `NeverGenerate`. It checks them for errors too: one with an error is skipped, its error is printed, and the exit code is 1.
- `codegen` leaves a generated file alone when its content would not change, and prints that it is already up to date.
- An element that an error check [fails](../gum-tool/project-files/README.md#check-that-failed-gum0056) on is skipped. When the check for duplicate references or for components with no base type fails, nothing is generated, because any element could have one of those errors. The exit code is 1 in both cases.
- Errors go to stderr; the summary line goes to stdout.

## Public or Internal Classes

Generated classes have no access modifier, so C# makes them `internal`. Gum has no setting for this, in the tool or in `codegen`. To make a class `public`, add the modifier to its custom code file, which `codegen` creates once and never overwrites:

```csharp
// ScoreComponent.cs, the custom code file
public partial class ScoreComponent
```

C# applies one partial's modifier to the whole class.

## Pruning Orphaned Files

`--prune` runs after generation and removes generated code files that no longer have a matching element, so a deleted or renamed element does not leave a stale `.cs` file compiling into the game forever.

```
gumcli codegen MyProject/MyProject.gumj --prune
```

```
Generated code for 12 element(s).
Pruned C:\MyGame\Screens\DeletedScreen.Generated.cs
Pruned 1 orphaned file(s).
Orphaned custom code file (not removed): C:\MyGame\Screens\DeletedScreen.cs
```

A `.Generated.cs` file is a pure function of its element, so deleting one is lossless. A custom `.cs` file that is still the untouched stub (an empty `CustomInitialize` and no other code) is deleted too, since it holds nothing and would no longer compile on its own. Comments and whitespace do not count as code. A custom `.cs` file with any code in it, and per-element `.codsj` settings files, are yours, so `--prune` lists them and leaves them in place.

Detection is conservative and never touches a file Gum did not write. It only recognizes a `.Generated.cs` file carrying the header Gum's code generation writes, and it only considers a custom `.cs` file whose `.Generated.cs` sibling is itself orphaned. Extra hand-written partials such as `MyScreen.Input.cs`, and files belonging to elements set to `NeverGenerate`, are never reported. See [Orphaned Code Files](../gum-tool/code-tab/orphaned-code-files.md) for the tool-side equivalent.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | All eligible elements generated successfully |
| 1 | One or more elements were skipped due to errors, or a check that every element needs failed |
| 2 | Project could not be loaded or code generation settings could not be resolved |
