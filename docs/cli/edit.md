# edit

```
gumcli edit <project.gumj> <operations.json> [--json]
gumcli edit --schema [--json]
```

Applies a list of changes from a JSON file to a project and saves it in the same format the **Gum** tool writes. Each change goes through the same code the tool runs when you make that change by hand, so a misspelled variable name fails instead of writing a file Gum cannot use.

`edit` writes only the files your changes reach and leaves every other file as it is. Raising `Version` writes the whole project, as the upgrade in the tool does. To rewrite every file in the current format, use [resave](resave.md).

## Options

- `<project.gumj>`: Path to the `.gumj` or `.gumx` project file
- `<operations.json>`: Path to the operations file
- `--json`: Report new errors as a JSON array, in the same format as [check](check.md)
- `--schema`: Print every operation with its required and optional fields and the JSON type each field takes (such as `string` or `bool`, or `any` for a field such as `value` that takes any JSON value) instead of editing. It takes no project or operations file. The text output marks operations that accept a standard element with `*`. It also lists the names `setProjectProperty` sets, with their value type and allowed values. With `--json` it prints `{ "version": 1, "optional": [ { "name": "colorSets", "type": "object" } ], "projectProperties": [ { "name": "FontGenerator", "type": "string", "allowed": ["BmFont", "KernSmith"], "description": "..." } ], "operations": [ { "op": "setVariable", "standardElements": true, "required": [ { "name": "element", "type": "string" }, ... ], "optional": [ ... ] } ] }`.

## The Operations File

```json
{
  "version": 1,
  "operations": [
    { "op": "addComponent", "name": "Hud" },
    { "op": "addInstance", "element": "Hud", "name": "Score", "type": "Text" }
  ]
}
```

`version` is the file format version, which is `1`. Each entry in `operations` names its operation in `op` and runs in order. An unknown `version`, `op` or field is an error.

`element` names a Screen, Component or standard element, including its folder, such as `Controls/Counter` or `Text`.

## Color Sets

{% hint style="info" %}
`colorSets` is available in January 2027, or now if building Gum from source.
{% endhint %}

To make components that come in several color schemes, name the colors once in `colorSets` and use them as `@name`:

```json
{
  "version": 1,
  "colorSets": {
    "Dark":  { "accent": "#3FA7D6", "text": "#FFFFFF" },
    "White": { "accent": "#C2410C", "text": "#222222" }
  },
  "operations": [
    { "op": "addComponent", "name": "Card" },
    { "op": "addInstance", "element": "Card", "name": "Bar", "type": "Rectangle", "values": { "IsFilled": true, "FillColor": "@accent" } },
    { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text", "values": { "Color": "@text" } },
    { "op": "addScreen", "name": "Hud" },
    { "op": "addInstance", "element": "Hud", "name": "First", "type": "Card" },
    { "op": "addInstance", "element": "Hud", "name": "Second", "type": "Card", "values": { "X": 200, "ColorSetState": "White" } }
  ]
}
```

`ColorSetState` picks the set of an instance. Without it, the instance shows the first set in the file.

`edit` saves the colors as instances in the `Styles` component, such as `DarkAccent` and `WhiteAccent`. `Card` gets a category named `ColorSet` with a state for each set, and variable references to `Styles`. To change a color later, change it in `Styles`.

- Every set needs the same color names. A color is `#RRGGBB`, without alpha.
- Only color variables read `@name`. A Text can still show `@home`.
- `@name` works in the default state of a Screen or Component, not in a named state or a standard element.
- The project needs a component named `Styles`, which comes with the Forms controls.
- To use the same sets in a later edit, repeat them unchanged and in the same order. A color that `Styles` already has with another value fails the edit.

## Standard Elements

`addState`, `addCategory`, `setVariable`, `clearVariable`, `setVariableReferences`, `removeState` and `removeCategory` also edit a standard element such as `Text` or `Sprite`, like editing it in the tool. A new project's `Text` has no categories, so the example first adds a `ColorCategory`, then a `Gold` state in it.

```json
{ "op": "addCategory", "element": "Text", "name": "ColorCategory" }
{ "op": "addState", "element": "Text", "name": "Gold", "category": "ColorCategory" }
{ "op": "setVariable", "element": "Text", "name": "Red", "value": 255, "state": "Gold", "category": "ColorCategory" }
```

A standard element has no instances or custom variables, so `setVariableReferences` takes no `instance` on one, and the other operations that take an `element` fail on one and name the Screen or Component to use instead. A standard element cannot be added; `removeStandard` removes one.

### addScreen and addComponent

