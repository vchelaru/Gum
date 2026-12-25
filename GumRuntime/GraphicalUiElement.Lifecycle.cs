using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.RenderingLibrary;
using GumDataTypes.Variables;

using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;


using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.ComponentModel;
using ToolsUtilitiesStandard.Helpers;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;
using GumRuntime;
using Gum.Collections;

#if FRB

using InteractiveGue = Gum.Wireframe.GraphicalUiElement;
#endif


#if !FRB
using Gum.StateAnimation.Runtime;
#endif

namespace Gum.Wireframe;

public partial class GraphicalUiElement
{

    public bool IsFullyCreated { get; private set; }
    /// <summary>
    /// Method which is called after a control is fully created when it is created from a FrameworkElement
    /// when ToGraphicalUiElement or SetGraphicalUiElement are called. 
    /// </summary>
    public virtual void AfterFullCreation()
    {
        IsFullyCreated = true;
    }

    /// <summary>
    /// Sets the default state.
    /// </summary>
    /// <remarks>
    /// This function is virtual so that derived classes can override it
    /// and provide a quicker method for setting default states
    /// </remarks>
    public virtual void SetInitialState()
    {
        var elementSave = this.Tag as ElementSave ?? this.ElementSave;
        // An element created in code has no ElementSave, so there is no initial state to apply.
        if (elementSave != null)
        {
            GumRuntime.ElementSaveExtensions.SetVariablesRecursively(this, elementSave, elementSave.DefaultState!, isInitialState: true);
        }
    }

    /// <summary>
    /// Optional delegate called by <see cref="RefreshStyles"/> before re-applying
    /// states, allowing Forms controls to save runtime property values (such as
    /// text content and caret position) that would be lost during state re-application.
    /// Wired by MonoGameGum to call <c>FrameworkElement.SaveRuntimeProperties()</c>.
    /// </summary>
    public static Action<object>? SaveFormsRuntimePropertiesAction;

    /// <summary>
    /// Optional delegate called by <see cref="RefreshStyles"/> to re-apply
    /// the current Forms visual state on an element. Wired by MonoGameGum
    /// to call <c>FrameworkElement.UpdateState()</c> and
    /// <c>FrameworkElement.ApplyRuntimeProperties()</c> since GumRuntime cannot
    /// reference Forms types directly.
    /// </summary>
    public static Action<object>? UpdateFormsStateAction;

    /// <summary>
    /// Optional delegate called by <see cref="RefreshStyles"/> after the layout, so a Forms control places
    /// again what it measures from it (a caret, a scroll offset, an open drop-down).
    /// </summary>
    internal static Action<object>? PlaceFormsPartsAction;

    /// <summary>
    /// Optional delegate called by <see cref="RefreshStyles"/> on every Forms control before the project's values are
    /// applied, and after BeforeRefreshStyles was raised on all: remembers what the control itself has on its parts.
    /// </summary>
    internal static Action<object>? KeepFormsPartsAction;

    /// <summary>
    /// Optional delegate called by <see cref="RefreshStyles"/> on every Forms control once the project's values are
    /// applied, before AfterRefreshStyles is raised on any: writes back what the control itself had on its parts.
    /// </summary>
    internal static Action<object>? PutBackFormsPartsAction;

    /// <summary>Optional delegate returning the part a Forms control keeps outside its visual, such as a drop-down.</summary>
    internal static Func<object, GraphicalUiElement?>? GetFormsPartOutsideFunc;

    /// <summary>
    /// Called by a hot reload after the diff and before <see cref="UpdateFormsStateAction"/>: lets a Forms
    /// control re-apply the Forms-property values (Placeholder, AcceptsReturn, ...) the reload changed or
    /// removed. The function maps an element name to the version the visuals were built from.
    /// </summary>
    public static Action<object, GraphicalUiElement, Func<string, ElementSave?>>? ReapplyChangedFormsPropertiesAction;

    /// <summary>
    /// Re-applies all default state values and current Forms visual states
    /// recursively on this element and all children. Call this after modifying
    /// variable values on ElementSave states (e.g., after
    /// <see cref="GumRuntime.ElementSaveExtensions.ApplyAllVariableReferences"/>)
    /// to push those changes to the live visual tree.
    /// </summary>
    public void RefreshStyles() => RefreshStylesOf(this);

