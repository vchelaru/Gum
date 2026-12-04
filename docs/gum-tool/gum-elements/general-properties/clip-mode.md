# Clip Mode

The `Clip Mode` property of a Container, or a component based on Container, controls how it hides children that cross its edges while [Clips Children](clips-children.md) is true. It has no effect while `Clips Children` is false.

* **Scissor** cuts children at the container's edges, so a child halfway outside shows its inside half. This is the default.
* **Bounds** hides every child that is not fully inside the container. Children are never cut, and the container draws in the same batch as the content around it, which costs fewer draw calls.

Bounds suits a list whose items scroll, such as the clip container of a ListBox: an item scrolled partly out of view disappears instead of showing a cut edge. Content that must show partially at the edge, such as long text in a TextBox, needs Scissor.

{% hint style="info" %}
`Clip Mode` is available in January 2027, or now if building Gum from source.
{% endhint %}
