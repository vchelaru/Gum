---
name: gumcli
description: Building, changing and checking a Gum project's UI with the gumcli command-line tool, without the Gum editor. Triggers: gumcli, gumcli edit, describe, an operations file, setVariables, check, codegen, screenshot, svg, making or changing a screen or component in a .gumj or .gumx project.
---

# gumcli

`gumcli` works on Gum projects without the editor. Install it with
`dotnet tool install -g GumCli`. Every command that takes a project accepts a
`.gumj` (JSON, what `gumcli new` creates) or `.gumx` (XML) file.

This skill describes the newest `gumcli`, so an installed release may lack some of
its commands, options and operations. `gumcli <command> --help` and
`gumcli edit --schema` are the reference for your version. When an operation is
missing, use the ones the schema lists. The online reference is
<https://docs.flatredball.com/gum/cli>.

## The loop

1. **Create.** `gumcli new MyProject` makes `MyProject/MyProject.gumj` with all
   the Forms controls. Skip it for an existing project.
2. **Look.** `gumcli describe MyProject.gumj` lists the elements. Add an element,
   and `--instance <name>`, to see variables with their types and values. `--short`
   lists only what was set there. `--state ButtonCategory/Pushed` lists what a state
   sets, and `--state Default` on a screen everything the screen sets.
3. **Edit.** Write an operations file and run
   `gumcli edit MyProject.gumj ops.json`. Read `gumcli edit --help` first: it has
   a complete example and explains units, anchors, states and copying.
   `gumcli edit --schema` lists every operation.
4. **Render.** `gumcli fonts MyProject.gumj` generates missing fonts. Without it,
   text can draw in the default font. Then
   `gumcli screenshot MyProject.gumj MyScreen --output out.png`, and look at the
   picture. `--set Play.ButtonCategoryState=Pushed` shows another state without
   saving it. Repeat `--size 1280x720` for one picture per window size.
5. **Measure.** `gumcli layout MyProject.gumj MyScreen` prints where each instance
   ends up, which ones reach outside the canvas or their parent, and which texts
   have a broken word, are cut off, or run out of their box or parent. Fix each one
   unless it says `into free room` and the picture looks right. Try the longest
   texts with `--set Item.Title=...`. It takes `--size` and `--zoom` too.

For a quick picture of an idea, `gumcli mock ops.json --output out.png` does steps 1, 3 and 4 at
once, without a project. `--keep MyProject` saves the project in a new or empty folder.

`edit` saves nothing when an operation fails or the edit adds an error, so fix
the file and run it again. Don't edit element files by hand. If you must, run
`gumcli check MyProject.gumj` afterwards, because Gum drops a misspelled element
name without an error (see **gum-file-format**).

If the game uses generated code, run `gumcli codegen-init MyProject.gumj` once,
then `gumcli codegen MyProject.gumj` after each edit. `--prune` deletes the files
of deleted or renamed elements.

## Before you build

- **Look at the themes before you draw controls from shapes.**
  `gumcli new Look --theme list` prints their names without creating anything, and
  `gumcli new Look --theme Meadow --demo` adds the screen `Meadow/DemoScreenGum` to
  render. Theme projects use other names than the ones below: `Meadow/Styles`,
  `Meadow/Icon` and `Meadow/Button` for `Styles`, `Elements/Icon` and
  `Controls/ButtonStandard`.
- **Use the ready-made controls.** The project listing marks the usual one of each
  kind with `default for`, such as `Controls/ButtonStandard`. For a bar that only
  shows a value, use `Elements/PercentBar`.
- **Put your colors in the `Styles` component** that comes with the Forms controls,
  and link to them. Changing one there then changes it everywhere:

  ```json
  { "op": "addInstance", "element": "Styles", "name": "PanelColor", "type": "Rectangle", "parent": "Colors",
    "values": { "IsFilled": true, "FillColor": "#2C3656" } },
  { "op": "setVariableReferences", "element": "MenuButton", "instance": "Background",
    "category": "ButtonCategory", "state": "Enabled",
    "lines": ["FillColor = Components/Styles.PanelColor.FillColor"] }
  ```

  A Text uses `Color` on the left. `lines` replaces all the lines the instance has
  in that state. Give each state of the category its own line.
- **For several color schemes, use `colorSets`** next to `operations`. It adds the
  colors to `Styles` and links them for you:

  ```json
  "colorSets": { "Dark":  { "accent": "#3FA7D6", "text": "#FFFFFF" },
                 "White": { "accent": "#C2410C", "text": "#222222" } }
  ```

  Write `"FillColor": "@accent"` in a component's default state. Each instance of the
  component picks a set with `"ColorSetState": "White"`, or shows the first one.
- **For your own control, `addBehavior` creates the states.** `ButtonBehavior` adds
  `ButtonCategory`, where `Highlighted` is hover and `Pushed` is pressed.
  `gumcli describe MyProject.gumj SliderBehavior` lists the instances and states a
  control needs.
- **A color is one value:** `"FillColor": "#5C3E2C"`. `"#5C3E2C80"` sets the alpha too.
  A single channel, such as `FillRed`, takes 0 to 255.