    /// <summary>
    /// Runs <see cref="RefreshStyles"/> on all roots as one refresh, so a control and the drop-down it shows
    /// in another root are saved, restyled and restored together.
    /// </summary>
    internal static void RefreshStylesOf(params GraphicalUiElement?[] roots)
    {
        bool didSuspend = false;
        if (!IsAllLayoutSuspended)
        {
            IsAllLayoutSuspended = true;
            didSuspend = true;
        }

        bool wasReapplyingStyles = IsReapplyingStyles;
        IsReapplyingStyles = true;
        try
        {
            // 1. Save runtime properties (text, caret, scroll position, etc.)
            ForEachRoot(roots, static (root, visited) => root.SaveFormsRuntimePropertiesRecursive(visited));
            // 2. Re-apply all states (default + categorical), keeping what the controls and the player had on the parts
            WriteStyles(roots);
            // 3. Restore runtime properties on top
            ForEachRoot(roots, static (root, visited) => root.RestoreFormsRuntimePropertiesRecursive(visited));
        }
        finally
        {
            IsReapplyingStyles = wasReapplyingStyles;
            if (didSuspend)
            {
                IsAllLayoutSuspended = false;
            }
        }

        if (didSuspend)
        {
            foreach (GraphicalUiElement? root in roots)
            {
                root?.UpdateLayout();
            }
            PlaceFormsParts(roots);
        }
    }

    private static void WriteStyles(GraphicalUiElement?[] roots)
    {
        bool isOutermost = !_isWritingStyles;
        // A change handler can take a control off the screen while the values are written, so the kept ones are
        // remembered here and not looked up again.
        List<object> kept = new List<object>();
        _isWritingStyles = true;
        try
        {
            if (isOutermost)
            {
                ForEachRoot(roots, (root, visited) => root.KeepFormsPartsRecursive(visited, kept));
            }
            ApplyKeepingFormsValues(
                roots,
                () => ForEachRoot(roots, static (root, visited) => root.RefreshStylesRecursive(visited)),
                appliesOnlyChanges: false);
        }
        finally
        {
            if (isOutermost)
            {
                _isWritingStyles = false;
                PutBackFormsParts(kept);
            }
        }
    }

    // Every control gets its turn, also when a handler of an earlier one throws.
    private static void PutBackFormsParts(List<object> kept)
    {
        ExceptionDispatchInfo? exception = null;
        foreach (object control in kept)
        {
            try
            {
                PutBackFormsPartsAction?.Invoke(control);
            }
            catch (Exception caught)
            {
                exception ??= ExceptionDispatchInfo.Capture(caught);
            }
        }
        exception?.Throw();
    }

    private static void ForEachRoot(GraphicalUiElement?[] roots, Action<GraphicalUiElement, HashSet<GraphicalUiElement>> pass)
    {
        // The parts already handled with the element that contains them, away from their place in the tree.
        HashSet<GraphicalUiElement> visitedWithOwner = new HashSet<GraphicalUiElement>();
        foreach (GraphicalUiElement? root in roots)
        {
            if (root != null)
            {
                pass(root, visitedWithOwner);
            }
        }
    }

    // Collected first, because placing a drop-down again moves it in its root.
    private static void PlaceFormsParts(GraphicalUiElement?[] roots)
    {
        if (PlaceFormsPartsAction == null)
        {
            return;
        }

        List<object> controls = new List<object>();
        foreach (GraphicalUiElement? root in roots)
        {
            root?.CollectFormsControls(controls);
        }
        foreach (object control in controls)
        {
            PlaceFormsPartsAction(control);
        }
    }

