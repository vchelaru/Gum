# Bottom-to-Top Stacking

## Introduction

By default a ScrollViewer stacks its children top-to-bottom. A bottom-up ScrollViewer, such as a chat display or console-style output, keeps its newest item at the bottom.

{% hint style="info" %}
`ReversesChildren` is available in January 2027, or now if building Gum from source.
{% endhint %}

## Creating the Layout

The ScrollViewer's `InnerPanel` stacks its children and grows with them. The following changes make it stack from the bottom:

1. `HeightUnits` of `RelativeToMaxParentOrChildren` makes the inner panel fill the ScrollViewer until its children outgrow it.
2. `ReversesChildren` places the first child at the bottom of the inner panel.
3. Each new item is inserted at the start of the children, so the newest item is at the bottom.

The following code shows how to achieve this:

```csharp
// Class scope
ScrollViewer scrollViewer;

// Initialize
var panel = new StackPanel();
panel.AddToRoot();
panel.Anchor(Anchor.Center);

scrollViewer = new ScrollViewer();
panel.AddChild(scrollViewer);
scrollViewer.Width = 400;
var innerPanel = scrollViewer.InnerPanel;
innerPanel.Height = 0;
innerPanel.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToMaxParentOrChildren;
innerPanel.ReversesChildren = true;

var button = new Button();
panel.AddChild(button);
button.Text = "Add Label";
button.Click += (sender, args) =>
{
    var label = new Label();
    label.Text = "Added at " + System.DateTime.Now.ToString("hh:mm:ss.ff");
    innerPanel.Children.Insert(0, label.Visual);
    scrollViewer.ScrollToBottom();
};
```

<figure><img src="../../../.gitbook/assets/24_06 06 37.gif" alt=""><figcaption><p>Labels added to a bottom-up stack</p></figcaption></figure>
