# Central Styling in Code

## Introduction

A code-only game can build each screen's controls in code and keep every styling decision in one place. This page combines four styling tools into that setup:

1. Colors and fonts on `Styling.ActiveStyle`
2. One visual for every control of a type
3. Variants, such as a danger button, made by subclassing a control
4. Text styles for labels

The `// Initialize` code in the next four sections belongs in one method, such as `GameStyle.Apply`, which runs once after Gum is initialized and before any screen creates a control. Controls read the style when they are created, so a control created earlier keeps the old look.

If one of Gum's packaged themes is close to the look you want, start from the theme and change its colors instead. See the [Themes](../themes/README.md) page.

## Colors and Fonts

`Styling.ActiveStyle.Colors` sets the colors that every control uses. The following code sets the main color and the background of text inputs and lists:

```csharp
// Initialize
Styling.ActiveStyle.Colors.Primary = new Color(40, 90, 160);
Styling.ActiveStyle.Colors.InputBackground = new Color(20, 24, 32);
```

For the full list of colors, and for fonts through `Styling.ActiveStyle.Text`, see the [Styling Using ActiveStyles](styling-using-activestyles.md) page.

## One Visual for Every Control of a Type

`FrameworkElement.DefaultFormsTemplates` decides which visual a control gets when it is created. A subclass of the control's default visual changes the look of every control of that type. The following code gives every `Button` a bordered background:

```csharp
public class GameButtonVisual : ButtonVisual
{
    public GameButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        Background.ApplyState(Styling.ActiveStyle.NineSlice.Bordered);
    }
}
```

```csharp
// Initialize
FrameworkElement.DefaultFormsTemplates[typeof(Button)] =
    new VisualTemplate((_, createForms) => new GameButtonVisual(tryCreateFormsObject: createForms));
```

The visual's constructor can set anything the [Styling Individual Controls](styling-individual-controls.md), [Styling Using States](styling-using-states.md) and [Adding and Removing Visual Children](adding-and-removing-visual-children.md) pages show on a single control.

{% hint style="info" %}
Slider and scroll bar thumbs are buttons too, so they also use `GameButtonVisual` unless `SliderThumb` or `ScrollBarThumb` has its own template.
{% endhint %}

## Variants

A variant is a subclass of a control with its own template. Gum looks up the template for the control's own type first, then for its base types, so a subclass without a template looks like its base control. The following code adds a `DangerButton` drawn in the `Danger` color:

```csharp
public class DangerButton : Button { }

public class DangerButtonVisual : GameButtonVisual
{
    public DangerButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        BackgroundColor = Styling.ActiveStyle.Colors.Danger;
    }
}
```

```csharp
// Initialize
FrameworkElement.DefaultFormsTemplates[typeof(DangerButton)] =
    new VisualTemplate((_, createForms) => new DangerButtonVisual(tryCreateFormsObject: createForms));
```

## Text Styles

`LabelVisual` has one state for each text style in `Styling.ActiveStyle.Text`, from `Tiny` through `Title`. A `Label` variant applies one of these states in its visual. The following code adds a `Heading` label that uses the `H1` style:

{% hint style="info" %}
Label text style states are available in December 2026, or now if building Gum from source.
{% endhint %}

```csharp
public class Heading : Label { }

public class HeadingVisual : LabelVisual
{
    public HeadingVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject)
    {
        ApplyState(States.H1);
    }
}
```

```csharp
// Initialize
FrameworkElement.DefaultFormsTemplates[typeof(Heading)] =
    new VisualTemplate((_, createForms) => new HeadingVisual(tryCreateFormsObject: createForms));
```

Text sizes other than 18 need a font creator such as KernSmith. See the [Styling and Fonts](styling-using-activestyles.md#styling-and-fonts) section.

## Building a Screen

Screen code creates controls and lays them out, with no styling code. The following code runs after `GameStyle.Apply`:

```csharp
// Initialize
var panel = new StackPanel();
panel.AddToRoot();
panel.Anchor(Anchor.Center);
panel.Spacing = 8;

var heading = new Heading();
heading.Text = "Options";
panel.AddChild(heading);

var playButton = new Button();
playButton.Text = "Play";
panel.AddChild(playButton);

var deleteButton = new DangerButton();
deleteButton.Text = "Delete Save";
panel.AddChild(deleteButton);
```