    private void CollectFormsControls(List<object> controls)
    {
        if (this is InteractiveGue interactive && interactive.FormsControlAsObject is { } control)
        {
            controls.Add(control);
        }
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].CollectFormsControls(controls);
        }
    }

    // What one pass of a refresh visits below this element: its children, and the part of it that its Forms control
    // keeps outside (a ComboBox's drop-down). Such a part takes its values from this element, so it is visited here and
    // skipped where it sits. A part that the game took out is not visited. Without
    // visitedWithOwner (a hot reload) only the children are visited.
    private void VisitForRefresh(HashSet<GraphicalUiElement>? visitedWithOwner, Action<GraphicalUiElement, HashSet<GraphicalUiElement>?> pass)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            GraphicalUiElement child = Children[i];
            if (visitedWithOwner?.Contains(child) != true)
            {
                pass(child, visitedWithOwner);
            }
        }

        if (visitedWithOwner == null)
        {
            return;
        }
        if (this is InteractiveGue { FormsControlAsObject: { } control }
            && GetFormsPartOutsideFunc?.Invoke(control) is { } part
            && part.ElementGueContainingThis == this && !part.IsBelow(this) && visitedWithOwner.Add(part))
        {
            pass(part, visitedWithOwner);
        }
    }

    private bool IsBelow(GraphicalUiElement ancestor)
    {
        for (GraphicalUiElement? current = Parent; current != null; current = current.Parent)
        {
            if (current == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    // True while a refresh writes the project's values. A refresh that a change handler starts then must not remember
    // the half-written values; the one it runs in puts the controls' own values back.
    private static bool _isWritingStyles;

    // True from saving what the Forms controls hold until it is restored, in RefreshStyles and in a hot reload.
    internal static bool IsReapplyingStyles;

    internal void SaveFormsRuntimePropertiesRecursive(HashSet<GraphicalUiElement>? visitedWithOwner = null)
    {
        if (this is InteractiveGue interactive && interactive.FormsControlAsObject != null)
        {
            SaveFormsRuntimePropertiesAction?.Invoke(interactive.FormsControlAsObject);
        }
        VisitForRefresh(visitedWithOwner, static (element, visited) => element.SaveFormsRuntimePropertiesRecursive(visited));
    }

    internal void ReapplyChangedFormsPropertiesRecursive(Func<string, ElementSave?> oldElement)
    {
        if (this is InteractiveGue interactive && interactive.FormsControlAsObject != null)
        {
            ReapplyChangedFormsPropertiesAction?.Invoke(interactive.FormsControlAsObject, this, oldElement);
        }
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].ReapplyChangedFormsPropertiesRecursive(oldElement);
        }
    }

    internal void RestoreFormsRuntimePropertiesRecursive(HashSet<GraphicalUiElement>? visitedWithOwner = null)
    {
        if (this is InteractiveGue interactive && interactive.FormsControlAsObject != null)
        {
            UpdateFormsStateAction?.Invoke(interactive.FormsControlAsObject);
        }
        VisitForRefresh(visitedWithOwner, static (element, visited) => element.RestoreFormsRuntimePropertiesRecursive(visited));
    }

    private void KeepFormsPartsRecursive(HashSet<GraphicalUiElement>? visitedWithOwner, List<object> kept)
    {
        if (this is InteractiveGue { FormsControlAsObject: { } control })
        {
            kept.Add(control);
            KeepFormsPartsAction?.Invoke(control);
        }
        VisitForRefresh(visitedWithOwner, (element, visited) => element.KeepFormsPartsRecursive(visited, kept));
    }

    private void RefreshStylesRecursive(HashSet<GraphicalUiElement>? visitedWithOwner)
    {
        // Children first — each child re-applies its own component defaults
        VisitForRefresh(visitedWithOwner, static (element, visited) => element.RefreshStylesRecursive(visited));

        // Re-apply this element's default state (includes instance-qualified
        // variables that override child properties)
        var elementSave = this.Tag as ElementSave ?? this.ElementSave;
        if (elementSave != null)
        {
            this.SetVariablesRecursively(elementSave, elementSave.DefaultState!);
        }
    }

    /// <summary>
    /// Optional delegate that re-translates the <c>Text</c> property on a single
    /// element using the most recently assigned localization key, if any. Wired
    /// by MonoGameGum since GumRuntime cannot reference
    /// <c>CustomSetPropertyOnRenderable</c> directly. Used by
    /// <c>GumService.RefreshLocalization</c>.
    /// </summary>
    public static Action<GraphicalUiElement>? RefreshLocalizationOnElementAction;

    /// <summary>
    /// Optional lookup for the original (untranslated) string ID last assigned to this element's
    /// "Text" property via the localized path, if any. Wired by the tool/runtime since GumRuntime
    /// cannot reference <c>CustomSetPropertyOnRenderable</c> directly. Used by callers (e.g. the
    /// Gum tool's <c>WireframeObjectManager.ApplyLocalization</c>) that need to re-translate an
    /// element without re-translating its already-translated live text.
    /// </summary>
    public static Func<GraphicalUiElement, string?>? TryGetLocalizationKey;

    /// <summary>
    /// Optional hook to enable/disable translation for every subsequent <c>SetProperty("Text",
    /// ...)</c> call (the tool's design-time "show localized text" preview toggle). Wired by the
    /// tool since GumRuntime cannot reference <c>CustomSetPropertyOnRenderable</c> directly - the
    /// wired implementation swaps its static <c>LocalizationService</c> between the real,
    /// database-populated instance and null. Passing false must be indistinguishable from no
    /// localization database ever having been loaded (raw string IDs display unchanged); passing
    /// true restores translation.
    /// </summary>
    public static Action<bool>? SetLocalizationEnabled;

    /// <summary>
    /// Re-applies the most recently assigned localization key on this element
    /// and all descendants via <see cref="RefreshLocalizationOnElementAction"/>.
    /// Each element that had its <c>Text</c> set via the localization path
    /// re-runs <c>SetProperty("Text", key)</c>, which routes through translation
    /// again with the current language.
    /// </summary>
    /// <remarks>
    /// Elements whose text was assigned via <c>SetTextNoTranslate</c> (e.g. user
    /// input in a <c>TextBox</c>) are skipped. Bound Text values may be overwritten
    /// — refresh while bindings are active is not supported.
    /// </remarks>
    public void RefreshLocalization()
    {
        RefreshLocalizationOnElementAction?.Invoke(this);
        if (ElementSave != null)
        {
            // Only the name selects the rows; the evaluator reads the language from the service itself.
            NotifyVariableChanged(VariableReferenceGraph.CurrentLanguageReadName, null);
        }
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].RefreshLocalization();
        }
