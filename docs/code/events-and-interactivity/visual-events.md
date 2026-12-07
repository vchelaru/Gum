# Visual Events

## Introduction

Visuals in Gum provide a large number of events. Most Forms events are based on the events provided by their underlying visuals. Visual events may be needed if you intend to:

* Handle events specific to certain visuals
* Create custom controls, such as a button "from scratch"
* Access additional events which are not exposed by the event, such as HoverOver on a Button
* Access events on controls which normally do not have events, such as click events on a Label

## Visual Types with Events

Not all Visual Types support events. To support events, the visual type must inherit from InteractiveGue. Furthermore, HasEvents must be set to true. The following shows which types have support for events:

| Type                    | Supports Events | Default HasEvents |
| ----------------------- | --------------- | ----------------- |
| CircleRuntime           | ❌ Not Supported | -                 |
| ColoredRectangleRuntime | ❌ Not Supported | -                 |
| ContainerRuntime        | ✅Supported      | true              |
| NineSliceRuntime        | ✅Supported      | false             |
| PolygonRuntime          | ✅Supported      | false             |
| RectangleRuntime        | ❌ Not Supported | -                 |
| SpriteRuntime           | ❌ Not Supported | -                 |
| TextRuntime             | ✅Supported      | false             |

{% hint style="info" %}
Note that future versions of Gum may add support for events on runtimes so the table above may change, however, if this happens the HasEvents property will still default to false as to not break existing behavior. If your project needs events on any types which are not supported, please file an issue on GitHub or let us know on Discord.
{% endhint %}

## Available Events

The following events are available on visuals:

<table><thead><tr><th width="234">Event Name</th><th>Description</th></tr></thead><tbody><tr><td><code>Click</code></td><td>Event raised when this is clicked by a cursor. A click occurs when the cursor is over this and is first pushed, then released.</td></tr><tr><td><code>ClickBubbling</code></td><td>Event raised when this is clicked by a cursor. Unlike <code>Click</code>, which is only raised on the clicked element, this event is raised first on the clicked element, then bubbles up to its parents in sequence. If a control sets the argument <code>RoutedEventArgs</code> Handled to true, then parent objects will not have this event raised. This is useful for responding to a click anywhere on an element's surface, even when the click lands on a child.</td></tr><tr><td><code>ClickPreview</code></td><td>Event raised when this is clicked by a cursor. A click occurs when the cursor is over this and is first pushed, then released. Preview events are received by parents before children, and if the event is handled, children do not receive the event.</td></tr><tr><td><code>DoubleClick</code></td><td>Event raised when this is double-clicked by a cursor. A double-click occurs when the cursor is over this and the left moue button is clicked twice in rapid succession.</td></tr><tr><td><code>Dragging</code></td><td>Event raised every frame the primary button is held after pushing on this object, whether or not the cursor has moved. Unlike RollOver, it is raised even if the cursor is outside of the bounds of the object. This can be used if an object is to be moved by dragging since it will be raised even if the user moves the cursor quickly outside of its bounds.</td></tr><tr><td><code>EnabledChange</code></td><td>Event raised when the Enabled property changed.</td></tr><tr><td><code>HoverOver</code></td><td>Event raised every frame the cursor is over this object whether the cursor has changed positions or not.</td></tr><tr><td><code>LosePush</code></td><td>Event raised when this loses a push. A push occurs when the cursor is over this and the left mouse button is pushed. A push is lost if the left mouse button is released or if the user moves the cursor so that it is no longer over this while the mouse button is pressed.</td></tr><tr><td><code>MouseWheelScroll</code></td><td>Event raised when the mouse wheel has been scrolled while the cursor is over this instance. This event is first raised on children, then bubbles up to parents. If a control sets the argument Handled to true, then parent objects will not receive this event.</td></tr><tr><td><code>Push</code></td><td>Event raised when this is pushed by a cursor. A push occurs when the cursor is over this and the left mouse button is pushed (not down last frame, down this frame).</td></tr><tr><td><code>PushPreview</code></td><td>Event raised when this is pushed by a cursor. A push occurs when the cursor is over this and the left mouse button is pushed (not down last frame, down this frame). Preview events are received by parents before children, and if the event is handled, children do not receive the event.</td></tr><tr><td><code>RemovedAsPushed</code></td><td>Event raised when this is pushed, then is no longer the pushed visual due to a cursor releasing the primary button. This can be used to detect the end of a drag operation, or to reset the state of a button.</td></tr><tr><td><code>RightClick</code></td><td>Event raised when this is right-clicked by a cursor. A right-click occurs when the cursor is over this and is first pushed, then released.</td></tr><tr><td><code>RollOff</code></td><td>Event raised when the cursor first leaves this object. When the cursor moves straight onto another object, this is raised before the other object's <code>RollOn</code>.</td></tr><tr><td><code>RollOffIncludingChildren</code></td><td>Event raised when the cursor leaves this object and all of its children. Moving between this object and its children does not raise it. See <a href="#rollonincludingchildren-and-rolloffincludingchildren">RollOnIncludingChildren and RollOffIncludingChildren</a>.</td></tr><tr><td><code>RollOn</code></td><td>Event raised when the cursor first moves over this object. This is only received if the cursor is moved directly over this object. If it is instead moved over a child object which has its own events, then the parent will receive this event. When the cursor moves here straight from another object, that object's <code>RollOff</code> is raised first.</td></tr><tr><td><code>RollOnIncludingChildren</code></td><td>Event raised when the cursor moves over this object or any of its children after being outside all of them. Moving between this object and its children does not raise it. See <a href="#rollonincludingchildren-and-rolloffincludingchildren">RollOnIncludingChildren and RollOffIncludingChildren</a>.</td></tr><tr><td><code>RollOver</code></td><td>Event raised every frame the cursor is over this object and the Cursor has changed position. This event is not raised if the cursor has moved off of the object. For events raised when the cursor is not over this instance, see Dragging.</td></tr><tr><td><code>RollOverBubbling</code></td><td>Event raised when the mouse rolls over this instance. This event is raised top-down, with the child object having the opportunity to handle the roll over first. If a control sets the argument <code>RoutedEventArgs</code> Handled to true, then parent objects will not have this event raised.</td></tr></tbody></table>

