using System;
using System.ComponentModel;
using Gum.Wireframe;

#if FRB
namespace FlatRedBall.Forms.Data;
#endif

#if !FRB
namespace Gum.Forms.Data;
#endif

/// <summary>
/// The element a binding writes to: a Forms control, or (outside FRB) a visual. Bindings read the target's
/// properties by reflection on its runtime type and follow its BindingContext through these events.
/// </summary>
internal interface IBindingTarget : INotifyPropertyChanged
{
    /// <summary>The object the target's bindings read from, its own or inherited from its parent.</summary>
    object? BindingContext { get; }

    /// <summary>
    /// Whether the target is in a subtree that left the root. Its bindings stay detached from their source,
    /// without resetting the target, until the subtree rejoins the root (<see cref="PropertyRegistry.SetPaused"/>).
    /// </summary>
    bool AreBindingsPaused { get; }

    /// <summary>Raised when the effective <see cref="BindingContext"/> changes.</summary>
    event EventHandler<BindingContextChangedEventArgs>? BindingContextChanged;

    /// <summary>Raised when the context the target would inherit from its parent changes.</summary>
    event EventHandler<BindingContextChangedEventArgs>? InheritedBindingContextChanged;

    /// <summary>
    /// The context the target would inherit from its parent. A binding of <see cref="BindingContext"/> reads its
    /// path from it.
    /// </summary>
    object? InheritedBindingContext { get; }

    /// <summary>
    /// Set while a binding sets <see cref="BindingContext"/>. The value it resolves, null included, is then the
    /// target's context, as WPF does for a bound DataContext; once the binding is cleared, the target inherits again.
    /// </summary>
    void SetIsBindingContextBound(bool isBound);

    /// <summary>
    /// Whether the target was given its own BindingContext, null included, rather than inheriting its parent's.
    /// </summary>
    bool HasLocalBindingContext { get; }

    /// <summary>Drops the target's own BindingContext so it inherits its parent's again.</summary>
    void ClearBindingContext();

    /// <summary>Raised when the target loses focus, for <see cref="UpdateSourceTrigger.LostFocus"/>.</summary>
    event EventHandler? LostFocus;

    /// <summary>
    /// The mode of a binding whose <see cref="Binding.Mode"/> is not set. A Forms control is TwoWay, since the
    /// user edits it. A visual is OneWay, since its property changes come from states, SetProperty and
    /// localization rather than user input; it writes to the source only through PushValueToViewModel.
    /// </summary>
    BindingMode DefaultBindingMode { get; }
}

/// <summary>
/// A binding target with a localized text property: its setter translates, so the getter's value (the translation)
/// would be translated again if a binding restored it through the setter.
/// </summary>
internal interface ILocalizedTextTarget
{
    /// <summary>
    /// The value a binding restores when cleared: the key that was set, a <see cref="NoTranslateText"/> for text
    /// with no key, or <paramref name="getterValue"/> when <paramref name="propertyName"/> is not localized.
    /// </summary>
    object? GetUnboundValue(string propertyName, object? getterValue);

    /// <summary>Applies a <see cref="NoTranslateText"/> restore value; false for any other value.</summary>
    bool TryRestoreUnboundValue(string propertyName, object? value);
}

/// <summary>A binding's restore value that goes through the property's no-translate method.</summary>
internal sealed class NoTranslateText
{
    public NoTranslateText(string? value) => Value = value;

    public string? Value { get; }
}
