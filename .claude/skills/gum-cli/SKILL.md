---
name: gum-cli
description: Using gumcli to build and check Gum screens and components without the editor. Triggers: making or changing a Gum project's UI, gumcli edit, describe, check, screenshot, an operations file, setVariables. To change gumcli itself, see gum-cli-development.
---

# Using gumcli

`gumcli <command> --help` is the full reference, and `ai-reference/gum-cli.md` lists the commands. From this checkout, run it with `dotnet run --project Tools/Gum.Cli -- <command>`. Changing gumcli's code is [gum-cli-development](../gum-cli-development/SKILL.md).

## The loop

1. `gumcli new <path>` creates a project with all the Forms controls. Skip it for an existing project.
2. `gumcli describe <project>` lists the elements, and `gumcli describe <project> <element> [--instance <name>]` the variables with their current values.
3. Write an operations file and run `gumcli edit <project> <ops.json>`. `gumcli edit --help` has a complete example, and `--schema` lists every operation.
4. `gumcli fonts <project>` generates missing fonts, then `gumcli screenshot <project> <element> --output <file.png>` renders the result. Look at the picture.

`edit` saves nothing when an operation fails or the edit adds an error, so fix the file and run it again. Don't edit element files by hand.

## Fewer operations

- `addInstance` takes `values`, `anchor`, `dock` and `margin`, so most objects need one operation.
- `setVariables` changes several variables on one instance or a list of them. `add` changes a number from its current value, such as 20 wider, and `multiply` scales it, such as `1.2` for 20% wider.
- `copyInstance` copies an instance with everything inside, in the same element or with `toElement` into another. `moveInstanceToElement` moves it. Read what they print: values in category states are not copied, so set those with `setVariables`.
- A color is one value: `"FillColor": "#5C3E2C"`. `"#5C3E2C80"` sets the alpha too.
- `anchor` and `dock` are the Alignment tab's buttons: `"anchor": "Center"`, `"dock": "Fill"`. Text gets its text alignment too.
- A Polygon's shape is one value: `"Points": [[0, 0], [32, 0], [16, 32], [0, 0]]`. The last point repeats the first.

## What goes wrong

- **A size is only pixels when its units are `Absolute`.** `Height` 40 on a `Controls/ButtonStandard` is 40 more than its content, because its `HeightUnits` is `RelativeToChildren`. `edit` prints the units of such a size. Set `HeightUnits` to `Absolute` for 40 pixels.
- **An instance picks a category's state with the variable `<Category>State`**, such as `"LevelState": "Low"`.
- **`TextureAddress` `Custom` also sets the texture coordinates.** Put your own coordinates in the same `setVariables`, or after it. An earlier operation's are replaced.
- **Change a custom variable's type with `setVariableType`,** which converts the values set for it. Removing and adding the variable loses them.
- **Use the ready-made controls.** The project listing marks the usual one of each kind with `default for`, such as `Controls/ButtonStandard`. For a bar that only shows a value, `Elements/PercentBar`.
