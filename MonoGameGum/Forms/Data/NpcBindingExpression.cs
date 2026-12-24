using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Gum.Wireframe;

#if FRB
using FlatRedBall.Forms.Controls;
namespace FlatRedBall.Forms.Data;
#endif

#if !FRB
using Gum.Forms.Controls;
namespace Gum.Forms.Data;
#endif

internal class NpcBindingExpression : UntypedBindingExpression
{
    private PropertyInfo TargetProperty { get; }
    internal PropertyInfo GetTargetProperty() => TargetProperty;

    /// <summary>
    /// Whether the target property has a setter of any visibility; SetValue reaches a non-public one.
    /// </summary>
    internal bool HasTargetSetter => TargetProperty.SetMethod != null;

    private object? DefaultTargetValue { get; }
    private object? LastTargetValue { get; set; }

    /// <summary>
    /// What the target held before the property was first bound (default(T) for a write-only target);
    /// <see cref="PropertyRegistry"/> carries it across rebinds. A cleared BindingContext or ClearBinding resets
    /// to it: Gum has no per-property default metadata, and this is the control's own value without a view model
    /// (an unchecked CheckBox, SelectedIndex -1, a visual's authored Text).
    /// </summary>
    internal object? UnboundTargetValue { get; set; }
    private bool _isUpdatingSource;
    private bool _isLostFocusTrigger;
    // Text typed mid-edit ("", "-") often does not convert yet; a failure is reported only if it is still the
    // last write when the edit ends.
    private (object Value, Type SourceType)? _pendingFailedSourceConversion;
    private int _targetWriteCount;
    // The target's last change came from user input rather than from code; only such a change is reported
    // when the source cannot take it.
    private bool _isTargetValueFromInput;
    // A TextBox/PasswordBox edit is being written to the source with the PropertyChanged trigger.
    private bool _isPushingTextEdit;
    // The source sent a value back during that edit; shown when the edit ends.
    private bool _hasDeferredTargetUpdate;
    // The source changed while the target was being written, by a handler of the target's changed event for example.
    private bool _hasSourceChangedDuringTargetWrite;
    // The open TargetWriteBatch has already written this target again.
    private bool _isRepeatedInBatch;
    // Sets the target straight from a compiled getter. A binding with one keeps the last written value there,
    // unboxed, instead of in LastTargetValue; the LostFocus trigger, which reads that too, never gets a writer.
    private readonly CompiledTargetWriter? _directTargetWriter;

    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "Only value types reach Activator.CreateInstance here, and every value type " +
            "has a parameterless constructor that the trimmer cannot remove.")]
    public NpcBindingExpression(
        IBindingTarget target,
        string targetPropertyName,
        Binding binding) : base(target, targetPropertyName, binding)
    {
        PropertyInfo targetProperty = target.GetType().GetProperty(targetPropertyName)
            ?? throw new InvalidOperationException(
                $"Property '{targetPropertyName}' not found on {target.GetType().Name}");
        // Declared lookup, so a private setter on a base class is found for the read-only check, writes and ClearBinding.
        TargetProperty = BinderHelpers.AsDeclared(targetProperty);

        // OneWay and TwoWay write the source value to the target, so refuse a target that cannot take it here
        // rather than when a BindingContext arrives. SetValue reaches a non-public setter, so any setter will do.
        if (Mode is not BindingMode.OneWayToSource &&
            !HasTargetSetter)
        {
            throw new InvalidOperationException(BinderHelpers.GetReadOnlyTargetMessage(
                target.GetType().Name, targetPropertyName, Mode.ToString()));
        }

        DefaultTargetValue = TargetProperty.PropertyType.IsValueType
            ? Activator.CreateInstance(TargetProperty.PropertyType)
            : null;
        UnboundTargetValue = DefaultTargetValue;

        // A write-only target has no value to send back, so it binds OneWay even when the mode is
        // TwoWay (the default). OneWayToSource would never do anything, so it is refused.
        if (!TargetProperty.CanRead)
        {
            if (Mode is BindingMode.OneWayToSource)
            {
                throw new InvalidOperationException(
                    $"Property '{targetPropertyName}' on {target.GetType().Name} has no getter, so it cannot be " +
                    $"the target of a {nameof(BindingMode.OneWayToSource)} binding.");
            }
        }
        else
        {
            LastTargetValue = TargetProperty.GetValue(target);
            // A localized text getter returns the translation, which its setter would translate again.
            UnboundTargetValue = target is ILocalizedTextTarget localizedText
                ? localizedText.GetUnboundValue(TargetProperty.Name, LastTargetValue)
                : LastTargetValue;
        }

        if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
        {
            HookUpdateSource(binding.UpdateSourceTrigger);
        }

        // A compiled source whose value the target takes as is skips conversion and boxing. Anything that would
        // change the value on the way (converter, format, null substitutes) goes through UpdateTarget's full path.
        if (binding.CompiledSource is { } compiledSource &&
            !IsBindingContextTarget &&
            !_isLostFocusTrigger &&
            binding.Converter is null &&
            binding.TargetNullValue is null &&
            binding.FallbackValue is null &&
            (binding.StringFormat is null || TargetProperty.PropertyType != typeof(string)) &&
            TargetProperty.PropertyType != typeof(object))
        {
            _directTargetWriter = compiledSource.CreateTargetWriter(target, TargetProperty);
        }

        if (IsBindingContextTarget)
        {
            target.InheritedBindingContextChanged += OnInheritedBindingContextChanged;

            // The context the target held of its own, null included, or UnsetValue when it inherited, so
            // clearing the binding restores that rather than keep the parent's context it read here.
            UnboundTargetValue = target.HasLocalBindingContext ? target.BindingContext : GumProperty.UnsetValue;
        }
    }
    
    private bool ShouldUpdateSource =>
        Mode is not BindingMode.OneWay &&
        TargetProperty.CanRead &&
        TargetProperty.Name is not nameof(FrameworkElement.BindingContext);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Automatic relay when an inherited BindingContext changes further up the visual " +
            "tree. The trim risk is already surfaced wherever SetBinding was actually called to create " +
            "this binding.")]
    private void OnInheritedBindingContextChanged(object? sender, BindingContextChangedEventArgs e)
    {
        if (TargetElement.AreBindingsPaused)
        {
            return;
        }
#if !FRB
        // An earlier handler replaced this context. FRB's target does not expose the inherited context.
        if (e.NewBindingContext != TargetElement.InheritedBindingContext)
        {
            return;
        }
#endif
        AttachToSource(e.NewBindingContext);
    }

    private void HookUpdateSource(UpdateSourceTrigger trigger)
    {
        if (trigger == UpdateSourceTrigger.Default)
        {
            trigger = Binding.ResolveDefaultUpdateTrigger(TargetElement.GetType(), TargetProperty.Name);
        }

        switch (trigger)
        {
            case UpdateSourceTrigger.PropertyChanged:
                TargetElement.PropertyChanged += OnTargetPropertyChanged;
                if (IsTextEditTarget && TargetElement is TextBoxBase textBox)
                {
                    textBox.LostFocus += OnTextEditEnded;
                    textBox.EditCommitted += OnTextEditEnded;
                }
                break;

            case UpdateSourceTrigger.LostFocus when ShouldUpdateSource:
                _isLostFocusTrigger = true;
                TargetElement.LostFocus += OnLostFocus;
                // Only notes whether each change came from user input; the write waits for focus to leave.
                TargetElement.PropertyChanged += OnTargetPropertyChanged;
                break;
        }
    }

    private void OnLostFocus(object? s, EventArgs e) => FlushPendingTargetValue();

    protected override void FlushPendingTargetValue()
    {
        if (!_isLostFocusTrigger || !ShouldUpdateSource)
        {
            return;
        }

        // Compared by value: a getter may build a new string or box a number on every read.
        object? targetValue = TargetProperty.GetValue(TargetElement);
        if (!Equals(targetValue, LastTargetValue))
        {
            // Remembered first, so a source that raises no PropertyChanged is not written again on the next
            // focus loss; a value the source sends back replaces it through UpdateTarget.
            LastTargetValue = targetValue;
            SetValueToSource(targetValue);
        }
    }

    private void OnTargetPropertyChanged(
        object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != TargetProperty.Name)
        {
            return;
        }

        _isTargetValueFromInput = IsDispatchingInput;
        if (_isLostFocusTrigger)
        {
            return;
        }

        // While the user types, a value the view model sends back for this edit (a re-entrant
        // PropertyChanged, or the post-write read-back) would rewrite the text mid-typing ("1." becoming
        // "1"), so it waits until the edit ends, as WPF does.
        _isPushingTextEdit = TargetElement is TextBoxBase { IsFocused: true } && IsTextEditTarget;
        try
        {
            UpdateSource();
        }
        finally
        {
            _isPushingTextEdit = false;
        }
    }

