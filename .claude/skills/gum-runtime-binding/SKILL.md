---
name: gum-runtime-binding
description: Gum runtime data binding — BindingContext, SetBinding on GraphicalUiElement visuals and FrameworkElement Forms controls (one shared engine), binding types (string, Binding, lambda), view model events bound to methods.
---

# Gum Runtime Binding

## One Engine, Two Kinds of Target

Visuals (`GraphicalUiElement`) and Forms controls (`FrameworkElement`) both implement `IBindingTarget` (`MonoGameGum/Forms/Data/IBindingTarget.cs`) and keep their bindings in a `PropertyRegistry`. A target property gets an `NpcBindingExpression`; a target method gets a `MethodBindingExpression`, which binds a view model event to it. `GumRuntime/GraphicalUiElement.Binding.cs` holds only BindingContext inheritance and thin `SetBinding` wrappers. FRB1 does not compile that file; it keeps its own visual engine in `../FlatRedBall/FRBDK/Glue/GumPlugin/GumPlugin/Embedded/GraphicalUiElement.Binding.cs`, and only the Forms side of this engine compiles there.

`FrameworkElement.BindingContext` delegates to its `Visual.BindingContext` — they share one context.

On a `Visual` swap, a context assigned on the old visual is copied to the new one (`CarryExplicitBindingContext`), so `SetBinding` bindings keep following the view model. A context the old visual only inherited from its parent is not copied; the new visual gets it when it is parented. After `ReactToVisualChanged`, every control-level binding re-evaluates its target (`PropertyRegistry.RefreshTargets`), so a bound property that lives on the visual (e.g. `Text`) shows the view-model value, not the new visual's authored one; it never writes to the source, and a binding with no source is left alone. Unbound properties keep what the new visual authors.

## BindingContext

Set on any `GraphicalUiElement` or `FrameworkElement`. Cascades automatically to all descendants unless overridden:

```csharp
root.BindingContext = viewModel;  // all children inherit it
child.BindingContext = other;     // explicit overrides inherited
child.BindingContext = null;      // no context; its children inherit the null
child.ClearBindingContext();      // inherits the parent's again
```

**An assigned `BindingContext`, null included, is the element's own, as WPF's local `DataContext` is.** `_hasLocalBindingContext` on the GUE records it; `ClearBindingContext()` (GUE and `FrameworkElement`) drops it. Nothing compares against the parent's value to decide "own": `NpcBindingExpression` captures `HasLocalBindingContext` for `ClearBinding` (`GumProperty.UnsetValue` means it inherited, and `PropertyRegistry.ClearBinding` calls `ClearBindingContext`), and `CarryExplicitBindingContext` copies an own context, null included, to a replacement Visual. Rows for null `Items` entries therefore have no context. Under `#if FRB` the FRB visual has no flag, so null still inherits there. Tests: `ExplicitNullBindingContextTests`.

Subscribes to `INotifyPropertyChanged` and updates bound UI properties on change.

**A BindingContext bound with `SetBinding` is the value its path resolves, null included.** The parent's context does not show through to the children; `ClearBinding` restores what the element had before it was bound, its own context or inheriting (`IBindingTarget.SetIsBindingContextBound`). The path is read from the parent's context (`IBindingTarget.InheritedBindingContext`), never from the context the binding sets. Losing the source (removal from the parent, the parent's context becoming null) also gives null, or `FallbackValue` when set (`NpcBindingExpression.ResetTarget`). Tests: `BoundBindingContextNullTests`, `BoundBindingContextScenarioTests`.

**A `BindingContext` set inside a `BindingContextChanged` handler is applied at once, and the outer event then still reaches the later handlers with the older context.** Bindings skip that stale event (`UntypedBindingExpression.OnTargetBindingContextChanged`); a handler should read `BindingContext`, not `args.NewBindingContext`. Tests: `NestedBindingContextTests`.

**Leaving the root pauses the subtree's bindings; every element keeps its context.** Any parent change that takes an element from anywhere under the GumService `Root` to outside every live root (`RemoveFromRoot`, `Root.Children.Clear`, `Parent = null` on a nested child, moving into a detached panel) sets `_isLeftRoot` on it (`HandleBindingParentChanged` walks both parent chains with `GetBindingRootKind`; GumService sets `PausesBindingsOfRemovedChildren` on its `Root`, the `FrameworkElement.PopupRoot`/`ModalRoot` setters and `ListBox.GetPopupTargetRoot` (for roots `ResolvePopupRoots` returns) set `KeepsBindingsOfChildrenLive`, and a root in `AdditionalPopupRootPairs` counts as live without the flag, so an open drop-down, submenu or modal moved out of `Root` stays live), and `SetBindingsPaused` walks the subtree calling `PropertyRegistry.SetPaused` on each visual and its Forms control. A paused expression detaches from its source without `ResetTarget` (targets, a bound `BindingContext` and bound `Items` keep their values; if the context became null meanwhile, `Resume` resets them as a live binding would) and ignores context-change events (`IBindingTarget.AreBindingsPaused`); entering any live root tree again by any parent resumes the whole subtree (clearing descendants' own `_isLeftRoot`), re-attaching to the current context. A bound `Items` keeps its collection, and the ItemsControl's own `CollectionChanged` subscription, while paused. Moving within the root tree, moving between detached parents and leaving `PopupRoot`/`ModalRoot` do not pause: popups such as a ComboBox drop-down leave and rejoin those roots on every open and close. `RemoveFromManagers` (also called by Forms `RemoveFromRoot`) leaves `BindingContext` alone, so an element only in managers, never in the root, stays live after it.