```json
{ "op": "addScreen", "name": "GameScreen" }
{ "op": "addComponent", "name": "Controls/Counter", "baseType": "Text" }
```

`baseType` applies only to `addComponent`. It is optional and defaults to `Container`.

When `baseType` is a component, the new component gets a copy of each of its instances marked as defined by the base, as the tool does when you pick a base type. You can then `setVariable` and `clearVariable` on those instances.

### duplicateScreen and duplicateComponent

{% hint style="info" %}
`duplicateScreen` is available in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "duplicateScreen", "name": "Menu", "newName": "PauseMenu" }
{ "op": "duplicateComponent", "name": "Controls/Counter", "newName": "Controls/CounterCopy" }
```

Copies a Screen or Component like the tool's **Duplicate**: the copy has the same instances, states, categories, behaviors and variables, plus a copy of its animations and code settings. `newName` includes the folder. The op fails if `name` is not a Screen or Component of that kind or `newName` is already taken. An animation file already at the new name is replaced; the tool asks first.

### addInstance

```json
{ "op": "addInstance", "element": "Hud", "name": "Counter1", "type": "Controls/Counter", "parent": "Stack" }
```

`parent` is optional and names another instance in the same element. When that instance's component has a **Default Slot**, the new instance goes in it. To use another slot, name it, such as `"parent": "Tabs.ContentPanelInstance"`.

Components that derive from `element` get a copy of the new instance. The op fails if one of them already has its own instance with that name, and `renameInstance` fails the same way.

To set the new instance's variables in the same operation, add `values`, `anchor`, `dock` or `margin`, which work as in [setVariables](#setvariables).

{% hint style="info" %}
`children` is available in January 2027, or now if building Gum from source.
{% endhint %}

To add instances inside the new one, list them in `children`:

```json
{ "op": "addInstance", "element": "Hud", "name": "Panel", "type": "Container", "children": [
  { "name": "Title", "type": "Text", "values": { "Text": "Score" } },
  { "name": "Row", "type": "Container", "children": [
    { "name": "Coin", "type": "Sprite" }
  ] }
] }
```

A child takes the same fields as `addInstance`, except `op`, `element` and `parent`. It can have its own `children`. The saved project is the same as with one `addInstance` for each.

### copyInstance and moveInstanceToElement

{% hint style="info" %}
`copyInstance` and `moveInstanceToElement` are in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "copyInstance", "element": "Hud", "instance": "Panel", "newName": "SecondPanel", "add": { "X": 220 } }
{ "op": "copyInstance", "element": "Hud", "instance": ["Panel", "Score"], "toElement": "PauseMenu", "parent": "Stack" }
{ "op": "moveInstanceToElement", "element": "Hud", "instance": "Panel", "toElement": "PauseMenu" }
```

`copyInstance` copies instances with their children, values and variable references, like **Duplicate** or **Copy** and **Paste** in the tool. `moveInstanceToElement` takes them out of `element`, like **Cut** and **Paste**.

- `instance`: One instance or a list.
- `newName`: One name for each `instance`. Without it, a taken name gets a number.
- `parent`: An instance, a slot such as `Tabs.ContentPanelInstance`, or `""` for none. Without it, a copy in the same element keeps its parent.
- `values`, `add`, `multiply`, `anchor`, `dock` and `margin`: Change the copies, as in [setVariables](#setvariables).
- `category` and `state`: Make those changes in this state when the copy is in the same element.

A copy in the same element keeps its values in every state. A copy in another element only gets the values of the default state.

`edit` prints the new names, and what the copy does not have, such as exposed names and **Is Slot**.

### addVariable

```json
{ "op": "addVariable", "element": "Hud", "name": "Score", "type": "int", "value": 0 }
```

Adds a new variable to a Screen or Component, like **Add Variable** in the **Variables** tab. `type` is `float`, `int`, `string` or `bool`. `value` is optional.

### setVariable

```json
{ "op": "setVariable", "element": "Hud", "name": "Counter1.Text", "value": "0" }
{ "op": "setVariable", "element": "Hud", "category": "Size", "state": "Big", "name": "Width", "value": 200 }
```

Sets a variable the element already has. [describe](describe.md) lists the names it accepts. An instance's variable is written `InstanceName.VariableName`. A path through nested instances, such as `HudInstance.Bar.Visible`, fails. Set `Bar.Visible` on the `Hud` component instead, which changes it in every `Hud`. A state can still hold such a value when a variable reference writes it (a Slider's `Slider1.ThumbInstance.X`, for example). A stored value keeps applying, and Gum removes it when the reference that wrote it goes away. Without `state`, the value goes in the default state. `state` alone names an uncategorized state, and `category` with `state` names a state in a category. A reference that reads the changed variable is updated too, in the element's other states and in other elements, as in the tool.