Every input event passes `InputEventArgs` whose `InputDevice` is the device that raised it, usually the cursor. A gamepad can raise `Click`, and the device is null when code calls `CallClick()`. Gum reuses the args, so copy any value you need before the handler returns.

```csharp
// Initialize
visual.Push += (_, args) =>
{
    if (args is InputEventArgs inputArgs && inputArgs.InputDevice is ICursor cursor)
    {
        System.Diagnostics.Debug.WriteLine($"Pushed at {cursor.X}, {cursor.Y}");
    }
};
```

### Events on a Disabled Visual

A visual is disabled when its `IsEnabled` or the `IsEnabled` of any parent is false. Setting `IsEnabled` on a Forms control sets it on the control's visual.

A disabled visual still raises `RollOn`, `RollOff`, `HoverOver` and `RollOver`, so a disabled control still shows its [tooltip](../controls/tooltip.md). A handler reads the cursor from these events' args the same way as the `Push` example above.

A disabled visual does not raise `Push`, `PushPreview`, `Click`, `ClickPreview`, `DoubleClick`, `RightClick`, `ClickBubbling`, `RollOverBubbling` or `MouseWheelScroll`. It still takes the cursor, so an enabled parent behind it does not get `Push` or `Click` either.

### RollOff and RollOn Order

When the cursor moves directly from one element to another, Gum raises `RollOff` on the element the cursor left, then `RollOn` on the element it entered. A handler that sets state on `RollOn` and clears it on `RollOff` therefore works when the cursor crosses from one control to the next.

A handler can also assign `cursor.VisualOver`. Because `RollOff` runs first, a `RollOn` handler in the same frame sees the value a `RollOff` handler assigned.

### RollOnIncludingChildren and RollOffIncludingChildren

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