#if FRB
    // FlatRedBall dispatches input through its own GuiManager, which raises no such flag, so no change is
    // known to come from the user there.
    private static bool IsDispatchingInput => false;
#else
    private static bool IsDispatchingInput => InteractiveGue.IsDispatchingInput;
#endif

    private bool IsTextEditTarget =>
        TargetElement is TextBoxBase &&
        TargetProperty.Name is nameof(TextBox.Text) or nameof(PasswordBox.Password);

    private void OnTextEditEnded(object? sender, EventArgs e)
    {
        // The last write of the edit failed, so the text the user left does not convert.
        if (_pendingFailedSourceConversion is { } failed)
        {
            _pendingFailedSourceConversion = null;
            ReportFailedSourceConversionOnce(failed.Value, failed.SourceType);
        }

        if (_hasDeferredTargetUpdate)
        {
            _hasDeferredTargetUpdate = false;
            RefreshTarget();
        }
    }

    /// <summary>
    /// Pushes the current source value to the target. Does nothing while detached from a source, so an
    /// absent view model leaves the target alone, and skips a BindingContext binding, whose value the
    /// control already carries.
    /// </summary>
    public void RefreshTarget()
    {
        if (CurrentRoot != null && TargetProperty.Name is not nameof(FrameworkElement.BindingContext))
        {
            UpdateTarget();
        }
    }

    public override void UpdateTarget()
    {
        if (Mode is BindingMode.OneWayToSource)
        {
            return;
        }

        if (IsUpdatingTarget)
        {
            // A handler of the BindingContext being set changed the member it is bound to.
            if (IsBindingContextTarget && TryBeginNestedTargetWrite())
            {
                try
                {
                    UpdateTarget();
                }
                finally
                {
                    EndNestedTargetWrite();
                }
            }
            else if (!IsBindingContextTarget && !_hasSourceChangedDuringTargetWrite &&
                TargetWriteBatch.ForThisThread is { IsOpen: true } openBatch)
            {
                // A change from another thread finds no open batch there, and nothing would write it later.
                _hasSourceChangedDuringTargetWrite = true;
                openBatch.Outdated.Add(this);
            }
            return;
        }

        if (_isPushingTextEdit)
        {
            _hasDeferredTargetUpdate = true;
            return;
        }
        _hasDeferredTargetUpdate = false;

        _hasSourceChangedDuringTargetWrite = false;
        TargetWriteBatch batch = TargetWriteBatch.ForThisThread;
        bool isOutermost = !IsBindingContextTarget && batch.TryOpen();
        try
        {
            WriteSourceToTarget(onlyIfChanged: false);
            if (isOutermost)
            {
                batch.WriteOutdatedTargets();
            }
        }
        finally
        {
            if (isOutermost)
            {
                batch.Close();
            }
        }
    }

    /// <summary>
    /// The target writes of one outermost update and of every update its handlers cause, on any binding. A binding
    /// whose source changes while its target is being written waits here, and the outermost update writes it again
    /// once every setter has finished. Repeating inside each nested update would multiply the writes by control.
    /// </summary>
    private sealed class TargetWriteBatch
    {
        // Every binding is repeated once. Repeats after that stop once all the writes reach this many times the
        // largest pass on top of it, where a pass is the outermost write or a binding's first repeat, each with the
        // writes its handlers cause. Later repeats do not raise the limit, so handlers that do more each time end.
        private const int MaxRepeats = 4;
        // Several controls correcting one value in turn may take more rounds than that to settle, and few writes each.
        private const int MinWriteLimitForSeveralWrites = 64;

        [ThreadStatic]
        private static TargetWriteBatch? _forThisThread;

        public static TargetWriteBatch ForThisThread => _forThisThread ??= new TargetWriteBatch();

        public List<NpcBindingExpression> Outdated { get; } = new List<NpcBindingExpression>();

        public int WriteCount { get; set; }

        public bool IsOpen { get; private set; }

        public bool TryOpen()
        {
            if (IsOpen)
            {
                return false;
            }
            IsOpen = true;
            WriteCount = 0;
            return true;
        }

        public void WriteOutdatedTargets()
        {
            int largestPass = WriteCount;
            // Grows while it runs, when a repeated write changes a source again.
            for (int i = 0; i < Outdated.Count; i++)
            {
                NpcBindingExpression binding = Outdated[i];
                if (binding._hasSourceChangedDuringTargetWrite && binding.CurrentRoot is not null &&
                    (!binding._isRepeatedInBatch || WriteCount < GetWriteLimit(largestPass)))
                {
                    binding._hasSourceChangedDuringTargetWrite = false;
                    int writeCountBefore = WriteCount;
                    binding.WriteSourceToTarget(onlyIfChanged: true);
                    if (!binding._isRepeatedInBatch)
                    {
                        binding._isRepeatedInBatch = true;
                        largestPass = System.Math.Max(largestPass, WriteCount - writeCountBefore);
                    }
                }
            }
        }

        private static int GetWriteLimit(int largestPass)
        {
            int limit = largestPass * (1 + MaxRepeats);
            return largestPass > 1 ? System.Math.Max(limit, MinWriteLimitForSeveralWrites) : limit;
        }

        public void Close()
        {
            foreach (NpcBindingExpression binding in Outdated)
            {
                binding._hasSourceChangedDuringTargetWrite = false;
                binding._isRepeatedInBatch = false;
            }
            Outdated.Clear();
            IsOpen = false;
        }
    }

    /// <summary>
    /// Reads the source and sets the target. With <paramref name="onlyIfChanged"/>, a value equal to the last one
    /// written is not set again.
    /// </summary>
    private void WriteSourceToTarget(bool onlyIfChanged)
    {
        if (_directTargetWriter is not null && TryGetSourceRoot(out object? root))
        {
            _targetWriteCount++;
            TargetWriteBatch.ForThisThread.WriteCount++;
            IsUpdatingTarget = true;
            try
            {
                if (_directTargetWriter.TryWrite(root, onlyIfChanged))
                {
                    return;
                }
            }
            finally
            {
                IsUpdatingTarget = false;
            }
        }

        object? value = GetRootSourceValue();

        bool isPathBroken = value == GumProperty.UnsetValue;
        if (isPathBroken)
        {
            // treat binding errors as null
            value = null;
        }

        // A resolved null shows TargetNullValue; a broken path (or a null with no TargetNullValue) shows
        // FallbackValue. Neither runs through the converter.
        bool isFallback = false;
        if (value is null && !isPathBroken && Binding.TargetNullValue is not null)
        {
            value = Binding.TargetNullValue;
        }
        else if (value is null && Binding.FallbackValue is not null)
        {
            value = Binding.FallbackValue;
            isFallback = true;
        }
        else if (Binding.Converter is not null && value != Binding.DoNothing) // we don't run fallbacks through the converter
        {
            value = Convert(Binding.Converter, value, TargetProperty.PropertyType);
        }

        if (value == Binding.DoNothing)
        {
            return;
        }

        // A value that cannot reach the target (a converter that failed or returned the wrong type, a
        // StringFormat the value cannot take, a name no enum member has) shows FallbackValue when one is set,
        // as WPF does. Without one, a name no enum member has throws and every other failure shows the default.
        bool canFallBack = !isFallback && Binding.FallbackValue is not null;
        value = ToTargetValue(value, canFallBack);
        if (value == GumProperty.UnsetValue && canFallBack)
        {
            value = ToTargetValue(Binding.FallbackValue, canFallBack: false);
        }

        if (value == GumProperty.UnsetValue)
        {
            // this will result in default(T), which is the best we can get
            // without more robust property metadata that could define its own default
            value = DefaultTargetValue;
        }

        if (onlyIfChanged && (_directTargetWriter?.IsLastWritten(value) ?? Equals(value, LastTargetValue)))
        {
            return;
        }
        SetTargetValue(value);
    }

    /// <summary>
    /// Shows FallbackValue (not converted), or <see cref="UnboundTargetValue"/> when there is none or it cannot
    /// reach the target. A BindingContext binding shows null instead, as a path that resolves to null does, so the
    /// element never keeps the context its lost source gave it. A OneWayToSource binding never writes the target.
    /// </summary>
    protected override void ResetTarget()
    {
        if (Mode is BindingMode.OneWayToSource)
        {
            return;
        }

        object? value = Binding.FallbackValue is null
            ? GumProperty.UnsetValue
            : ToTargetValue(Binding.FallbackValue, canFallBack: true);

        if (value == GumProperty.UnsetValue)
        {
            value = IsBindingContextTarget ? null : UnboundTargetValue;
        }
        _hasSourceChangedDuringTargetWrite = false;
        TargetWriteBatch batch = TargetWriteBatch.ForThisThread;
        bool isOutermost = !IsBindingContextTarget && batch.TryOpen();
        try
        {
            SetTargetValue(value);
            if (isOutermost)
            {
                batch.WriteOutdatedTargets();
            }
        }
        finally
        {
            if (isOutermost)
            {
                batch.Close();
            }
        }
    }

    private void SetTargetValue(object? value)
    {
        int write = ++_targetWriteCount;
        TargetWriteBatch.ForThisThread.WriteCount++;
        IsUpdatingTarget = true;
        try
        {
            SetTargetProperty(TargetElement, TargetProperty, value);
        }
        finally
        {
            IsUpdatingTarget = false;
        }
        // A nested write came later and already recorded its value.
        if (write == _targetWriteCount)
        {
            object? written = value is NoTranslateText ? TargetProperty.GetValue(TargetElement) : value;
            if (_directTargetWriter is not null)
            {
                _directTargetWriter.RecordWritten(written);
            }
            else
            {
                LastTargetValue = written;
            }
        }
    }

    /// <summary>
    /// Sets the target property, or for a <see cref="NoTranslateText"/> restore value (see
    /// <see cref="UnboundTargetValue"/>) calls the property's no-translate method.
    /// </summary>
    internal static void SetTargetProperty(IBindingTarget target, PropertyInfo targetProperty, object? value)
    {
        if (target is not ILocalizedTextTarget localizedText || !localizedText.TryRestoreUnboundValue(targetProperty.Name, value))
        {
            targetProperty.SetValue(target, value);
        }
    }

    /// <summary>
    /// Formats or converts a value for the target property. Returns <see cref="GumProperty.UnsetValue"/> when
    /// it cannot; with <paramref name="canFallBack"/> false, an enum-name failure throws instead.
    /// </summary>
    private object? ToTargetValue(object? value, bool canFallBack)
    {
        if (value == GumProperty.UnsetValue)
        {
            return value;
        }

        if (TargetProperty.PropertyType == typeof(string) &&
            Binding.StringFormat is not null &&
            value is not null)
        {
            try
            {
                return string.Format(Binding.StringFormat, value);
            }
            catch (FormatException ex)
            {
                // A specifier the value's type rejects; SetBinding refuses it only when the type is known there.
                ReportFailedFormatOnce(value, ex, canFallBack);
                return GumProperty.UnsetValue;
            }
        }

        if (IsValidForType(value, TargetProperty.PropertyType))
        {
            return value;
        }

        object? converted = TryConvert(value, TargetProperty.PropertyType);

        // An enum target refuses a value that names no member rather than showing its default.
        if (converted == GumProperty.UnsetValue && !canFallBack && value is not null &&
            GetEnumType(TargetProperty.PropertyType) is { } enumType)
        {
            throw new InvalidOperationException(BinderHelpers.GetUnmatchedEnumMessage(
                value, enumType, TargetElement.GetType().Name, TargetProperty.Name));
        }

        if (converted == GumProperty.UnsetValue && value is not null)
        {
            ReportFailedConversionOnce(value, canFallBack);
        }

        return converted;
    }

    // A value the target cannot take shows FallbackValue or the default instead of throwing, so it is reported
    // once per binding and source type rather than going unseen.
    private void ReportFailedConversionOnce(object value, bool showsFallback)
    {
        if (!ShouldReport(nameof(ReportFailedConversionOnce), CurrentRoot?.GetType()))
        {
            return;
        }
        string shown = showsFallback ? nameof(Binding.FallbackValue) : "default";
        GumRuntime.ElementSaveExtensions.ReportDiagnostic(
            $"Binding for {TargetElement.GetType().Name}.{TargetProperty.Name} could not convert the value " +
            $"'{value}' ({value.GetType().Name}) to {TargetProperty.PropertyType.Name}, so the property shows its {shown}.");
    }

    private void ReportFailedFormatOnce(object value, FormatException ex, bool showsFallback)
    {
        if (!ShouldReport(nameof(ReportFailedFormatOnce), CurrentRoot?.GetType()))
        {
            return;
        }
        string shown = showsFallback ? nameof(Binding.FallbackValue) : "default";
        GumRuntime.ElementSaveExtensions.ReportDiagnostic(
            $"Binding for {TargetElement.GetType().Name}.{TargetProperty.Name}: StringFormat '{Binding.StringFormat}' " +
            $"cannot format the value '{value}' ({value.GetType().Name}): {ex.Message} The property shows its {shown}.");
    }

    /// <summary>
    /// The message for a StringFormat that the source member's declared type rejects, when the target's
    /// BindingContext is already set so that type is known at SetBinding. Null when the format works, when the type
    /// is not known (no context, a path past an object-typed member), when a converter decides the formatted
    /// value's type, and when a FallbackValue is set, which the binding shows instead.
    /// </summary>
    [RequiresUnreferencedCode("Calls " + nameof(BinderHelpers.TryGetDeclaredLeafType) + ".")]
    internal string? GetStringFormatSourceTypeErrorMessage()
    {
        if (Binding.StringFormat is not { } stringFormat ||
            Binding.Converter is not null ||
            Binding.FallbackValue is not null ||
            Mode is BindingMode.OneWayToSource ||
            TargetProperty.PropertyType != typeof(string) ||
            TargetElement.BindingContext is not { } context ||
            !BinderHelpers.TryGetDeclaredLeafType(context.GetType(), Binding.Path, out Type? leafType))
        {
            return null;
        }

        return BinderHelpers.GetStringFormatValueTypeErrorMessage(stringFormat, leafType,
            $"{context.GetType().Name}.{Binding.Path}");
    }

    // An edit the source cannot take is dropped, so it is reported once per binding and source type rather than
    // going unseen.
    private void ReportFailedSourceConversionOnce(object value, Type sourceType)
    {
        if (!ShouldReport(nameof(ReportFailedSourceConversionOnce), CurrentRoot?.GetType()))
        {
            return;
        }
        string source = CurrentRoot is null ? Binding.Path : $"{CurrentRoot.GetType().Name}.{Binding.Path}";
        GumRuntime.ElementSaveExtensions.ReportDiagnostic(
            $"Binding for {TargetElement.GetType().Name}.{TargetProperty.Name} could not convert the value " +
            $"'{value}' ({value.GetType().Name}) to {sourceType.Name} for {source}, so the view model was not changed.");
    }

    public override void UpdateSource()
    {
        if (!ShouldUpdateSource)
        {
            return;
        }
        WriteTargetToSource();
    }

    /// <summary>
    /// Writes the target's value to the source when the target asks for it (a visual's PushValueToViewModel).
    /// Unlike a PropertyChanged trigger, this also writes for a binding that left its mode unset.
    /// </summary>
    public void PushTargetToSource()
    {
        if (!CanWriteSource || !TargetProperty.CanRead ||
            TargetProperty.Name is nameof(FrameworkElement.BindingContext))
        {
            return;
        }
        // A field or a property with no setter ignores the push; the target asked for the write, so say why once.
        if (!IsUpdatingTarget)
        {
            ReportUnwritableSourceOnce("pushed its value", advise: false);
        }
        WriteTargetToSource();
    }

    /// <summary>
    /// Reports once per binding and source type that a value meant for the source was dropped because the source is
    /// a field or a property with no setter. Does nothing when the source can be written.
    /// </summary>
    private void ReportUnwritableSourceOnce(string whatTargetDid, bool advise)
    {
        if (CurrentRoot is null || !(IsSourceField || IsSourceResolvedWithoutSetter) ||
            !ShouldReport(nameof(ReportUnwritableSourceOnce), CurrentRoot.GetType()))
        {
            return;
        }
        string reason = IsSourceField ? "is a field, which bindings never write" : "has no setter";
        string advice = !advise ? string.Empty
            : IsSourceField
                ? " Bind with Mode = OneWay for a display-only control, or make it a property with a setter."
                : " Bind with Mode = OneWay for a display-only control, or give the property a setter.";
        GumRuntime.ElementSaveExtensions.ReportDiagnostic(
            $"{TargetElement.GetType().Name}.{TargetProperty.Name} {whatTargetDid}, but " +
            $"{CurrentRoot.GetType().Name}.{Binding.Path} {reason}, so the view model was not changed.{advice}");
    }

    private void WriteTargetToSource()
    {
        // During a BindingContext change, a binding that has not re-attached yet still points at the
        // outgoing view model; a target change raised by a sibling binding must not be written there (#7856).
        if (_isUpdatingSource || IsUpdatingTarget || !IsAttachedToCurrentBindingContext)
        {
            return;
        }
        _isUpdatingSource = true;
        try
        {
            object? targetValue = TargetProperty.GetValue(TargetElement);
            SetValueToSource(targetValue);
        }
        finally
        {
            _isUpdatingSource = false;
        }
    }

    private void SetValueToSource(object? value)
    {
        if (LeafType is not { } sourceType)
        {
            return;
        }
        _pendingFailedSourceConversion = null;

        // TargetNullValue is what the target shows for a null source, so the target holding it means null, as
        // in WPF. Like the way in, it skips the converter.
        if (Binding.TargetNullValue is not null && Equals(value, Binding.TargetNullValue))
        {
            value = null;
        }
        else if (Binding.Converter is { } converter)
        {
            value = ConvertBack(converter, value, sourceType);
        }

        // UnsetValue (a ConvertBack that threw or produced no value) leaves the source unchanged, as WPF does;
        // FallbackValue is a target-side value and never reaches the source.
        if (value == Binding.DoNothing || value == GumProperty.UnsetValue) return;

        if (!IsValidForType(value, sourceType))
        {
            object? converted = TryConvert(value, sourceType);
            if (converted == GumProperty.UnsetValue)
            {
                // The source keeps its value; a null into a value type stays silent, as on the way to the target.
                // While the user types, the report waits for the edit to end (OnTextEditEnded).
                if (value is not null && _isPushingTextEdit)
                {
                    _pendingFailedSourceConversion = (value, sourceType);
                }
                else if (value is not null)
                {
                    ReportFailedSourceConversionOnce(value, sourceType);
                }
                return;
            }
            value = converted;
        }

        if (!SetSourceValue(value))
        {
            // A value set from code is left alone: a TwoWay binding to a get-only property is the usual
            // display-only binding, and only a user's edit shows that the view model was expected to change.
            if (_isTargetValueFromInput)
            {
                ReportUnwritableSourceOnce("was changed by the user", advise: true);
            }
            return;
        }

        // A setter may keep another value (clamping to the value it already holds) without raising
        // PropertyChanged, so read the source back and show it when it differs, as WPF does since .NET 4.
        // Read once, never written again. Skipped while a BindingContext change is flushing a pending edit:
        // the incoming context refreshes the target.
        if (IsAttachedToCurrentBindingContext &&
            !Equals(GetRootSourceValue(), value))
        {
            UpdateTarget();
        }
    }

    public override void Dispose()
    {
        // Cleared by a handler of the write in progress, which must not write the target again.
        _hasSourceChangedDuringTargetWrite = false;
        TargetElement.PropertyChanged -= OnTargetPropertyChanged;
        TargetElement.LostFocus -= OnLostFocus;
        TargetElement.LostFocus -= OnTextEditEnded;
        if (TargetElement is TextBoxBase textBox)
        {
            textBox.EditCommitted -= OnTextEditEnded;
        }
        TargetElement.InheritedBindingContextChanged -= OnInheritedBindingContextChanged;
        base.Dispose();
    }

    static bool IsValidForType(object? value, Type targetType)
    {
        if (value is null)
        {
            return !targetType.IsValueType ||
                   Nullable.GetUnderlyingType(targetType) is not null;
        }

        return value.GetType() == targetType ||
               targetType.IsInstanceOfType(value);
    }
    static Type? GetEnumType(Type type) =>
        (Nullable.GetUnderlyingType(type) ?? type) is { IsEnum: true } enumType ? enumType : null;

    static object? TryConvert(object? source, Type targetType)
    {
        // Convert.ChangeType refuses Nullable<T>, so convert to T. Only TargetNullValue writes null (SetValueToSource).
        targetType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        // Convert.ChangeType does not reach enums; names and numbers convert as WPF's binding does.
        if (source is not null && targetType.IsEnum)
        {
            return BinderHelpers.ConvertToEnum(source, targetType);
        }

        try
        {
            // Integral Parse rejects group separators, so a number shown as "1,234" would never come back.
            // Parsed as a decimal with the current culture's separators instead; a fraction is refused.
            if (source is string text && IsIntegral(targetType))
            {
                return decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal number) &&
                       decimal.Truncate(number) == number
                    ? System.Convert.ChangeType(number, targetType, CultureInfo.InvariantCulture)
                    : GumProperty.UnsetValue;
            }

            return System.Convert.ChangeType(source, targetType);
        }
        catch
        {
            return GumProperty.UnsetValue;
        }
    }

    static bool IsIntegral(Type type) => Type.GetTypeCode(type) is
        TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or
        TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64;
}