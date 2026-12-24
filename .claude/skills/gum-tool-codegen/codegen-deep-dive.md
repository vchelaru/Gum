# Code Generation for Agents

Gum can generate strongly-typed C# from a project's Screens and Components, so game code refers to UI
by name and type instead of by magic string. This page explains the whole system: what gets written,
where it goes, the two instantiation models, how the two halves of each partial class relate, and what
happens to files on disk when an element is renamed, moved, or deleted.

Written for an agent working on a Gum project or on Gum itself. For running generation from the
command line, see [GumCli for Agents](gumcli-for-agents.md) and [`codegen`](../cli/codegen.md).

## The core model: two files per element

Every generated element produces a **pair of files** that form one `partial class`:

| File | Owner | Rule |
|---|---|---|
| `MyScreen.Generated.cs` | Gum | Regenerated from the element on every generation. Never hand-edit. Deleting it is lossless. |
| `MyScreen.cs` | You | Written once as a stub, then never touched again by Gum except to rewrite its `namespace` and class declaration on a rename. |

The generated half declares the fields, states, and construction logic. The custom half exists purely
to hold your code, and starts as a stub containing a single empty `partial void CustomInitialize()`.

The generated constructor calls `CustomInitialize()`, which is how your code runs. If you delete the
method from the custom file, the `partial void` simply compiles away to nothing.

