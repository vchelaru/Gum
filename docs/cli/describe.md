# describe

```
gumcli describe <project.gumj> [<element>] [--instance <name>] [--state <category/state>] [--short] [--json]
```

Lists the variables a Screen, Component or standard element can set with [edit](edit.md)'s `setVariable`, with each variable's type, current value and where that value comes from, followed by the element's states and categories. `setVariable` accepts exactly the names `describe` lists. After the categories, it also reads the element back: its base type, behaviors, instances, exposed variables and variable references, so you can confirm what an `edit` did without opening the element's file. Without an `<element>`, it lists the project's elements instead.

## Options

- `<project.gumj>`: Path to the `.gumj` or `.gumx` project file
- `<element>`: The Screen, Component, standard element or behavior, including its folder, such as `Controls/Counter`, `Text` or `SliderBehavior`. Leave it out to list the project's elements.
- `--instance <name>`: List the variables of this instance instead of the element's own. Each name is written `InstanceName.VariableName`, as `setVariable` takes it. Variables the component hides from its instances are left out.
- `--state <category/state>`: List only the values this state sets, such as `ButtonCategory/Highlighted`, or `Default` for a state without a category. With `--instance`, only that instance's values.
- `--short`: List only the values the element itself sets, without inherited and default values, allowed values, and the variable references of category states
- `--json`: Output the description as a JSON document

{% hint style="info" %}
`--state`, `--short` and describing a behavior are available in January 2027, or now if building Gum from source.
{% endhint %}

## Output

Each variable shows its name, type and value in the default state, then in brackets where the value comes from. A width or height also shows its units. A Forms control also lists its behavior properties, such as `Minimum` and `Value` on a Slider. The values that enum variables and state variables accept follow under `Allowed values`.

```
Hud
Variables:
  ChildrenLayout  ChildrenLayout = "Regular" [Container default]
  Height          float = 0 (HeightUnits = RelativeToChildren) [from Panel]
  Score           int = 0 [set here]
  SizeState       Size
  State           State
Allowed values:
  ChildrenLayout: Regular, TopToBottomStack, LeftToRightStack, AutoGridHorizontal, AutoGridVertical
  SizeState: Big, Normal
  State: Default
States: Default
Categories:
  Size: Big, Normal
```

| Source | The value is set by |
|--------|---------------------|
| `set here` | The element you described |
| `from Panel` | The component it inherits from, or the instance's type |
| `Container default` | The standard element |
| `state Size/Big of Hud` | A state selected in the default state |

{% hint style="info" %}
Values, sources and units are available in January 2027, or now if building Gum from source.
{% endhint %}

Some standard variables need a higher project version than the project has. `describe` leaves these out of the list and names them after the variables, with the version each one needs:

```
Not available at project version 4:
  ColorOperation  needs version 5
```

This section appears only when the project's version hides a variable.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

The states and categories are the element's own, which `setVariable` and `clearVariable` name with `state` and `category`. With `--instance` they are still the element's, since the instance's values are set in the element's states.

The element's details follow, each shown only when the element has any. An instance marked `inherited` comes from the element's base type, and `in` names its parent. `Exposed` maps each exposed name to the instance variable it stands for. `References` shows the variable reference lines per instance, with the state in brackets when the lines are not in the Default state.

```
Base type: Panel
Behaviors: ButtonBehavior
Instances:
  Title (Text) inherited
  Container (Container)
  Label (Text) in Container
Exposed:
  LabelText -> Label.Text
References:
  Label: Text = Title.Text
```

With `--instance`, the details are left out, since they belong to the element.

## Values in a State

`--state` shows what one state sets. On a screen, `--state Default` shows every value the screen sets on its instances.

```
Controls/ButtonStandard in state ButtonCategory/Highlighted
Variables:
  Background.Blue           int = 193
  Background.Green          int = 180
  Background.Red            int = 74
  FocusedIndicator.Visible  bool = false
References:
  Background [ButtonCategory/Highlighted]: Color = Components/Styles.PrimaryLight.FillColor
```

## Behaviors

For a behavior, `describe` lists the instances, variables, categories and states a component needs to have it, and the properties it adds.

```
SliderBehavior (behavior)
Default component: Controls/Slider
Required instances:
  TrackInstance (Container)
Categories:
  SliderCategory: Enabled, Highlighted, HighlightedFocused, Focused
Properties:
  Minimum double = 0
  Maximum double = 100
```

## Listing Elements

Without an element, `describe` lists the project's Screens, Components, standard elements and behaviors, with a component's or screen's base type in parentheses. `default for ButtonBehavior` marks the component Gum uses for that kind of control unless you pick another.

```
Screens:
  Game
Components:
  Controls/ButtonConfirm (Container)
  Controls/ButtonStandard (Container) - default for ButtonBehavior
  Hud (Panel)
  Panel
Standards:
  Container
  Text
Behaviors:
  ButtonBehavior
```

## JSON Output

```json
{
  "element": "Hud",
  "instance": null,
  "type": "Hud",
  "variables": [
    { "name": "Height", "type": "float", "value": 0, "source": "from Panel", "units": "RelativeToChildren" },
    { "name": "SizeState", "type": "Size", "value": null, "source": null, "values": [ "Big", "Normal" ] }
  ],
  "states": [ "Default" ],
  "categories": [
    { "name": "Size", "states": [ "Big", "Normal" ] }
  ],
  "baseType": "Panel",
  "behaviors": [ "ButtonBehavior" ],
  "instances": [
    { "name": "Label", "type": "Text", "parent": "Container", "definedByBase": false, "locked": false }
  ],
  "exposedVariables": [
    { "name": "LabelText", "variable": "Label.Text" }
  ],
  "variableReferences": [
    { "instance": "Label", "state": "Default", "category": null, "lines": [ "Text = Title.Text" ] }
  ]
}
```

- `baseType`, `behaviors`, `instances`, `exposedVariables` and `variableReferences` are written only when no `--instance` is given. `baseType` is `null` when the element has none, `parent` is `null` for an instance without a parent, and a reference's `instance` is `null` for lines on the element itself.
- Listing elements writes `{ "elements": [ { "name": "Hud", "kind": "component", "baseType": "Panel" } ] }`, where `kind` is `screen`, `component`, `standard` or `behavior`. A component that is the default for a behavior also has `defaultFor`, the behavior's name.
- `--state` writes `element`, `instance`, `state` (as given), `variables` and `variableReferences`.
- A behavior writes `behavior`, `defaultImplementation`, `requiredInstances`, `requiredVariables`, `categories` and `properties`.
- `instance` is the `--instance` name, or `null`.
- `type` is the element whose variables are listed: the element itself, or the instance's type.
- `variables` is sorted by name. `value` and `source` are `null` when nothing sets the variable. `units` appears only on a width or height, and `values` only on a variable that accepts a fixed set of values.
- `projectVersion` and `hiddenByVersion` appear only when the project's version hides a variable. Each `hiddenByVersion` entry has the variable's `name` and the `versionNeeded`, such as `{ "name": "ColorOperation", "versionNeeded": 5 }`.

## Examples

```
gumcli describe MyProject/MyProject.gumj
gumcli describe MyProject/MyProject.gumj Hud
gumcli describe MyProject/MyProject.gumj Hud --instance Counter1 --json
gumcli describe MyProject/MyProject.gumj Hud --short
gumcli describe MyProject/MyProject.gumj Hud --state Size/Big
gumcli describe MyProject/MyProject.gumj ButtonBehavior
```

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | The description was printed |
| 2 | The project could not be loaded, it has no such element, instance or state, or `--instance` or `--state` was given without an element or with a behavior |