- **Change numbers from their current value.** In `setVariables`, `add` makes something
  20 wider, for example, and `multiply` scales it, such as `1.2` for 20% wider.
- **Nest instances with `children`** in `addInstance`, which is shorter than one operation
  for each. A child takes the same fields, without `op`, `element` and `parent`:

  ```json
  { "op": "addInstance", "element": "Menu", "name": "Panel", "type": "Container", "children": [
    { "name": "Title", "type": "Text", "values": { "Text": "Paused" } } ] }
  ```

- **Make children follow their parent's size**, with `dock` or `RelativeToParent`,
  so a later size change is one edit.
- **For an icon that grows with its parent, make your own copy of `Elements/Icon`.**
  The original's picture keeps its size whatever the instance's `Width` is:

  ```json
  { "op": "duplicateComponent", "name": "Elements/Icon", "newName": "Elements/SizedIcon" },
  { "op": "setVariables", "element": "Elements/SizedIcon",
    "values": { "Width": 32, "WidthUnits": "Absolute", "Height": 32, "HeightUnits": "Absolute" } },
  { "op": "setVariables", "element": "Elements/SizedIcon", "instance": "IconSprite", "dock": "Fill" },
  { "op": "addInstance", "element": "Slot", "name": "Item", "type": "Elements/SizedIcon", "anchor": "Center",
    "values": { "IconCategoryState": "Heart", "Width": 85, "WidthUnits": "PercentageOfParent",
      "Height": 85, "HeightUnits": "PercentageOfParent" } }
  ```

- **To color many instances, make a small shape component with one state per color.**
  Each instance then needs one value, such as `"TintState": "Leaf"`.

## Does it look finished?

Check these in the picture:

- Blocks line up on one grid. Panels have the same inner margin, and gaps are equal.
- One button stands out and its text is the easiest to read. Warning colors only warn.
- A dialog is in the middle over a neutral dim, with room around its title and picture.
  What it would cut in half, such as a speech bubble or a number, is hidden or moved.
- Every number has a label.
- The background isn't bare, and repeated decorations vary a little.
- All drawn figures have the same kind of outline.
- The selected item differs by more than its color.
- What the player can't have yet is still easy to see, and says why.

## Phones

- **Look at the size a player sees.** A phone lays out in points, not in its screen's
  pixels: `gumcli screenshot MyProject.gumj MyScreen --zoom --size 844x390` is a
  common phone held sideways. View the picture at 100%.
- **Starting points, in that picture:** text at least 12 high, things to touch at least
  44 by 44. In the project, multiply by canvas height / 390, so on a canvas 720 high
  that is a `FontSize` of 22 and buttons of 80.
- **Keep the sides free** for the notch and rounded corners, about 50 on each side in
  that picture. Backgrounds can go to the edge.

## What goes wrong

- **A size is only pixels when its units are `Absolute`.** `Height` 40 on a
  `Controls/ButtonStandard` is 40 more than its content, and `Width` 60 with
  `PercentageOfParent` is 60 percent. `describe` shows a size's units, so look
  before you set a number.
- **The size of the content includes the children's `X` and `Y`.** For 12 free above and
  below a child at `Y` 12, the parent's `Height` is 12 with `RelativeToChildren`, not 24.
- **`TextureAddress` `Custom` also sets the texture coordinates.** Put your own
  coordinates in the same `setVariables` or after it. Earlier ones are replaced.
- **Change a custom variable's type with `setVariableType`**, which converts the values
  set for it. Removing and adding the variable loses them.
- **Scaled images look blocky**, because `TextureFilter` starts as `Point`. Unless it
  is pixel art, set it with
  `{ "op": "setProjectProperty", "name": "TextureFilter", "value": "Linear" }`.
- **`allowHidden` is only for a variable that a component hides from its instances.**
  It does not unlock one that a state or a variable reference sets. Change that
  state or reference instead.
- **A Forms control sets its own look when it loads**, so a saved
  `ListBoxItemCategoryState` of `Selected` shows nowhere. `edit` prints this. For a
  picture, use `screenshot --set Row.ListBoxItemCategoryState=Selected`.
- **Zoomed text is blurry** unless the project properties `UseFontOversampling` is `true`
  and `FontGenerator` is `KernSmith`. Run `gumcli fonts` after changing the generator.
- **UI keeps its pixel size in a larger screenshot.** That is normal. A game scales
  it with `GumUI.EnableZoomToWindow()`, see
  <https://docs.flatredball.com/gum/code/layout/resizing-the-game-window>. Add
  `--zoom` to `screenshot` to see that.

## Output

- Results go to stdout, banners and progress to stderr. `check`, `describe`,
  `edit` and `layout` take `--json`.
- Exit code `0` is success, `1` is errors found or a failed operation, `2` is a
  project that could not be loaded or bad arguments.
- `gumcli svg` renders to SVG, and `gumcli pack` bundles a project into one
  `.gumpkg` file. `gumcli --help` lists the rest.