A Forms control's behavior properties, such as a Slider's `Minimum`, `Maximum` and `Value` or a CheckBox's `IsChecked`, are the rows in the tool's **Behavior** category, and `setVariable` sets them the same way: `VolumeSlider.Maximum` with `10`, or `Maximum` on a component derived from the Slider. The value takes the property's type, such as a number, `true` or `false`, or an enum's name. A property the element's behaviors do not declare fails.

A variable that is read-only in the tool's **Variables** tab fails, and the message names what sets it, such as the variable reference line. To set the value yourself, put a `setVariableReferences` without that line before the `setVariable` in the same file. A line in the default state also locks the value in the other states; to override it there, give that state its own line. On an instance whose `Locked` is on, `setVariable`, `clearVariable`, `setVariableReferences`, `setBaseType`, `renameInstance` and `IsSlot` fail until a `setInstanceProperty` sets `Locked` to false, which can be earlier in the same file.

A variable that a component hides from its instances, such as `RadioButtonCategoryState` on a RadioButton, fails on an instance, and the message names the properties to set instead. Setting it in the default state of the RadioButton itself fails the same way. `"allowHidden": true` sets it anyway, but a later edit of that instance's properties can compute it again. A Forms control sets its look from its own properties when the game loads, so a stored `RadioButtonCategoryState` can show on the tool's canvas but not in the game. `edit` prints each state you set that the control replaces. To get a picture of such a state, use [`screenshot --set`](screenshot.md) instead of storing it.

A variable that a tool plugin adds to a standard element is accepted once the standard's `.gutx` declares it. The tool writes it there when you open and save the project with the plugin installed, or you can add it to the `.gutx` by hand. The Skia standards, such as `Arc`, work without either step.

Enum values such as `ChildrenLayout` take the value's name, for example `"TopToBottomStack"`. A category's state variable, such as `SizeState`, takes the state's name. A units variable takes only its own axis' units: `YUnits` takes `PixelsFromTop`, not `PixelsFromLeft`.

{% hint style="info" %}
Setting the other values described here, and refusing an unsupported file type, is available in January 2027, or now if building Gum from source.
{% endhint %}

Some values set others too, as in the tool, and `edit` prints them:

- A `SourceFile` that is an `.achx` or `.achj` animation sets `TextureAddress` to `Custom`.
- A `TextureAddress` of `Custom` sets `TextureLeft`, `TextureTop`, `TextureWidth` and `TextureHeight` to the part of the image that was showing. Set your own coordinates in the same `setVariables`, or after it.

A `SourceFile` of a type Gum cannot show fails. A `Font` can be a font file, and a full path is stored relative to the project.

{% hint style="info" %}
Setting a color as one value is available in January 2027, or now if building Gum from source.
{% endhint %}

A color the tool shows as one row, such as `Color`, `FillColor` or `StrokeColor`, takes a hex value like the row's hex box: `"#5C3E2C"`. It sets the red, green and blue variables. `"#5C3E2C80"` also sets the alpha. Each of these variables takes 0 to 255, and another value fails.

```json
{ "op": "setVariable", "element": "Hud", "name": "Panel.FillColor", "value": "#5C3E2C" }
```

{% hint style="info" %}
Setting `Points` is available in January 2027, or now if building Gum from source.
{% endhint %}

A Polygon's `Points` takes a list of points, at least four, and the last repeats the first to close the outline. `edit` says so when the outline is left open.

```json
{ "op": "setVariable", "element": "Hud", "name": "Arrow.Points", "value": [[0, 0], [32, 0], [16, 32], [0, 0]] }
```

A `Parent` names another instance in the same element. When a component exposes the `Parent` of one of its instances, the value names an instance inside that component. A parent that does not exist, forms a loop, or has a **Contained Type** the instance does not match fails.

{% hint style="warning" %}
`setVariable` only sets variables the element's type defines. To create a new variable, use `addVariable`.
{% endhint %}

### setVariables

