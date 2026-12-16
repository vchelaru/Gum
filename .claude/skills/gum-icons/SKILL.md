---
name: gum-icons
description: Umbrella for icons in Gum. Triggers: GumIcon, GumIconKind, GumIconGenerator, GumIcons.xaml, Lucide, menu icons, ContextMenuIconKeys, FluentIcon usage in the tool, replacing/adding icons in the tool's chrome (either head), tree view, or Forms runtime. Read this first before adding an icon anywhere — it routes you to the right pipeline.
type: skill
---

# Gum Icons Reference

There are **three independent icon pipelines** in Gum. Pick the right one before authoring or adding code.

## At a glance

| Where | Format on disk | Runtime form | Theming | Detail skill |
|---|---|---|---|---|
| **Tool chrome, both heads** (variable grid, dock/anchor/alignment, toggle-button option displays) | SVG in `Gum/Content/Svg/` | `PathGeometry` resources in `Gum/Themes/GumIcons.xaml`, consumed via `<controls:GumIcon Icon="…"/>` in WPF and the `GumIcon` control in `Tool/Gum.Avalonia/Themes/GumIcon.cs`, which reads the same XAML embedded (so one generator run updates both heads) | `Fill` follows the control's `Foreground` (theme brush) | this file |
| **Tool tree view** (Screens/Components/Behaviors panel, '!' overlay, sizing/origin badges) | PNG in `Gum/Content/Icons/UpdatedTreeViewIcons/` | `TreeIconCatalog` (index to artwork + color key), drawn by `TreeIconRegistry` (WPF) and `AvaloniaTreeIcons` (Avalonia) | White-on-transparent source, multiplicatively tinted from `Frb.Colors.Icon.*` per a key→color map | [gum-tool-tree-view](../gum-tool-tree-view/SKILL.md) |
| **Forms runtime default visuals** (in-game UI on the user's MonoGame/Skia/etc. surface — not the tool itself) | Sprite sheet (PNG atlas) shipped with `Styling.ActiveStyle` | Sprite coords from `Icons` table, drawn through the runtime sprite system | Style-driven (V2/V3 styling); no DynamicResource concept | [gum-forms-default-visuals](../gum-forms-default-visuals/SKILL.md) |

Don't mix them. A tree-view PNG is not a `GumIcon`. A `GumIcon` `PathGeometry` cannot be drawn into the MonoGame viewport. The Forms sprite sheet has nothing to do with the tool's chrome.

## Pipeline 1 — Tool chrome (`GumIcon`, both heads)

The standard for any icon in the tool **outside the tree view**, in both heads. Replaces ad-hoc `{wpf:FluentIcon …}` usage from the FluentIcons.Wpf NuGet.

These icons live *inside* displayer controls (e.g. the variable grid's origin/alignment/dock toggles). For how such a displayer gets attached to a variable, see [gum-tool-variable-grid](../gum-tool-variable-grid/SKILL.md).

**Components:**
- `Gum/Content/Svg/*.svg` — authored 32x32 fill icons (key = file name). `Gum/Content/Svg/Lucide/*.svg` — Lucide stroke icons copied verbatim (24x24, `stroke="currentColor"`; key = the name in PascalCase, `clipboard-paste` → `ClipboardPaste`), with Lucide's ISC `LICENSE`. Credited in `THIRD-PARTY-NOTICES.txt`.
- `Gum/GumIconGenerator` — cross-platform console tool (SkiaSharp). `SvgIconConverter` widens strokes (caps, joins, dashes) into fills, applies transforms and clip paths, routes ≥0.95-opacity shapes into the primary geometry and the rest into `.Secondary`, and clips to the 2..30 live area. A viewBox other than 32x32 is scaled onto 1..31.
- `Gum/Themes/GumIcons.xaml` + `Gum/Themes/GumIconKind.g.cs` — generated, never hand-edited. Merged in `Frb.Styles.Defaults.xaml` (WPF) and embedded in the Avalonia head.
- `Gum/Controls/GumIcon.cs` (WPF) and `Tool/Gum.Avalonia/Themes/GumIcon.cs` — draw a key in the inherited foreground, the secondary tone at 0.32.

**Menu icons.** Every menu-bar and right-click item carries an icon key: `MenuItemModel.IconKey`, `ContextMenuItemViewModel.IconKey`, `VariableContextMenuAction.IconKey`, `InstanceMember.AddContextMenuItem(header, handler, iconKey)`, `MemberCategoryContextMenuItem.IconKey`. Well-known keys are semantic constants in `Tools/Gum.Presentation/ViewModels/ContextMenuIconKeys.cs`; plugins pass one to `PluginBase.AddMenuEntry(path, click, iconKey)`. `AvaloniaContextMenus.CreateIcon` resolves a key (GumIcon geometry, Fluent State/Category, or tree PNG name). An item that names a kind of project content (Screen, Component, Instance, Behavior, standard element, folder) uses the tree PNG key for it, so it shows the tree's artwork; in a menu that artwork draws in the chrome icon ink, not the tree tint (`ProjectContentMenuIconTests`). A menu item's icon column (`PART_IconPresenter`) is sized by the `FrbThemeResources.MenuIconSizeKey` resource, 16 at base font 12 and in proportion after, so icons grow with the menu text (`MenuIconZoomTests`). `MenuIconTests` fails when an item has none.
- The macOS menu bar takes only bitmaps and Avalonia does not mark them as template images, so `MenuIconBitmaps` renders each icon in the menu text color of the system appearance and `AvaloniaNativeMenuBuilder` redraws them when it changes.

**Adding an icon:**
1. Lucide: copy the icon's SVG from Lucide (lucide.dev, ISC) into `Gum/Content/Svg/Lucide/<name>.svg`. Custom: author a 32x32 SVG into `Gum/Content/Svg/` per the format below.
2. From the repo root: `dotnet run --project Gum/GumIconGenerator`. It rewrites both generated files.
3. Commit the SVG and both generated files. `GumIconGeneratorTests.CommittedFiles_AreWhatTheGeneratorMakes` fails if they are stale.
4. Use the key: `new GumIcon { Icon = "Key" }` (Avalonia), `<controls:GumIcon Icon="Key"/>` (WPF), or a `ContextMenuIconKeys` constant for a menu item.

**Migrating from FluentIcons.Wpf:**
- Replace `Content="{wpf:FluentIcon Icon=Foo}"` with `Content="{controls2:GumIcon Icon=YourEquivalent}"` (or a nested `<controls:GumIcon Icon="…"/>` element).
- The icon library is yours, not Microsoft's — names are whatever the SVG filename was.

**Author format (passable to a designer or icon-producing AI):**

> SVG, 32×32 `viewBox="0 0 32 32"`. Keep all visible content within a 2px margin (live area 2..30; the generator hard-clips outside this). Single solid color (any — color is replaced by theme `Foreground` at runtime). Use `fill-opacity` ≥0.95 for the primary tone and `<0.95` for any secondary detail (the generator routes secondary geometry into a `.Secondary` resource that draws at 0.32 opacity, giving free two-tone). Pure path geometry only — no gradients, filters, masks, or embedded raster; text must be converted to outlines.

## Pipeline 2 — Tool tree view (PNG `ImageList`)

Used by the element tree, its search results, the Standards palette, and tree context menus, in both heads. White-on-transparent PNGs are tinted at draw time with a theme color (`Frb.Colors.Icon.*`); the index-to-artwork-and-color table is `Tool/TreeViewPlugin.Core/TreeIconCatalog.cs`, shared by the WPF `TreeIconRegistry` and the Avalonia `AvaloniaTreeIcons` (which links the same PNGs as `AvaloniaResource`s).

**To add a tree-view icon, see [gum-tool-tree-view](../gum-tool-tree-view/SKILL.md).** The short version: drop a white-on-transparent PNG into `Gum/Content/Icons/UpdatedTreeViewIcons/`, add a constant to `TreeNodeImageIndices`, and add an entry (key, artwork path, theme color key) to `TreeIconCatalog`. Both heads pick it up; `ElementTreeViewTests.EveryCatalogIcon_ResolvesToLinkedArtwork` fails if the Avalonia head cannot find the PNG.

Do not migrate tree-view icons to `GumIcon`: tree nodes carry an `ImageIndex` that `TreeNodeImageLogic` computes headlessly, and the catalog maps that index to tinted artwork in both heads.

## Pipeline 3 — Forms runtime default visuals

In-game UI icons (Forms controls' check marks, arrows, etc.) come from a sprite sheet bundled with the active styling. This is a runtime concern (MonoGame/Skia/Raylib), not WPF chrome, and is handled by the Forms styling system rather than any of the above.

**To add an in-game icon, see [gum-forms-default-visuals](../gum-forms-default-visuals/SKILL.md).** Coordinates live in the `Icons` table and are referenced by sprite name from styling.

## Notable existing third-party usage to be aware of

- `wpf:FluentIcon` (FluentIcons.Wpf NuGet, frozen WPF head only; the Avalonia head uses `FluentIcons.Avalonia` for its few Fluent glyphs) — still used in `StateAnimationPlugin`, `AnchorControl.xaml`, `DockControl.xaml`, and a few ToggleButtonOptionDisplay templates. Treat as legacy: prefer `GumIcon` for any new chrome icon, and migrate existing ones opportunistically.
- `MaterialDesignThemes` `PackIcon` — used for tree-view collapse buttons (sized via `UpdateCollapseButtonSizes`). Distinct from the tree's image-list icons; left as-is for now.
- `gumcli svg <project> <element>` — exports a Gum **project element** to an SVG file (via SkiaGum's `SKSvgCanvas`). Unrelated to icon authoring; do not confuse with this pipeline.

## Gotchas

- **The generator is not wired into MSBuild.** After editing an SVG, run `dotnet run --project Gum/GumIconGenerator`; `GumIconGeneratorTests` catches a stale `GumIcons.xaml`.
- **Converter geometry landmines.** `SvgIconConverter` unions shapes with sequential `SKPath.Op` after simplifying each one: an `OpBuilder`, or one combined path in a non-zero `Simplify`, punches holes where round caps meet another stroke or where outlines wind opposite ways. A `rect` is built as the SVG spec outline (starting after the top-left corner), not `AddRoundRect`, or its dashes land in the wrong place.
- **Live-area clip is silent.** Anything in the SVG outside `2..30` on either axis is clipped without warning. Designers used to authoring at the full 32×32 will see edges chopped.
- **Two-tone is opacity-driven, not class- or layer-driven.** Tone routing uses the resolved fill/stroke alpha (fill-opacity, stroke-opacity, group opacity), not `<g class="secondary">` or layer name. Use `fill-opacity` (or RGBA) to mark secondary detail.
- **Avalonia chrome icons are muted by style.** `ChromeIconInkStyles` in `GumChromeStyles.cs` sets every `GumIcon` and `FluentIcon` to `Frb.Brushes.IconInk.Muted` (a step dimmer than text) and to `Frb.Brushes.IconInk` on a `:selected` menu item, hovered/pressed button, checked toggle or selected tree/list row; a disabled icon takes `Frb.Brushes.Foreground.Disabled`, and a Primary-filled button's icon takes the button's foreground. An icon that needs its own color (warning, error) sets `Foreground` locally, which beats the style. A menu (ContextMenu or a button's `MenuFlyout`) is a logical descendant of the control it opens from, so container-state rules reach its icons; the menu-item rules come after them and use triggered (`:selected` / `:not(:selected)`) selectors, because an Avalonia triggered style outranks a plain one regardless of order. A `MenuFlyout`'s items sit in a `MenuFlyoutPresenter`, which is its own kind in the drop-down row styles (`MenuFlyoutItem`). The macOS menu-bar bitmaps stay in the system menu text color. WPF `GumIcon` still binds `Fill` to the inherited `Foreground`.
- **Tree-view PNG source must be white.** A pre-colored tree-view PNG will multiply with the theme color and look wrong. The tree-view pipeline does not support two-tone.
