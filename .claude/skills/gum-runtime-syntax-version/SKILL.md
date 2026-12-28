---
name: gum-runtime-syntax-version
description: The integer version stamped on Gum runtime assemblies via GumSyntaxVersionAttribute, used by the tool's codegen to gate emitted code. Triggers when bumping the runtime syntax version, touching AssemblyAttributes.cs in GumCommon/MonoGameGum/RaylibGum/SkiaGum, or changing SyntaxVersionDetectionService.
---

# Gum Runtime Syntax Version

Not the same thing as `.gumx` file format versioning (see `gum-project-versioning`). This is an **assembly-level** integer stamped on each runtime DLL that tells the Gum tool's codegen which conventions / namespaces / role interfaces the consumer's runtime supports.

## Where it lives

- Attribute type: `GumDataTypes/GumSyntaxVersionAttribute.cs`.
- Stamped via `AssemblyAttributes.cs` in each runtime project:
  - `GumCommon/AssemblyAttributes.cs`
  - `MonoGameGum/AssemblyAttributes.cs` (KniGum and FnaGum csprojs glob `..\**\*.cs`, so they inherit this stamp automatically)
  - `Runtimes/<Name>/AssemblyAttributes.cs` for RaylibGum, SkiaGum and every Skia host (KniSkiaGum, SilkNetGum, StrideGum, UnityGum, SkiaGum.Standalone/.Maui/.ShadowDusk/.Wpf)
- Detection (tool side): `Tools/Gum.ProjectServices/CodeGeneration/SyntaxVersionDetectionService.cs`.
- Public docs / version table (the version history lives here, not in this skill):
  `docs/gum-tool/upgrading/syntax-versions.md` — published at
  https://docs.flatredball.com/gum/gum-tool/upgrading/syntax-versions

## How detection works

A manual `SyntaxVersion` in `.codsj` wins. Otherwise reads the consumer's `.csproj` (`CodeProjectCsprojLocator` prefers `Assembly-CSharp.csproj`, then the shortest name), then the projects it `ProjectReference`s, breadth-first, each read once so a cycle ends (XML only, no MSBuild evaluation). Each project runs the three checks below before the next project is read:
1. If `ProjectReference` to a runtime → opens `AssemblyAttributes.cs` in that project's folder, or the folder above it (KniGum/FnaGum), and regex-parses the version.
2. Else if `PackageReference` → locates the DLL in the NuGet cache (`NUGET_PACKAGES` if set, else `~/.nuget/packages`), reads the attribute from the raw metadata. A floating `Version="*"` / `"2026.*"` resolves to the highest restored stable version in the cache, so the package must be restored before detection works. The version comes from `VersionOverride`, then `Version` (attribute or child element), then, under Central Package Management, the `PackageVersion` in the nearest `Directory.Packages.props` above that csproj (the search keeps walking up when the nearest one lacks the package).
3. Else if a `<Reference>` has a `<HintPath>` to a runtime DLL (how Unity references Gum) → reads that DLL's attribute.

A runtime project or dll is recognized by name: `<Engine>Gum` or `<Engine>Gum.<Host>` (`IsRuntimeName`), so a new runtime or host named that way needs no list entry for ProjectReference or HintPath. Its NuGet package ID must still be added to `GumPackageNames`, because add-on packages (`Gum.Expressions`, `Gum.Shapes.*`) share the `Gum.` prefix. It does not go in the legacy-era lists.

When none of the three finds a version, a current runtime is assumed (`SyntaxVersionDetectionService.LatestSyntaxVersion`, the stamp on GumCommon), because games on a pre-unification runtime get rarer over time. Version 0 needs evidence of an old build of a runtime that shipped before unification (`LegacyEraRuntimeNames` / `LegacyEraPackageNames`): a dll that was read and has no stamp, a source folder that exists and has no stamp, or an unrestored package older than `FirstUnifiedPackageVersion`. Anything that only means "can't tell" (a missing or unreadable dll, an MSBuild property, a range, `*`) is not evidence, so never add it as a reason for version 0.

**The stamp must stay in each runtime's own `AssemblyAttributes.cs`.** Step 1 reads that file by path and never follows linked files or props, so moving the attribute into a shared linked file makes a `ProjectReference` to a pre-unification runtime look like an old build and resolve to 0.

**GumCommon is not on the detection scan list** — stamping it is for assembly-metadata consistency, not for codegen detection.

**A detection or stamp change can change the version a `Tests/CodeGen_*` harness resolves**, which makes its checked-in output stale. `Detect_CodeGenHarnessProject_MatchesTheVersionItsOutputWasGeneratedAt` pins each harness; when it fails, regenerate (see `gum-tool-codegen`) and update the pin.

## When to bump

When the runtime surface that codegen cares about changes in a way that requires the tool to emit different code (renamed/removed role interfaces, new runtime types, namespace changes). Bump every stamped assembly (grep `GumSyntaxVersion(Version`) in lock step and add a row to the version table.

## Gate on a safe floor, not the exact release that added the API

A codegen check like `context.ResolvedSyntaxVersion >= N` doesn't need to match the version that
introduced the target API — it only needs to guarantee the API exists. If an API shipped mid-cycle
inside an already-stamped version (so some assemblies at that version have it and some don't), gate
on the *next* bumped version instead. The cost is early adopters keep seeing the old code path a
little longer; the alternative — gating loosely to minimize that — risks emitting code that fails to
compile against older runtimes still reporting that version. See `AddFindByNameAssignment` in
`CodeGenerator.cs`, which gates `FindFormsControl<T>` on `ResolvedSyntaxVersion >= 1` even though the
method shipped mid-version-0.

## User-supplied usings follow the same gates

`CodeGenerator.TranslateLegacyUsingStatements` rewrites legacy namespaces in the `.codsj` `CommonUsingStatements` and element `UsingStatements` at the versions where generated code itself switches (`MonoGameGum.GueDeriving`/`SkiaGum.GueDeriving` -> `Gum.GueDeriving` at >= 1, `MonoGameGum` -> `Gum` at >= 3). A new namespace-unification bump that changes `GetGueDerivingNamespace` or `GetGumServiceNamespace` must extend that translation with the same threshold.

## When NOT to bump

Pure renderable / Forms / sample changes that the codegen doesn't pattern-match against. The version is for **codegen gates**, not a general changelog.

## Instance-Member Pattern vs Extension-Method Shims

When migrating a static extension to an instance method on `GraphicalUiElement` (or another GumCommon type), the instance method **entirely eliminates** the need for namespace-migration shims:

- Extension methods require a `using` directive in scope; instance methods need nothing.
- Two extensions with identical signatures cause CS0121 ambiguity when both namespaces are imported — instance methods sidestep this entirely (they always win over extensions).
- No `[Obsolete]` spam: the old extension is deleted; call sites resolve to the instance method automatically.

This pattern is viable wherever a GumCommon seam (like `IGumService.Default`) can dispatch the work. Applied to `AddToRoot` / `RemoveFromRoot` at syntax version 3: the per-platform extension classes were deleted and the instance methods dispatch via `IGumService.Default`. See issue #3119.