{% hint style="info" %}
`setVariables` is in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "setVariables", "element": "Hud", "instance": "Score", "anchor": "Top", "margin": 16, "values": { "Text": "0", "FontSize": 24 } }
{ "op": "setVariables", "element": "Hud", "instance": ["PlayButton", "QuitButton"], "add": { "Width": 20 } }
{ "op": "setVariables", "element": "Hud", "instance": ["PlayButton", "QuitButton"], "multiply": { "Width": 1.2 } }
```

Sets several variables in one operation, with the same rules as `setVariable`.

- `instance`: One instance or a list. Without it, names are written as in `setVariable`, such as `Width` or `Score.Text`.
- `values`: The variables and their new values.
- `add`: Numbers to add to the current values. A negative number subtracts. `edit` prints each value before and after.
- `multiply`: Numbers to multiply the current values by, printed the same way. A whole-number variable drops the fraction. `multiply` goes before `add`.
- `anchor`: `TopLeft`, `Top`, `TopRight`, `Left`, `Center`, `Right`, `BottomLeft`, `Bottom`, `BottomRight`, `CenterHorizontally` or `CenterVertically`.
- `dock`: `Top`, `Left`, `Fill`, `Right`, `Bottom`, `FillHorizontally`, `FillVertically` or `SizeToChildren`.
- `margin`: Pixels to keep free at the edges that `anchor` or `dock` uses, like **Margin** in the tool's **Alignment** tab.

`anchor` and `dock` set the same variables as the tool's **Alignment** tab. `values` can change what they set. `state`, `category` and `allowHidden` work as in `setVariable`.

### addCategory and addState

```json
{ "op": "addCategory", "element": "Hud", "name": "Size" }
{ "op": "addState", "element": "Hud", "category": "Size", "name": "Big" }
```

`category` is optional on `addState`. Without it, the state is uncategorized.

A derived component edits only its own categories, as in the tool's State tab. Naming a category that comes from the base type fails and names the base; make the edit on the base.

### exposeVariable

```json
{ "op": "exposeVariable", "element": "Hud", "instance": "Counter1", "variable": "Text", "name": "Counter1Text" }
```

Exposes `Counter1.Text` on `Hud` as `Counter1Text`, so instances of `Hud` can set it. The op fails if `name` is already a variable or property of `Hud`, such as `Width` or `Name`, ignoring case.

### addBehavior

```json
{ "op": "addBehavior", "element": "MyButton", "behavior": "ButtonBehavior" }
```

Makes a Component implement a behavior, like checking it in the **Behaviors** tab: it adds the reference and copies the behavior's categories and their states into the component, creating the ones it lacks. The behavior must already be in the project (for example after `add-forms`). The op fails if the project has no behavior of that name (the message lists the project's behaviors), if `element` is a Screen, or if the component already has the behavior. Required instances are not added, the same as in the tool, so a behavior that requires instances needs its own `addInstance` ops; `check` reports any that are missing.

## Reordering

Instance order is draw order: the last instance draws in front. State order is the order the tool lists the states in.

```json
{ "op": "moveInstance", "element": "Hud", "name": "Panel", "toFront": true }
{ "op": "moveInstance", "element": "Hud", "name": "Panel", "before": "Label" }
{ "op": "moveState", "element": "Hud", "category": "Size", "name": "Big", "after": "Small" }
{ "op": "moveState", "element": "Hud", "category": "Size", "name": "Big", "toCategory": "Mood" }
```

Give exactly one position: `before` or `after` naming a sibling, or `toFront` / `toBack` for an instance and `toStart` / `toEnd` for a state. `moveInstance` also takes `index`, the instance's 0-based position among the siblings that share its parent once it has moved, such as `"index": 0` for the back. `moveInstance` orders against siblings that share a parent, and components that derive from `element` follow the new order. A derived component can order the instances it inherits differently, but moving an instance in the base can change that order. An instance whose `Parent` the derived component sets is drawn in front of the ones its base put in that parent, and an instance whose `Parent` is a part of another instance, such as `Host.Other`, is drawn where that part is. A move that cannot give the order you ask for fails with the reason, and with what to change when one change makes it work. A variable reference that reads `Index` is not recalculated, so open the project in the tool after reordering.

`moveState` takes `category` for the category the state is in (leave it out for an uncategorized state). With `toCategory` the state moves to that category's end, or to the `before` / `after` position, and the category's variables are added to it as in the tool. Uncategorized states can be reordered but not moved into a category, the default state stays first, and a state a behavior needs cannot change category.

## Removing

The remove operations take out what the tool's delete commands take out, including the values other elements set for what is removed. A remove the tool refuses fails the edit with the tool's message.

### removeScreen and removeComponent

```json
{ "op": "removeScreen", "name": "Game" }
{ "op": "removeComponent", "name": "Controls/Hud" }
```

Removes the element from the project and deletes its file, its animation file and its code settings, like the tool's delete with **Delete file** and **Delete Animation file** checked. The code settings stay when they turn off code generation for the element. A removed component is also dropped from the project's favorites. `name` includes the folder. A component that another element still uses, as an instance or as its base type, cannot be removed: the edit fails and reports what uses it.

### removeStandard

```json
{ "op": "removeStandard", "name": "Arc" }
```

Removes a standard element such as `Arc` from the project and deletes its file. The tool cannot remove a standard element. The Gum tool re-creates the built-in standards (`Sprite`, `Text`, `Polygon` and the others it starts every project with) with their defaults when it opens the project, so removing one lasts only until then. As with a component, the edit fails while an instance or a component still uses the standard, for example a component whose base type is `Container`. A Screen or Component name fails and names `removeScreen` or `removeComponent`.

### removeBehavior

```json
{ "op": "removeBehavior", "element": "MyButton", "behavior": "ButtonBehavior" }
```

Takes the behavior off a Component. Like unchecking it in the **Behaviors** tab, it leaves the categories and states the behavior added, which the component may now use for itself. The op fails if the component does not have the behavior.

### removeInstance

{% hint style="info" %}
`withChildren` is available in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "removeInstance", "element": "Hud", "name": "Panel" }
{ "op": "removeInstance", "element": "Hud", "name": "Panel", "withChildren": true }
```

