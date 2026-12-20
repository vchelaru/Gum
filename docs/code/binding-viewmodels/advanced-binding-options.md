# Advanced Binding Options

## Introduction

Gum provides multiple options to control how binding behaves using the `Binding` type.

A binding connects two properties. The source is the ViewModel property, found on the control's `BindingContext`. The target is the UI property, such as a TextBox's `Text`.

## Lambda Binding

The recommended way to set up a binding is with a lambda expression, which provides compile-time checking, refactoring support, and (unlike a string path) safety under `PublishTrimmed` -- see the hint below. Lambda expressions are extension methods available on `FrameworkElement`.

A typed lambda specifies the ViewModel type explicitly:

```csharp
// Initialize
textBox.SetBinding<MyViewModel>(
    nameof(TextBox.Text),
    vm => vm.PlayerName);
```

A parameterless lambda supplies only the property path. Gum reads the value from the control's `BindingContext`, not from the variable in the lambda, so `BindingContext` must be set:

```csharp
// Initialize
MyViewModel vm = new();
textBox.BindingContext = vm;
textBox.SetBinding(
    nameof(TextBox.Text),
    () => vm.PlayerName);
```

Both approaches extract the property path from the expression at call time. The resulting binding behaves identically to a string-based binding.

## Compiled Binding

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

`SetCompiledBinding` reads the view model through a delegate you pass instead of reflection, so each update is a direct call. It works on Forms controls and visuals. When the getter returns the target property's own type, an update allocates nothing:

```csharp
// Initialize
// Score is an int; the cast makes the getter return X's type (float)
scoreText.SetCompiledBinding(nameof(scoreText.X), nameof(HudViewModel.Score),
    (HudViewModel vm) => (float)vm.Score);
```

The second argument names the property whose `PropertyChanged` triggers an update. When the getter only reads that property, leave the name out and Gum reads it from the getter:

```csharp
// Initialize
nameLabel.SetCompiledBinding(nameof(Label.Text), (PlayerViewModel vm) => vm.PlayerName);
```

This short form accepts only a plain property read such as `(PlayerViewModel vm) => vm.PlayerName` or `(PlayerViewModel vm) => vm.Stats.Name`. A getter that casts, calls a method or formats throws an `ArgumentException`, so pass the property name for those.

Pass a setter to write the control's value back to the view model. Without one, the binding is one way:

```csharp
// Initialize
nameBox.SetCompiledBinding(nameof(TextBox.Text),
    (PlayerViewModel vm) => vm.PlayerName,
    (vm, text) => vm.PlayerName = text);
```

`SetCompiledBinding` takes no converter or format. Format in the getter instead, for example `(ShopViewModel vm) => vm.Gold.ToString("N0")`.

## Using the Binding Class

A binding can also be set up using the name of the properties being bound:

```csharp
// Initialize
label.SetBinding(
    // UI property:
    nameof(label.Text),

    // ViewModel property:
    nameof(MyViewModel.LabelText));
```

{% hint style="warning" %}
This string-path overload resolves `LabelText` by reflection when the binding is applied. Under `PublishTrimmed`, a VM member reached *only* through a string-path binding can be removed by the trimmer if nothing else in your code references it directly. The binding then stops updating instead of throwing. The lambda overloads above avoid this: writing `vm => vm.LabelText` gives the compiler a direct reference to the property, which keeps the trimmer from removing it. Prefer lambda binding for any project that publishes with `PublishTrimmed` enabled.
{% endhint %}

A string path that names a property the `BindingContext` does not have, such as a misspelled name, does not throw. Gum writes one `[Gum]` warning for that binding naming the missing property, the `BindingContext` type and the bound property. The bound property shows the binding's `FallbackValue`, or the default of the property's type (such as `null` for `Text`) when none is set, on a Forms control and on a visual alike.

The SetBinding call shown above is a shortcut for creating a `Binding` object. The following code is functionally identical:

```csharp
// Initialize
// Binding is created using the ViewModel property
Binding binding = new(nameof(MyViewModel.LabelText));
label.SetBinding(
    // UI property:
    nameof(label.Text),
    binding);
```

The Binding instance can be modified by setting its properties on initializers. For example the following code shows how to update the binding to be one-way from the source (ViewModel) to the target (Label):