#if !FRB
        // The children just re-translated, which moves the one Forms property that reads translated text
        // (a TextBox Placeholder) without going through its setter.
        if (this is InteractiveGue { FormsControlAsObject: not null })
        {
            ReportFormsPropertyChanged("Placeholder");
        }
#endif
    }

    string NameOrType => !string.IsNullOrEmpty(Name) ? Name : $"<{GetType().Name}>";

    string ParentQualifiedName => Parent as GraphicalUiElement == null ? NameOrType : (Parent as GraphicalUiElement).ParentQualifiedName + "." + NameOrType;

    public static bool AreUpdatesAppliedWhenInvisible { get; set; } = false;

    // The managers passed to PreRender(ISystemManagers), set only while that call runs PreRender().
    ISystemManagers? _preRenderDrawingManagers;

    public virtual void PreRender()
    {
        if (mContainedObjectAsIpso != null)
        {
            if (_preRenderDrawingManagers != null)
            {
                mContainedObjectAsIpso.PreRender(_preRenderDrawingManagers);
            }
            else
            {
                mContainedObjectAsIpso.PreRender();
            }
        }
    }

    /// <summary>
    /// Called by a renderer, passing the managers of the renderer doing the drawing. Runs
    /// <see cref="PreRender()"/>, during which <see cref="GetPreRenderCamera"/> can use those managers.
    /// Null behaves like <see cref="PreRender()"/>.
    /// </summary>
    public void PreRender(ISystemManagers? managers)
    {
        _preRenderDrawingManagers = managers;
        try
        {
            PreRender();
        }
        finally
        {
            _preRenderDrawingManagers = null;
        }
    }

    /// <summary>
    /// The camera that per-frame PreRender work resolves screen units against: the camera of this
    /// element's <see cref="EffectiveManagers"/>, or, when it has none, of <paramref name="drawingManagers"/>
    /// or the managers passed to <see cref="PreRender(ISystemManagers)"/> (the managers of the renderer
    /// drawing it). Null when none is available.
    /// </summary>
    protected Camera? GetPreRenderCamera(ISystemManagers? drawingManagers = null) =>
        (EffectiveManagers ?? drawingManagers ?? _preRenderDrawingManagers)?.Renderer?.Camera;
}
