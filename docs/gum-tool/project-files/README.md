# Project Files

## Introduction

A Gum project consists of several files and folders created and managed by the Gum tool. This page describes each file type, what it contains, and whether it should be included in version control.

## Folder Structure

A typical Gum project has the following layout:

```
MyProject.gumj
.gumfcs
ProjectCodeSettings.codsj
TextureCoordinateSettings.tcsj
MyProject.user.setj
Screens/
  MainMenu.gusj
  MainMenuAnimations.ganj
Components/
  Controls/
    Button.gucj
    Button.codsj
    ButtonAnimations.ganj
Standards/
  Text.gutj
  Sprite.gutj
Behaviors/
  ButtonBehavior.behj
FontCache/
  Font12Arial.fnt
  Font12Arial.bmfc
  Font12Arial_0.png
EventExport/
  gum_events.json
```

The layout above uses the JSON format (`.gumj`), which new projects use. Projects created in older versions of Gum may use the XML format (`.gumx`) instead. See [JSON and XML Formats](#json-and-xml-formats) below. Not all files and folders are present in every project. For example, `EventExport/` is only created once a change is made in the Gum tool.

## Project File (.gumj/.gumx)

The `.gumj` file is the main project file opened by the Gum tool. It is a JSON file containing project-wide settings such as canvas size, font ranges, and display options. It also contains references to all screens, components, and standard elements in the project. Older projects use an XML project file with the `.gumx` extension, which holds the same data.

For details on project settings, see the [Project Settings](../project-properties.md) page.

## Element Files

Element files define the screens, components, standard elements, behaviors, and animations that make up your project. New projects save element files in JSON format (see [JSON and XML Formats](#json-and-xml-formats) below for the XML counterparts). Either way, element files store paths relative to the project and contain no machine-specific data. These files should always be committed to version control.

### Screen Files (.gusj/.gusx)

Located in the `Screens/` folder. Each screen in your project is saved as a separate `.gusj` file containing instances and their property values organized by state.

### Component Files (.gucj/.gucx)

Located in the `Components/` folder. Each component is saved as a `.gucj` file with the same structure as screen files. Components can be organized in subfolders within `Components/`.

### Standard Element Files (.gutj/.gutx)

Located in the `Standards/` folder. These define default property values for built-in element types such as Text, Sprite, Container, ColoredRectangle, and others.

### Behavior Files (.behj/.behx)

Located in the `Behaviors/` folder. Behaviors define required state categories for components. For example, `ButtonBehavior.behj` requires that a component have Enabled, Disabled, Highlighted, and Pushed states. For more information, see the [Behaviors](../gum-elements/behaviors/README.md) page.

### Animation Files (.ganj/.ganx)

Animation files are saved alongside their parent element. For example, a component named `Button` would have its animations stored in `ButtonAnimations.ganj` in the same folder as `Button.gucj`. These files store animation sequences that reference states by name. For more information, see the [Animation Tutorials](../tutorials-and-examples/animation-tutorials/README.md).

## JSON and XML Formats

Every project and element file type has a JSON form and an XML form:

| Content | JSON | XML |
| --- | --- | --- |
| Project | `.gumj` | `.gumx` |
| Screen | `.gusj` | `.gusx` |
| Component | `.gucj` | `.gucx` |
| Standard element | `.gutj` | `.gutx` |
| Behavior | `.behj` | `.behx` |
| Animation | `.ganj` | `.ganx` |

JSON is the recommended format, and new projects use it. It also works with Native AOT, which `XmlSerializer` does not. The Gum tool picks the format from the file's extension.

To move an XML project to JSON, conversion is explicit and non-destructive. Nothing converts your project automatically, and converting never deletes or modifies the original XML:

* In the Gum tool, use **Content → Convert to JSON…**.
* From the command line, run `gumcli convert-to-json <project.gumx>`.

Both write a `.gumj` sibling of your `.gumx`, plus a JSON sibling for every Screen/Component/StandardElement/Behavior/animation file the project references, in the same folder as the existing XML file.

## Settings Files

### ProjectCodeSettings.codsj

A JSON file storing project-wide code generation configuration including the output library, root namespace, using statements, and generation behavior. These settings are configured through the [Code Tab](../code-tab/README.md). This file should be committed to version control so all team members share the same code generation settings.

Individual elements may also have their own `<ElementName>.codsj` files saved alongside the element file (e.g., `Button.codsj` next to `Button.gucj`). These store per-element code generation settings such as namespace overrides and generation behavior.

### TextureCoordinateSettings.tcsj

A JSON file storing texture coordinate editor preferences such as whether snap-to-grid is enabled and the grid size. This is a project-level setting that can be shared across the team, so it is safe to commit to version control.

### \<ProjectName>.user.setj

A JSON file storing per-user UI state such as which tree nodes are expanded in the project tree. The filename is derived from your project filename (e.g., `GumProject.gumj` produces `GumProject.user.setj`). This file is automatically created for each user and **should not be committed** to version control. Each user has different expanded nodes, so committing this file causes unnecessary churn.

## Font Character Set File (.gumfcs)

A text file containing the set of Unicode characters to include when generating bitmap fonts. This file is automatically created with default characters (ASCII 32-126 and Latin Supplement 160-255) when the project is saved. The **Use Font Character File (.gumfcs)** option on the **Fonts** page of the [Settings window](../fonts.md) controls whether the Gum tool reads this file to determine font character ranges.

If customized, this file should be committed to version control so all team members generate fonts with the same character set.

## FontCache Folder

The `FontCache/` folder contains auto-generated bitmap font files:

* `.fnt` files contain character positions, sizes, and kerning information
* `.bmfc` files are Bitmap Font Generator configuration files used as input to the font generation tool
* `.png` files are font atlas images containing the rendered characters

These files are generated by the `bmfont.exe` tool bundled with the Gum tool. They are regenerated automatically when font settings (font family, size, style, or character ranges) change. For details on the `.fnt` file format and creating custom fonts, see the [Bitmap font generator (.fnt)](../bitmap-font-generator-.fnt.md) page.

{% hint style="info" %}
FontCache files are typically committed to version control because regenerating them requires the same fonts to be installed on each developer's machine. Teams where all members have matching font installations can optionally exclude this folder.
{% endhint %}

## EventExport Folder

The `EventExport/` folder contains `gum_events.json`, an event log that tracks changes made in the Gum tool:

* Element additions, deletions, and renames (screens, components, standard elements)
* Instance additions, deletions, and renames
* State and state category renames

This is an append-only log. Deleting a screen adds a "deleted" event rather than removing earlier entries. Events are grouped by a hashed username for privacy and automatically expire after 14 days when the project is loaded.

This file is transient and user-specific. It **should not be committed** to version control.

## Missing Source Files (GUM0004)

If the Gum tool opens a project whose project file references an element (screen, component, or standard element) but the matching element file is not found on disk, the element still appears in the tree with a red "!" indicator. This can happen when an element file is deleted, renamed, or moved outside the Gum tool — for example by a version-control operation that removes the file while the project is open.

When this happens the Gum tool reports a **GUM0004** error in the [Errors tab](../editor-tab.md), naming the element and the path where its file was expected (for example `Components/Button.gucj`). The element itself is still present in memory, so the project keeps working. To resolve the error, either:

* **Restore the missing file** — undo the deletion or move it back to the expected location, then reload the project.
* **Re-save the element** — saving the element (for example by editing it) recreates the file from the in-memory copy.

GUM0004 is a listed error only; it does not block saving the project.

## Missing Referenced External File (GUM0006)

An instance or element variable that references an external file, such as a Sprite's `Source File` (including `.achx`/`.achj` animation chains), or a `Custom Font File`, can point at a path that does not exist on disk, for example after a typo, a rename, or a moved file.

When this happens the Gum tool reports a **GUM0006** warning in the [Errors tab](../editor-tab.md), naming the instance and the path it referenced. To resolve it, either point the variable at the correct file or restore the missing file to the expected location.

## Invalid Enum Variable Value (GUM0007)

Gum saves variables that pick from a fixed list of options, such as `Width Units`, `X Units`, and `Children Layout`, as plain numbers rather than names. A file that has been hand edited, merged badly, or written by a tool using a different set of options can end up holding a number that matches none of the options.

When this happens the Gum tool reports a **GUM0007** error in the [Errors tab](../editor-tab.md), naming the element, the state, the variable, and the number it found. To resolve it, select the element and pick a valid option for that variable in the **Variables** tab.

Gum treats an unrecognized `Width Units`, `Height Units`, `X Units`, or `Y Units` value as `Absolute`, so the element still renders and the rest of the project keeps working. Other variables holding an unrecognized number may behave unpredictably until you correct them.

{% hint style="info" %}
Available in October 2026, or now if building Gum from source.
{% endhint %}

## File Name Case Mismatch (GUM0008)

A project can reference a file whose name differs from the file on disk only by letter case: a Sprite's `SourceFile` set to `Textures/Hero.png` when the file is saved as `Textures/hero.png`, or a component named `Button` whose file is `Components/button.gucx`. Windows ignores the difference, so the project works there, but on a case-sensitive file system such as Linux the file is not found.

When this happens the Gum tool reports a **GUM0008** entry in the [Errors tab](../editor-tab.md), naming what referenced the file, the name it used, and the name on disk. It is a warning on a file system where the file still loads and an error where it does not. The entry names where the reference lives: the element and instance (such as `Menu.Logo`), the `.achx` or `.fnt` file that loads the texture and the element that uses it, or the project setting (single pixel texture, localization file, behavior). To resolve it, rename the file to match the reference, or change the reference to match the file.

When the project itself stores the reference (a Sprite's `SourceFile`, the single pixel texture, or a localization file), the entry has a **Fix** button that changes every such reference to the name on disk. Element changes can be undone with Ctrl+Z; changes to the project settings (single pixel texture, localization files) cannot be undone. If two files differ only by letter case, Fix explains this and changes nothing; delete or rename one of them first. A reference inside another file, such as an `.achx` frame, has no Fix button and must be edited in that file.

`gumcli check` reports GUM0008 for every file the project loads at runtime. Besides element files and the files elements reference, this covers behavior files, localization files, element animation files, and the textures that a `.fnt` or `.achx` file names. These belong to the whole project rather than one element, so the Errors tab lists them whichever element is selected. A mismatched animation file is always an error, because the game never connects its animations to the element, on any file system.

## Font Range Entry That Matches No Font (GUM0010)

A project file can hold a character range for one specific font, in the `FontRangeEntries` list next to the project-wide `FontRanges` value. Each entry names a font in its `FontFamily` and the characters to include in its `Ranges`. For a font file, `FontFamily` is the project-relative path exactly as a Text names it. For an installed font, it is the family name.

```json
"FontRangeEntries": [
  { "FontFamily": "Fonts/Icons.ttf", "Ranges": "57344-57400" }
]
```

An entry applies only when a Text uses the font it names. A font file matches by its whole path, so `Fonts/Icon.ttf` does not match a Text that uses `Fonts/Icons.ttf`, and an absolute path does not match a relative one. The direction of the slashes does not matter. An installed font matches by family name, ignoring letter case.

When no Text uses the font an entry names, the Gum tool reports a **GUM0010** warning in the [Errors tab](../editor-tab.md), naming the entry. The entry has no effect until it matches a font, so a typo looks the same as the setting doing nothing. To resolve it, correct the `FontFamily` to match the name or path the Text uses, or remove the entry. The [Fonts](../fonts.md#ranges-for-one-font) page edits these entries and shows the same warning on the row. `gumcli check` reports GUM0010 too.

## Invalid Font Range (GUM0011)

A font range is a comma separated list of characters and ranges, such as `32-126,160-255`. Each item is either a single character code or a `start-end` pair, written as numbers with no spaces. A value like `50-40`, where the end comes before the start, `abc`, or `32-126, 160-255` with a space is not valid.

When a range is not valid, the font is still created but without the characters you asked for. The BMFont font generator uses the default range instead, and the KernSmith font generator skips each part it cannot read, which can leave the font with no characters from that entry. The Gum tool reports a **GUM0011** warning in the [Errors tab](../editor-tab.md), naming the font and the range it found. The project-wide range is checked as well as each font's own entry. To resolve it, correct the range on the [Fonts](../fonts.md#character-ranges) page or in the project file. `gumcli check` reports GUM0011 too.

## Text Outside Its Font Range (GUM0012)

A font only has the characters in its ranges. When a Text's value, in any state, has a character its font's ranges leave out, the Gum tool reports a **GUM0012** warning in the [Errors tab](../editor-tab.md), naming the Text and the character codes. At runtime the character draws as `?`. To resolve it, add the codes to the font's range on the [Fonts](../fonts.md#character-ranges) page. Line breaks and tabs are not checked, and neither is a Text that uses a pre-built `.fnt` file. `gumcli check` reports GUM0012 too.

## Value That Does Not Fit Its Type (GUM0019)

A variable saved as `float` or `int` must hold a number, and a `bool` variable must hold `true` or `false`. A hand-written file can save `Width` as a `float` holding `wide`. Nothing loads that as a number, so the variable does not do what the file says. `gumcli check` reports **GUM0019** as an error, naming the variable, the state, and the value it found. To resolve it, set the variable to a number (or `true`/`false`).

## Duplicate Names (GUM0020, GUM0021, GUM0022)

Names inside one element must be unique, because Gum finds an item by name and takes one of the matches. The Errors tab and `gumcli check` report an error when an element has:

* two instances with the same name (**GUM0020**)
* two states with the same name, in the element or within one category, or two categories with the same name (**GUM0021**)
* the same variable or list twice in one state with different values (**GUM0022**, a warning in a Behavior)

To resolve it, rename or delete all but one of them. For a variable, Gum uses the last value and keeps the others in the file. Delete them there, or right-click the variable in the Gum tool, pick **Make Default**, and set the value again.

## Element Referenced Twice (GUM0023)

The project file lists each Screen, Component, Standard Element, and Behavior once. When the same name is listed twice, the file loads as two items with one name. `gumcli check` reports **GUM0023** as an error, and `gumcli codegen` skips that element until the extra reference is deleted from the `.gumx` file.

## Parents That Form a Loop (GUM0024)

Following the `Parent` of one instance to the next must end at an instance with no parent. When instance A has B as its parent and B has A (or an instance is its own parent), none of them can be placed. `gumcli check` reports **GUM0024** as an error naming the loop, for example `A -> B -> A`. The parents can also come from variables a component exposes, set on an instance of it. To resolve it, clear or change the `Parent` of one instance in the loop.

## Screen Used as a Type (GUM0025)

A Screen is a whole page and cannot be used inside another element. `gumcli check` reports **GUM0025** as an error when an instance's type is a Screen, or when a component's `Base Type` is a Screen. The Gum tool does not allow either; a hand-written file can. To resolve it, use a Component instead.

## State the Category Does Not Have (GUM0026)

A variable that selects a state, such as `Switch.ModeState`, must name a state that exists in that category (or in the instance type's uncategorized states for `State`). When it names a state that is not there, such as `Nope` in a `Mode` category that has only `On` and `Off`, the selection does nothing and generated code does not compile. `gumcli check` reports **GUM0026** as an error listing the states that do exist. To resolve it, correct the name or add the state to the category.

## Variable of an Instance That Does Not Exist (GUM0027)

A variable such as `Ghost.Text` sets a property on the instance `Ghost`, so the element, or one of its base elements, must contain an instance with that name. When the file holds such a variable for an instance that does not exist, the value is ignored. `gumcli check` reports **GUM0027** as a warning and does not block code generation. The Gum tool can leave these variables behind, for example after an instance is deleted, and does not show them, so its Errors tab does not list GUM0027. The same applies to a variable on a child of an instance, such as `Bar.FillArea.Visible`, when the type of `Bar` has no instance `FillArea`. If you edit the file by hand, delete the variable or add the instance.

## Variable With an Unknown Type (GUM0028)

Each variable stores the name of its type, such as `float`, `HorizontalAlignment`, or the name of a state category. When that name is none of those, for example `Blorp`, the value cannot be converted and generated code that uses it does not compile. `gumcli check` reports **GUM0028** as a warning. To resolve it, correct the type name in the element file.

## Behavior File Missing (GUM0031)

The project file can list a behavior whose file is not on disk, for example after the file was renamed or deleted. The behavior then loads empty, so the requirements it places on components that use it are never checked. `gumcli check` reports **GUM0031** as a warning naming the behavior and the path it expected, and it does not block code generation. To resolve it, restore the file or delete the behavior from the project file.

## Missing Behavior (GUM0032)

A component lists the behaviors it uses by name. When a name matches no behavior in the project, for example after the behavior was renamed or deleted, the requirements of that behavior are never checked. `gumcli check` reports **GUM0032** as an error naming the behavior. To resolve it, add the behavior to the project or remove it from the component.

## Behavior Variable Requirements (GUM0033)

A behavior can require a variable with a given name and type, such as a `bool` named `IsOn`. When a component that uses the behavior has no such variable, or has it with a different type, code that relies on the behavior does not work. `gumcli check` reports **GUM0033** as an error naming the behavior, the variable, and the required type. To resolve it, add or expose a variable with the required name and type.

## Parent That Does Not Exist (GUM0034)

An instance's `Parent` names another instance in the same element. When no instance has that name, for example after the parent was renamed or deleted, the instance is not attached where the file says. A parent such as `Bar.FillArea` names the child `FillArea` inside the instance `Bar`, so it is also missing when the type of `Bar` has no instance `FillArea`. A `Parent` that a component exposes names an instance inside that component. `gumcli check` reports **GUM0034** as an error naming the instance, the missing parent, and the state. To resolve it, set `Parent` to an existing instance or clear it.

## Stale Parent Variable (GUM0048)

A state can hold a `Parent` variable for an instance the element no longer has, for example after the instance was deleted or the element was copied or merged. When that variable also names a parent that does not exist, `gumcli check` reports **GUM0048** as an error naming the element, the variable, and the state. To resolve it, remove the variable from the element's file.

## Component Variable Naming a Missing Component (GUM0049)

Some variables hold the name of a component, such as a ListBox's `FrameworkElementTemplate`. Deleting that component keeps the name, so the variable names a component the project no longer has. `gumcli check` reports **GUM0049** as a warning naming the variable and the state. To resolve it, pick another component in the Variables tab or clear the value.

## Behavior Default Naming a Missing Component (GUM0054)

A behavior's **Default Implementation** names the component that generated code uses for that control. When the project has no component with that name, for example after it was deleted, the control gets no default. The **Errors** tab and `gumcli check` report **GUM0054** as a warning naming the behavior and the component. To resolve it, select the behavior and pick another component or `<None>` in the Variables tab.

## Unreadable Code Settings File (GUM0058)

An element's `.codsj` file is empty or damaged, for example cut off or left with merge conflict markers. The **Errors** tab and `gumcli check` report **GUM0058** as an error naming the file. Until it is fixed:

* Gum does not generate code for the element or for elements that use it.
* Renaming or deleting the element leaves its code files as they are. After a rename, a message says which custom code file to move by hand.
* Gum does not look for [orphaned code files](../code-tab/orphaned-code-files.md).

To resolve it, repair the file or restore it from version control. Deleting the file gives the element the default code settings. If you renamed the element, move its custom code file by hand first. Then use **Content** > **Scan for Orphaned Code Files**.

Gum finds these files while it looks for orphaned code files, so it reports nothing when the project has no **Code Project Root**.

## Visible Sprite or NineSlice With No Texture (GUM0050)

A visible Sprite or NineSlice with an empty `Source File` draws nothing. Games often assign the texture in code, so this check runs only when asked: `gumcli check --warn-missing-textures` reports **GUM0050** as a warning naming the element and instance. A Sprite inside a component instance is reported as `Row1.Icon` on the element that clears its `Source File` or makes it visible, and only once, on the component, when the component itself has no `Source File`. The tool's Errors tab never shows it. A Sprite with a `Render Target Texture Source` is not reported. To resolve it, set `Source File` or hide the instance.

## Instance of a Missing Type (GUM0035)

Each instance has a type, which is a component or standard element in the project. When the project has no element with that name, the instance cannot be created. `gumcli check` reports **GUM0035** as an error naming the instance and its type. To resolve it, add the missing element or change the instance's type.

## State Variable Without the State Suffix (GUM0036)

A variable that selects a state of a category is named after the category with a `State` suffix, such as `ButtonModeState`. Older versions of Gum saved some of these variables without the suffix, and generated code that uses them may not compile. `gumcli check` reports **GUM0036** as a warning naming the variable and the name it should have. To resolve it, rename the variable as the message says.

## Animation Chain Offsets With a Non-Center Origin (GUM0037)

The FlatRedBall AnimationEditor positions each frame of an `.achx` relative to the center of the Sprite. When a Sprite plays an `.achx` whose frames have offsets but its `XOrigin` or `YOrigin` is not `Center`, the animation drifts as frames change size. `gumcli check` reports **GUM0037** as a warning naming the Sprite and the `.achx`. To resolve it, set both origins to `Center`.

## Malformed Element File (GUM0038)

An element file that is not valid XML or JSON, for example after a hand edit left a tag unclosed, or that has an empty entry Gum cannot use, such as a variable without a name, does not load, while the rest of the project still does. `gumcli check` reports **GUM0038** as an error naming the element and the problem: the empty entry, or the parser's message, which usually gives the line and column. To resolve it, fix the file in a text editor.

## Element File Load Problem (GUM0039)

Loading the project can report a problem with an element file that has no more specific code, such as a file whose element name differs from the name the project file lists. `gumcli check` reports **GUM0039** as a warning, and the message names the problem. To resolve it, change the file or the project file so the two agree.

## Ignored File Content (GUM0040)

Loading skips XML elements and JSON properties it does not know, such as `<States>` wrapped around states or a JSON property spelled `states` instead of `States`. The content inside them is lost. `gumcli check` reports **GUM0040** as an error naming the ignored element or property. To resolve it, rename it as the message says.

## Git Conflict Markers (GUM0041)

A merge or rebase can leave git conflict markers (`<<<<<<<`, `=======`, `>>>>>>>`) in an element file. The file is then not valid XML or JSON, so the element does not load. `gumcli check` reports **GUM0041** as an error naming the file. To resolve it, resolve the conflict in your editor and reload the project.

## Unreadable Animation File (GUM0042)

An element's animations are saved in a file next to the element file. When that file cannot be read, for example because it is damaged, the element's animations are not checked. `gumcli check` reports **GUM0042** as an error naming the reason. To resolve it, fix or delete the animation file.

## Animation Keyframe That Uses a Missing State or Animation (GUM0043, GUM0044)

An animation keyframe either applies a state of the element or plays another animation. When the state does not exist (**GUM0043**) or the animation does not exist (**GUM0044**), for example after it was renamed, the keyframe does nothing. `gumcli check` reports both as errors naming the animation, the keyframe time, and the missing name. To resolve it, change or delete the keyframe.

## Animation Keyframe Without a Name (GUM0057)

An animation keyframe names the state it applies, the animation it plays, or the event it raises. A keyframe whose name is missing or empty does nothing. This usually comes from an animation file that was edited by hand. `gumcli check` reports **GUM0057** as a warning naming the animation and the keyframe time. To resolve it, delete the keyframe or give it a name in the animation file.

## Category Name Collision in Generated Code (GUM0045)

Code generation creates an enum and a state property for each category, named after it, plus a class for the element. When a category name produces a name that another category or the class already uses, such as categories named `Mode` and `ModeState`, the generated code does not compile. `gumcli codegen` reports **GUM0045** as an error naming the clash. To resolve it, rename a category.

## Forms Component With an Unsupported Base Type (GUM0046)

With Forms code generation, a component must inherit from `Container` or have a Forms behavior. `gumcli codegen` reports **GUM0046** as an error for a component that does neither. To resolve it, change its base type to `Container` or add a Forms behavior.

## Check That Failed (GUM0056)

One of Gum's own error checks stopped unexpectedly on an element or on the project. The row names the check. Any errors that check would have found are missing from the list, and all other checks still ran.

This is a problem in Gum rather than in your project, though a damaged file can cause it. Please [report it](https://github.com/vchelaru/Gum/issues) and include the full error, which is in the **Output** tab or in what `gumcli` prints.

## Version Control (.gitignore)

The following `.gitignore` entries are recommended for Gum projects:

```
# Gum - user-specific settings (expanded tree nodes)
*.user.setj

# Gum - transient event log
**/EventExport/gum_events.json
```

{% hint style="info" %}
If all team members have the same fonts installed, you can optionally also exclude the FontCache folder since it can be regenerated by the Gum tool.
{% endhint %}