```csharp
// Initialize
Binding binding = new(nameof(MyViewModel.LabelText))
{
    Mode = BindingMode.OneWay
};

label.SetBinding(
    nameof(label.Text),
    binding);
```

## Nested Property Paths

The `Path` on a `Binding` supports dotted paths to bind through multiple levels of properties. For example, if a ViewModel has a `CurrentPlayer` property which itself has a `Name` property, the binding can reach through both:

```csharp
// Initialize
Binding binding = new("CurrentPlayer.Name");
label.SetBinding(nameof(Label.Text), binding);
```

If any intermediate property in the path changes, the binding automatically re-evaluates. For example, if `CurrentPlayer` is replaced with a different object, the label updates to show the new player's name.

Lambda expressions also support nested paths:

```csharp
// Initialize
label.SetBinding<MyViewModel>(
    nameof(Label.Text),
    vm => vm.CurrentPlayer.Name);
```

## Index-Based Binding

Binding paths support integer indexer access using bracket notation. This is useful for binding to a specific item in a list or array.

```csharp
// Initialize
// Bind to the Text property of the first item in the Items collection
textBox.SetBinding(
    nameof(TextBox.Text),
    new Binding("Items[0].Text"));
```

Indexes can appear at any position in a path:

```csharp
// Initialize
// Bind through a nested property, then into a collection
textBox.SetBinding(
    nameof(TextBox.Text),
    new Binding("CurrentTeam.Members[0].Name"));
```

Lambda expressions also support indexing:

```csharp
// Initialize
textBox.SetBinding<MyViewModel>(
    nameof(TextBox.Text),
    vm => vm.Items[0].Text);
```

A lambda index can also be a variable, such as a loop counter. The binding uses the variable's value at the time `SetBinding` is called:

```csharp
// Initialize
for (int i = 0; i < labels.Count; i++)
{
    labels[i].SetBinding<MyViewModel>(
        nameof(Label.Text),
        vm => vm.Items[i].Text);
}
```

If the collection implements `INotifyCollectionChanged` (such as `ObservableCollection`), the binding automatically re-evaluates when items are added, removed, replaced, or cleared. If the bound index is out of range, the binding uses the `FallbackValue` if one is set.

The following fiddle demonstrates index-based binding with a team of players. The TextBox is two-way bound to `Players[0].Name`, and three Labels display each player by index. Typing in the TextBox updates the first player's label, and the Replace button demonstrates collection change notification.

