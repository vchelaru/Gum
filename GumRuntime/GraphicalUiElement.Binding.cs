using Gum.Forms.Data;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

// This file is NOT linked by FRB — FRB provides its own binding implementation via its own partial class files.

namespace Gum.Wireframe;

public class BindingContextChangedEventArgs : EventArgs
{
    public object? OldBindingContext { get; set; }
    public object? NewBindingContext { get; set; }
}

/// <summary>
/// BindingContext inheritance and SetBinding for visuals. Bindings run on the same engine as Forms controls
/// (<see cref="PropertyRegistry"/>), with this element as the target.
/// </summary>
public partial class GraphicalUiElement : IBindingTarget
{
    // Created by the first SetBinding, so an element that is never bound allocates nothing for binding.
    PropertyRegistry? _propertyRegistry;

    // The IBindingTarget form of BindingContextChanged, which the binding engine subscribes to.
    EventHandler<BindingContextChangedEventArgs>? _bindingTargetContextChanged;

    event EventHandler<BindingContextChangedEventArgs>? IBindingTarget.BindingContextChanged
    {
        add => _bindingTargetContextChanged += value;
        remove => _bindingTargetContextChanged -= value;
    }

    // A visual has no focus of its own, so a LostFocus trigger never fires on it.
    event EventHandler? IBindingTarget.LostFocus
    {
        add { }
        remove { }
    }

