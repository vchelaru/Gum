# Migrating to 2027 January

## Introduction

This page lists the changes that may need code updates when moving from `2026 December` to `2027 January`.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Forms

### Cursor Event Arguments Are Reused

Gum now reuses the `InputEventArgs` passed to cursor events (`Click`, `DoubleClick`, `RightClick`, `ClickPreview`, `PushPreview` and `RollOff`), so the arguments are valid only while the handler runs and `InputDevice` is null afterwards.

If a handler stores the arguments or reads them after an `await`, copy the values it needs first.

❌ Old:

```csharp
// Initialize
button.Click += async (_, args) =>
{
    await System.Threading.Tasks.Task.Delay(100);
    object? device = ((InputEventArgs)args).InputDevice;
};
```

✅ New:

```csharp
// Initialize
button.Click += async (_, args) =>
{
    object? device = ((InputEventArgs)args).InputDevice;
    await System.Threading.Tasks.Task.Delay(100);
};
```

Reusing the arguments keeps clicks and hover changes from allocating memory every frame.