## GraphicalUiElement Binding (Visuals)

`SetBinding(string, Binding)` takes every `Binding` option. The string and lambda overloads build a `Binding`; their `toStringFormat` is a numeric specifier that becomes `StringFormat = "{0:" + spec + "}"`:

```csharp
element.SetBinding("X", nameof(vm.Position));           // basic
element.SetBinding("Text", nameof(vm.Gold), "N0");      // numeric format specifier, not "{0:N0}"
element.SetBinding("Width", new Binding(nameof(vm.W)) { Mode = BindingMode.TwoWay });
```

**A visual binding that does not set `Mode` is VM to UI only** (`IBindingTarget.DefaultBindingMode`, OneWay on a visual, TwoWay on a Forms control). States, `SetProperty`, localization and variable references set visual properties and raise `PropertyChanged`, so a TwoWay default would write them into the view model (a localized `Text` would overwrite its string ID). A derived visual writes back with `PushValueToViewModel()` (`NpcBindingExpression.PushTargetToSource`), which an unset mode allows and an explicit `OneWay` blocks. `Binding.IsModeSet` tells unset from an explicit TwoWay. Tests: `VisualBindingEnginePinTests`.

## FrameworkElement Binding (Forms)

Three binding styles; visuals take the same three.

### 1. String-based

```csharp
textBox.SetBinding(nameof(TextBox.Text), nameof(vm.Name));
```

Shorthand — wraps the string in a default `Binding` object internally.

### 2. Explicit Binding object

```csharp
var binding = new Binding(nameof(vm.IsEnabled))
{
    Mode = BindingMode.OneWay,
    Converter = new BoolToVisibilityConverter(),
    FallbackValue = false
};
checkBox.SetBinding(nameof(CheckBox.IsChecked), binding);
```

`Binding` properties: `Path`, `Mode` (OneWay/TwoWay/OneWayToSource), `UpdateSourceTrigger` (Default/PropertyChanged/LostFocus), `Converter`, `ConverterParameter`, `StringFormat`, `FallbackValue`, `TargetNullValue`.

### 3. Lambda / expression tree

```csharp
// Typed (preferred — compiler-checked, extracts "Child.Text" path):
textBox.SetBinding<MyVm>(nameof(TextBox.Text), vm => vm.Child.Text);

// Parameterless closure:
textBox.SetBinding(nameof(TextBox.Text), () => vm.Child.Text);
```

Extension methods in `FrameworkElementExt.cs`. `BinderHelpers.ExtractPath()` walks the expression tree to produce a dotted path string, then creates a `Binding` normally. Nested paths (e.g. `vm => vm.A.B.C`) are fully supported via `PropertyPathObserver`.

### 4. Compiled (typed delegates)