[Try on XnaFiddle.NET](https://xnafiddle.net/#code=H4sIAAAAAAAAA7VW32_TMBB-719h5YVUTGHAC1rZpLXTpkkUEC0DCSHkJNfWzI0r22k3pv7vnB3XcfpDDSDy0Lh33_k-3_kuVypWTMlQFOKGzuGmnPc6pRXhMrkWcq52BMlAFFoKvkdzBRNacn3HVEm5Su5eh5DhctnY_QuTMJHodSMcskwKJSY6-VrQ5NqoVkLeH1EnN5IuZizzdEaPSsMcWXIOmWaiUMmH9CcuhyIH3ut0FmXKWUYyTpUiHzl9BHnHYGXV5Iz4deepQ_BxcKWl2f09urXiSmmeKWhyfkFuQL-tQBdxt-e1qtKOQMdLyktwqnVnvcVkDHTegseHVIFc0pRDfcK3W6e4cMdSh5m22qbdQUJ2jUPE3S3_jhU5JwWs2p3E29a7mMfYb6fuySYHN48ukQpEZH3yBzZ9kf6hxWBGJWfGjzdaH0quqa6XmFTzdvnc3NsrWCLbIS3oFCSZ-ttsMeV8hDFCvVl-vrXZ87JNvfUaKbCu4i4S3ezl4r3XYaxnTHV75FYNRakAS5dhQtBCyxJ6PrtSaEwQ5EQsQUqWA1kKlpPbgmlGOfsFO7m2fJMAYBydkGaLuMPbgFnHTtF1hzBPsxKWfmWPEYfIkabZ_UdaoHJhfz1kg7Di5DLPx-KTEHqPqshmQsaNjuSEyQAKDXLHZLSgmekF5-RNwOXFC_KOpsAVSUVZ5EQLohaQsQnmhBU5PIDCN9Ez8HWQ-Xvvd7FbkAmTSlfLwycazBjP4xoaYGph0kffSNY0bXjACq7juReO5e0s4mYpYFjEJK5AY9ypu1sqwYeAarrxHEfuuN9OvyemdqJuw7JZ2FVWTRc1O1FDOLo29M7I0-k6amDX4VWooqUgE0XeLnIBttHmvLRV7EL8_wzey78M3sjyaxc9LFHZMng1NMDUwlahC-D_M3Kv_jJyY0PvWOCw6i-JIdYXD6bkJRjKtsptVZGFZbEVaMhZy_L2yADiZTYihuqnymvo8SxqdNSKoEGZ9zGvDhcAnAR7ZK5naP_q9HRX2SbpG-yRjDvG_9xqdnKVllqLokoVRirbzRXBro9fAv7oDfuVjTNw_47FsIEOYA15kEEzXyGrZ-_90PEsOmQ1wA_9PXl-TuIfJ-RHF8eCA3OST0BSR8aNA4cHm5pBtJlo7L0PQplSBeHHfWsYPDAufF7kVENsJpQxQ19Tt9g_Ozi0B_Wa3verjzC4knTVwn9jUsJoA5UxDqlmJBCymHCxAtmvZ-Cas91_m6kV7vBcd34DDJXIxX0NAAA)

## Available Binding Properties

The following properties are available on the Binding class:

* `Path` - the property path on the source. This can be a simple name like `LabelText`, a dotted path like `Player.Name`, or an indexed path like `Items[0].Text`.
* `Mode` - the direction of data flow in binding. This can be used to create one-way binding.
* `UpdateSourceTrigger` - controls when binding is applied. See [Enter and Binding](../controls/textbox.md#enter-and-binding) for a `TextBox`-specific example, including how the Enter key interacts with `UpdateSourceTrigger.LostFocus`.
* `FallbackValue` - the value to apply when binding cannot retrieve a value from the source, or the value cannot convert to the target's type
* `TargetNullValue` - the value to use when the source property value is null. A two-way binding writes `null` back when the UI value equals `TargetNullValue`
* `Converter` - a converter to transform values between the source and target
* `ConverterParameter` - an optional parameter to pass to the Converter
* `StringFormat` - a format string to apply to the value

### Default Update Triggers

By default, `UpdateSourceTrigger.Default` resolves to `UpdateSourceTrigger.PropertyChanged` for every control and property. A project can change this per control type and property using `Binding.DefaultUpdateTriggers`:

```csharp
// Initialize
Binding.DefaultUpdateTriggers[(typeof(TextBox), nameof(TextBox.Text))] = UpdateSourceTrigger.LostFocus;
```

Once registered, any binding to that property that doesn't set `UpdateSourceTrigger` explicitly uses the registered trigger instead of `PropertyChanged`. An explicit `UpdateSourceTrigger` on an individual `Binding` always overrides the registered default.

Registering against a base type applies to all its subclasses, unless a more derived type has its own registration. Remove a registration with `Remove`, or clear all of them with `Clear`.

### Converter Example

The `Converter` property accepts an `IValueConverter` implementation that transforms values as they flow between the source and target. The following example converts a boolean to a display string:

```csharp
// Class scope
class BoolToYesNoConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter)
    {
        return value is true ? "Yes" : "No";
    }

    public object? ConvertBack(object? value, Type sourceType, object? parameter)
    {
        return value is string s && s.Equals("Yes",
            System.StringComparison.OrdinalIgnoreCase);
    }
}
```

The converter is assigned through the Binding object:

```csharp
// Initialize
Binding binding = new(nameof(MyViewModel.IsActive))
{
    Converter = new BoolToYesNoConverter()
};
label.SetBinding(nameof(Label.Text), binding);
```

When `IsActive` is `true`, the label displays "Yes". If the binding is two-way and the label text is set to "No", the converter's `ConvertBack` method sets `IsActive` to `false`.

A converter that throws does not crash the game. Gum writes one `[Gum]` warning per direction for that binding, naming the converter and the exception: one the first time `Convert` throws and one the first time `ConvertBack` throws. A `Convert` that throws shows the binding's `FallbackValue`, or the property type's default. A `ConvertBack` that throws leaves the source unchanged.

### StringFormat Example

The `StringFormat` property applies a format string when displaying source values. This is useful for formatting numbers, dates, or adding prefix text:

```csharp
// Initialize
Binding binding = new(nameof(MyViewModel.Health))
{
    StringFormat = "HP: {0:N0}"
};
label.SetBinding(nameof(Label.Text), binding);
```

`StringFormat` must contain a `{0}` placeholder where the value goes, or `SetBinding` throws, whatever the target property's type. `SetBinding` also throws for a format `string.Format` rejects, such as `"{0} of {1}"` (a binding formats one value) or an unclosed brace. Write it as a plain string: an interpolated `$"HP: {0:N0}"` fills in `{0}` before the binding sees it.

A specifier the value's type rejects, such as `"{0:Q}"` on an `int`, also throws from `SetBinding` when Gum knows the source property's type at that call: the `BindingContext` is already assigned and the path leads to a number, enum, date, time or `Guid` property, or a visual binds with a lambda. Otherwise, and for a binding with a `FallbackValue` or a `Converter`, Gum writes one `[Gum]` warning for that binding when a value fails to format, and the property shows the binding's `FallbackValue`, or the property type's default.

A two-way binding with a `StringFormat` writes the UI value back without removing the format. A TextBox bound with `"Name: {0}"` that holds `"Name: Bob"` sets a `string` source to `"Name: Bob"`. A number keeps working because the text converts back to the source type: a TextBox bound to an `int` of `1234` with `"{0:N0}"` shows `"1,234"`, and editing it to `"1,235"` sets the source to `1235`.

### FallbackValue Example

The `FallbackValue` is used when the binding path cannot be resolved, such as when an intermediate property is null or a collection index is out of range:

```csharp
// Initialize
Binding binding = new("CurrentPlayer.Name")
{
    FallbackValue = "No player selected"
};
label.SetBinding(nameof(Label.Text), binding);
```

## Implicit Type Conversion

When the source and target of a binding have different types, Gum automatically attempts to convert values using `System.Convert.ChangeType` in both directions. This means a string-typed control property like `TextBox.Text` can be bound to a numeric ViewModel property without writing a converter.

The following ViewModel exposes an `int` property:

```csharp
// Class scope
class MyViewModel : ViewModel
{
    public int Score
    {
        get => Get<int>();
        set => Set(value);
    }
}
```

The TextBox can be bound directly to `Score`:

```csharp
// Initialize
MyViewModel vm = new() { Score = 8 };
TextBox textBox = new() { BindingContext = vm };
textBox.SetBinding(nameof(TextBox.Text), nameof(MyViewModel.Score));
```

In the example above, setting `vm.Score = 12` updates `textBox.Text` to `"12"`, and typing `"42"` into the textbox updates `vm.Score` to `42`. The standard numeric types are supported: `byte`, `int`, `float`, `double`, and `decimal`, and their nullable forms such as `int?`.

A `string` or integer source also converts to an enum target property, such as `ListBox.SelectionMode`. A string matches a member name in any case, and a number matches a member value. A value that matches no member makes the binding throw, naming the enum and the value. A `[Flags]` enum accepts any number, including bits no member defines.

### Conversion Failures

If a value cannot convert, no exception is thrown. A value typed into the UI that does not convert, such as `"hello"` or `"$1,235"` in a TextBox bound to `int`, leaves the source unchanged. If the text still does not convert when editing ends (the TextBox loses focus or Enter is pressed), Gum writes one `[Gum]` warning for that binding naming the value and the source property, so partly typed text such as `"-"` raises no warning. This includes empty strings: clearing the text in a TextBox bound to `int` does **not** reset the source to `0`. Group separators in the current culture, such as the `,` in `"1,235"`, are accepted.

A source value that does not convert to the UI property's type shows the binding's `FallbackValue`. With no `FallbackValue`, the UI property gets its type's default, such as `0` for a Slider's `Value` bound to a `string` holding `"hello"`.

{% hint style="info" %}
The same rule applies to `Nullable<T>` source properties. An empty string does not convert to `null`, so the source is left unchanged. To let clearing a numeric field write `null`, set the binding's `TargetNullValue` to `""`.
{% endhint %}

### Culture Sensitivity

Implicit conversion uses the current culture. On a system where the decimal separator is `,`, the string `"3.14"` will not parse as a decimal number; `"3,14"` will. If your application needs culture-invariant parsing regardless of system settings, supply a `Converter` rather than relying on implicit conversion.