Standard Elements (`Text`, `ColoredRectangle`, `Sprite`, and so on) are **never** generated as element
pairs. See [Standard Elements fallback file](#standard-elements-fallback-file) for the one file that
does concern them.

### Why this split matters

`.Generated.cs` is derived data: a pure function of the element plus the settings. Regenerating
recreates it byte-identical, so anything in the tool may delete it freely.

`MyScreen.cs` is unrecoverable. Gum's undo covers project state, not files on disk, so deleting an
element and pressing undo restores the element but not the file. Every code path in Gum treats these
two files asymmetrically for this reason, and any change you make to Gum must preserve that.

## Where files are placed

### The output root

`CodeProjectRoot` (a project-level setting, relative to the `.gumx`) is the folder everything is
written under. It normally points at the game's `.csproj` folder. When it is empty, generation is
effectively disabled: file-path resolution returns null and the tool silently skips writing.

### Folder layout

Within `CodeProjectRoot`, an element's path mirrors its type and its folder inside the Gum project:

```
<CodeProjectRoot>/
  Screens/
    MainMenu.Generated.cs
    MainMenu.cs
  Components/
    Buttons/                     <- folders inside the Gum project are preserved
      IconButton.Generated.cs
      IconButton.cs
  StandardElements.Generated.cs  <- project-wide, not under a subfolder
```

The `Screens` / `Components` / `Standards` prefix comes from the element's type, not from where the
`.gucx` sits on disk.

`GeneratedCodeFolder` (relative to `CodeProjectRoot`) moves this whole layout into a subfolder.
`GeneratedCodeFolderPrefix` goes in front of the `Screens` / `Components` names themselves: `GumCodeGen/`
makes a `GumCodeGen` folder holding both, `Gum` makes `GumScreens` / `GumComponents`.
`CodeGenerationFileLocationsService.GetElementCodeSubfolder` is the one place that builds it (it drops
`.`/`..` segments so files stay inside the output folder). It changes only the code location: the
namespace, `.gumx` element names and variable-reference names keep the plain `Screens`/`Components`
(`ElementReference.GetSubfolder` must not be changed for this), and `StandardElements.Generated.cs`
ignores the prefix.

A per-element `GeneratedFileName` setting overrides this entirely. When set, that path is used verbatim
(resolved against the Gum project directory if relative), and the folder convention above does not
apply.

### Custom file path is derived

With `CustomCodeFolder` empty (the default), the custom file's path is the generated file's with the
`.Generated.cs` suffix replaced by `.cs`. When `CustomCodeFolder` is set, the same
`<prefix>/Screens|Components/<Gum folders>/<Class>.cs` layout is built under that folder instead
(relative to `CodeProjectRoot`, or absolute). A per-element `GeneratedFileName` override puts the custom
file beside the overridden generated file regardless. `CodeGenerationFileLocationsService.GetCustomCodeFileName`
is the one place this is computed; callers never string-replace the generated path. The namespace is
unchanged by the folder, so both halves keep one namespace.

### Namespace derivation

If the element has a per-element `Namespace` override, it wins outright. Otherwise, when
`RootNamespace` is set:

```
<RootNamespace>.<Screens|Components|Standards>[.<folder path inside the Gum project>]
```

The trailing folder segment is appended only when `AppendFolderToNamespace` is true (the default for
new projects). So a component named `Buttons/IconButton` with root namespace `MyGame` becomes
`MyGame.Components.Buttons`.

Code that names another element (an instance's type, the `using` for an instance or base type, a state enum, a Forms template) uses that element's namespace, read from its own `.codsj`. `CodeGenerator.GetReferencedElementNamespace` is the one place this happens; passing the generating element's settings puts a screen's `Namespace` on every component it contains.

When `RootNamespace` is empty and the element has no `Namespace`, generation emits **no namespace at all**, and a header rewrite removes the custom file's namespace (unindenting a block) so both halves stay in the global namespace. A custom file with no namespace gets one added in the generator's form. `CustomCodeNamespace` (`Tools/Gum.ProjectServices/CodeGeneration`) does both and skips comments and strings; a class inside nested namespaces is left alone.

## Project settings versus element settings

Two `.codsj` files (JSON despite the extension) drive everything.

**`ProjectCodeSettings.codsj`**, alongside the `.gumx`:

| Setting | Effect |
|---|---|
| `OutputLibrary` | Which runtime to target. Drives almost every shape decision below. |
| `CodeProjectRoot` | Output folder, relative to the `.gumx`. |
| `GeneratedCodeFolder` | Optional subfolder of `CodeProjectRoot` that generated code goes in. |
| `CustomCodeFolder` | Optional subfolder of `CodeProjectRoot` for the custom `.cs` files; empty keeps them beside the generated ones. |
| `GeneratedCodeFolderPrefix` | Optional text in front of the `Screens` / `Components` folder names (`GumCodeGen/` or `Gum`). |
| `RootNamespace` | Namespace root. Empty means no namespace is emitted. |
| `AppendFolderToNamespace` | Append the element's Gum folder path to its namespace. |
| `ObjectInstantiationType` | `FullyInCode` or `FindByName`. See below. |
| `InheritanceLocation` | Whether the base class is declared in the generated or the custom file. |
| `DefaultScreenBase` | Optional base class for Screens. Empty means the generator picks a library-appropriate default. |
| `CommonUsingStatements` | Usings prepended to every file, generated and custom. |
| `BaseTypesNotCodeGenerated` | Base types to skip. |
| `AdjustPixelValuesForDensity` | Scale emitted pixel values by display density. |
| `GenerateGumDataTypes` | Removed (#8971). Still read so old files load, ignored by codegen, never written. |
| `SyntaxVersion` | `"*"` auto-detects the referenced runtime's syntax version. A number pins it. |
| `Version` | Schema version of the file itself, used for migrations on load. |

**`<ElementName>.codsj`**, alongside the element's `.gucx` / `.gusx`, not in the code folder:

| Setting | Effect |
|---|---|
| `GenerationBehavior` | `NeverGenerate`, `GenerateManually`, or `GenerateAutomaticallyOnPropertyChange`. |
| `Namespace` | Overrides the derived namespace for this element. |
| `UsingStatements` | Extra usings for this element only. |
| `GeneratedFileName` | Overrides the output path for this element. |
| `LocalizeElement` | Emit an `ApplyLocalization()` pass for this element. |

`NeverGenerate` means the element is hand-managed. Nothing generates it, and the file-reconciliation
paths described later deliberately leave its files alone.

## The two instantiation models

`ObjectInstantiationType` is the single biggest fork in what gets generated. Both models produce the
same class surface, so calling code looks identical either way. They differ in where the objects come
from.

### FullyInCode

The generated code **creates** the visual tree. It emits instantiation for every instance, parents
them, and applies every default variable:

* `InitializeInstances()` news up each instance.
* `AddToParents()` builds the hierarchy.
* `ApplyDefaultVariables()` writes every variable value the element defines.

Use this when the C# is the source of truth at runtime and no `.gumx` ships with the game.

### FindByName

The generated code **binds to** a visual tree that something else already created, normally by loading
the Gum project at runtime. Instead of instantiation, each instance field is assigned by looking it up:

```csharp
// In generated code, roughly
myButton = Gum.Forms.GraphicalUiElementFormsExtensions
    .TryGetFrameworkElementByName<ButtonRuntime>(this.Visual, "myButton");
```

`AddToParents()` and `ApplyDefaultVariables()` are **not generated at all** in this mode, because the
loaded project already carries that structure and those values. `InitializeInstances()` is still
generated in both modes, and in `FindByName` it is where the lookups live and where `CustomInitialize()`
is called from.

This is the mode to reach for when the game loads `.gumx` content at runtime and you want typed
accessors over it.

{% hint style="warning" %}
The legacy `OutputLibrary.Raylib` and `Silk` support `FindByName` only. The headless CLI throws
`NotSupportedException` and exits 1 on `Raylib` + `FullyInCode`; the interactive tool quietly snaps the
setting back to `FindByName` instead.
{% endhint %}

## Output libraries

Use `GumForms` for every runtime. The Code tab labels it "Gum Forms (recommended)".
`MonoGameForms` is an obsolete alias with the same value (5). Forms controls live in `GumCommon` and every runtime exposes the same
`Gum.GueDeriving` and `GumService` names, so one generated shape serves MonoGame, KNI, FNA, raylib,
Skia, Silk.NET, Stride and Unity. `MonoGame`, `Skia`, `Raylib`, `Silk`, `WPF`, `XamarinForms` and `Maui`
are legacy values kept so existing projects keep generating.

Two consequences worth knowing:

* **GumForms wraps visuals.** Property access on a Forms object goes through `.Visual`
  (`this.Visual`, `this.MyInstance.Visual`). The generator treats anything that is not a Standard
  Element as a Forms object.
* **Forms base types come from behaviors.** For GumForms, the generated base class is chosen by
  scanning the element's behaviors, so a component carrying `ButtonBehavior` generates as a `Button`.
  Screen inheritance resolves in the order `element.BaseType`, then `DefaultScreenBase`, then a
  library-appropriate fallback (`FrameworkElement` for GumForms, `GraphicalUiElement` otherwise).

The legacy `MonoGame`, `Raylib` and `Silk` values emit an identical shape (no Forms wrapping), because
the runtime API is unified across them. Code that needs to branch on this uses
`CodeGenerator.UsesUnifiedGumRuntime` rather than testing the values separately.

## Anatomy of a generated file

The generated file is written in a fixed order:

1. First line: a `//Code for <element>` header. This is the marker that proves Gum wrote the file, and
   the orphan scan relies on it.
2. Using statements, auto-detected from the instances plus `CommonUsingStatements`.
3. Namespace, if one is derived.
4. `partial class`, with the base class if `InheritanceLocation` is `InGeneratedCode`.
5. One enum per state category.
6. State properties that call `ApplyState()`.
7. Instance fields.
8. Custom variables (user-defined properties on the element).
9. Exposed variables, which delegate to a child instance's variable.
10. Constructor, calling `InitializeInstances()`, then in `FullyInCode` also `AddToParents()` and
    `ApplyDefaultVariables()`.
11. `ApplyState()` methods.
12. `ApplyLocalization()`, when `LocalizeElement` is set.

State code is deliberately **not** generated when the output library is GumForms and the state
container is a Standard Element; the Forms framework handles those itself.

## Anatomy of the custom file

The stub is intentionally minimal:

```csharp
using Gum.Converters;
using Gum.DataTypes;
// ...CommonUsingStatements, then any element-level UsingStatements

namespace MyGame.Components;

partial class IconButton
{
    partial void CustomInitialize()
    {

    }
}
```

The stub's namespace form follows the generated file's (`CodeGenerator.ResolveUseFileScopedNamespace`):
file-scoped from C# 10 or when the version is unknown, a block below C# 10. Every rewrite of an existing
custom file keeps the form the file already has, since older projects hold block-namespace files.

Two details matter if you are editing Gum itself:

* The class declaration carries **no access modifier**, on purpose, so you can add one without the
  generator fighting you.
* The base class appears here only when `InheritanceLocation` is `InCustomCode`. In the default
  `InGeneratedCode` mode the generated half declares it and the custom half must not.

Everything else in the file is yours. Add fields, methods, event handlers, additional interfaces.

### Extra hand-written partials

Nothing stops you adding `IconButton.Input.cs` as a third partial. Gum has **no knowledge of these
files**. They are not moved when the element is renamed, and they are never reported as orphans when
the element is deleted. That is a deliberate limit, not an oversight: Gum only touches files it can
prove it wrote. Clean them up yourself.

### Standard Elements fallback file

`StandardElements.Generated.cs` is written directly under `CodeProjectRoot`, with no subfolder. It
registers Standard-Element-owned category and state assignments so they still work in a code-only game.
It belongs to the project rather than to any element, so no reconciliation path ever treats it as
orphaned. A `.gumj` project at syntax version 5 or later embeds the standards as JSON read by
`GumJsonFileSerializer`, so the game stays trim/AOT-safe; every other project embeds XML read by
`XmlSerializer` (`GenerateStandardElementsFallbackCode`).

## When generation runs

| Trigger | Path |
|---|---|
| Code tab button in the tool | Manual generation for the selected element or the whole project. |
| Any edit to an element set to `GenerateAutomaticallyOnPropertyChange` | The tool's code output plugin listens to nearly every edit event and regenerates. |
| `gumcli codegen <project.gumx>` | Headless generation, per-element error checks gate each element. |
| `RequestCodeGenerationMessage` | Sent by external integrations such as the FlatRedBall editor. |

Automatic regeneration must never show a dialog. The established mechanism is a `showPopups: false`
argument threaded through the generation call. If you add a prompt to any generation path, check that
flag or you will spawn a dialog on every keystroke.

Generation also notices when an element it depends on has no code file yet, and offers to generate the
missing dependency too. In automatic mode it does so silently.

## File reconciliation: rename, move, delete

Generated code lives outside the `.gumx`, so anything that changes an element's identity has to
reconcile the files on disk. Identity here is the tuple of name, folder, and base type, and deletion is
the case where the new identity is nothing. SDK-style `.csproj` files glob every `.cs` under the
project, so a stale file keeps compiling forever with no warning. That is the failure this whole area
exists to prevent.

### Rename, folder move, and base type change

All three funnel through the same path, `RenameService`:

1. Delete the old `.Generated.cs`. Lossless, so no prompt.
2. Move the custom `.cs` to its new path, creating the destination directory if needed. If a file is
   already sitting at the target, you are asked before it is displaced, and the displaced file goes to
   the Recycle Bin rather than being destroyed.
3. Rewrite the custom file's `namespace` line and its `partial class` declaration to match the new
   identity. A folder move changes the namespace when `AppendFolderToNamespace` is on, and a custom
   file left with the old namespace silently stops being the same partial class, so `CustomInitialize`
   never runs.
4. Move the element's `.codsj` alongside it, so per-element settings survive.
5. Regenerate this element and everything that references it.
6. In the custom file of each element directly inheriting from it, replace the base name in the class
   declaration when it names the old class. Nothing else in the file changes, and a base the user wrote
   is kept. Elements further down name their own base, which was not renamed.

A case-only rename (`Foo` to `foo`) moves through a temporary name, because the filesystem is
case-insensitive on Windows and macOS while git is not.

### Delete

The delete dialog decides per file, not all-or-nothing:

* `.Generated.cs` and `.codsj` are removed unconditionally, with no prompt. Both are derived.
* The custom `.cs` is a separate, unchecked checkbox, and it only appears when the file actually holds
  code. An untouched stub is removed silently.
* Everything removed goes to the Recycle Bin, never a hard delete.
* A multi-element or whole-folder delete shows **one** dialog for the batch, not one per element.

"Holds code" is decided structurally: strip usings, namespace, class header, comments and whitespace,
and if all that remains is an empty-bodied `CustomInitialize`, the file is an untouched stub. Whitespace
and comments deliberately do not count as user code. The generated stub itself carries a whitespace-only
line inside `CustomInitialize`, so treating whitespace as an edit would flag every pristine file.

### Orphan scan

Files still orphan without passing through the delete dialog: you decline the prompt, a `.gucx` is
deleted in Explorer or by a branch switch, `CodeProjectRoot` was empty at the time, or the project was
last edited by an older Gum version.

The scan runs on project load and on demand from **Content > Scan for Orphaned Code Files**, and
reports each finding as a **GUM0005** row in the Errors tab with a **Delete File** action. The tool
never walks the disk on the UI thread: `IOrphanCodeFileScanService.CreatePlan` reads the project on the
UI thread, `Execute` walks the disk on the thread pool, and `OrphanCodeFileReporter` posts the result
back through `IDispatcher`, discarding it if a newer scan started. A new tool caller goes through the
reporter, never `Scan` (the synchronous pair, meant for `gumcli`).

How it decides something is an orphan, and the limits that follow:

* It enumerates `*.Generated.cs` only. A hand-written partial is never even looked at.
* A generated file counts as Gum's only if its first line carries the `//Code for` header. Files
  written by other tools, or by a Gum old enough to predate the header, are invisible to it.
* A custom `.cs` is flagged only when its generated sibling is itself a proven orphan. It is never
  judged on its own content. One consequence: a custom file you chose to keep at delete time can never
  be found later, because its anchor is gone.
* `bin`, `obj`, `node_modules` and dot-folders (`.git`, `.vs`) are skipped, `NeverGenerate` elements
  are left alone, and an element whose source file is merely missing keeps its code files off the list.
* The walk stops after `MaxCodeRootDirectories` folders and says so in Output (or on stderr for
  `gumcli`). Hitting it almost always means `CodeProjectRoot` resolves to the wrong folder, such as a
  project copied shallow under `%TEMP%` whose `..\..\` lands in `%LOCALAPPDATA%`.

**Content > Migrate Code Files** reuses the scan's result: `CodeFileMigrationPlanner` sorts orphans
whose element still exists (files left at old paths by a code settings change) into remove, move and
leave-alone steps, matching elements only through the `//Code for` header. `CodeFileMigrationApplier`
backs every touched file up through `CodeFileBackupService` (outside the repo, newest 10 per project)
before changing anything, and restores the backup itself if a step fails. **Restore Last Code File
Migration** undoes the newest `MigrateCommand`-origin backup (menu or Errors tab) but never overwrites a file edited since. A manifest with no `Origin` predates the field and reads as `Unknown`, which Restore skips: settings edits wrote backups then too (#9186). A Code tab edit to the
output library, code project root, generated code folder or its prefix offers the same migration
(`CodeFileLocationWatcher` sends `CodeFileLocationsChangedMessage`, and the scan also walks the old
root), and an orphan row whose element still exists offers Migrate instead of Delete File. After a
successful apply, the applier removes folders the move emptied, never above `CodeProjectRoot`. A new
setting that moves files needs only its row in `CodeFileLocationChange.Describe` plus the path logic;
the scan, planner and applier already follow `GetGeneratedFileName`.

### Command line

`gumcli codegen <project.gumx> --prune` regenerates and then removes generated files with no matching
element, plus an orphaned custom `.cs` that `CustomCodeStubDetector` calls an untouched stub (the
delete dialog's rule). Edited custom files and `.codsj` files are listed for you to decide on. For a project under source control this is usually the better tool than deleting during
editing, because it is explicit, batched, and lands as a reviewable diff.

## Invariants to preserve

If you are changing Gum's code generation, these are the rules the existing code follows:

1. **Never destroy a custom `.cs` without consent, and never with a plain `File.Delete`.** Use the
   Recycle Bin path.
2. **`.Generated.cs` may be deleted freely.** It is derived data.
3. **Never prompt during automatic regeneration.** Honor `showPopups: false`.
4. **Leave `NeverGenerate` elements alone** in every reconciliation path.
5. **Fail toward an unnecessary prompt, never toward silent deletion.** Anything the stub detector
   cannot account for must read as "not a stub".
6. **Only touch files Gum can prove it wrote.** The `//Code for` header is that proof.

## Key files

| File | Purpose |
|---|---|
| `Tools/Gum.ProjectServices/CodeGeneration/CodeGenerator.cs` | The engine. Large. |
| `Tools/Gum.ProjectServices/CodeGeneration/CustomCodeGenerator.cs` | The user-editable stub. |
| `Tools/Gum.ProjectServices/CodeGeneration/CodeGenerationFileLocationsService.cs` | Output path resolution. |
| `Tools/Gum.ProjectServices/CodeGeneration/CodeOutputProjectSettings.cs` | Project settings and the enums. |
| `Tools/Gum.ProjectServices/CodeGeneration/CodeOutputElementSettings.cs` | Per-element settings. |
| `Tools/Gum.ProjectServices/CodeGeneration/CustomCodeStubDetector.cs` | Untouched-stub detection. |
| `Tools/Gum.ProjectServices/CodeGeneration/OrphanCodeFileScanService.cs` | Orphan detection. |
| `Tools/Gum.ProjectServices/CodeGeneration/CodeGenerationNameVerifier.cs` | C# name compliance. |
| `Tools/Gum.Presentation/CodeOutputPlugin/Manager/CodeGenerationService.cs` | Generation orchestration. |
| `Tools/Gum.Presentation/CodeOutputPlugin/Manager/RenameService.cs` | Rename, move, base type change. |
| `Tools/Gum.Presentation/CodeOutputPlugin/Manager/CodeFileDeleteService.cs` | Delete decisions. |
| `Gum/CodeOutputPlugin/MainCodeOutputPlugin.cs` | Tool UI entry point. |
| `Tools/Gum.Cli/Commands/CodegenCommand.cs` | The CLI command, including `--prune`. |

## Gotchas

* **Names are made C#-safe automatically.** A keyword gets an `@` prefix, a leading digit gets `_`, and
  spaces become `_`. An element named `class` in Gum generates as `@class`.
* **Certain variables are excluded per output library.** Exclusion runs through a query event, so a
  variable visible in the tool may legitimately not appear in generated code.
* **Syntax version gates emitted code.** `"*"` auto-detects from the referenced Gum runtime assembly.
  Pinning it wrong produces code that does not compile against the runtime actually referenced.
* **The `ObjectFinder` cache is toggled around generation loops** for performance, and is managed by the
  caller rather than by the generator.
