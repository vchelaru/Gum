# Source File

### Introduction

The Source File property determines the file that is used by the Sprite. Sprite Source Files support the following formats:

* .png files
* .jpg and .jpeg files
* .bmp files
* .gif files (animated GIFs show only their first frame)
* .achx and .achj files (AnimationChains)
* Images from URLs

Gum rejects any other extension, including .tga. To use one of those images, save it in one of the supported formats first. Each runtime loads its own subset of these files; see [Supported Files](../../../code/files-and-fonts/supported-files.md) for what each runtime loads.

<figure><img src="../../../.gitbook/assets/image (93).png" alt=""><figcaption><p>Sprite displaying the FlatRedBall logo</p></figcaption></figure>

If a Sprite has an empty Source File or if it references a missing file, then the missing file texture is displayed.

<figure><img src="../../../.gitbook/assets/image (2) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1).png" alt=""><figcaption><p>Sprite with a missing or emtpy Source File</p></figcaption></figure>

### Setting a PNG Source File

Source File can be set by typing a value or using the **...** button to browser for a file.

All files are added as paths relative to the .gumj project.

<figure><img src="../../../.gitbook/assets/image (94).png" alt=""><figcaption><p>Sprite referencing UISpriteSheet.png located in the same folder as the .gumj file</p></figcaption></figure>

If a file is referenced outside of the .gumj folder, then Gum asks if you would like to copy the file or reference it outside of the current directory. Usually files should be copied to the project folder to keep the entire Gum project portable.

<figure><img src="../../../.gitbook/assets/image (95).png" alt=""><figcaption><p>Gum asking whether a file should be copied or referenced in its current location.</p></figcaption></figure>

### ACHX Files

Gum natively supports referencing Animation Chain XML files (.achx), which you create with the [AnimationEditor](https://github.com/vchelaru/FlatRedBall2/releases/tag/animationeditor-latest). Download the latest AnimationEditor from that page.

Once you have created an .achx file, you can reference it the same as a .png by entering its name or selecting it with the **...** button.

<figure><img src="../../../.gitbook/assets/30_18 48 51.gif" alt=""><figcaption><p>Animated sprite referencing an .achx file</p></figcaption></figure>

To play the animation, check **Animate**. The Sprite plays the first chain in the file unless **Current Chain Name** selects a different one. **Current Chain Name** alone does not start playback.

{% hint style="info" %}
.achx files are XML files which reference one or more other PNG files. If you are moving an .achx file be sure to also move the referenced PNG files.
{% endhint %}

#### Per-Frame Offsets and Sprite Origin

Frames in an .achx can carry per-frame `RelativeX` / `RelativeY` offsets, typically authored in the AnimationEditor to keep visual content (e.g. the bottom of a collapsing object) anchored as the source rectangle changes size from frame to frame.

The AnimationEditor authors these offsets against a **center-anchored** Sprite. When a Sprite in Gum plays back an .achx with non-zero offsets, set both **XOrigin** and **YOrigin** to **Center** so the offsets compensate as intended.

{% hint style="warning" %}
If the Sprite's origin is left at the default (top-left) and its Width/Height units track the source file (such as `PercentageOfSourceFile`), frames that change size will drift. Typically the visual will appear to climb or slide as the animation progresses, even though the offsets look correct in the AnimationEditor. The Gum tool will surface a warning in the Errors tab when it detects this combination.
{% endhint %}

### Referencing URLs

Gum Sprites can also reference URLs. Gum can display images from URLs with standard file extensions such as .png and .jpg

<figure><img src="../../../.gitbook/assets/image (96).png" alt=""><figcaption><p>Gum Sprite referencing an image of Super Mario World from gameuidatabase.com</p></figcaption></figure>

Sprites can also reference images without extensions, such as urls from [https://picsum.photos/](https://picsum.photos/)

<figure><img src="../../../.gitbook/assets/image (97).png" alt=""><figcaption><p>400x320 image referenced from Lorem Picsum</p></figcaption></figure>
