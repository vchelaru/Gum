# Upgrading File (GUMX) Version

## Introduction

Gum project files include a `Version` tag which is used by the Gum tool and Gum runtimes to determine how to handle the file.

Unless otherwise stated below, these version upgrades are optional - you can continue to use old versions.

## Upgrading Versions

{% hint style="danger" %}
Upgrading your Gum version can make changes to your project which cannot be undone. Before performing any upgrades, be sure to back up your project, or start with a clean commit in Git.
{% endhint %}

To upgrade to the newest version:

1. Open your project in the Gum tool.
2. Select **Content** -> **Upgrade Project to Version N…**. The item is disabled when your project is already at the newest version.
3. Read what the upgrade changes in your project, then click **Upgrade**.

Without the tool, [gumcli edit](../../cli/edit.md#setprojectproperty) raises the version with the `setProjectProperty` operation. It makes the same changes and prints the same warnings.

{% hint style="info" %}
The **Upgrade Project** menu item is available in January 2027, or now if building Gum from source. Before it, upgrade by hand as described below.
{% endhint %}

### Upgrading by Hand

Changing the number in the file skips the check for what the upgrade affects, and does not keep the old outline of shapes (see [Version 3](#version-3)). Use it only to upgrade to a version other than the newest without gumcli.

1. Close the Gum tool.
2. Open your Gum project file (`.gumx`) in a text editor.
3. Change the number in the `<Version>` tag, for example `<Version>1</Version>`, and save the file.
4. Open the project in the Gum tool, then select **File** -> **Save All**.

## Version 1

The initial file version, which was used until February 2026.

## Version 2

**Required Gum Tool Version**: February 2026

This version uses XML Attributes to greatly reduce the size of XML files and to make manual editing and diffing of files easier.

✅No manual changes are needed to your project beyond changing the version number.

❗Be sure that your entire team is using the new version of the Gum (February 2026 or later) before making any upgrades, and once the upgrade has been made, make sure that no one on your team is still making Gum changes on V1. This can cause a "hybrid" file which is partially V2 and partially V1, which can break a project.

After changing the version number:

1. Open the Gum project in the Gum tool
2. Select File->Save All to save all files to disk using the new attribute format.

You should notice significant reduction in file size and number of lines. The following files will be affected by this change:

* Screen files
* Component files
* StandardElementSave files
* Main Gum project file

Before:

<figure><img src="../../.gitbook/assets/22_08 35 48.png" alt=""><figcaption></figcaption></figure>

After:

<figure><img src="../../.gitbook/assets/22_08 49 01.png" alt=""><figcaption></figcaption></figure>

Note that the file savings vary by project type and by content type.

The savings are both in file size, but also in line number which makes comparing files in diffs much easier than before. Here are some typical savings in line count. These were taken from the Cranky Chibi Cthulhu game ([https://store.steampowered.com/app/2631990/Cranky\_Chibi\_Cthulhu/](https://store.steampowered.com/app/2631990/Cranky_Chibi_Cthulhu/))

* GumProject .gumx file: 620 -> 180 lines
* PauseMenu Component: 513 -> 248 lines
* GameScreenGum Screen: 798 -> 381 lines
* SplashScreenGum Screen: 63 -> 37 lines
* PlayerHud Component: 2646 -> 1309 lines
* Circle Standard Element File: 165 -> 72 lines

## Version 3

**Required Gum Tool Version**: 2026 May (or later)

This version unlocks the expanded **Circle** and **Rectangle** shape variables — fill, gradient, drop shadow, stroke-and-fill, and antialiasing — along with the Circle `Radius` -> `Width`/`Height` change. The tool only shows these new variable categories for projects at version 3 or later, so a project still at version 2 keeps the new shape variables hidden even on a tool build that supports them.

At version 3, outlines of **Circle** and **Rectangle** are 2 pixels wide by default and take their color from the stroke color variables. **Upgrade Project** and gumcli keep your old 1 pixel outline and its color. If you change the version number by hand, set `Stroke Width` and the stroke color on both standard elements yourself.

If your game's code turns on a gradient for a **Circle** or **Rectangle** from your project, set the gradient's colors, positions and radii in code too. At version 3 they start from the values on the standard elements.

Unlike Version 2, which is a real XML-format change requiring a **File** -> **Save All** to rewrite every file, Version 3 uses the **same XML format** as Version 2. The version bump exists only to unlock the new variable surface and to make older tool builds refuse the file rather than silently dropping the new variables on the next save. There is no format conversion.

❗Be sure that your entire team is using the new version of Gum (2026 May or later) before making this upgrade. As with Version 2, mixing tool versions across a team can produce a "hybrid" file which can break a project.

{% hint style="info" %}
New projects created with the 2026 May tool (or later) are stamped Version 3 automatically. Only projects created before this release need the manual bump.
{% endhint %}

## Version 4

**Required Gum Tool Version**: 2026 July (or later)

This version unlocks the `Localize Text` variable on the **Text** standard element, which controls whether that instance's text is translated when a localization database is loaded. The tool only shows and back-fills this variable for projects at version 4 or later, so a project still at version 3 keeps it hidden even on a tool build that supports it.

✅No manual changes are needed to your project beyond changing the version number.

Version 4 uses the **same XML format** as Version 3. The version bump exists only to unlock the new variable and to make older tool builds refuse the file rather than silently dropping it on the next save. There is **no format conversion or Save All step**, you only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 July or later) before making this upgrade. As with previous versions, mixing tool versions across a team can produce a "hybrid" file which can break a project.

{% hint style="info" %}
New projects created with the 2026 July tool (or later) are stamped Version 4 automatically. Only projects created before this release need the manual bump.
{% endhint %}

## Version 5

**Required Gum Tool Version**: 2026 October (or later)

This version unlocks the `Color Operation` variable on the **Sprite** and **NineSlice** standard elements (Modulate, Color Texture Alpha, Add). The tool only shows and back-fills this variable for projects at version 5 or later, so a project still at version 4 keeps it hidden even on a tool build that supports it.

✅No manual changes are needed to your project beyond changing the version number.

Version 5 uses the **same XML format** as Version 4. There is **no format conversion or Save All step**, you only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 October or later) before making this upgrade.

{% hint style="info" %}
New projects created with the 2026 October tool (or later) are stamped Version 5 automatically.
{% endhint %}

## Version 6

**Required Gum Tool Version**: 2026 November (or later)

This version changes the name of the generated font files for fonts loaded from a font file, such as `Fonts/Icons.ttf`. At Version 5 and below, the name only used the file's name, so `Fonts/Icons.ttf` and `Other/Icons.ttf` shared one `.fnt` and only one of them was ever generated. At Version 6, the name also includes a short code made from the file's path, for example `FontCache/Font18Icons_ttf_3fa91c2b.fnt`, so each file gets its own. Fonts that are installed on the system, such as `Arial`, keep their names.

⚠️Changing the version number is not enough if your game ships generated font files. After the upgrade, Gum looks for the new names and no longer finds the old ones, so text using a font file falls back to the default font until the new files exist. Open the project in the Gum tool so it generates the new files, copy them into your game's `FontCache` folder, and delete the old font file entries. A project that only uses system fonts, or that generates its fonts at runtime, needs nothing else.

Version 6 uses the **same XML format** as Version 5. There is **no format conversion or Save All step**, you only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 November or later) before making this upgrade.

{% hint style="info" %}
New projects created with the 2026 November tool (or later) are stamped Version 6 automatically.
{% endhint %}

## Version 7

**Required Gum Tool Version**: 2026 November (or later)

This version unlocks the `Shader Parameters` variable on a render target **Container**. When the container has a `Source Shader File`, the **Variables** tab lists the parameters the shader declares, and the tool saves your edits in this variable. The tool only shows and back-fills it for projects at version 7 or later.

✅No manual changes are needed to your project beyond changing the version number.

Version 7 uses the **same XML format** as Version 6. There is **no format conversion or Save All step**, you only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 November or later) before making this upgrade.

{% hint style="info" %}
New projects created with the 2026 November tool (or later) are stamped Version 7 automatically.
{% endhint %}

## Version 8

**Required Gum Tool Version**: 2026 December (or later)

This version unlocks the `Raise Children Events Outside Of Bounds` variable in the **Behavior** category of the standard elements that have children events. When it is true, children placed outside the object's bounds, such as the resize borders of a Window, still receive the cursor. The tool only back-fills it into the standard elements of projects at version 8 or later.

✅No manual changes are needed to your project beyond changing the version number.

Version 8 uses the **same XML format** as Version 7. There is **no format conversion or Save All step**, you only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 December or later) before making this upgrade.