`SetCompiledBinding(ui, vmName, getter, setter?)` and `SetCompiledBinding(ui, getter, setter?)` (instance methods on `GraphicalUiElement` and `FrameworkElement`; the short form parses the getter's `[CallerArgumentExpression]` text, plain member access only, else `ArgumentException`). They build a normal `Binding` carrying an internal `CompiledBindingSource` (`Binding.cs`): the getter/setter replace `BuildGetter`/`BuildSetter`, the path still drives `PropertyPathObserver`. When the getter returns the target property's type, `NpcBindingExpression` writes through a closed `Action<TValue>` over the target setter (`CompiledTargetWriter`), so an update allocates nothing; any converter/format/null substitute, a LostFocus trigger or a type mismatch takes the normal boxed path. Not named `SetBinding`: a `(string, Func<TVm,TValue>)` overload would beat the existing untyped lambda calls (`SetBinding("Text", (Vm v) => v.Name)`) at compile time. Without a setter the binding is explicit OneWay. The explicit-name form keeps `[RequiresUnreferencedCode]`, since `vmProperty` is still resolved by reflection and a getter that skips it lets the trimmer drop it; only the short form, whose getter reads every path segment, suppresses IL2026. Tests: `CompiledBindingTests`.

## Index-Based Binding

Paths support integer indexer access via `[N]` syntax. Works in string paths, Binding objects, and lambdas:

```csharp
// String path
textBox.SetBinding(nameof(TextBox.Text), new Binding("Items[0].Text"));

// Lambda
textBox.SetBinding<MyVm>(nameof(TextBox.Text), vm => vm.Items[0].Text);

// Nested: index in the middle of a path
textBox.SetBinding(nameof(TextBox.Text), new Binding("Child.Items[1].Text"));
```

All binding features work with indexed paths: modes, converters, StringFormat, FallbackValue, LostFocus trigger.

**Collection change notification:** `PropertyPathObserver` subscribes to `INotifyCollectionChanged` on collections in indexed path segments. Any change to that collection re-walks the path below the index (`OnCollectionChanged`), so the binding follows the item now at the index; a `PropertyChanged` re-walks from its own segment, including the collection it holds. Each listener records its path level and detaching goes by level, not list position, because a level that is not `INotifyPropertyChanged` adds no listener. Out-of-bounds indexes resolve to null (triggering `FallbackValue` if set). Currently reacts to ALL collection changes regardless of whether the specific bound index is affected — this is intentionally broad for correctness; a future optimization could filter by index relevance.

**Limitations:** Dictionary/string key indexing is not supported.

**Implementation:** `BinderHelpers.ParseSegments()` splits paths into `PathSegment` structs (name + optional int index). `BuildGetter`/`BuildSetter` emit indexer calls via `Expression.MakeIndex` or `Expression.ArrayIndex`. `ExtractPath` handles `MethodCallExpression` (`get_Item`) and `IndexExpression` nodes from lambdas. `PropertyPathObserver` uses `GetIndexedValue()` after property resolution for indexed segments.

## Where Visuals and Forms Controls Differ

Only the default mode (above) and `UpdateSourceTrigger.LostFocus`, which never fires on a visual because it has no focus. Everything else, including conversions, `FallbackValue` on a broken path and the read-only target check, is the same engine.

## Key Files

| File | Purpose |
|---|---|
| `GumRuntime/GraphicalUiElement.Binding.cs` | Visual BindingContext inheritance, `SetBinding` wrappers, `PushValueToViewModel` |
| `MonoGameGum/Forms/Data/IBindingTarget.cs` | What a binding needs from its target; `FrameworkElement` and `GraphicalUiElement` implement it |
| `MonoGameGum/Forms/Data/PropertyRegistry.cs` | One target's bindings; picks a value binding (property) or an event binding (method) |
| `MonoGameGum/Forms/Data/MethodBindingExpression.cs` | View model event bound to a target method of any visibility, re-subscribed on context changes; a signature mismatch throws an `ArgumentException` naming the method, the event and both signatures |
| `MonoGameGum/Forms/Data/Binding.cs` | Binding config class + BindingMode + UpdateSourceTrigger + IValueConverter |
| `MonoGameGum/Forms/Data/NpcBindingExpression.cs` | Value binding — UpdateTarget, UpdateSource, PushTargetToSource |
| `GumCommon/Mvvm/PropertyPathObserver.cs` | Watches dotted paths, re-hooks on intermediate changes, weak listeners |
| `MonoGameGum/Forms/Data/BinderHelpers.cs` | Lambda path extraction, compiled getter/setter delegates |
| `MonoGameGum/Forms/Controls/FrameworkElementExt.cs` | Lambda SetBinding extension methods |
| `GumRuntime/BindableGue.cs` | Deprecated alias for GraphicalUiElement — do not use |

## Non-Obvious Behaviors

**A string path that misses a member reports once, never throws.** Every binding builds the message with `BinderHelpers.GetMissingPathMessage` and send it through `ElementSaveExtensions.ReportDiagnostic` (the `[Gum]` `PropertyAssignmentError` channel), once per binding and context type, when a non-null context is attached. Every once-only binding report is keyed this way (`BindingExpressionBase.ShouldReport`), so a report spent on a context inherited from the parent does not hide the same problem on the target's own view model. The check walks declared member types; past the root, a member the declared type lacks is judged on the object held there, and when that object is null it reports only for a sealed declared type.

**BindableGue is deprecated.** `GraphicalUiElement` now owns all binding logic. `BindableGue` exists only as a legacy alias.

**A null or empty `PropertyChanged` name means every property changed.** `PropertyPathObserver` re-reads the path from the level that raised it, for every binding on either kind of target. Tests: `BindingSourceNotificationTests`.

**Weak listeners in PropertyPathObserver.** Bindings use weak references to avoid memory leaks on deep paths.

**Compiled getters and setters are cached per (type, path).** `BinderHelpers.BuildGetter`/`BuildSetter` compile an expression tree once per pair; attaching a BindingContext only looks them up. A per-attach compile costs several KB and most of a millisecond per binding (`BindingAllocationTests`).

**A view model field is read but never written.** `PropertyPathObserver` resolves a public field at the leaf (`IsLeafField`), and `UntypedBindingExpression.SetSourceValue` skips it.

**What the visual engine used to throw on is reported once per binding and context type.** A value the target cannot take (`NpcBindingExpression.ReportFailedConversionOnce`) and a `PushValueToViewModel` to a source with no setter (`PushTargetToSource`) or to a field write one `[Gum]` warning; a null into a value type stays silent.

**Forms `StringFormat` is a composite format for one value and must contain `{0}`.** `SetBinding` throws (`BinderHelpers.GetStringFormatErrorMessage`) on a format `string.Format` rejects with one argument (`{1}`, an unclosed brace) and on one without `{0}`, which is what a C# `$"..."` interpolated format leaves behind; a specifier the value type rejects (`{0:Q}` on an int) throws only when the source member's type is known at SetBinding (context already set and no `FallbackValue`/`Converter`, or a visual lambda; `NpcBindingExpression.GetStringFormatSourceTypeErrorMessage`), and otherwise is reported once while the target shows `FallbackValue` or its default. The visual overloads' `toStringFormat` is a numeric specifier (`"N0"`) wrapped as `"{0:N0}"`; a valid composite format (`"{0:N0}"`) passed there is used as is, and a string that is neither throws `ArgumentException`.

**A converter that throws is caught and reported once per direction per binding** (`UntypedBindingExpression.Convert`/`ConvertBack`). `Convert` shows `FallbackValue` or the default; `ConvertBack` leaves the source unchanged, as does `UnsetValue` from it. On the way back a target value equal to `TargetNullValue` writes null and skips the converter (`NpcBindingExpression.SetValueToSource`). Text written to an integral source parses with `NumberStyles.Number` in the current culture, so `"{0:N0}"` text round-trips; text that still fails (`"$1,235"`, `""`) leaves the source unchanged and is reported once (`ReportFailedSourceConversionOnce`); during a focused TextBox edit the report waits for the edit to end (`OnTextEditEnded`).

**Forms bindings convert strings and integers to enum targets.** `BinderHelpers.ConvertToEnum` parses names ignoring case (as WPF's `EnumConverter` does) and maps numbers with `Enum.ToObject`; a value naming no member throws in `UpdateTarget`, while an unmatched edit written back to an enum source leaves the source unchanged.

**A `Nullable<T>` source or target converts as its `T`** (`NpcBindingExpression.TryConvert`, the one conversion both binding systems use). Empty text is not null: it writes null only when it equals the binding's `TargetNullValue`, otherwise it is a failed conversion that leaves the source unchanged. Tests: `NullableNumberWriteBackTests`.

**A bound target (Forms control or visual) resets when an attached BindingContext becomes null.** `NpcBindingExpression.ResetTarget` shows `FallbackValue`, else the value the property held before it was first bound (`UnboundTargetValue`, kept per property by `PropertyRegistry` across rebinds; `ClearBinding` restores it too); OneWayToSource and BindingContext targets are skipped, and binding before any context resets nothing. Visuals reset the same way (`CompiledBindingTests`). Tests: `BindingContextNullResetTests`, whose expected values go through `ContextResetExpectation`.

**A focused TextBox/PasswordBox with the PropertyChanged trigger is not rewritten mid-typing.** A source value raised during its own edit is deferred (`_hasDeferredTargetUpdate`) and shown on `LostFocus` or `EditCommitted`. Tests: `TextBoxPropertyChangedEditTests`.

**A source that changes while its target is being written is shown once the outermost update finishes** (`NpcBindingExpression.TargetWriteBatch`), for example a `TextChanged` handler that sets the bound view model property again. Only the outermost update repeats writes: once for every binding involved, then more up to a total that later repeats cannot raise; repeating inside nested updates multiplies the writes by the number of controls on the property. A setter that keeps another value than the one written is covered by the read-back in `SetValueToSource`. Tests: `TwoWayBindingCorrectedValueTests`, `TwoWayBindingSourceReReadTests`.

**A setter-only target property binds OneWay on every target.** Nothing may read the target without checking `CanRead` (`NpcBindingExpression.ShouldUpdateSource`, `NpcBindingExpression.PushTargetToSource`); a default TwoWay binding only pushes source values, and `OneWayToSource` on a setter-only target throws.

**A view model member with no setter still feeds a TwoWay binding; only `OneWayToSource` refuses it.** TwoWay is the Forms default mode, so a computed `FullName => ...` shown in a Label must keep working; `OneWayToSource` throws at attach (`BinderHelpers.GetReadOnlySourceMessage`). A private setter counts as a setter on both sides, as `PropertyInfo.SetValue` reaches it; on the source side one a base class declares is found through `BinderHelpers.AsDeclared`, since a `PropertyInfo` reflected from the derived type hides it. A value the user enters into such a binding is dropped and reported once (`NpcBindingExpression.ReportUnwritableSourceOnce`); "the user" means the change happened while `InteractiveGue.IsDispatchingInput` was true, so a value set from code stays silent (and FlatRedBall, which dispatches input itself, never reports).

**A write through a struct (`Position.X`, `Vector2.X`) changes a copy and assigns it back up the path** (`BinderHelpers.CompileStructWriteBackSetter`), so the view model is written only through the setter of the property holding the struct; the struct's own member may be a field. Past a runtime-resolved segment or a `Nullable<T>`, `BinderHelpers.SetOnRuntimeType` does the same by reflection. When that holder has no setter or is a view model field, the first dropped write reports once and `OneWayToSource` throws at attach (`BinderHelpers.GetUnassignableStructMessage`). Tests: `StructMemberPathWriteBackTests`.

**A Forms `OneWayToSource` binding writes the control's current value to each source it attaches to** (`UntypedBindingExpression.AttachToSource`), as WPF does. This is how a view model bound to `ListBox.SelectedItems` receives the live selection collection, which never raises `PropertyChanged` itself. `ClearBinding` resets the target only when it has a setter of any visibility (`NpcBindingExpression.HasTargetSetter`). Tests: `OneWayToSourceAttachTests`.

**`[DependsOn("Game.Gold")]` follows a dotted path.** `ViewModel` handles the root segment in `NotifyPropertyChanged` and watches the rest with a `PropertyPathObserver` on the root's value (weak, so the referenced VM never keeps the dependent alive); it attaches when the root is notified or on the first `PropertyChanged` subscription, and reports an unknown segment once through the `[Gum]` channel. The root may be non-public, including a private property a base view model declares (`FindPropertyInHierarchy` walks the base types); middle segments stay public only, as in `SetBinding` paths, and the leaf may be non-public because the observer matches it by `PropertyChanged` name. Undotted `[DependsOn]` is unchanged. Tests: `ViewModelDottedDependsOnTests`, `DottedDependsOnBindingTests`.

**Lambda extracts path at call time, not at update time.** `vm => vm.Child.Text` becomes the static path `"Child.Text"`. If `Child` is replaced, `PropertyPathObserver` re-hooks the listener chain automatically. An index in the lambda may be a constant or a captured variable, field or property (`v => v.Slots[i].Name` in a loop); `BinderHelpers.EvaluateIndex` reads its value once at the call. An index that reads the lambda parameter, calls a method or is not an `int` throws at `SetBinding`, naming the index. Tests: `LambdaCapturedIndexBindingTests`.

**ListBox `Items` is bindable.** `listBox.SetBinding(nameof(ListBox.Items), nameof(vm.Items))` works and keeps the list in sync with an `ObservableCollection` on the VM.

**`UpdateSourceTrigger.Default` is project-configurable.** `Binding.DefaultUpdateTriggers` lets a project register a default trigger per control type + property, resolved in `NpcBindingExpression.HookUpdateSource` before falling back to `PropertyChanged`. See [Default Update Triggers](../../../docs/code/binding-viewmodels/advanced-binding-options.md#default-update-triggers).

**Forms getters tell a null leaf from a broken path.** `BinderHelpers.BuildGetter` returns null for a null leaf (the target shows `TargetNullValue`) and `GumProperty.UnsetValue` for a null intermediate or a missing member (`FallbackValue`, also for a missing root member). Past the root, a segment the declared type lacks (an intermediate typed `object` or a base class) is resolved on the held object's runtime type at every read and write (`GetOnRuntimeType`/`SetOnRuntimeType`).
