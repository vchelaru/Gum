# add-forms

```
gumcli add-forms <project.gumj> [--behaviors-only] [--overwrite-behaviors]
```

Adds the Forms controls to a Gum project that already exists. Use it to add Button, CheckBox, ListBox, TextBox, and the rest of the Forms set to a project you created with the `empty` template or that predates Forms.

The command merges in the Forms components, standard elements, behaviors, fonts, and `UISpriteSheet.png`. Anything the project already references by name is skipped, so running the command on a project that has some Forms controls does not overwrite them.

## Options

- `<project.gumj>`: Path to the `.gumj` or `.gumx` project file
- `--behaviors-only`: Add only the Forms behaviors the project is missing. Components, standard elements, fonts, and `UISpriteSheet.png` are left alone.
- `--overwrite-behaviors`: Replace each Forms behavior the project already has with this release's version, when the two differ. Use it to update behaviors that an older Gum added. Any edits you made to those behavior files are lost. Behaviors that are not part of Forms are never touched, and a behavior linked to a shared file through its `SourcePath` is skipped and listed in the output. Each component that implements a replaced behavior gets the categories and states the new version adds, and its existing states keep their values.

{% hint style="info" %}
`--behaviors-only` and `--overwrite-behaviors` are available in January 2027, or now if building Gum from source.
{% endhint %}

## Examples

```
gumcli add-forms MyProject/MyProject.gumj
```

Output on success:

```
Added 45 component(s), 0 standard(s), and 33 behavior(s) to: /full/path/to/MyProject/MyProject.gumj
```

To update the behaviors of a project made with an older Gum, without adding any controls:

```
gumcli add-forms MyProject/MyProject.gumj --behaviors-only --overwrite-behaviors
```

The output lists each behavior that was replaced and each component that gained states:

```
Added 0 component(s), 0 standard(s), and 0 behavior(s) to: /full/path/to/MyProject/MyProject.gumj
Replaced 2 behavior(s) that differed from this release's.
  SliderBehavior
  ToggleBehavior
Added the replaced behaviors' new states to 1 element(s).
  MyToggle
```

To start a new project with Forms already in it, use the default `forms` template with [new](new.md) instead.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Forms controls were added |
| 2 | The path is not a `.gumx` or `.gumj` file, the project was not found, or the merge failed |