Removes the instance and every variable that sets or names it. Its children move to the instance's own parent, like the tool's default **Delete only parent(s)**, and children in one of its slots (`Panel.Slot`) lose their `Parent`. `"withChildren": true` removes everything inside it too, like **Delete parent and children**. An instance defined in a base element cannot be removed, and one inside a removed instance stays with its children.

Each component that derives from `element` changes the same way.

### removeState and removeCategory

```json
{ "op": "removeState", "element": "Hud", "category": "Size", "name": "Big" }
{ "op": "removeCategory", "element": "Hud", "name": "Mood" }
```

`category` is optional on `removeState`. Variables that set the removed state, in this element or others, are cleared so they fall back to their inherited value; an exposed variable stays exposed. When another component exposes the removed category's state variable again, `removeCategory` also removes the values set through that exposed name. The default state, and a state or category a behavior needs, cannot be removed.

### removeVariable

```json
{ "op": "removeVariable", "element": "Hud", "name": "Score" }
```

Removes a variable added with `addVariable`, and the values instances set for it. A variable used by a variable reference cannot be removed.

### setVariableType

{% hint style="info" %}
`setVariableType` is available in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "float" }
```

Changes the type of a variable added with `addVariable` and converts every value set for it, in this element and in others, like the tool's **Edit Variable**. A value the new type cannot hold, such as `1.5` as an `int`, is cleared, and `edit` prints it. The op fails if a variable reference uses the variable.

### unexposeVariable

{% hint style="info" %}
`keepValues` is available in January 2027, or now if building Gum from source.
{% endhint %}

```json
{ "op": "unexposeVariable", "element": "Hud", "name": "Counter1Text" }
{ "op": "unexposeVariable", "element": "Hud", "name": "Counter1Text", "keepValues": true }
```

Un-exposes the variable `Hud` exposes as `Counter1Text`, like the tool's **Un-expose Variable** with **Un-expose and clear values**. Gum removes the values other elements set for `Counter1Text`, and `Counter1.Text` keeps its own value. If another component exposes `Counter1Text` again under its own name, that exposed variable and the values set for it are removed too. The op fails if a variable reference uses any of these names.

`"keepValues": true` leaves those values in the files, like **Un-expose, keep values**. They apply again if the variable is exposed again under the same name.

### clearVariable

```json
{ "op": "clearVariable", "element": "Hud", "name": "Width" }
{ "op": "clearVariable", "element": "Hud", "category": "Size", "state": "Big", "name": "Width" }
{ "op": "clearVariable", "element": "Hud", "category": "Size", "name": "Width" }
```

Removes a set value so the variable falls back to its inherited value, like **Make Default** in the **Variables** tab. `name`, `state` and `category` work as in `setVariable`. An exposed variable stays exposed. A variable that is read-only in the **Variables** tab fails, as in `setVariable`, unless it is read-only because a category state always applies on top and sets it: its unused value can be cleared. A variable added with `addVariable` goes back to its type's zero value, such as `0` or `false`. In a category state the variable takes the default state's value instead, since every state in a category sets it. References that read the variable are updated like they are after `setVariable`.

With `category` and no `state`, the variable is removed from every state in the category, like the X next to a variable when the category is selected in the tool. Other categories and the default state keep their values. The op fails if no state in the category sets the variable. References that read the variable are not updated, the same as in the tool.

## Renaming

The rename operations run the tool's rename, so everything that names the old name follows: base types, instance types, `Parent` values, variables set on the renamed thing, state selectors on other elements, [variable references](#variable-references) lines, exposed variables, favorite components, and the element's animation (`.ganx`) and code settings (`.codsj`) files. Generated code is not moved; run [codegen](codegen.md) with `--prune` afterward. A rename the tool refuses, or that leaves a reference dangling, fails the edit.

```json
{ "op": "renameElement", "name": "Card", "newName": "Controls/Panel" }
{ "op": "renameInstance", "element": "Hud", "name": "Title", "newName": "Heading" }
{ "op": "renameState", "element": "Toggle", "category": "OnOff", "name": "On", "newName": "Enabled" }
{ "op": "renameCategory", "element": "Toggle", "name": "OnOff", "newName": "Power" }
{ "op": "renameVariable", "element": "Hud", "name": "Score", "newName": "Points" }
{ "op": "renameBehavior", "name": "Selectable", "newName": "Pickable" }
```

* `renameElement` renames a Screen or Component. A `/` in `newName` moves it to that folder, and its file moves with it. A rename that changes only letter case is refused, because file systems that ignore case cannot do it in one step. A rename to a name that already has an animation file is refused too, and the message names the file.
* `renameInstance` renames the instance in its element and in the elements that inherit it. An inherited instance is renamed on the element that defines it.
* `renameState` and `renameCategory` work on Screens and Components; standard elements are refused. `category` is omitted for an uncategorized state. The default state cannot be renamed, and a category that one of the component's behaviors requires cannot be renamed.
* `renameVariable` renames a custom variable everywhere it is set, or, for an exposed variable, its exposed name.
* `renameBehavior` renames a behavior and its file. A standard Forms behavior, and a behavior stored outside the project's `Behaviors` folder, are refused.
* A file cannot mix `renameElement`, `renameInstance`, `renameState` or `renameCategory` with the animation operations, because both change the element's animation file. Run the renames in one `edit` and the animation operations in another.

## Creating a Component From an Instance

### extractToComponent

```json
{ "op": "extractToComponent", "element": "Hud", "instance": "Panel", "name": "Controls/PanelComponent", "replace": true }
```

Makes a new component from `Panel`, like **Create Component** in the tool's right-click menu. The component's base type is `Panel`'s type, the instances attached to `Panel` become its instances, and the variables `Panel` sets, other than its position, become the component's. The attached instances keep their positions, which were already relative to `Panel`. The attached instances' events move to the component too. Variable references do not, except lines that read only design tokens. The values they last wrote do.

`replace` is the tool's checkbox. With `true`, `Panel` and the instances attached to it leave `Hud`, and an instance of the new component named `Panel` takes its place, with the same position and draw order. An attached instance that `Hud` inherits from its base stays in `Hud`, inside the new `Panel`, and the new component does not get a copy. Values other states set on `Panel` stay on the new instance, and so do its events. The new component exposes the variables and events `Hud` exposed from the attached instances under the same names, and `Hud` exposes them from the new `Panel`, so values and variable references that use those names keep working. A variable reference that read or set an exposed variable through the attached instance, such as `Text = Label.Text` with `Label.Text` exposed as `LabelText`, becomes `Text = Panel.LabelText`, and a component derived from `Hud` that set `Label.Text` sets `Panel.LabelText` instead. Other values and variable references that named one of the attached instances are removed, and a removed variable reference leaves its last value behind. A keyframe that plays an animation of `Panel` or an attached instance is removed too. The edit then lists the keyframes, variable references and other values it removed, including the references of `Panel` and the attached instances that the component did not get. With `--json` the list goes to stderr. With `false`, `Hud` does not change.

## Variable References

### setVariableReferences

```json
{ "op": "setVariableReferences", "element": "SegmentBar", "instance": "Total", "lines": [ "Width = TotalHealth * 4" ] }
{ "op": "setVariableReferences", "element": "SegmentBar", "lines": [ "Height = Total.Width" ] }
```

Replaces the variable references of `Total`, or of `SegmentBar` itself when `instance` is left out, like typing them in the **Variable References** box. Gum checks each line the way the tool does and writes the values the lines set, so `Total.Width` becomes `40` when `TotalHealth` is `10`. Gum also updates other states and elements whose references read a changed value. A new line that sets a variable hidden from instances fails without `"allowHidden": true`, as in `setVariable`. On a Forms control instance, the control's own values win over a line that sets its visual state, as in the tool: on a button whose `IsEnabled` is at its default, a line that sets `ButtonCategoryState` stores no value. A line that does not parse, names a variable that does not exist, or has a right side of the wrong type fails the edit with the line and the reason. A line sets only its owner's variables, so a new line such as `Total.Width = 4` without `instance` also fails; set `"instance": "Total"` and write `Width = 4`. `state` and `category` work as in `setVariable`. An empty `lines` list removes the references and leaves the values they set.

## Base Types and Instance Flags

### setBaseType

```json
{ "op": "setBaseType", "element": "Controls/Counter", "baseType": "Container" }
{ "op": "setBaseType", "element": "Hud", "instance": "Score", "baseType": "Sprite" }
```

Changes the base type of `element`, or the type of its instance `instance`, like picking another **Base Type** in the **Variables** tab. Gum removes the variables, variable lists and variable reference lines the new type does not define, in every state, and the values other elements set for an exposed variable that goes. Variables on elements that inherit from `element` stay as hidden leftovers, as in the tool. A Component that changes base type swaps its inherited instances for the new base's. When the new base lacks an inherited instance, Gum removes it as `removeInstance` does, also in components that derive from the Component. An instance whose type changes changes the same way in every component that inherits it.

The op fails, naming what to change, when `baseType` is not a Screen, Component or standard element in the project, would create a circular reference, or is empty for a Component or an instance. A Screen can derive only from another Screen, and `""` clears its base. A Component cannot derive from a Screen, and an instance cannot be a Screen. An instance that `element` inherits from its base cannot change type here; change it in the base. A standard element has no base type. The op does not apply a project's engine profile restrictions, so it can pick a type the tool's picker hides.

### setInstanceProperty

```json
{ "op": "setInstanceProperty", "element": "Controls/Panel", "instance": "Body", "property": "IsSlot", "value": true }
{ "op": "setInstanceProperty", "element": "Hud", "instance": "Background", "property": "Locked", "value": true }
```

Sets the **Locked** or **Is Slot** flag of an instance, like the same rows in the **Variables** tab. `Locked` keeps the instance from being selected by clicking in the editor. `IsSlot` marks a place that holds children when the component is used, and only an instance in a Component can have it. An instance the component inherits from its base cannot change here, like its type; change it in the base. Any other `property` fails the edit.

## Project Properties

### setProjectProperty

```json
{ "op": "setProjectProperty", "name": "DefaultCanvasWidth", "value": 256 }
{ "op": "setProjectProperty", "name": "TextureFilter", "value": "Point" }
{ "op": "setProjectProperty", "name": "LocalizationFiles", "value": ["Localization/strings.csv"] }
{ "op": "setProjectProperty", "name": "FontRanges", "value": "32-126,160-255,1024-1279" }
{ "op": "setProjectProperty", "name": "FontGenerator", "value": "KernSmith" }
```

Sets a project property, like the **Canvas**, **Rendering**, **Localization** and **Fonts** pages of the tool's **Project Properties**. `edit --schema` lists every name with its value type and, for a fixed set, the allowed values. Any other name fails the edit, and the message lists the names it accepts.

| Name | Value |
| --- | --- |
| `Version` | The project's file version, a whole number from the current version up to the newest one this Gum writes. |
| `DefaultCanvasWidth`, `DefaultCanvasHeight` | Positive whole number. |
| `TextureFilter` | `"Point"` or `"Linear"`. |
| `SnapLayoutToWholePixels` | `true` or `false`. |
| `UseFontOversampling` | `true` or `false`. Redraws zoomed text sharp. Needs `FontGenerator` set to `KernSmith`. |
| `RestrictToUnitValues`, `RestrictFileNamesForAndroid` | `true` or `false`. |
| `EngineProfile` | Path of the `.gumengine` profile, or `""` for none. |
| `LocalizationFiles` | Array of CSV or RESX paths. It replaces the list, and `[]` clears it. |
| `CurrentLanguageIndex` | Whole number from 0, the language to start in. |
| `ShowLocalizationInGum` | `true` or `false`. |
| `FontRanges` | Project-wide character ranges such as `"32-126,160-255"`. Spaces are removed, and a malformed range fails the edit. |
| `FontGenerator` | `"BmFont"` or `"KernSmith"`. |
| `FontSpacingHorizontal`, `FontSpacingVertical` | Whole number from 0. |
| `AutoSizeFontOutputs` | `true` or `false`. |
| `PackFontsIntoSharedAtlas` | `true` or `false`. Packs every font into one shared PNG; KernSmith only. |
| `SinglePixelTextureFile` | Path of an image, or `""` for none. |
| `SinglePixelTextureLeft`, `SinglePixelTextureTop`, `SinglePixelTextureRight`, `SinglePixelTextureBottom` | Whole number from 0, or `null` for the whole image. |

Paths are stored relative to the project file with forward slashes, so an absolute path works. A path is not checked to exist, so create the file first or run [check](check.md) afterward. Set `FontRanges` before running [fonts](fonts.md), which bakes with the new ranges. `SinglePixelTexture*` is read only by the tool's canvas, but [pack](pack.md) bundles the texture file. The edit writes forward slashes in path lists, so a list the tool wrote with backslashes can end up with mixed separators when only some entries are replaced.

`UseFontCharacterFile` (it reads a `.gumfcs` file in the tool) and `FontRangeEntries` (per-font ranges, edited on the tool's **Fonts** page) are refused with a message naming `FontRanges` instead. Editor-only view settings such as outlines and the checkerboard are not set.

`Version` upgrades the project the way **Content** -> **Upgrade Project to Version N…** does in the tool, and prints a warning for each thing in the project that will look or play differently. A version cannot be lowered. See [Upgrading File (GUMX) Version](../gum-tool/upgrading/upgrading-file-gumx-version.md) for what each version changes.

## Animations

Animations are saved beside the element in its animations file (`HudAnimations.ganx`, or `.ganj` in a `.gumj` project), the same file the **Animations** tab writes. These operations change that file and leave the element file alone. A file left with no animations is deleted, as in the tool.

### addAnimation and removeAnimation

```json
{ "op": "addAnimation", "element": "Popup", "name": "FadeIn", "loops": false }
{ "op": "removeAnimation", "element": "Popup", "name": "FadeIn" }
```

Adds an empty animation, like **Add Animation**. `loops` is optional and defaults to `false`. The name follows the tool's rules: it cannot be empty, contain spaces, repeat another animation's name, or match an instance, category or exposed variable on the element. `removeAnimation` fails when the element has no animation with that name.

### setAnimationLoops

```json
{ "op": "setAnimationLoops", "element": "Popup", "animation": "FadeIn", "loops": true }
```

Turns looping on or off for an existing animation.

### addKeyframe and removeKeyframe

```json
{ "op": "addKeyframe", "element": "Popup", "animation": "FadeIn", "state": "Visibility/Hidden", "time": 0 }
{ "op": "addKeyframe", "element": "Popup", "animation": "FadeIn", "state": "Visibility/Shown", "time": 0.5, "interpolation": "Exponential", "easing": "In" }
{ "op": "removeKeyframe", "element": "Popup", "animation": "FadeIn", "state": "Visibility/Hidden", "time": 0 }
```

Adds a keyframe that moves the element to a state at `time` seconds. `state` is `Category/State` for a state in a category, or the bare name for an uncategorized state. The state must exist, so add it first with `addState`, in the same file if you like. `time` is 0 or more. `interpolation` and `easing` are optional and default to `Linear` and `Out`, the tool's defaults; any other name fails the edit and the message lists the valid names. Keyframes stay in time order whatever order you add them in. A second keyframe for the same state at the same time fails. `removeKeyframe` finds the keyframe by its `state` and `time`.

Removing a state that a keyframe uses fails the edit with the same error [check](check.md) reports. Sub-animation keyframes and named events are not available in `edit`; add them in the **Animations** tab.

## All or Nothing

`edit` writes nothing unless every operation applies and the edit adds no errors. It runs the same check as [check](check.md) before and after the operations. Errors the project already had do not block the edit, and only errors the edit adds are reported, in the same format as `check`. A check that already [failed](../gum-tool/project-files/README.md#check-that-failed-gum0056) before the edit does not block it.

## Examples

```
gumcli edit MyProject/MyProject.gumj changes.json
gumcli edit MyProject/MyProject.gumj changes.json --json
```

Output on success:

```
No errors found.
Also changed 31 elements the edit does not name: Controls/ButtonClose, Controls/ButtonConfirm, Controls/ButtonDeny, Controls/ButtonIcon, Controls/ButtonStandard and 26 more
Saved /full/path/to/MyProject/MyProject.gumj
```

The second line is there when the edit reaches other elements, for example through variable references.

An operation that cannot apply prints its position in the list, its element and its variable to stderr:

```
error: operations[3] (setVariable "Hud" "Widht"): "Hud" has no variable named "Widht".
```

An instance in `children` is named by its place, such as `operations[3].children[0]`.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | The project was saved |
| 1 | An operation could not apply, the edit added errors, or saving failed |
| 2 | The project could not be loaded, or the operations file is not valid |