`RollOn` and `RollOff` treat a parent and its children as separate objects, so moving the cursor from a parent onto a child with events raises `RollOff` on the parent. `RollOnIncludingChildren` and `RollOffIncludingChildren` treat an object and everything inside it as one area, like `mouseenter` and `mouseleave` in HTML or `MouseEnter` and `MouseLeave` in WPF:

* Moving the cursor from outside onto a nested child raises `RollOnIncludingChildren` on every ancestor that did not already contain the cursor, outermost first.
* Moving between a parent and its children, or between children, raises nothing on the parent.
* Moving the cursor out of a nested child raises `RollOffIncludingChildren` on every object it left, innermost first.

These events are raised after `RollOff` and `RollOn` in the same frame. They are not routed, so there is nothing to handle. Like `RollOn`, only objects with `HasEvents` set to true receive them; a disabled object still does. The args are `InputEventArgs` whose `InputDevice` is the cursor.

The following code keeps a card highlighted while the cursor is over the card or any button inside it:

```csharp
// Initialize
card.RollOnIncludingChildren += (_, _) => highlight.Visible = true;
card.RollOffIncludingChildren += (_, _) => highlight.Visible = false;
```

## Event Examples

The following table provides examples on which events are raised when the user performs various actions. This can help provide context for how visual events are raised.

| User Action                                                                                                                                                                           | Events                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| User moves cursor over a Button, pushes, then releases the left mouse button.                                                                                                         | <ol><li><code>RollOn</code> is raised when the cursor moves over the button</li><li><code>RollOver</code> and <code>RollOverBubbling</code> are raised as the cursor moves over the button every frame, but are not raised if the cursor is stationary</li><li><code>HoverOver</code> is raised every frame the cursor is over the button, even if it is not moving</li><li><code>PushPreview</code> and <code>Push</code> are raised when the user first presses the left mouse button</li><li><code>ClickPreview</code>, <code>Click</code>, and <code>ClickBubbling</code> are raised when the user releases the button</li><li><code>LosePush</code> and <code>RemoveAsPushed</code> are raised when the user releases the left mouse button</li></ol>                                                                                                                                                                                                                                                                                           |
| User moves the cursor over a Button, pushes the left mouse button, moves the cursor off of the button while still holding the left mouse button, then releases the left mouse button. | <ol><li><code>RollOn</code> is raised when the cursor moves over the button</li><li><code>RollOver</code> and <code>RollOverBubbling</code> are raised as the cursor moves over the button every frame, but are not raised if the cursor is stationary</li><li><code>HoverOver</code> is raised every frame the cursor is over the button, even if it is not moving</li><li><code>PushPreview</code> and <code>Push</code> are raised when the user first presses the left mouse button</li><li><code>RollOver</code> is raised every frame the cursor moves over the button, and <code>Dragging</code> is raised every frame the button is held, even if the cursor is stationary</li><li><code>LosePush</code> is raised when the cursor moves outside of the Button's bounds</li><li><code>Dragging</code> is still raised every frame as the user holds the left mouse button, including while the cursor is outside of the Button's bounds</li><li><code>RemoveAsPushed</code> is raised when the user releases the left mouse button</li></ol> |

## Code Example: Polygon Hit Testing

The Polygon type can be used to create custom shapes. All events respect the shape of the polygon, including convex and concave shapes.

The following code shows how to create hit testing for polygons:

```csharp
// Class scope
Label label;

// Initialize
label = new Label();
label.X = 10;
label.Y = 10;
label.AddToRoot();

// Triangle pointing up
AddPolygon("Triangle", 10, new[]
{
    new Vector2(0, 100),
    new Vector2(50, 0),
    new Vector2(100, 100),
    new Vector2(0, 100),
});

// Tall pointed shape
AddPolygon("Tall", 140, new[]
{
    new Vector2(20, 0),
    new Vector2(40, 40),
    new Vector2(40, 160),
    new Vector2(0, 160),
    new Vector2(0, 40),
    new Vector2(20, 0),
});

// L shape (concave). The notch at the top right is outside the polygon.
AddPolygon("L Shape", 220, new[]
{
    new Vector2(0, 0),
    new Vector2(40, 0),
    new Vector2(40, 60),
    new Vector2(100, 60),
    new Vector2(100, 100),
    new Vector2(0, 100),
    new Vector2(0, 0),
});

// Class scope
void AddPolygon(string name, float x, Vector2[] points)
{
    var polygon = new PolygonRuntime();
    polygon.Name = name;
    polygon.X = x;
    polygon.Y = 40;
    polygon.SetPoints(points);
    polygon.HasEvents = true;

    polygon.RollOver += (_, _) =>
        label.Text = name + " rolled over at " + System.DateTime.Now;

    polygon.AddToRoot();
}
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAAA4VRXW_aQBD8K6t7sqWTdbi0DyA_pG1EK0U0AtQ2wii64A096T7Q3ZmQRvz36uwLLcSmfrC1O7O745kX8tVNakVG3tZISe2E3jgyWpL5s_Oosk9GSlx7YbTLJqjRijWhZFKr7Iew-Gi5QkLJd1x7Y3MoII5NaxWoLosIWVGiUD2gdWREbvgDSpDhPS71zogKrqrq1sjnjdGJ81boDWiukMKjNNzDnkJctFzB1gjtXVrql1IDAOy4hW07CwVofIK4aVZrLxQm6bglRlI25QoDkys8Q35CAfuz3h0UMGRnzTn620ZGEtWc4V-4u96h9g4KCM6OS31KmBkpv-3QQlkzln8sILmncJ9CEep31y05PI1L2QL3PkqOE-0nBxsCqsCEXdy_diMnpvGZe1wIhdnUPL1RclVVCzMzxjc-HQglQgsvuBS_kYxIcz_62uTW0FpVwa4BO5Z3p-Xp4n8CbjUurOB6I7GtKAwYDUeWq2Ow4WSMPWGBwFL6FnnPKHQCA9Y_9Bc5dIvjUh6FDS8qy_vuh7FhLzL40CusF-nelr8K6P6VG5j_4tujzXmgX_S5V3Iv0C248f8C9N9o-rQd0jE5_AGIeLjouQQAAA)

{% hint style="info" %}
If a PolygonRuntime has an open shape, then the hit test will register as if the last two points are connected.

<img src="../../.gitbook/assets/OpenShape.png" alt="" data-size="original">
{% endhint %}

## Code Example: Handling Visual Events

Visual events can be subscribed to on any control. The following code shows how to subscribe to a `Visual.HoverOver` event which is raised every frame that the cursor is hovering over the `Button`.

```csharp
// Initialize
Button button = new();
button.AddToRoot();
button.Anchor(Anchor.Center);
button.Visual.HoverOver += (_, _) =>
{
    button.Text = 
        $"Hovered at {DateTime.Now:HH:mm:ss.fff}";
};
```

<figure><img src="../../.gitbook/assets/21_04 46 25.gif" alt=""><figcaption></figcaption></figure>

## Code Example: Bubbling Click Events

The `Click` event is only raised on the element that was clicked. If you want to respond to a click anywhere on a container's surface — even when the click lands on a child — subscribe to `ClickBubbling` instead. It is raised first on the clicked element, then bubbles up to each parent in sequence.

The following code subscribes to `ClickBubbling` on a `StackPanel`. The handler runs whenever either child `Button` is clicked, because the event bubbles from the clicked button up to the panel.

```csharp
// Initialize
StackPanel panel = new();
panel.AddToRoot();
panel.Anchor(Anchor.Center);

Button first = new();
first.Text = "First";
panel.AddChild(first);

Button second = new();
second.Text = "Second";
panel.AddChild(second);

Label status = new();
status.AddToRoot();
status.Anchor(Anchor.Bottom);

// ClickBubbling is raised on the panel even though the click lands on a child Button.
panel.Visual.ClickBubbling += (sender, args) =>
{
    status.Text = "A button in the panel was clicked";
};
```

A handler can set `args.Handled` to `true` to stop the event from bubbling to further parents. For example, a child can mark the event handled so its parent's `ClickBubbling` handler does not run.