    // States, SetProperty and localization change a visual's properties, so a binding that does not set its mode
    // never writes them to the view model; only PushValueToViewModel does.
    BindingMode IBindingTarget.DefaultBindingMode => BindingMode.OneWay;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Replays bindings the source already registered, so the trim risk was surfaced " +
            "at the source's SetBinding call.")]
    partial void ResetBindingStateForClone()
    {
        // MemberwiseClone shares the registry, whose expressions apply values to the source, so the clone gets
        // its own and the source's bindings are replayed on it. The clone has no parent to inherit a context
        // from and does not copy an explicit one; whoever places the clone supplies its context.
        PropertyRegistry? sourceRegistry = _propertyRegistry;

        _propertyRegistry = null;
        _bindingTargetContextChanged = null;
        mBindingContext = null;
        _hasLocalBindingContext = false;
        mInheritedBindingContext = null;
        _announcedBindingContext = null;
        _isApplyingBindingContext = false;
        _isRaisingBindingContextChanged = false;
        _isBindingContextBound = false;
        _isLeftRoot = false;
        _isAncestorBindingPaused = false;
        BindingContextChanged = null;
        InheritedBindingContextChanged = null;

        // The clone has no BindingContext yet, so SetBinding only registers the binding and writes no value;
        // nothing here can reach a renderable that a runtime's Clone override has yet to reset.
        if (sourceRegistry != null)
        {
            foreach (KeyValuePair<string, Binding> binding in sourceRegistry.GetBindings())
            {
                SetBinding(binding.Key, binding.Value);
            }
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Automatic parent-to-child BindingContext propagation, always wired regardless " +
            "of whether binding is used. The trim risk is already surfaced wherever an ancestor's " +
            "BindingContext/SetBinding was actually called by the app.")]
    partial void OnParentChangedForBinding(GraphicalUiElement? oldParent, GraphicalUiElement? newParent)
    {
        GetBindingRootKind(oldParent, out _, out bool wasUnderPausingRoot);
        GetBindingRootKind(newParent, out bool isUnderLiveRoot, out _);
        // Under a live root everything below resumes, including descendants that left the root on their own before
        // being added to this subtree. That includes a move within the root's tree: a handler can move an element
        // whose old parent was just shown and has not resumed it yet.
        // Outside every live root, an element stays paused if it was paused for any reason (a paused ancestor
        // included) or just left the root tree; one that was never under a pausing root stays live.
        bool isLeftRoot = !isUnderLiveRoot && (AreBindingsPaused || wasUnderPausingRoot);

        // Paused before the new parent's context arrives, so a removed subtree never attaches to it; resumed
        // after, so a re-added one attaches once to the context it ends up with.
        bool isAncestorPaused = newParent?.AreBindingsPaused == true;
        bool isPausing = !AreBindingsPaused && (isLeftRoot || isAncestorPaused);
        if (isPausing)
        {
            SetBindingsPaused(isLeftRoot, isAncestorPaused, clearsLeftRoot: false);
        }

        // Later changes of the parent's context are pushed by its HandleBindingContextChangedInternal.
        object? newContext = newParent?.BindingContext;
        if (InheritedBindingContext != newContext)
        {
            InheritedBindingContext = newContext;

            // A handler of the new context can move this element, which already set its paused state for the parent
            // it has now, or can show, remove or move the new parent.
            if (Parent != newParent)
            {
                return;
            }
            GetBindingRootKind(newParent, out isUnderLiveRoot, out _);
            isLeftRoot = !isUnderLiveRoot && (AreBindingsPaused || wasUnderPausingRoot);
            isAncestorPaused = newParent?.AreBindingsPaused == true;
        }

        if (!isPausing)
        {
            SetBindingsPaused(isLeftRoot, isAncestorPaused, clearsLeftRoot: isUnderLiveRoot);
        }
    }

    // A live root is the Root or any popup or modal root (the global pair, a pair in AdditionalPopupRootPairs, or
    // one returned by ResolvePopupRoots): elements under any of them are shown, so their bindings run. Only
    // leaving a pausing root (the Root) pauses.
    private static void GetBindingRootKind(GraphicalUiElement? element, out bool isUnderLiveRoot, out bool isUnderPausingRoot)
    {
        for (GraphicalUiElement? current = element; current != null; current = current.Parent as GraphicalUiElement)
        {
            if (current.PausesBindingsOfRemovedChildren || current.KeepsBindingsOfChildrenLive ||
                Gum.Forms.Controls.FrameworkElement.IsAdditionalPopupOrModalRoot(current))
            {
                isUnderLiveRoot = true;
                isUnderPausingRoot = current.PausesBindingsOfRemovedChildren;
                return;
            }
        }
        isUnderLiveRoot = false;
        isUnderPausingRoot = false;
    }

    // Set on an element that left the tree under a root with PausesBindingsOfRemovedChildren, until it is
    // anywhere under one again; _isAncestorBindingPaused is set on its descendants. Either keeps the element's
    // bindings off their source while its BindingContext stays as it was.
    bool _isLeftRoot;
    bool _isAncestorBindingPaused;

    internal bool AreBindingsPaused => _isLeftRoot || _isAncestorBindingPaused;

    bool IBindingTarget.AreBindingsPaused => AreBindingsPaused;

    // A work counter for tests, like UpdateLayoutCallCount.
    internal static int SetBindingsPausedCallCount;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Resuming re-resolves bindings the app already set up; their trim risk was surfaced at " +
            "SetBinding or BindingContext.")]
    private void SetBindingsPaused(bool isLeftRoot, bool isAncestorPaused, bool clearsLeftRoot)
    {
        SetBindingsPausedCallCount++;
        bool wasPaused = AreBindingsPaused;
        _isLeftRoot = isLeftRoot;
        _isAncestorBindingPaused = isAncestorPaused;
        bool isPaused = AreBindingsPaused;

        if (wasPaused == isPaused && !clearsLeftRoot)
        {
            return;
        }

        // Top down, so a descendant with a bound BindingContext resumes after its parent's context is current.
        if (wasPaused != isPaused)
        {
            _propertyRegistry?.SetPaused(isPaused);
            if (this is InteractiveGue { FormsControlAsObject: Gum.Forms.Controls.FrameworkElement control })
            {
                control.SyncBindingsPausedToVisual();
            }
        }

        PushToChildren(pushesContext: false, clearsLeftRoot);
    }

    // Counts changes of Children, so PushToChildren can tell that a handler changed them.
    int _childrenVersion;

    partial void OnChildrenChangedForBinding() => _childrenVersion++;

    /// <summary>
    /// Gives every child this element's BindingContext, or its paused state when <paramref name="pushesContext"/>
    /// is false.
    /// </summary>
    /// <remarks>
    /// Indexed, so it allocates nothing, and repeated when the children changed meanwhile: a child's handler can add,
    /// remove or move its siblings, which shifts children not reached yet past the index. A child that already has
    /// the state is not told again. The paused state is read for each child, since a handler can change this element's
    /// too; a handler that changes this element's context ends the pass, and ApplyBindingContext starts another.
    /// </remarks>
    [RequiresUnreferencedCode(
        "Each binding re-resolves its VM member by name on the context's own type. Those members may " +
        "be removed under PublishTrimmed if nothing else in the app references them.")]
    private void PushToChildren(bool pushesContext, bool clearsLeftRoot = false)
    {
        int version;
        object? context = BindingContext;
        do
        {
            version = _childrenVersion;
            IList<GraphicalUiElement> children = GetAllBindableChildren();
            for (int i = 0; i < children.Count; i++)
            {
                GraphicalUiElement child = children[i];
                if (pushesContext)
                {
                    child.InheritedBindingContext = context;
                    if (BindingContext != context)
                    {
                        return;
                    }
                }
                else
                {
                    bool isPaused = AreBindingsPaused;
                    bool clearsChild = clearsLeftRoot && !isPaused;
                    child.SetBindingsPaused(!clearsChild && child._isLeftRoot, isPaused, clearsChild);
                }
            }
        }
        while (version != _childrenVersion);
    }

    public event EventHandler<BindingContextChangedEventArgs>? InheritedBindingContextChanged;

    /// <summary>
    /// Whether a child that leaves this element, by any path, has its bindings and its descendants'
    /// paused until it is added to such an element again. Every element keeps its BindingContext. The
    /// GumService sets this on its Root; popup and modal roots leave it off.
    /// </summary>
    internal bool PausesBindingsOfRemovedChildren { get; set; }

    /// <summary>
    /// Whether elements under this one count as shown, so their bindings run, without a child that leaves it
    /// being paused. FrameworkElement sets this on the PopupRoot and ModalRoot, whose popups come and go, and
    /// on the roots ResolvePopupRoots returns when a popup opens.
    /// </summary>
    internal bool KeepsBindingsOfChildrenLive { get; set; }

    object? mInheritedBindingContext;
    internal object? InheritedBindingContext
    {
        get => mInheritedBindingContext;
        [RequiresUnreferencedCode(
            "Propagates a new BindingContext down from a parent, which re-resolves every existing " +
            "binding's VM member by name on the new context's type. Those members may be removed " +
            "under PublishTrimmed if nothing else in the app references them.")]
        set
        {
            var oldInherited = mInheritedBindingContext;

            if (oldInherited != value)
            {
                mInheritedBindingContext = value;

                // A binding of BindingContext re-resolves here and sets this element's own context, which
                // notifies the children itself, so the old context is computed after it with the own context
                // it set; one captured before would announce that change a second time.
                InheritedBindingContextChanged?.Invoke(this, new BindingContextChangedEventArgs
                {
                    OldBindingContext = oldInherited,
                    NewBindingContext = mInheritedBindingContext
                });

                object? oldContext = IsBindingContextOwn ? mBindingContext : oldInherited;
                if (oldContext != BindingContext)
                {
                    HandleBindingContextChangedInternal();
                }
            }
        }
    }

    object? IBindingTarget.InheritedBindingContext => mInheritedBindingContext;

    // While BindingContext is bound, the value the binding resolves is this element's context even when it is
    // null, so the parent's context does not show through.
    bool _isBindingContextBound;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Called by a BindingContext binding, whose trim risk was surfaced at its SetBinding call.")]
    void IBindingTarget.SetIsBindingContextBound(bool isBound)
    {
        if (_isBindingContextBound != isBound)
        {
            object? oldContext = BindingContext;
            _isBindingContextBound = isBound;
            if (oldContext != BindingContext)
            {
                HandleBindingContextChangedInternal();
            }
        }
    }

    object? mBindingContext;
    // Set by assigning BindingContext, null included, and cleared by ClearBindingContext. While it is set, the
    // parent's context does not show through.
    bool _hasLocalBindingContext;
    bool IsBindingContextOwn => _hasLocalBindingContext || _isBindingContextBound;

    /// <summary>
    /// The object this element's bindings read from and write to. Children inherit it unless they
    /// are given their own. Leaving the root, by any path (<see cref="RemoveFromRoot"/>, removing
    /// from or clearing the root's <see cref="Children"/>, or assigning a <see cref="Parent"/> outside
    /// it), keeps it but pauses this element's bindings and its children's until the element is under
    /// the root again, which shows the view model's current values. Assigning null means no context:
    /// the parent's does not show through and children inherit the null, as with WPF's DataContext; call
    /// <see cref="ClearBindingContext"/> to inherit the parent's again. While BindingContext is bound with
    /// SetBinding, it is the value the binding resolves, null included, and clearing the binding restores
    /// what the element had before it was bound.
    /// </summary>
    public object? BindingContext
    {
        get => IsBindingContextOwn ? mBindingContext : mInheritedBindingContext;
        [RequiresUnreferencedCode(
            "Assigning a new BindingContext re-resolves every existing binding's VM member by name " +
            "on the new context's type. Those members may be removed under PublishTrimmed if nothing " +
            "else in the app references them.")]
        [UnconditionalSuppressMessage("Trimming", "IL2112",
            Justification = "The DynamicallyAccessedMembers annotation on GraphicalUiElement preserves " +
                "this setter without calling it. The trim risk is surfaced at the caller instead.")]
        set
        {
            var oldEffectiveBindingContext = BindingContext;
            mBindingContext = value;
            _hasLocalBindingContext = true;

            if (oldEffectiveBindingContext != BindingContext)
            {
                HandleBindingContextChangedInternal();
            }
        }
    }

    /// <summary>
    /// Drops this element's own <see cref="BindingContext"/>, null included, so it inherits its parent's
    /// context again, as WPF's <c>ClearValue(DataContextProperty)</c> does. A binding of BindingContext is
    /// left alone; <see cref="ClearBinding"/> removes it.
    /// </summary>
    [RequiresUnreferencedCode(
        "Inheriting the parent's BindingContext re-resolves every existing binding's VM member by name " +
        "on that context's type. Those members may be removed under PublishTrimmed if nothing else in " +
        "the app references them.")]
    public void ClearBindingContext()
    {
        if (!_hasLocalBindingContext)
        {
            return;
        }
        var oldEffectiveBindingContext = BindingContext;
        mBindingContext = null;
        _hasLocalBindingContext = false;

        if (oldEffectiveBindingContext != BindingContext)
        {
            HandleBindingContextChangedInternal();
        }
    }

    /// <summary>
    /// Whether this element was given its own <see cref="BindingContext"/>, null included, rather than
    /// inheriting its parent's. <see cref="ClearBindingContext"/> clears it.
    /// </summary>
    internal bool HasLocalBindingContext => _hasLocalBindingContext;

    bool IBindingTarget.HasLocalBindingContext => _hasLocalBindingContext;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Called by ClearBinding on a BindingContext binding, whose trim risk was surfaced at its SetBinding call.")]
    void IBindingTarget.ClearBindingContext() => ClearBindingContext();

    [RequiresUnreferencedCode(
        "Each binding re-resolves its VM member by name on the new context's own type. Those members may " +
        "be removed under PublishTrimmed if nothing else in the app references them.")]
    private void HandleBindingContextChangedInternal()
    {
        // Changed by one of this element's bindings or by a child while the context is being applied: the loop in
        // ApplyBindingContext goes on with the new one.
        if (_isApplyingBindingContext)
        {
            return;
        }

        BindingContextChangedEventArgs args = ApplyBindingContext();

        // Changed by a BindingContextChanged handler: this element's visual bindings and its children have the new
        // context already, and the loop below announces it once every handler was told of the earlier one.
        if (_isRaisingBindingContextChanged)
        {
            return;
        }

        _isRaisingBindingContextChanged = true;
        try
        {
            while (args.NewBindingContext != args.OldBindingContext)
            {
                _announcedBindingContext = args.NewBindingContext;
                BindingContextChanged?.Invoke(this, args);

                if (BindingContext == _announcedBindingContext)
                {
                    break;
                }
                args = new() { OldBindingContext = _announcedBindingContext, NewBindingContext = BindingContext };
            }
        }
        finally
        {
            _isRaisingBindingContextChanged = false;
        }
    }

    // The context the last BindingContextChanged reported, so each event's old value is the one before it.
    object? _announcedBindingContext;
    bool _isApplyingBindingContext;
    bool _isRaisingBindingContextChanged;

    /// <summary>
    /// Gives this element's visual bindings and its children the current context, again while they change it.
    /// Returns the event args for the change from the last announced context to the one it ended with.
    /// </summary>
    [RequiresUnreferencedCode(
        "Each binding re-resolves its VM member by name on the new context's own type. Those members may " +
        "be removed under PublishTrimmed if nothing else in the app references them.")]
    private BindingContextChangedEventArgs ApplyBindingContext()
    {
        BindingContextChangedEventArgs args;
        _isApplyingBindingContext = true;
        try
        {
            do
            {
                args = new() { OldBindingContext = _announcedBindingContext, NewBindingContext = BindingContext };

                // This element's own bindings follow the new context before its children inherit it.
                _bindingTargetContextChanged?.Invoke(this, args);

                // Children get only a context the bindings above have too, even if it changes and changes back.
                if (BindingContext == args.NewBindingContext)
                {
                    PushToChildren(pushesContext: true);
                }
            }
            while (args.NewBindingContext != BindingContext);
        }
        finally
        {
            _isApplyingBindingContext = false;
        }
        return args;
    }

    /// <summary>
    /// The object a binding of <see cref="BindingContext"/> (see <see cref="BindingContextBinding"/>) reads its
    /// path from: the context this element inherits from its parent. Null when BindingContext is not bound.
    /// </summary>
    public object? BindingContextBindingPropertyOwner => BindingContextBinding == null ? null : mInheritedBindingContext;

    /// <summary>
    /// The path <see cref="BindingContext"/> is bound to, resolved against the parent's BindingContext, or null
    /// when BindingContext is not bound.
    /// </summary>
    public string? BindingContextBinding
    {
        get
        {
            if (_propertyRegistry != null)
            {
                foreach (KeyValuePair<string, Binding> binding in _propertyRegistry.GetBindings())
                {
                    if (binding.Key == nameof(BindingContext))
                    {
                        return binding.Value.Path;
                    }
                }
            }
            return null;
        }
    }

    public event Action<object, BindingContextChangedEventArgs>? BindingContextChanged;

    /// <summary>
    /// Returns whether <paramref name="uiProperty"/> on this element has a binding.
    /// </summary>
    internal bool IsDataBound(string uiProperty) =>
        _propertyRegistry?.GetBindingExpression(uiProperty) != null;

    /// <summary>
    /// Binds <paramref name="uiProperty"/> to the VM member named by <paramref name="vmProperty"/>,
    /// resolved by reflection at bind time. Under <c>PublishTrimmed</c>, that member survives only if
    /// something else in the app references it directly -- prefer the
    /// <see cref="SetBinding{TVm}(string, Expression{Func{TVm, object}}, string?)"/> overload, whose
    /// expression argument keeps the member from being trimmed.
    /// </summary>
    /// <param name="uiProperty">The property on this element to set, or a method to call when the view
    /// model event named by <paramref name="vmProperty"/> is raised.</param>
    /// <param name="vmProperty">The path of the view model member.</param>
    /// <param name="toStringFormat">A .NET format specifier such as "N0", applied when the target is a
    /// string and equivalent to a <see cref="Binding.StringFormat"/> of "{0:N0}", or a composite format with a
    /// {0} placeholder such as "{0:N0}", used as is.</param>
    [RequiresUnreferencedCode(
        "vmProperty is resolved by name against the BindingContext's own type. That member may be " +
        "removed under PublishTrimmed if nothing else in the app references it. Prefer the " +
        "SetBinding<TVm> overload that takes an expression instead of a string.")]
    public void SetBinding(string uiProperty, string vmProperty, string? toStringFormat = null)
    {
        SetBinding(uiProperty, new Binding(vmProperty)
        {
            StringFormat = ToCompositeFormat(toStringFormat)
        });
    }

    private static string? ToCompositeFormat(string? toStringFormat)
    {
        string? stringFormat = string.IsNullOrEmpty(toStringFormat) ? null
            : BinderHelpers.GetStringFormatErrorMessage(toStringFormat) == null ? toStringFormat
            : "{0:" + toStringFormat + "}";
        if (BinderHelpers.GetStringFormatErrorMessage(stringFormat) != null)
        {
            throw new ArgumentException(
                $"toStringFormat '{toStringFormat}' is neither a format specifier such as \"N0\" nor a composite " +
                "format with a {0} placeholder such as \"{0:N0}\".",
                nameof(toStringFormat));
        }
        return stringFormat;
    }

    /// <summary>
    /// Binds <paramref name="uiProperty"/> using <paramref name="binding"/>, with every option a Forms control's
    /// SetBinding takes (mode, converter, StringFormat, UpdateSourceTrigger, FallbackValue, TargetNullValue).
    /// <paramref name="uiProperty"/> may also name a method, called when the view model event at
    /// <see cref="Binding.Path"/> is raised. Binding <see cref="BindingContext"/> resolves the path against the
    /// parent's BindingContext. The path is resolved by reflection at bind time; under <c>PublishTrimmed</c>, the
    /// bound VM member survives only if something else in the app references it directly.
    /// </summary>
    [RequiresUnreferencedCode(
        "binding.Path is resolved by name against the BindingContext's own type. That member may be " +
        "removed under PublishTrimmed if nothing else in the app references it. Prefer the " +
        "SetBinding<TVm> overload that takes an expression instead of a string.")]
    public void SetBinding(string uiProperty, Binding binding)
    {
        _propertyRegistry ??= new PropertyRegistry(this);
        _propertyRegistry.SetBinding(uiProperty, binding);
    }

    /// <summary>
    /// Binds <paramref name="uiProperty"/> to the VM member referenced by <paramref name="vmPropertyExpression"/>.
    /// Prefer this over the string-path overload: the expression is a compile-time reference to the VM
    /// member, which keeps that member from being removed under <c>PublishTrimmed</c>. See
    /// <see cref="SetBinding(string, string, string?)"/> for the trim-safety caveat this avoids. A
    /// <paramref name="toStringFormat"/> the member's type rejects throws here, with or without a BindingContext.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "vmPropertyExpression is a compiler-built expression tree that references the " +
            "VM member directly, which keeps the trimmer from removing it. The string-path overload this " +
            "forwards to can therefore always resolve that member by name at runtime.")]
    public void SetBinding<TVm>(string uiProperty, Expression<Func<TVm, object?>> vmPropertyExpression, string? toStringFormat = null)
    {
        string path = BinderHelpers.ExtractPath(vmPropertyExpression);
        string? stringFormat = ToCompositeFormat(toStringFormat);
        if (stringFormat != null &&
            GetType().GetProperty(uiProperty)?.PropertyType == typeof(string) &&
            BinderHelpers.GetStringFormatValueTypeErrorMessage(stringFormat,
                BinderHelpers.GetLeafType(vmPropertyExpression), $"{typeof(TVm).Name}.{path}") is { } message)
        {
            throw new InvalidOperationException(message);
        }

        SetBinding(uiProperty, new Binding(path) { StringFormat = stringFormat });
    }

    /// <summary>
    /// Binds <paramref name="uiProperty"/> through typed delegates: <paramref name="getter"/> reads the view model
    /// on every change, with no reflection or expression tree. When it returns the property's own type (for example
    /// <c>(Vm v) =&gt; (float)v.Score</c> for X), an update allocates nothing. <paramref name="vmProperty"/> names
    /// the member whose PropertyChanged triggers an update.
    /// </summary>
    /// <param name="uiProperty">The property on this element to set.</param>
    /// <param name="vmProperty">The path of the view model member, as in the string overload.</param>
    /// <param name="getter">Reads the value to show from the BindingContext. Formatting goes here, since this
    /// overload takes no format.</param>
    /// <param name="setter">Writes the value back for <see cref="PushValueToViewModel"/>. Without it the
    /// binding is OneWay.</param>
    [RequiresUnreferencedCode(
        "vmProperty is still resolved by name against the BindingContext's own type to watch PropertyChanged. " +
        "Under PublishTrimmed that member survives only if the getter or other code references it. The " +
        "SetCompiledBinding overload without vmProperty reads the name from the getter, which references it.")]
    public void SetCompiledBinding<TVm, TValue>(string uiProperty, string vmProperty, Func<TVm, TValue> getter,
        Action<TVm, TValue>? setter = null) =>
        SetBinding(uiProperty, CompiledBindingSource.CreateBinding(vmProperty, getter, setter));

    /// <summary>
    /// Binds <paramref name="uiProperty"/> through typed delegates, as
    /// <see cref="SetCompiledBinding{TVm, TValue}(string, string, Func{TVm, TValue}, Action{TVm, TValue}?)"/>, taking the
    /// watched member from the getter's source text. The getter must be a plain member access such as
    /// <c>(Vm v) =&gt; v.Score</c>; a cast, call or format throws <see cref="ArgumentException"/>, so pass the member
    /// name to the other overload for those.
    /// </summary>
    /// <param name="uiProperty">The property on this element to set.</param>
    /// <param name="getter">Reads the value from the BindingContext.</param>
    /// <param name="setter">Writes the value back for <see cref="PushValueToViewModel"/>. Without it the
    /// binding is OneWay.</param>
    /// <param name="getterExpression">Filled in by the compiler with the getter's source text; leave it out.</param>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The path is read from the getter, a plain member access, so the getter references " +
            "every member the path names and the trimmer keeps them.")]
    public void SetCompiledBinding<TVm, TValue>(string uiProperty, Func<TVm, TValue> getter, Action<TVm, TValue>? setter = null,
        [CallerArgumentExpression(nameof(getter))] string? getterExpression = null) =>
        SetBinding(uiProperty, CompiledBindingSource.CreateBinding(
            CompiledBindingSource.GetPathFromGetterText(getterExpression, typeof(TVm)), getter, setter));

    /// <summary>
    /// Removes the binding on <paramref name="uiProperty"/> and restores the value the property held before it
    /// was bound. Does nothing if <paramref name="uiProperty"/> has no binding.
    /// </summary>
    public void ClearBinding(string uiProperty) => _propertyRegistry?.ClearBinding(uiProperty);

    /// <summary>
    /// Writes this element's <paramref name="uiPropertyName"/> to the view model member it is bound to. Call it
    /// from a property setter on a derived visual whose value the user changes. A binding whose mode is
    /// <see cref="BindingMode.OneWay"/> ignores it.
    /// </summary>
    protected void PushValueToViewModel([CallerMemberName] string? uiPropertyName = null)
    {
        if (uiPropertyName == null)
        {
            return;
        }
        _propertyRegistry?.PushTargetToSource(uiPropertyName);
    }

    private IList<GraphicalUiElement> GetAllBindableChildren()
    {
        if (Children != null) return Children;
        else return ContainedElements;
    }

    // Obsoleted 2026-11, keep until at least 2027-05.
    /// <summary>No longer updated: bindings on visuals run on the Forms engine. Always 0.</summary>
    [Obsolete("No longer updated since November 2026, when visual bindings moved to the Forms binding engine. Always 0.")]
    public static int PropertyUnsubscribeCallCount = 0;

    // Obsoleted 2026-11, keep until at least 2027-05.
    /// <summary>No longer updated: bindings on visuals run on the Forms engine. Always 0.</summary>
    [Obsolete("No longer updated since November 2026, when visual bindings moved to the Forms binding engine. Always 0.")]
    public static int GetTypeCallCount = 0;

    // Obsoleted 2026-11, keep until at least 2027-05.
    /// <summary>
    /// The conversion visual bindings used before November 2026. Bindings no longer call it; they convert the way
    /// Forms bindings do.
    /// </summary>
    [Obsolete("Bindings no longer use this since November 2026; they convert the way Forms bindings do. " +
        "Use a Binding Converter for custom conversion.")]
    public static object? ConvertValue(object? value, Type desiredType, string? format)
    {
        object? convertedValue = value;
        if (desiredType == typeof(string))
        {
            if (!string.IsNullOrEmpty(format))
            {
                if (value is int asInt) convertedValue = asInt.ToString(format);
                else if (value is double asDouble) convertedValue = asDouble.ToString(format);
                else if (value is decimal asDecimal) convertedValue = asDecimal.ToString(format);
                else if (value is float asFloat) convertedValue = asFloat.ToString(format);
                else if (value is long asLong) convertedValue = asLong.ToString(format);
                else if (value is byte asByte) convertedValue = asByte.ToString(format);
            }
            else
            {
                convertedValue = value?.ToString();
            }
        }
        else if (desiredType == typeof(int))
        {
            if (value is decimal asDecimal)
            {
                convertedValue = (int)asDecimal;
            }
            else if (value is string asString)
            {
                if (int.TryParse(asString, out int asInt))
                {
                    convertedValue = asInt;
                }
            }
        }
        else if (desiredType == typeof(double))
        {
            if (value is int asInt)
            {
                convertedValue = (double)asInt;
            }
            else if (value is decimal asDecimal)
            {
                convertedValue = (double)asDecimal;
            }
            else if (value is float asFloat)
            {
                convertedValue = (double)asFloat;
            }
            else if (value is string asString && double.TryParse(asString, out double doubleResult))
            {
                convertedValue = doubleResult;
            }
        }
        else if (desiredType == typeof(decimal))
        {
            if (value is int asInt)
            {
                convertedValue = (decimal)asInt;
            }
            else if (value is double asDouble)
            {
                convertedValue = (decimal)asDouble;
            }
            else if (value is float asFloat)
            {
                convertedValue = (decimal)asFloat;
            }
            else if (value is string asString && decimal.TryParse(asString, out decimal asDecimal))
            {
                convertedValue = asDecimal;
            }
        }
        else if (desiredType == typeof(float))
        {
            if (value is int asInt)
            {
                convertedValue = (float)asInt;
            }
            else if (value is double asDouble)
            {
                convertedValue = (float)asDouble;
            }
            else if (value is decimal asDecimal)
            {
                convertedValue = (float)asDecimal;
            }
            else if (value is string asString)
            {
                convertedValue = float.TryParse(asString, out float result) ? result : 0;
            }
        }
        else if (desiredType == typeof(byte))
        {
            decimal numeric = 0;
            bool isNumeric = false;
            if (value is int asInt)
            {
                numeric = (decimal)asInt;
                isNumeric = true;
            }
            else if (value is double asDouble)
            {
                numeric = (decimal)asDouble;
                isNumeric = true;
            }
            else if (value is decimal asDecimal)
            {
                numeric = asDecimal;
                isNumeric = true;
            }
            else if (value is float asFloat)
            {
                numeric = (decimal)asFloat;
                isNumeric = true;
            }
            else if (value is string asString && byte.TryParse(asString, out byte asByte))
            {
                numeric = (decimal)asByte;
                isNumeric = true;
            }

            if (isNumeric)
            {
                var clamped = Math.Min(numeric, 255);
                clamped = Math.Max(clamped, 0);
                convertedValue = (byte)Math.Round(clamped);
            }
        }
        return convertedValue;
    }
}