{% hint style="info" %}
Available in December 2026, or now if building Gum from source. New projects created with the 2026 December tool (or later) are stamped Version 8 automatically.
{% endhint %}

## Version 9

**Required Gum Tool Version**: 2026 December (or later)

This version turns on the built-in BBCode text effects, such as `[Wave]` and `[Rainbow]` (see [Text Effects](../../code/standard-visuals/textruntime/bbcode.md#text-effects)). In a project below version 9, these tags are drawn as plain text. It also unlocks setting a NineSlice's [Custom Frame Texture Coordinate Width](../gum-elements/nineslice/custom-frame-texture-coordinate-width.md) per side.

The upgrade lists the texts in your project that use one of these tags. Check your game's code for them too, since Gum cannot see text set there.

Version 9 uses the **same XML format** as Version 8. There is **no format conversion or Save All step**. You only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2026 December or later) before making this upgrade.

{% hint style="info" %}
Available in December 2026, or now if building Gum from source. New projects created with the 2026 December tool (or later) are stamped Version 9 automatically.
{% endhint %}

## Version 10

**Required Gum Tool Version**: 2027 January (or later)

This version unlocks the `Is Filled` and fill color variables on [Polygon](../gum-elements/polygon/README.md). The tool only back-fills them into the Polygon standard element of projects at version 10 or later.

✅No manual changes are needed to your project beyond changing the version number.

Version 10 uses the **same XML format** as Version 9. There is **no format conversion or Save All step**. You only change the `<Version>` number.

❗Be sure that your entire team is using the new version of Gum (2027 January or later) before making this upgrade.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. New projects created with the 2027 January tool (or later) are stamped Version 10 automatically.
{% endhint %}

## Version 11

**Required Gum Tool Version**: 2027 January (or later)

This version changes how Gum finds an element's animation file, such as `Components/PopupAnimations.ganx`. Below version 11, Gum finds it by its name. At version 11, each element lists its animation file in its own file (`.gusx`, `.gucx` or `.gutx`), and Gum loads only the files listed there. The Gum tool keeps the list up to date when you add, rename or delete animations.

✅After changing the version number, open the project in the Gum tool. Gum adds each element's existing animation file to the element's list and saves the elements. Running [gumcli edit](../../cli/edit.md#setprojectproperty) with `setProjectProperty` makes the same change.

⚠️If you change the version number and run your game without opening the project in the Gum tool first, your game loads no animations, since no element lists its animation file yet.

Version 11 uses the **same XML format** as Version 10. There is no **Save All** step.

❗Be sure that your entire team is using the new version of Gum (2027 January or later) before making this upgrade.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. New projects created with the 2027 January tool (or later) are stamped Version 11 automatically.
{% endhint %}

## Version 12

**Required Gum Tool Version**: 2027 January (or later)

This version lets a variable reference read a design token from a `.tokens.json` file, such as `Color = {Brand:color.primary}`. The Gum tool saves the token's value, and your game uses that saved value. See [Design Tokens](../design-tokens.md).

Version 12 uses the **same XML format** as Version 11. There is no **Save All** step.

❗Be sure that your entire team is using the new version of Gum (2027 January or later) before making this upgrade.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. New projects created with the 2027 January tool (or later) are stamped Version 12 automatically.
{% endhint %}
