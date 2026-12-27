---
name: gum-forms-controls
description: "Forms controls (FrameworkElement subclasses) and their relationship to the visual behind them. Triggers: Button, CheckBox, ListBox, ComboBox, TextBox, ScrollViewer, Gum.Forms.Controls, FlatRedBall.Forms.Controls, FrameworkElement, button.Visual, InteractiveGue, FormsControlAsObject, state machines, DefaultVisuals, ReactToVisualChanged."
---

# Gum Forms Controls Reference

## What They Are

Forms controls are classes inheriting from `FrameworkElement` (`MonoGameGum/Forms/Controls/FrameworkElement.cs`). Their names and API intentionally mirror WPF (Button, CheckBox, ListBox, TextBox, etc.), but the visual and layout engine is Gum (`GraphicalUiElement`/`InteractiveGue`), not WPF. A control reaches its visual through `Visual`; see **gum-architecture-layers** for the Forms, visual and Renderable layers and the user docs [Controls vs Visuals: What Goes Where](../../../docs/code/about/for-wpf-users.md#controls-vs-visuals-what-goes-where) and [Visual/Logical Tree Separation](../../../docs/code/about/for-wpf-users.md#visuallogical-tree-separation).

**WPF conventions that do NOT apply here:**
- No `Margin`, `Padding`, `HorizontalAlignment`, `VerticalAlignment` (in the WPF sense) on `FrameworkElement`
- No direct `Background`, `Foreground`, or `BorderBrush` properties — visual styling is done through states
- No WPF grid/dock/wrap panel auto-layout — sizing and positioning follow Gum's unit system (`X`, `Y`, `XUnits`, `YUnits`, `Width`, `Height`, `WidthUnits`, `HeightUnits`)

## The Visual / FrameworkElement Split

Every `FrameworkElement` has a `Visual` property of type `InteractiveGue` (which is `GraphicalUiElement`). The Visual owns all layout and rendering; the `FrameworkElement` is a logical/behavioral layer on top.

- `Visual.FormsControlAsObject` — back-link from the `InteractiveGue` to its `FrameworkElement`
- `FrameworkElement.X/Y/Width/Height/etc.` — all forward to `Visual`; there is no separate logical sizing
- `ActualWidth` / `ActualHeight` — computed pixel values, read from `Visual.GetAbsoluteWidth/Height()`

**The control does not own or know its visual's internal structure.** The `Visual` is arbitrary and pluggable — the code-only default (`*Visual`/`Default*Runtime`), a tool-authored component with Forms behaviors, or a custom `InteractiveGue` subclass — and the control knows only the **named children** it looks up in `ReactToVisualChanged` (which may be absent). So "a Window has an `InnerPanelInstance` that fills it" is a property of *one visual*, not of `Window`. Any feature that depends on internal layout (e.g. sizing the content host to children) must live in a **visual**, never in the control, and cannot be assumed across visuals — which is why `WindowVisual.MakeSizedToChildren()` is on the visual. See **gum-forms-default-visuals**.

## Two Construction Paths

**Forms-first** (`new Button()`): The default constructor calls `GetGraphicalUiElementFor(this)` which looks up `DefaultFormsTemplates` (or the older `DefaultFormsComponents`) to find the registered visual type, instantiates it with `createFormsInternally: false`, and assigns it as `Visual`. This path requires the type to be registered before the constructor runs.

**Visual-first** (`new ButtonVisual()`): The `DefaultVisuals` classes (in `MonoGameGum/Forms/DefaultVisuals/`) are `InteractiveGue` subclasses that construct all child runtimes, set up the state machine, and then call `FormsControlAsObject = new Button(this)` in their constructor. The two-bool constructor `(bool fullInstantiation, bool tryCreateFormsObject)` controls this — `tryCreateFormsObject: false` skips creating the Forms object, used when the visual is being instantiated by a Forms-first control.

## ReactToVisualChanged

When `Visual` is assigned, `ReactToVisualChanged()` fires. Built-in controls look up named children in `RefreshNamedChildren` (internal), which `ReactToVisualChanged` calls:

```csharp
internal override void RefreshNamedChildren() =>
    _codeText.MoveTo(ref textComponent, FindNamedChild("TextInstance", textComponent));
```

**A new cached child is looked up and subscribed in `RefreshNamedChildren`, never directly in `ReactToVisualChanged`.** Hot reload runs it again on the same Visual, through `RefreshNamedChildrenAfterReload`, when children were added, removed or replaced. So it unsubscribes from the old child first, keeps what the control holds, and throws for a missing required child before changing anything. `IsRefreshingAfterReload` is true only during that call. Do not derive it from the Visual being set: a generated class runs its first `ReactToVisualChanged` after the `Visual` setter finished. A child whose absence makes a public member throw, and the panel that holds a control's content, are looked up with `FindNamedChild`, which keeps the removed one in use; `MoveContent` then moves the content to the panel that comes back. Any other child is let go, as after a restart. `NamedChildrenCoverageTests` checks all of this by reflection.

Subclasses may override `RefreshInternalVisualReferences` without calling base, so setup a control cannot do without (scroll bars, a MenuItem's sub-items) is also called from `ReactToVisualChanged`.

Named child lookup is the standard pattern — controls depend on specific child names being present in the visual. Properties like `Button.Text` silently no-op (or throw in `FULL_DIAGNOSTICS` mode) if the expected child is absent.

`ReactToVisualChanged` runs only when a non-null visual is assigned, so an override can dereference `Visual` freely. Assigning `Visual = null` detaches the visual, and only `ReactToVisualRemoved` runs.

## Visual States (Not WPF Styles)

Appearance changes are driven by a `StateSaveCategory` on the Visual. `UpdateState()` is called whenever interaction state changes and applies the correct state by name:

```csharp
Visual.SetProperty("ButtonCategoryState", stateName);
```

Common state names are defined as constants on `FrameworkElement` (`EnabledStateName`, `DisabledStateName`, `HighlightedStateName`, `PushedStateName`, `FocusedStateName`, etc.). The `GetState(string stateName)` method searches all categories on the Visual.

To customize appearance, either replace the Visual with a custom one that has different state variable values, or get and modify states directly via `control.GetState(...)`. For a deep dive into how variable values flow from save data through runtime application and how `RefreshStyles` pushes style changes to live Forms controls, see the **gum-variable-deep-dive** skill.

**Adding states is not a breaking change.** `Visual.SetProperty("XCategoryState", name)` silently ignores a category or state the visual doesn't have, so a control can set a new state set and older visuals simply don't change. When a new state should replace an old one, check that it exists and fall back: `TextBoxBase.UpdateStateForSingleOrMultiLine` sets `MultiNoWrap` only when `LineModeCategory` contains it, otherwise `Multi`. A Forms control that grows new states keeps working with every visual made before them.

## Class Hierarchy

```
FrameworkElement
├── ButtonBase (IInputReceiver)
│   ├── Button
│   ├── ToggleButton
│   ├── RadioButton
│   └── CheckBox
├── ItemsControl (→ ScrollViewer)
│   ├── ListBox
│   └── ComboBox
├── ScrollViewer
│   └── (also base of ItemsControl)
├── TextBoxBase (IInputReceiver)
│   ├── TextBox
│   └── PasswordBox
├── Panel
│   └── StackPanel
├── Label
├── ProgressBar (RangeBase)
├── Slider (ThumbRangeBase)
├── ScrollBar (ThumbRangeBase)
├── ListBoxItem
├── MenuItem
├── UserControl
└── Splitter
```

**User-codegen'd screens and components also inherit from `FrameworkElement`** when `OutputLibrary` is `GumForms` (the default for new projects). The generated partial class derives from `FrameworkElement` (or a matching built-in control when the element has Forms behaviors), so `this` inside `CustomInitialize` is a `FrameworkElement` — events like `AfterRefreshStyles` and overrides of `SaveRuntimeProperties` / `ApplyRuntimeProperties` are available on screens and components, not just on built-in controls like Button or Label. Only StandardElements (`Container`, `Text`, `Sprite`, etc.) remain non-Forms. See the **gum-tool-codegen** skill for how codegen picks the base class.

## Key Files

| Path | Purpose |
|------|---------|
| `MonoGameGum/Forms/Controls/FrameworkElement.cs` | Base class: Visual link, layout forwarding, state constants, construction |
| `MonoGameGum/Forms/Controls/Primitives/ButtonBase.cs` | Push/click/hold input handling |
| `MonoGameGum/Forms/Controls/ItemsControl.cs` | Items collection, InnerPanel management, ListBoxItemsInternal sync |
| `MonoGameGum/Forms/DefaultVisuals/` | Pre-built `InteractiveGue` subclasses that create state machines and Forms objects |
| `MonoGameGum/Forms/Controls/FrameworkElementExt.cs` | Extension helpers (AddToRoot, etc.) |

## Non-Obvious Behaviors

**Layout is Gum layout, not WPF layout.** A `Button` with default `Width = 128` and `WidthUnits = Absolute` is 128 pixels wide regardless of content — there is no WPF-style `Auto` sizing unless `WidthUnits = RelativeToChildren`. Do not expect WPF layout rules.

**`IsVisible` vs `Visibility`**: There is no `Visibility` enum. `IsVisible` maps directly to `Visual.Visible` (bool).

**Touch typing in web builds goes through an invisible HTML field, not `Keyboard`.** `BrowserTextTap` (`MonoGameGum/Input/BrowserTextInput.cs`) opens it and `InlineTextInput` (`GumCommon/Input/InlineTextInput.cs`) copies text and selection both ways each frame. The field must get focus inside the browser's own `touchend` event, because iPhones ignore a focus set later, in Gum's update.

**No color shortcut on the control.** To change a button's color, either modify the state's variables on the Visual, or access the child runtime directly (`(listBox.Visual as ButtonVisual)?.Background.Color = ...`). There is no `Background` property on `Button`.

**A control's constructor body runs after `ReactToVisualChanged`, so it must not overwrite a value a subclass set there.** The `Visual` is assigned in `FrameworkElement`'s constructor, and generated `partial class X : Slider` code runs `CustomInitialize` from `ReactToVisualChanged`. A derived constructor that assigns a default (`Slider.Initialize`, `ScrollBar`'s orientation, `RadioButton.GroupName`) guards it with a "was it set" flag (`IsMaximumSet`, `IsLargeChangeSet`, `hasAssignedOrientation`) or relies on the field's own default. Do not re-assign a property to the value its field already holds.

**`ReactToVisualChanged` can fire before child references exist.** If `Visual` is reassigned at runtime, all `GetGraphicalUiElementByName` lookups re-run. Code that caches Visual children must refresh inside `ReactToVisualChanged` (`RefreshNamedChildren` for a built-in control), not in the constructor.

**`ParentFrameworkElement` walks the Visual parent chain**, skipping non-Forms Gue nodes, until it finds a Gue whose `FormsControlAsObject` is a `FrameworkElement`. It does not just return the direct parent.

**Re-adding a child is safe through the helpers, not through the raw collection.** `AddToRoot`, `GraphicalUiElement.AddChild` (both overloads), `FrameworkElementExt.AddChild`, and `Window`/`ScrollViewer.AddChild` do nothing when the child is already under that parent, and move it when it is under another. They all funnel through `GraphicalUiElement.AddChild(GraphicalUiElement)`; a raw `Children.Add` of an existing child still duplicates it.

**A new control type needs a role in `GumCommon/Forms/AriaSnapshot.cs` (`RoleOf`).** `GetAriaSnapshot` maps controls by type; an unmapped control is hoisted like a panel, so only its text shows. Pin the mapping in `MonoGameGum.Tests/Forms/AriaSnapshotTests.cs`.
