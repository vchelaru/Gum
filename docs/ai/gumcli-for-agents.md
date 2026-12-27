# GumCli for Agents

[GumCli](../cli/README.md) (`gumcli`) lets an AI agent change a Gum project and check its own work without opening the editor. For the installation and one complete example, start with [Using Gum with AI](README.md). This page covers what each step can do beyond that example.

## Reading the results

* Results (JSON, file paths, summaries) go to **stdout**. Banners and progress go to **stderr**. For example, `gumcli check MyProject.gumj --json` prints only JSON to stdout.
* Exit code `0` is success, `1` is errors found, and `2` is a project that could not be loaded or invalid arguments.

## The agent loop

### 1. Look

Run [`describe`](../cli/describe.md) with no element to list the project's elements. With an element, it prints the exact variable names, types and allowed values to use in an edit.

### 2. Edit

Use [`edit`](../cli/edit.md) instead of writing element files by hand. It goes through the same code as the **Gum** tool, fails on a variable name the element does not have, and saves nothing when an operation fails or adds an error. `gumcli edit --schema` lists every operation.

* A Forms control's own properties, such as a Slider's `Minimum` or a CheckBox's `IsChecked`, are set with `setVariable` too.
* Rename with the `rename` operations instead of removing and adding again, so every reference follows the new name.
* Animations and keyframes are operations too (`addAnimation`, `addKeyframe`).

### 3. Validate

Run [`check`](../cli/check.md) after changing a project by hand or with other tools. It catches misspelled element names, which Gum otherwise drops without an error.

### 4. Generate fonts

Run [`fonts`](../cli/fonts.md) before the first screenshot and after using a new font, size or style. Without it, text can draw in the wrong font.

### 5. Verify visually

* [`screenshot`](../cli/screenshot.md) renders a Screen or Component to a PNG. Open the PNG and look at it. Repeat `--size` to check several window sizes at once.
* [`layout`](../cli/layout.md) prints where each instance ends up, which ones reach outside the canvas or their parent, and which texts don't fit.
* [`diff-screenshots`](../cli/diff-screenshots.md) renders every Screen and Component with both `monogame` and `raylib` and reports mismatches.
* [`svg`](../cli/svg.md) renders to SVG.

{% hint style="info" %}
`layout` and `screenshot --size` are available in January 2027, or now if building Gum from source.
{% endhint %}

### 6. Generate code

Run [`codegen`](../cli/codegen.md) after each edit so the game's C# classes match the project. Pass `--prune` to also delete generated files left behind by deleted or renamed elements. `codegen` finds its settings by itself. If it can't, run [`codegen-init`](../cli/codegen-init.md).
