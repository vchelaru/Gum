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

    public void AddCategory(DataTypes.Variables.StateSaveCategory category)
    {
#if FULL_DIAGNOSTICS
        if (string.IsNullOrEmpty(category.Name))
        {
            throw new ArgumentException("The category must have its Name set before being added to this");
        }
#endif
        //mCategories[category.Name] = category;
        // Why call "Add"? This makes Gum crash if there are duplicate catgories...
        //mCategories.Add(category.Name, category);
        Categories[category.Name] = category;
    }

    public void AddStates(List<DataTypes.Variables.StateSave> list)
    {
        foreach (var state in list)
        {
#if FULL_DIAGNOSTICS
            if (state.Name == null)
            {
                throw new ArgumentException("One of the states being added has a null name - be sure to set the name of all states");
            }
#endif
            // Right now this doesn't support inheritance
            // Need to investigate this....at some point:
            States[state.Name] = state;
        }
    }

    // When interpolating between two states,
    // the code is goign to merge the values from
    // the two states to create a 3rd set of (merged)
    // values. Interpolation can happen in complex animations
    // resulting in lots of merged lists being created. This allocates
    // tons of memory. Therefore we create a static set of variable lists
    // to store the merged values. We don't know how deep the stack will go
    // (animations within animations) so we need to support a dynamically growing
    // list. The numberOfUsedInterpolationLists stores how many times this is being
    // called so it knows if it needs to add more lists.
    static List<List<Gum.DataTypes.Variables.VariableSaveValues>> listOfListsForReducingAllocInInterpolation = new List<List<Gum.DataTypes.Variables.VariableSaveValues>>();
    int numberOfUsedInterpolationLists = 0;

    public void InterpolateBetween(Gum.DataTypes.Variables.StateSave first, Gum.DataTypes.Variables.StateSave second, float interpolationValue)
    {
        if (numberOfUsedInterpolationLists >= listOfListsForReducingAllocInInterpolation.Count)
        {
            const int capacity = 20;
            var newList = new List<DataTypes.Variables.VariableSaveValues>(capacity);
            listOfListsForReducingAllocInInterpolation.Add(newList);
        }

        List<Gum.DataTypes.Variables.VariableSaveValues> values = listOfListsForReducingAllocInInterpolation[numberOfUsedInterpolationLists];
        values.Clear();
        numberOfUsedInterpolationLists++;

        Gum.DataTypes.Variables.StateSaveExtensionMethods.Merge(first, second, interpolationValue, values);

        // The merged values replace the state applied in the category of either one, so its lines end.
        for (int i = (_pickedReferenceStates?.Count ?? 0) - 1; i >= 0; i--)
        {
            string categoryName = _pickedReferenceStates![i].Key;
            if (TryGetCategory(categoryName, out StateSaveCategory? category)
                && (category.States.Contains(first) || category.States.Contains(second)))
            {
                EndPickedReferenceState(categoryName, second, this);
                break;
            }
        }

        this.ApplyState(values);
        numberOfUsedInterpolationLists--;
    }



    #region Set Values/States


    // This is made public so that specific implementations can fall back to it if needed:
    public static bool SetPropertyThroughReflection(IRenderableIpso mContainedObjectAsIpso, GraphicalUiElement graphicalUiElement, string propertyName, object? value)
    {
        ReflectionFallbackObserver?.Invoke(graphicalUiElement, propertyName);
        bool wasSet = TrySetPropertyThroughReflection(mContainedObjectAsIpso.GetType(), mContainedObjectAsIpso, propertyName, value);
        if (wasSet)
        {
            // Gum does not know the property, so layout may read it.
            graphicalUiElement.MarkLayoutInputChanged();
        }
        return wasSet;
    }

    // Shared by SetPropertyThroughReflection (targets the contained renderable) and
    // TrySetCustomVariableOnThis (targets this GUE/generated runtime class itself, issue #4891) so
    // both get the same enum/Nullable<T> coercion tolerance.
    //
    // targetObjectType is passed separately from target so the trimmer can see it carries public
    // properties: each caller gets it from GetType() on a statically typed value whose type is
    // annotated with DynamicallyAccessedMembers(PublicProperties) (IRenderableIpso, GraphicalUiElement),
    // which a GetType() on a plain object cannot express.
    private static bool TrySetPropertyThroughReflection(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type targetObjectType,
        object target, string propertyName, object? value)
    {
        System.Reflection.PropertyInfo? propertyInfo = targetObjectType.GetProperty(propertyName);
        return propertyInfo != null && TrySetPropertyThroughReflection(propertyInfo, target, value);
    }

    private static bool TrySetPropertyThroughReflection(System.Reflection.PropertyInfo propertyInfo, object target, object? value)
    {
        if (!propertyInfo.CanWrite)
        {
            return false;
        }

        if (value != null && value.GetType() != propertyInfo.PropertyType)
        {
            // This is the data-driven path (ApplyState → SetProperty → reflection); strongly-typed
            // C# setters never reach it. .gumx serializes enums as their underlying int (and
            // hand-written files sometimes by name), and many renderable properties are declared
            // Nullable<T> (e.g. Blend? on Sprite/NineSlice). Convert.ChangeType handles neither: it
            // throws on int/string → enum and cannot produce a Nullable<T>. So convert against the
            // underlying T — routing enums through Enum.ToObject / Enum.Parse — and let the boxed T
            // assign cleanly into a Nullable<T> property via SetValue.
            Type targetType = Nullable.GetUnderlyingType(propertyInfo.PropertyType) ?? propertyInfo.PropertyType;
            if (value.GetType() != targetType)
            {
                try
                {
                    if (targetType.IsEnum)
                    {
                        value = value is string enumName
                            ? Enum.Parse(targetType, enumName, ignoreCase: true)
                            : Enum.ToObject(targetType, value);
                    }
                    else
                    {
                        value = System.Convert.ChangeType(value, targetType);
                    }
                }
                catch
                {
                    // One bad variable (incompatible type, undefined enum name, out-of-range value)
                    // must not tear down the entire screen load — skip this assignment.
                    return false;
                }
            }
        }

        propertyInfo.SetValue(target, value, null);
        return true;
    }

    // Sees each variable that reaches the reflection fallback below. A standard variable never should:
    // tests assert that every one has a typed case (#8615). Per thread, so parallel tests don't mix.
    [ThreadStatic]
    internal static Action<GraphicalUiElement, string>? ReflectionFallbackObserver;

    /// <summary>
    /// Set only by the tool while it builds its canvas, which has no Forms controls: sees where in a build a game's controls
    /// are created and get their properties. Per thread, so another build does not reach it.
    /// </summary>
    [ThreadStatic]
    internal static IFormsPropertyObserver? FormsPropertyObserver;

    /// <summary>
    /// Last-resort fallback for a variable name that neither TrySetValueOnThis nor the contained
    /// renderable's dispatch (SetPropertyOnRenderable) claims. Covers a Component's custom ("new")
    /// variable (issue #4891): CodeGenerator.FillWithNewVariables emits it as a bare auto-property
    /// on the generated partial class with no wiring back into the Gum variable system, so without
    /// this, a .gumx-authored value for it never reaches the property under FindByName
    /// instantiation. Scoped to properties declared on a type more derived than GraphicalUiElement
    /// itself - GraphicalUiElement's own properties are already owned by TrySetValueOnThis, and
    /// this must never compete with it or with a renderable-dispatched name.
    /// </summary>
    private bool TrySetCustomVariableOnThis(string propertyName, object? value) =>
        TrySetCustomVariableOnThis(propertyName, value, this.GetType().GetProperty(propertyName));

    private bool TrySetCustomVariableOnThis(string propertyName, object? value, System.Reflection.PropertyInfo? propertyInfo)
    {
        ReflectionFallbackObserver?.Invoke(this, propertyName);
        FormsPropertyObserver?.HandlePropertySet(this, propertyName, value);
        if (propertyInfo == null)
        {
            if (TrySetCustomVariableOnFormsControl(propertyName, value))
            {
                return true;
            }
            // No property holds the value, so keep it where a reference reads it from. Without this a
            // keyframe's X = OffsetX (#7645) would never see an OffsetX set on a plain element, since no
            // row of the element's own default state reads it. Only a variable the element declares is kept,
            // so a misspelled name is not stored.
            if (ElementSave?.DefaultState?.GetVariableRecursive(propertyName) != null)
            {
                RecordReferenceInput(propertyName, value);
            }
            return false;
        }

        if (propertyInfo.DeclaringType == typeof(GraphicalUiElement))
        {
            return false;
        }

        // InteractiveGue holds IsEnabled for its Forms control.
        if (propertyName == nameof(InteractiveGue.IsEnabled) && HoldFormsValue(propertyName, value))
        {
            return true;
        }

        bool wasSet = TrySetPropertyThroughReflection(propertyInfo, this, value);
        RecordBuiltFormsValue(propertyName, value);
        return wasSet;
    }

    /// <summary>
    /// Sets a variable the element or one of its base components declares itself, when a Gum runtime has a property of
    /// the same name (#9955). That property, declared on <paramref name="gumRuntimeType"/>, is left alone. False when no
    /// component declares the variable.
    /// </summary>
    internal bool TrySetDeclaredCustomVariable(string propertyName, object? value, Type gumRuntimeType)
    {
        if (!DeclaresCustomVariable(propertyName))
        {
            return false;
        }

        // By name alone, GetProperty is ambiguous when the generated property has another type than the runtime's.
        System.Reflection.PropertyInfo? generatedProperty = null;
        foreach (System.Reflection.PropertyInfo property in this.GetType().GetProperties())
        {
            if (property.Name == propertyName && property.DeclaringType != gumRuntimeType)
            {
                generatedProperty = property;
                break;
            }
        }
        TrySetCustomVariableOnThis(propertyName, value, generatedProperty);
        return true;
    }

    private bool DeclaresCustomVariable(string name)
    {
        for (ElementSave? element = ElementSave; element != null; element = ObjectFinder.Self.GetBaseElement(element))
        {
            List<DataTypes.Variables.VariableSave>? variables = element.DefaultState?.Variables;
            for (int i = 0; i < variables?.Count; i++)
            {
                if (variables[i].IsCustomVariable && variables[i].Name == name)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Second half of the custom-variable fallback, for MonoGameForms codegen (issue #4947): there
    /// the generated property lives on the Forms class rather than on the visual, so the reflection
    /// above cannot find it. The generated template applies the element's state before creating the
    /// Forms control, so a value that arrives first is held until one is assigned.
    /// </summary>
    private bool TrySetCustomVariableOnFormsControl(string propertyName, object? value)
    {
        InteractiveGue? interactiveGue = this as InteractiveGue;
        if (interactiveGue == null)
        {
            return false;
        }

        object? formsControl = interactiveGue.FormsControlAsObject;
        if (HoldFormsValue(propertyName, value))
        {
            return true;
        }
        if (formsControl != null)
        {
            bool wasSet = TrySetPropertyThroughReflection(GetFormsControlType(formsControl), formsControl, propertyName, value);
            RecordBuiltFormsValue(propertyName, value);
            return wasSet;
        }

        if (_pendingCustomVariables == null)
        {
            _pendingCustomVariables = new Dictionary<string, object?>();
        }
        _pendingCustomVariables[propertyName] = value;
        return false;
    }

    // FormsControlAsObject is typed object because this file also compiles into FlatRedBall, which
    // has its own FrameworkElement. The value is always a FrameworkElement, whose
    // DynamicallyAccessedMembers(PublicProperties) type annotation keeps the public properties of
    // every subclass.
    [UnconditionalSuppressMessage("Trimming", "IL2073",
        Justification = "Forms controls derive from FrameworkElement, which is annotated with DynamicallyAccessedMembers(PublicProperties).")]
    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
    private static Type GetFormsControlType(object formsControl) => formsControl.GetType();

    /// <summary>
    /// Applies the custom variables that arrived before a Forms control existed, then discards
    /// them so a later Forms control does not inherit stale values. Called by
    /// <see cref="InteractiveGue.FormsControlAsObject"/>'s setter.
    /// </summary>
    private protected void ApplyPendingCustomVariables(object formsControl)
    {
        if (_pendingCustomVariables == null)
        {
            return;
        }

        Dictionary<string, object?> pending = _pendingCustomVariables;
        _pendingCustomVariables = null;

        foreach (KeyValuePair<string, object?> variable in pending)
        {
            TrySetPropertyThroughReflection(GetFormsControlType(formsControl), formsControl, variable.Key, variable.Value);
            // The control can be made after the build that gave the value.
            if (Array.IndexOf(ProjectValueRule.KeptFormsProperties, variable.Key) >= 0)
            {
                RecordProjectFormsValue(variable.Key, variable.Value);
            }
        }
    }

    /// <summary>
    /// Sets a variable on this object (such as "X") to the argument value
    /// (such as 100.0f). This can be a primitive property like Height, or it can be
    /// a state.
    /// </summary>
    /// <param name="propertyName">The name of the variable on this object such as X or Height. If the property is a state, then the name should be "{CategoryName}State".</param>
    /// <param name="value">The value, casted to the correct type.</param>
    public void SetProperty(string propertyName, object? value) =>
        SetProperty(propertyName, instanceName: null, instanceVariable: null, value);

    // ApplyState passes a VariableSave's own split of a dotted name (its SourceObject and root name) so
    // the name is not split again on every state change (#8218). Both are null for any other caller.
    private void SetProperty(string propertyName, string? instanceName, string? instanceVariable, object? value)
    {
        if (propertyName == "SourceFile")
        {
            ReleaseChainsFromPreviousSourceFile(value as string);
        }

        SetPropertyCore(propertyName, instanceName, instanceVariable, value);

        if (propertyName == "SourceFile")
        {
            RecordAssignedSourceFile(value as string);
        }

        // These names are reported by their own property setter.
        if (!ReportsFromTypedSetter(propertyName))
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
    }

    // The file last assigned through the SourceFile variable. A Sprite or NineSlice shows the texture or
    // animation chains the file produced, not the path, so hot reload needs this to find who shows a
    // file that changed on disk.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, string> _assignedSourceFiles =
        new System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, string>();

    internal string? AssignedSourceFile => _assignedSourceFiles.TryGetValue(this, out string? file) ? file : null;

    private void RecordAssignedSourceFile(string? file)
    {
        _assignedSourceFiles.Remove(this);
        _chainsFromSourceFile.Remove(this);
        if (!string.IsNullOrEmpty(file))
        {
            _assignedSourceFiles.Add(this, file!);
            if (IsChainFile(file!)
                && (mContainedObjectAsIpso as IAnimationChainRenderable)?.AnimationChainList is { } chains)
            {
                _chainsFromSourceFile.Add(this, new WeakReference(chains));
            }
        }
    }

    private static bool IsChainFile(string file) => file.EndsWith(".achx") || file.EndsWith(".achj");

    // The chain list the last chain file assigned through SourceFile produced. Chains a game assigns
    // afterward are not this list and are never dropped when the SourceFile changes.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, WeakReference> _chainsFromSourceFile =
        new System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, WeakReference>();

    // A SourceFile that is empty or not a chain file shows no animation, as a restart does, so the
    // chains the previous chain file produced go and the texture area the frames set goes back to the
    // element's variables.
    private void ReleaseChainsFromPreviousSourceFile(string? newFile)
    {
        if (!string.IsNullOrEmpty(newFile) && IsChainFile(newFile!))
        {
            return;
        }

        if (!_chainsFromSourceFile.TryGetValue(this, out WeakReference? owned)
            || mContainedObjectAsIpso is not IAnimationChainRenderable renderable
            || !ReferenceEquals(renderable.AnimationChainList, owned.Target))
        {
            return;
        }

        renderable.ClearAnimationChains();
        _chainsFromSourceFile.Remove(this);

        bool wasSuspended = IsLayoutSuspended;
        SuspendLayout();
        try
        {
            RestoreTextureVariables();
        }
        finally
        {
            if (!wasSuspended)
            {
                ResumeLayout();
            }
        }
    }

    private static readonly string[] _chainDrivenVariables = { "TextureAddress", "TextureLeft", "TextureTop", "TextureWidth", "TextureHeight", "FlipHorizontal" };

    // Sets the variables a chain frame writes to what the saved element gives them: the default
    // state, then the category states applied (or being applied) on the element that contains this one.
    // The chain name is not among them: the renderable keeps the name asked for.
    private void RestoreTextureVariables()
    {
        InstanceSave? instance = Tag as InstanceSave;
        string prefix = instance == null ? "" : instance.Name + ".";
        foreach (string name in _chainDrivenVariables)
        {
            object? fromProject = instance?.ParentContainer?.DefaultState?.GetValueRecursive(prefix + name);
            SetProperty(name, fromProject ?? name switch
            {
                "TextureAddress" => TextureAddress.EntireTexture,
                "FlipHorizontal" => false,
                _ => 0,
            });
        }

        GraphicalUiElement? container = ElementGueContainingThis;
        if (instance == null || container == null)
        {
            return;
        }

        List<StateSave> states = new List<StateSave>();
        if (container._appliedCategoryStates != null)
        {
            foreach (KeyValuePair<string, string> applied in container._appliedCategoryStates)
            {
                StateSave? state = container.mCategories != null && container.mCategories.TryGetValue(applied.Key, out StateSaveCategory? category)
                    ? category.States.FindByName(applied.Value)
                    : null;
                if (state != null)
                {
                    states.Add(state);
                }
            }
        }
        if (container.statesInStack != null)
        {
            states.AddRange(container.statesInStack);
        }

        foreach (StateSave state in states)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (variable.SetsValue && variable.Value != null && variable.Name.StartsWith(prefix, StringComparison.Ordinal)
                    && Array.IndexOf(_chainDrivenVariables, variable.Name.Substring(prefix.Length)) >= 0)
                {
                    SetProperty(variable.Name.Substring(prefix.Length), variable.Value);
                }
            }
        }
    }

    /// <summary>While a hot reload applies the edited files, the last value set by name on each visual; otherwise null.</summary>
    [ThreadStatic]
    internal static Dictionary<GraphicalUiElement, Dictionary<string, object?>>? WritesOfReload;

    /// <summary>The variable behind each exposed name, or null when this visual keeps none.</summary>
    internal Dictionary<string, string>? OwnExposedVariables => mExposedVariables;

    private void SetPropertyCore(string propertyName, string? splitInstanceName, string? splitInstanceVariable, object? value)
    {

        if (WritesOfReload is { } writes)
        {
            if (!writes.TryGetValue(this, out Dictionary<string, object?>? written))
            {
                written = new Dictionary<string, object?>(StringComparer.Ordinal);
                writes[this] = written;
            }
            written[propertyName] = value;
        }

        if (mExposedVariables != null && mExposedVariables.TryGetValue(propertyName, out string? underlyingProperty))
        {
            int indexOfDot = underlyingProperty.IndexOf('.');

            // ExposedAsName forwards to a named child instance's property, so the
            // underlying property must be instance-qualified (e.g. "Background.ColorCategoryState").
            // A malformed/unqualified underlying property has nowhere to forward to - skip it
            // rather than crash the whole load (mirrors SetPropertyThroughReflection's handling
            // of bad values below).
            if (indexOfDot >= 0)
            {
                string instanceName = underlyingProperty.Substring(0, indexOfDot);
                GraphicalUiElement? containedGue = GetGraphicalUiElementByName(instanceName);
                string variable = underlyingProperty.Substring(indexOfDot + 1);

                // Children may not have been created yet
                if (containedGue != null)
                {
                    // SetProperty reports the write under the exposed name, so the instance must not
                    // report that name for this element as well (it would evaluate the rows twice).
                    _exposedForwardDepth++;
                    try
                    {
                        containedGue.SetProperty(variable, value);
                    }
                    finally
                    {
                        _exposedForwardDepth--;
                    }
                }
            }
        }
        else if (ToolsUtilities.StringFunctions.ContainsNoAlloc(propertyName, '.'))
        {
            string instanceName;
            string variable;
            if (!string.IsNullOrEmpty(splitInstanceName) && splitInstanceVariable != null)
            {
                instanceName = splitInstanceName;
                variable = splitInstanceVariable;
            }
            else
            {
                int indexOfDot = propertyName.IndexOf('.');
                instanceName = propertyName.Substring(0, indexOfDot);
                variable = propertyName.Substring(indexOfDot + 1);
            }
            GraphicalUiElement? containedGue = GetGraphicalUiElementByName(instanceName);

            // instances may not have been set yet
            if (containedGue != null)
            {
                containedGue.SetProperty(variable, value);
            }


        }
        else if (TrySetValueOnThis(propertyName, value))
        {
            // success, do nothing, but it's in an else if to prevent the following else if's from evaluating
        }
        else if (this.mContainedObjectAsIpso != null)
        {
#if FULL_DIAGNOSTICS
            if (SetPropertyOnRenderable == null)
            {
                throw new Exception($"{nameof(SetPropertyOnRenderable)} must be set on GraphicalUiElement");
            }
#endif
            bool handledByRenderable;
            try
            {
                handledByRenderable = SetPropertyOnRenderable(mContainedObjectAsIpso, this, propertyName, value);
            }
            catch (InvalidCastException invalidCastException)
            {
                throw new InvalidCastException($"Error trying to set {propertyName} to {value} on {mContainedObjectAsIpso}", invalidCastException);
            }

            if (!handledByRenderable)
            {
                TrySetCustomVariableOnThis(propertyName, value);
            }
        }
        else
        {
            TrySetCustomVariableOnThis(propertyName, value);
        }
    }

    #region Variable reference re-evaluation (ADR 0022)

    private VariableReferenceGraph? _referenceGraph;

    // Greater than zero while SetVariablesRecursively applies this element's own default state. That
    // call applies the element's rows itself, in order, so what it writes to the element reports to
    // nobody. What it writes to the element's children does report: a child's rows were evaluated
    // when the child was created, against its defaults, and need the values the parent overrides.
    private int _referenceLoadDepth;

    internal void BeginReferenceLoad() => _referenceLoadDepth++;

    internal void EndReferenceLoad() => _referenceLoadDepth--;

    [ThreadStatic]
    private static List<ReferenceRow>? _affectedRowsScratch;

    /// <summary>
    /// Re-evaluates the same-component variable references that read one of the given variables, so a
    /// variable such as <c>Y = Math.Sin(Progress)</c> follows <c>Progress</c> when it changes. Rows that read
    /// a result of an affected row are re-evaluated after it. References to other elements are not
    /// touched; those stay explicit (see <see cref="RefreshStyles"/>).
    /// </summary>
    /// <remarks>
    /// Animations and state application call this for you. Call it directly after changing a variable
    /// through a typed property, such as <c>element.X = 5</c>, when a reference reads it. Rows read every other
    /// variable at the value the element holds now, falling back to the authored value for one it cannot read.
    /// </remarks>
    /// <param name="changedVariables">The variables that changed, with their new values. Names are relative to this element,
    /// such as <c>Progress</c> or <c>Instance.Width</c>.</param>
    public void NotifyVariablesChanged(IReadOnlyList<DataTypes.Variables.VariableSave> changedVariables)
    {
        ElementSave? element = ElementSave;
        VariableReferenceGraph? graph = GetReferenceGraph();
        if (element == null || graph == null || !graph.HasRows || changedVariables.Count == 0)
        {
            return;
        }

        List<ReferenceRow> affected = _affectedRowsScratch ??= new List<ReferenceRow>();
        // Rows reading a laid-out value re-run after the layout that changes it, not on every set.
        graph.FindAffectedRows(changedVariables, affected, includeLiveLayoutRows: false,
            skipRowsNeedingExpressions: ElementSaveExtensions.CustomEvaluateExpression == null, liveRoot: this);
        if (affected.Count == 0)
        {
            return;
        }

        for (int i = 0; i < changedVariables.Count; i++)
        {
            RecordReferenceInput(changedVariables[i]);
        }

#if !FRB
        // Without Gum.Expressions a plain row reads and writes the live objects directly. A row it cannot apply leaves
        // every row to the general path below.
        if (ElementSaveExtensions.CustomEvaluateExpression == null && TryApplyPlainRows(element, affected, changedVariables))
        {
            return;
        }
#endif

        // Rows read their inputs from a state, so the new values are put in one. It is owned by the
        // element only to resolve names; nothing else sees it.
        DataTypes.Variables.StateSave evaluationState = new DataTypes.Variables.StateSave
        {
            Name = "ReferenceChanges",
            ParentContainer = element
        };
        for (int i = 0; i < changedVariables.Count; i++)
        {
            evaluationState.Variables.Add(changedVariables[i]);
        }

        // Every other input a row reads is the value the object holds now, not the authored one (#6411).
        AddLiveInputs(affected, evaluationState);

        VariableReferenceGraph.Evaluate(affected, evaluationState, this);
    }

    /// <summary>
    /// Evaluates variable references that read a laid-out value (such as <c>AbsoluteWidth</c>) again on this
    /// element and everything it contains. A build applies references while layout is suspended, so those
    /// references read zero until this runs after the build's final layout.
    /// </summary>
    /// <remarks>
    /// Building from a Gum project and generated code call this for you, so games do not need to call it.
    /// It exists for code that builds an element itself and lays it out at the end, as generated code does.
    /// Elements without such a reference cost one cached lookup.
    /// </remarks>
    public void ReevaluateLiveLayoutReferences()
    {
        EvaluateLiveLayoutRows();

        IList<GraphicalUiElement> contained = ContainedElements;
        for (int i = 0; i < contained.Count; i++)
        {
            contained[i].ReevaluateLiveLayoutReferences();
        }
    }

    // Set while a caller evaluates this element's own rows itself, one at a time, so a layout does not run them all.
    internal bool IsLiveLayoutPaused { get; set; }

    private void EvaluateLiveLayoutRows()
    {
        if (IsLiveLayoutPaused)
        {
            return;
        }

        // Read first: it primes _hasLiveLayoutRows for code that builds an element itself.
        VariableReferenceGraph? graph = GetReferenceGraph();
        ElementSave? element = ElementSave;
        // Without Gum.Expressions only a row reading names applies (X = Source.AbsoluteX), so the others are skipped.
        bool withoutExpressions = ElementSaveExtensions.CustomEvaluateExpression == null;
        if (graph != null && element != null
            && (withoutExpressions ? graph.HasPlainLiveLayoutRows : graph.HasLiveLayoutRows))
        {
            // Rented, so a layout that runs the direct path allocates nothing for the list. A write that lays out another
            // owner takes a new one.
            List<ReferenceRow> rows = s_liveLayoutRows ?? new List<ReferenceRow>();
            s_liveLayoutRows = null;
            try
            {
                graph.FindLiveLayoutRows(rows, skipRowsNeedingExpressions: withoutExpressions, liveRoot: this);
                ApplyRowsWithLiveInputs(element, rows);
            }
            finally
            {
                rows.Clear();
                s_liveLayoutRows = rows;
            }
        }
    }

    [ThreadStatic] private static List<ReferenceRow>? s_liveLayoutRows;

    private void ApplyRowsWithLiveInputs(ElementSave element, List<ReferenceRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }
#if !FRB
        if (ElementSaveExtensions.CustomEvaluateExpression == null && TryApplyPlainRows(element, rows, null))
        {
            return;
        }
#endif
        DataTypes.Variables.StateSave evaluationState = new DataTypes.Variables.StateSave
        {
            Name = "LiveReferences",
            ParentContainer = element
        };
        AddLiveInputs(rows, evaluationState);
        VariableReferenceGraph.Evaluate(rows, evaluationState, this);
    }

#if !FRB
    #region Plain rows without Gum.Expressions

    // Rented by TryApplyPlainRows; a write inside it that runs another element's rows takes a new list.
    [ThreadStatic] private static List<object>? s_plainRowValues;

    private static readonly object BoxedTrue = true;
    private static readonly object BoxedFalse = false;
    // Stands for a row that writes nothing this pass (a refused NaN or infinity, or a live name with no value); a later
    // row reading what it writes reads past it, as the general path does.
    private static readonly object KeepsItsValue = new object();

    /// <summary>
    /// Applies <paramref name="rows"/> without the evaluation state: each row's value is read from the live objects
    /// and written with <see cref="SetProperty(string, object?)"/>. All rows are read first; the writes happen only when every value
    /// was found and has the type the written property holds now. Otherwise nothing is written and false leaves the
    /// rows to the general path, which owns the conversions, null rules and every report.
    /// </summary>
    private bool TryApplyPlainRows(ElementSave element, List<ReferenceRow> rows,
        IReadOnlyList<DataTypes.Variables.VariableSave>? changed)
    {
        List<object> values = s_plainRowValues ?? new List<object>();
        s_plainRowValues = null;
        try
        {
            for (int i = 0; i < rows.Count; i++)
            {
                ReferenceRow row = rows[i];
                if (!PreparePlainRow(element, row))
                {
                    return false;
                }
                object? value = ReadPlainInput(element, row.PlainReadName!, rows, i, values, changed);
                if (value == null && row.PlainNegations == 0 && LiveReferenceNames.IsLiveName(row.PlainReadName!))
                {
                    // A name from the running game that has no value (Index of an element with no siblings) is not a
                    // variable, so the general path would write nothing either.
                    values.Add(KeepsItsValue);
                    continue;
                }
                for (int n = 0; n < row.PlainNegations; n++)
                {
                    if (value is not bool flag)
                    {
                        return false;
                    }
                    value = flag ? BoxedFalse : BoxedTrue;
                }
                if (row.HasPlainConstant && value != null)
                {
                    // A division by zero leaves the row to the general path, which reports it.
                    value = ElementSaveExtensions.ApplyPlainConstant(value, row.PlainConstant, out _);
                    if (value == null)
                    {
                        return false;
                    }
                }
                // A NaN or infinity the target refuses is reported and that row keeps its value, as on the general path.
                // The type check compares with the value the property holds now, so a base element changed in place,
                // or a custom variable the object cannot be asked for, goes to the general path. So does a value whose
                // type is not what its source declares.
                GraphicalUiElement? owner = string.IsNullOrEmpty(row.SourceObject) ? this : GetGraphicalUiElementByName(row.SourceObject!);
                if (value != null && element.DefaultState != null
                    && ElementSaveExtensions.PlainRowRefusesNonFinite(row, element.DefaultState, this, value))
                {
                    values.Add(KeepsItsValue);
                    continue;
                }
                if (value == null || owner == null || element.DefaultState == null
                    || !ElementSaveExtensions.IsPlainValueWrittenAsIs(element.DefaultState, row.PlainReadName!, value)
                    || !owner.TryGetPropertyExact(row.Left, out object? current) || current == null
                    || current.GetType() != value.GetType())
                {
                    return false;
                }
                values.Add(value);
            }

            // Same order as VariableReferenceGraph.Evaluate: writes report to nobody, and a child component hears
            // what was written into it.
            VariableReferenceGraph.BeginSuppression();
            try
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    ReferenceRow row = rows[i];
                    object value = values[i];
                    if (value == KeepsItsValue)
                    {
                        continue;
                    }
                    GraphicalUiElement owner = string.IsNullOrEmpty(row.SourceObject) ? this : GetGraphicalUiElementByName(row.SourceObject!)!;
                    owner.SetProperty(row.Left, value);
                    owner.RecordReferenceInput(row.Left, value);
                    if (owner != this)
                    {
                        owner.NotifyVariableChanged(row.Left, value);
                    }
                }
            }
            finally
            {
                VariableReferenceGraph.EndSuppression();
            }
            return true;
        }
        finally
        {
            values.Clear();
            s_plainRowValues = values;
        }
    }

    // Parses the row once: the name it reads, with @ and instance names resolved, and its leading negations.
    private static bool PreparePlainRow(ElementSave element, ReferenceRow row)
    {
        if (row.PlainIneligible || row.NeedsExpressions)
        {
            return false;
        }
        if (row.PlainReadName == null)
        {
            string right = row.Line.Substring(row.Line.IndexOf('=') + 1).Trim();
            right = ElementSaveExtensions.DecodeOwnerName(ElementSaveExtensions.ResolveOwnerPrefix(right, row.Instance?.Name,
                ElementSaveExtensions.GetReferencableInstanceNames(element)));
            int negations = 0;
            int index = 0;
            while (index < right.Length && (right[index] == '!' || char.IsWhiteSpace(right[index])))
            {
                if (right[index] == '!')
                {
                    negations++;
                }
                index++;
            }
            string readName = right.Substring(index);
            ElementSaveExtensions.PlainArithmetic arithmetic = default;
            string constantRead = readName;
            bool hasConstant = negations == 0 && ElementSaveExtensions.TryParsePlainConstant(readName, out constantRead,
                out arithmetic);
            if (hasConstant)
            {
                readName = constantRead;
            }
            // An element path (Components/Styles.Width) reads another element's state, and a Parent path reads whatever
            // the parent is now, which the general path resolves on each evaluation.
            if (readName.IndexOf('/') >= 0 || ElementSaveExtensions.ReadsParent(readName))
            {
                row.PlainIneligible = true;
                return false;
            }
            row.PlainNegations = negations;
            row.PlainReadName = readName;
            if (hasConstant)
            {
                row.HasPlainConstant = true;
                row.PlainConstant = arithmetic;
            }
        }
        return true;
    }

    // What the general path reads for name, in its order: a name from the running game (LiveReferenceNames), a value an
    // earlier row of this pass wrote, the changed value, what the live object holds, the authored value, then Index.
    private object? ReadPlainInput(ElementSave element, string name, List<ReferenceRow> rows, int rowIndex, List<object> values,
        IReadOnlyList<DataTypes.Variables.VariableSave>? changed)
    {
        if (LiveReferenceNames.TryResolveLocalizationValue(name, out object? value)
            || LiveReferenceNames.TryResolveCanvasValue(name, out value)
            || LiveReferenceNames.TryResolveAbsoluteValue(this, name, out value))
        {
            return value;
        }
        for (int i = rowIndex - 1; i >= 0; i--)
        {
            if (rows[i].Writes(name) && values[i] != KeepsItsValue)
            {
                return values[i];
            }
        }
        if (changed != null)
        {
            for (int i = 0; i < changed.Count; i++)
            {
                if (changed[i].Name == name)
                {
                    return changed[i].Value;
                }
            }
        }
        if (TryReadLiveInput(name, out value))
        {
            return value;
        }
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return null;
        }
        // An authored Index variable wins over the position. Without one nothing declares Index, so the lookup of the
        // authored value, which walks the element's and the standard elements' states, is skipped.
        bool isIndex = LiveReferenceNames.IsSiblingIndexPath(name);
        value = isIndex && !ElementSaveExtensions.IsDeclared(defaultState, name) ? null : defaultState.GetValueRecursive(name);
        if (value == null && isIndex)
        {
            LiveReferenceNames.TryResolveSiblingIndex(this, defaultState, name, out value);
        }
        return value;
    }

    #endregion
#endif

    // Reads the reference graph of this element and everything it contains, so the layouts that follow know
    // which elements have rows reading a laid-out value (_hasLiveLayoutRows) without validating a graph per layout.
    internal void TrackLiveLayoutReferences()
    {
        GetReferenceGraph();

        IList<GraphicalUiElement> contained = ContainedElements;
        for (int i = 0; i < contained.Count; i++)
        {
            contained[i].TrackLiveLayoutReferences();
        }
    }

    #region Live layout rows after layout (#8890)

    // A row reading a laid-out value (AbsoluteWidth) or Index re-runs after each outermost UpdateLayout that laid
    // out its owner, or an instance of its owner. Set from the last graph read, so an element with no such row pays
    // one field check per layout.
    private bool _hasLiveLayoutRows;

    // Whether a row of this element reads Index, which a sibling added, removed or moved before it changes with no
    // layout of this element.
    private bool _hasSiblingIndexRows;

    // The pass this element was last queued in, so each owner runs its rows once per pass. A row that writes a size
    // it reads lays its owner out again, which must not queue it again.
    private int _liveLayoutQueuedPass;

    [ThreadStatic] private static int s_layoutDepth;
    [ThreadStatic] private static int s_liveLayoutPass;
    [ThreadStatic] private static bool s_isReapplyingLiveLayout;
    [ThreadStatic] private static List<GraphicalUiElement>? s_liveLayoutOwners;

    private static void BeginOutermostLayoutIfNeeded()
    {
        if (s_layoutDepth == 0 && !s_isReapplyingLiveLayout)
        {
            s_liveLayoutPass++;
        }
        s_layoutDepth++;
    }

    private static void EndLayout()
    {
        s_layoutDepth--;
        if (s_layoutDepth == 0 && !s_isReapplyingLiveLayout && s_liveLayoutOwners is { Count: > 0 } owners)
        {
            s_isReapplyingLiveLayout = true;
            try
            {
                // Rows run in the order their owners were laid out, parents first. A layout one of them causes can
                // queue an owner not yet run in this pass, which the loop reaches.
                for (int i = 0; i < owners.Count; i++)
                {
                    owners[i].EvaluateLiveLayoutRows();
                }
            }
            finally
            {
                owners.Clear();
                s_isReapplyingLiveLayout = false;
                RunContentChecks();
            }
        }
        else if (s_queuedContentWatches is { Count: > 0 })
        {
            RunContentChecks();
        }
    }

    // Called once per layout that got past its early outs.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void QueueLiveLayoutOwnersOfThis()
    {
        if (_hasLiveLayoutRows)
        {
            QueueLiveLayoutOwner(this);
        }
        if (mWhatContainsThis is GraphicalUiElement container && container._hasLiveLayoutRows)
        {
            QueueLiveLayoutOwner(container);
        }
    }

    // Whether a layout of this element queues live-layout rows, so it is never placed instead of laid out.
    private bool QueuesLiveLayoutRows() =>
        _hasLiveLayoutRows || (mWhatContainsThis is GraphicalUiElement container && container._hasLiveLayoutRows);

    // A move can place the parent directly, without laying out its children.
    private void HandleReferenceParentPositionChanged(object? sender, EventArgs args)
    {
        BeginOutermostLayoutIfNeeded();
        try
        {
            QueueLiveLayoutOwner(this);
        }
        finally
        {
            EndLayout();
        }
    }

    private void ChangeReferenceParent(GraphicalUiElement? previous, GraphicalUiElement? current)
    {
        if (previous != null)
        {
            previous.PositionChanged -= HandleReferenceParentPositionChanged;
        }
        if (current != null)
        {
            current.PositionChanged += HandleReferenceParentPositionChanged;
        }
    }

    // The children from startIndex on have a new Index: queue the owners of rows reading it, and run them now unless a
    // layout is under way, which runs them when it ends. Costs a field check per moved child, like the move itself.
    private void QueueSiblingIndexReaders(int startIndex)
    {
        IList<GraphicalUiElement> children = Children;
        bool began = false;
        try
        {
            for (int i = startIndex < 0 ? 0 : startIndex; i < children.Count; i++)
            {
                GraphicalUiElement child = children[i];
                GraphicalUiElement? container = child.mWhatContainsThis;
                bool ownerReads = child._hasSiblingIndexRows;
                bool containerReads = container != null && container._hasSiblingIndexRows;
                if (!ownerReads && !containerReads)
                {
                    continue;
                }
                if (!began)
                {
                    BeginOutermostLayoutIfNeeded();
                    began = true;
                }
                if (ownerReads)
                {
                    QueueLiveLayoutOwner(child);
                }
                if (containerReads)
                {
                    QueueLiveLayoutOwner(container!);
                }
            }
        }
        finally
        {
            if (began)
            {
                EndLayout();
            }
        }
    }

    private static void QueueLiveLayoutOwner(GraphicalUiElement owner)
    {
        if (owner._liveLayoutQueuedPass != s_liveLayoutPass)
        {
            owner._liveLayoutQueuedPass = s_liveLayoutPass;
            (s_liveLayoutOwners ??= new List<GraphicalUiElement>()).Add(owner);
        }
    }

    #endregion

    // Variables that have no property on the visual (a component's custom variables) are not held
    // anywhere on the live object, so the last value reported for each is kept here. Read only when the
    // object cannot be asked, and only for names some row reads. Holds the names a row of the default state reads
    // that were reported, and the custom variables the element declares (a keyframe's rows read those).
    private Dictionary<string, object?>? _referenceInputs;

    // Same as RecordReferenceInput(string, object?), using the parts of the name the change already split.
    private void RecordReferenceInput(DataTypes.Variables.VariableSave change)
    {
        GraphicalUiElement? owner = change.SourceObject == null ? this : GetGraphicalUiElementByName(change.SourceObject);
        if (owner == null)
        {
            return;
        }
        owner._referenceInputs ??= new Dictionary<string, object?>();
        owner._referenceInputs[change.GetRootName()] = change.Value;
    }

    // Keeps the value of a variable some row reads. For an instance-qualified name the instance holds it.
    internal void RecordReferenceInput(string name, object? value)
    {
        GraphicalUiElement? owner = this;
        string propertyName = name;
        int dot = name.IndexOf('.');
        if (dot >= 0)
        {
            owner = GetGraphicalUiElementByName(name.Substring(0, dot));
            propertyName = name.Substring(dot + 1);
        }
        if (owner == null)
        {
            return;
        }
        owner._referenceInputs ??= new Dictionary<string, object?>();
        owner._referenceInputs[propertyName] = value;
    }

    private bool TryReadLiveInput(string name, out object? value)
    {
        value = null;
        GraphicalUiElement? owner = this;
        string propertyName = name;
        int dot = name.IndexOf('.');

        // Laid-out values, Index, the canvas size and the language are resolved by the reader of the row (LiveReferenceNames).
        // Checked in place, before the name is split.
        if (string.CompareOrdinal(name, dot + 1, "Absolute", 0, 8) == 0
            || name == VariableReferenceGraph.CanvasWidthReadName || name == VariableReferenceGraph.CanvasHeightReadName
            || name == VariableReferenceGraph.CurrentLanguageReadName
            || LiveReferenceNames.IsSiblingIndexPath(name))
        {
            return false;
        }

        if (dot >= 0)
        {
            owner = GetGraphicalUiElementByName(name.Substring(0, dot));
            propertyName = name.Substring(dot + 1);
        }
        if (owner == null)
        {
            return false;
        }
        // An exposed name is the instance variable behind it, which can be another exposed name.
        if (owner.ExposedVariables is { } exposedVariables && exposedVariables.TryGetValue(propertyName, out string? underlying))
        {
            return owner.TryReadLiveInput(underlying, out value);
        }

#if !FRB
        // The property reader is not part of the FlatRedBall build.
        if (owner.TryGetPropertyExact(propertyName, out value) && value != null)
        {
            return true;
        }

        // A Forms-only property lives on the Forms control, which holds the effective value: the behavior
        // default, what code set, and the control's own clamping.
        if (owner.TryReadFormsControlProperty(propertyName, out value, out _))
        {
            return true;
        }
#endif
        // A null cannot be seeded: the state would fall back to the authored value for it.
        return owner._referenceInputs != null && owner._referenceInputs.TryGetValue(propertyName, out value) && value != null;
    }

#if !FRB
    /// <summary>
    /// Reads a behavior-declared Forms property (such as <c>Slider.Minimum</c>) from the live Forms control
    /// of this element. Only a name some behavior on the element's type chain declares is read, so a
    /// reference resolves exactly the properties the tool and the checker know about. False when the
    /// element has no Forms control (the tool's canvas never creates one) or no such property.
    /// </summary>
    internal bool TryReadFormsControlProperty(string propertyName, out object? value, out VariableSave? declaration)
    {
        value = null;
        declaration = null;
        object? formsControl = (this as InteractiveGue)?.FormsControlAsObject;
        ElementSave? element = ElementSave;
        if (formsControl == null || element == null)
        {
            return false;
        }

        declaration = Gum.ProjectServices.FormsBehaviorChain.FindFormsPropertyDeclaration(element, propertyName);
        if (declaration == null)
        {
            return false;
        }

        System.Reflection.PropertyInfo? propertyInfo = GetReadableFormsProperty(formsControl, propertyName);
        if (propertyInfo == null)
        {
            return false;
        }
        value = propertyInfo.GetValue(formsControl, null);
        return value != null;
    }

    /// <summary>
    /// Reports a Forms-only property that code just assigned on this element's Forms control to the references
    /// that read it, with the value the control ends with (after clamping). Nothing is read or boxed unless a
    /// reference reads the property.
    /// </summary>
    internal void ReportFormsPropertyChanged(string propertyName)
    {
        if (GetReferenceAudience(propertyName, forFormsProperty: true) != ReferenceAudience.None &&
            TryReadFormsControlProperty(propertyName, out object? value, out _))
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
    }

    // A live update reads the same few properties on every change, so the reflection lookup is kept per type.
    // Like the other static reflection caches here, it is never cleared: types are kept for the process lifetime.
    private static readonly Dictionary<(Type, string), System.Reflection.PropertyInfo?> _readableFormsProperties =
        new Dictionary<(Type, string), System.Reflection.PropertyInfo?>();

    private static System.Reflection.PropertyInfo? GetReadableFormsProperty(object formsControl, string propertyName)
    {
        Type type = GetFormsControlType(formsControl);
        lock (_readableFormsProperties)
        {
            if (_readableFormsProperties.TryGetValue((type, propertyName), out System.Reflection.PropertyInfo? cached))
            {
                return cached;
            }
        }

        System.Reflection.PropertyInfo? found = null;
        try
        {
            System.Reflection.PropertyInfo? propertyInfo = GetFormsControlType(formsControl).GetProperty(propertyName);
            if (propertyInfo != null && propertyInfo.CanRead && propertyInfo.GetIndexParameters().Length == 0)
            {
                found = propertyInfo;
            }
        }
        catch (System.Reflection.AmbiguousMatchException)
        {
        }
        lock (_readableFormsProperties)
        {
            _readableFormsProperties[(type, propertyName)] = found;
        }
        return found;
    }
#endif

    private static bool StateHasVariable(DataTypes.Variables.StateSave state, string name)
    {
        for (int i = 0; i < state.Variables.Count; i++)
        {
            if (state.Variables[i].Name == name)
            {
                return true;
            }
        }
        return false;
    }

    private static bool WrittenByAny(IReadOnlyList<ReferenceRow> rows, string name)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Writes(name))
            {
                return true;
            }
        }
        return false;
    }

    // Puts the live value of every input the rows read into the state they evaluate against. The changed
    // variables are already there, and a result of one of the rows is computed in order, so neither is read.
    private void AddLiveInputs(IReadOnlyList<ReferenceRow> rows, DataTypes.Variables.StateSave state)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            AddLiveInputs(rows[i].ReadNames, rows, state);
            if (rows[i].ParentMembers.Length > 0)
            {
                AddLiveParentInputs(rows[i], rows, state);
            }
        }
    }

    private void AddLiveInputs(IReadOnlyList<string> reads, IReadOnlyList<ReferenceRow> rows, DataTypes.Variables.StateSave state)
    {
        for (int j = 0; j < reads.Count; j++)
        {
            string read = reads[j];
            if (StateHasVariable(state, read) || WrittenByAny(rows, read))
            {
                continue;
            }
            if (TryReadLiveInput(read, out object? value))
            {
                state.Variables.Add(new DataTypes.Variables.VariableSave { Name = read, Value = value, SetsValue = true });
            }
        }
    }

    // A row reading Instance.Parent.X reads X on whatever the parent is now, which the graph's reads (built from the
    // saved parent) do not name after a live reparent.
    private void AddLiveParentInputs(ReferenceRow row, IReadOnlyList<ReferenceRow> rows, DataTypes.Variables.StateSave state)
    {
        ElementSave? element = ElementSave;
        if (element == null)
        {
            return;
        }
        string right = ElementSaveExtensions.ResolveOwnerPrefix(row.Line.Substring(row.Line.IndexOf('=') + 1).Trim(),
            row.Instance?.Name, ElementSaveExtensions.GetReferencableInstanceNames(element));
        string resolved = ElementSaveExtensions.ResolveParentPaths(right, state, this, out _);
        List<string> reads = new List<string>();
        VariableReferenceGraph.ScanReads(resolved, reads);
        AddLiveInputs(reads, rows, state);
    }

    /// <summary>
    /// A copy of the animation keyframe state with each of its variable-reference rows evaluated against
    /// this element's live values (#7645), so a keyframe's <c>X = OffsetX</c> is the offset the element holds
    /// now. The state itself is not changed, since it is shared by every element playing the animation.
    /// A row that cannot be evaluated (unknown name, a type that does not fit, an expression without
    /// Gum.Expressions) leaves the variable at its stored value and is reported once, like any other row.
    /// </summary>
    internal DataTypes.Variables.StateSave ResolveKeyframeReferences(ElementSave element, DataTypes.Variables.StateSave keyframeState)
    {
        VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, keyframeState);
        if (!graph.HasRows)
        {
            return keyframeState;
        }

        DataTypes.Variables.StateSave resolved = keyframeState.Clone();

        // Rows read the keyframe's own variables first, then what this element holds now. The evaluation
        // state shares the variables of the copy, so a result lands in the copy; a result for a variable
        // the keyframe does not store is added to the copy below.
        DataTypes.Variables.StateSave evaluationState = new DataTypes.Variables.StateSave
        {
            Name = "KeyframeReferences",
            ParentContainer = element
        };
        evaluationState.Variables.AddRange(resolved.Variables);
        IReadOnlyList<ReferenceRow> rows = graph.LoadOrderRows;
        AddLiveInputs(rows, evaluationState);

        for (int i = 0; i < rows.Count; i++)
        {
            ReferenceRow row = rows[i];
            ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, evaluationState, this, propagateNull: false);

            DataTypes.Variables.VariableSave? result = null;
            for (int j = 0; j < evaluationState.Variables.Count; j++)
            {
                if (evaluationState.Variables[j].Name == row.WrittenName)
                {
                    result = evaluationState.Variables[j];
                    break;
                }
            }
            if (result != null && result.Value != null && !StateHasVariable(resolved, row.WrittenName))
            {
                resolved.Variables.Add(result);
            }
        }

        return resolved;
    }

    /// <summary>
    /// Re-evaluates the same-component variable references that read the variable. See
    /// <see cref="NotifyVariablesChanged"/>.
    /// </summary>
    /// <param name="variableName">The variable relative to this element, such as <c>Progress</c>.</param>
    /// <param name="value">The variable's new value.</param>
    public void NotifyVariableChanged(string variableName, object? value)
    {
        VariableReferenceGraph? graph = GetReferenceGraph();
        if (graph == null || !graph.HasRows)
        {
            return;
        }

        // The report is rented, so a typed setter a game calls every frame allocates no VariableSave. A report made while
        // it is in use (a write inside the evaluation that changes another element) takes a new one. Setting the same
        // name again is skipped, since the setter splits it.
        DataTypes.Variables.VariableSave[] changed = s_singleChange ?? new[] { new DataTypes.Variables.VariableSave() };
        s_singleChange = null;
        DataTypes.Variables.VariableSave change = changed[0];
        if (change.Name != variableName)
        {
            change.Name = variableName;
        }
        change.Value = value;
        change.SetsValue = true;
        try
        {
            NotifyVariablesChanged(changed);
        }
        finally
        {
            change.Value = null;
            // The general path can assign to the report through its state; one it changed is not reused.
            if (change.Name == variableName && string.IsNullOrEmpty(change.Type) && !change.IsFile && !change.IsFont
                && change.ShaderParameter == null && change.ExposedAsName == null)
            {
                s_singleChange = changed;
            }
        }
    }

    // Rented by NotifyVariableChanged.
    [ThreadStatic] private static DataTypes.Variables.VariableSave[]? s_singleChange;

    private struct PendingReferenceChange
    {
        public GraphicalUiElement Root;
        public string Name;
        public object? Value;
    }

    // While a state is being applied, changes are collected and reported once at the end, so a state
    // that sets several variables re-evaluates each affected row once.
    [ThreadStatic]
    private static int _stateBatchDepth;

    // Identifies the outermost state being applied, across threads. Lines don't change while a state is applied, so a
    // visual validates its reference graph once per batch instead of once per variable.
    [ThreadStatic]
    private static int s_stateBatch;
    private static int s_lastStateBatch;
    private int _graphValidatedInBatch;

    [ThreadStatic]
    private static List<PendingReferenceChange>? _pendingReferenceChanges;

    [Flags]
    private enum TypedVariables : byte
    {
        None = 0,
        X = 1,
        Y = 2,
        Width = 4,
        Height = 8,
        Rotation = 16,
        Visible = 32
    }

    // The variables whose last write changed their value, so RecordAppliedState can tell what a generated setter changed.
    private TypedVariables _changedByLastWrite;

    // The variables whose last change was made by a line rather than by a setter call from code.
    private TypedVariables _changedByLine;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RecordTypedWrite(TypedVariables variable, bool changed)
    {
        if (changed)
        {
            _changedByLastWrite |= variable;
            if (VariableReferenceGraph.IsSuppressed)
            {
                _changedByLine |= variable;
            }
            else
            {
                _changedByLine &= ~variable;
            }
        }
        else
        {
            _changedByLastWrite &= ~variable;
        }
    }

    // The variables that only report a write that changes the value; None for one that reports every write.
    private static TypedVariables GetTypedVariable(string propertyName)
    {
        switch (propertyName)
        {
            case "X": return TypedVariables.X;
            case "Y": return TypedVariables.Y;
            case "Width": return TypedVariables.Width;
            case "Height": return TypedVariables.Height;
            case "Rotation": return TypedVariables.Rotation;
            case "Visible": return TypedVariables.Visible;
            default: return TypedVariables.None;
        }
    }

    private static bool ReportsFromTypedSetter(string propertyName) => GetTypedVariable(propertyName) != TypedVariables.None;

    // Whether the last write of the variable, by its own name rather than an exposed one, reported a change.
    private bool DidLastWriteReport(string variableName)
    {
        TypedVariables variable = GetTypedVariable(variableName);
        return variable == TypedVariables.None || (_changedByLastWrite & variable) != 0;
    }

    /// <summary>
    /// Follows a name (<c>Width</c>, <c>Instance.Width</c>, an exposed name) to the visual that has the variable and the
    /// variable's own name. The visual is null when the name goes through an instance that does not exist.
    /// </summary>
    internal (GraphicalUiElement? Owner, string VariableName) ResolveVariable(string name)
    {
        GraphicalUiElement? owner = this;
        while (owner != null)
        {
            if (owner.ExposedVariables is { } exposedVariables && exposedVariables.TryGetValue(name, out string? underlying))
            {
                name = underlying;
            }
            int dot = name.IndexOf('.');
            if (dot <= 0)
            {
                break;
            }
            // Kept, so setting a state in code does not allocate the parts each time.
            s_nameParts ??= new Dictionary<string, (string InstanceName, string VariableName)>();
            if (!s_nameParts.TryGetValue(name, out (string InstanceName, string VariableName) parts))
            {
                parts = (name.Substring(0, dot), name.Substring(dot + 1));
                s_nameParts.Add(name, parts);
            }
            owner = owner.GetGraphicalUiElementByName(parts.InstanceName);
            name = parts.VariableName;
        }
        return (owner, name);
    }

    [ThreadStatic]
    private static Dictionary<string, (string InstanceName, string VariableName)>? s_nameParts;

    // Adds the variables that setting the values of the state on this visual changed. They are already set.
    private void FindChangedVariables(StateSave state, HashSet<(GraphicalUiElement? Owner, string VariableName)> changed)
    {
        foreach (VariableSave variable in state.Variables)
        {
            if (variable.IsAppliedWhenStateApplies(state))
            {
                (GraphicalUiElement? Owner, string VariableName) resolved = ResolveVariable(variable.Name);
                if (resolved.Owner?.DidLastWriteReport(resolved.VariableName) == true)
                {
                    changed.Add(resolved);
                }
            }
        }
    }

    // Which elements have a reference that reads the variable: this element's own, and the one
    // containing this instance. Allocates nothing, so a typed property can ask before boxing its value.
    private ReferenceAudience GetReferenceAudience(string propertyName, bool forFormsProperty = false)
    {
        ReferenceAudience audience = ReferenceAudience.None;
        if (!MayHaveReferenceAudience)
        {
            return audience;
        }

        // A row writing its result, or this element applying its own default state: the load applies
        // its rows right after, so a report would only evaluate them twice.
        if (VariableReferenceGraph.IsSuppressed || _referenceLoadDepth > 0)
        {
            return audience;
        }

        // The element's own rows read plain names. A dotted name was forwarded to the instance, which
        // reports it to this element itself.
        if (ElementSave != null && IsFullyCreated && propertyName.IndexOf('.') < 0)
        {
            VariableReferenceGraph? graph = GetReferenceGraph(forFormsProperty);
            if (graph != null && graph.IsAffectedByLive(propertyName, ElementSaveExtensions.CustomEvaluateExpression == null))
            {
                audience |= ReferenceAudience.Self;
            }
        }

        GraphicalUiElement? container = mWhatContainsThis;
        // A container that is loading applies its own rows after the state that wrote this value.
        if (container != null && container.IsFullyCreated && container._referenceLoadDepth == 0 && Tag is InstanceSave instance)
        {
            VariableReferenceGraph? containerGraph = container.GetReferenceGraph(forFormsProperty);
            if (containerGraph != null && containerGraph.IsAffectedByLive(instance.Name, propertyName, ElementSaveExtensions.CustomEvaluateExpression == null))
            {
                audience |= ReferenceAudience.Container;
            }

            // The container may expose this variable under its own name (IsMyButtonVisible for
            // MyButton.Visible). That is the same value, so rows reading the exposed name follow a write
            // through the instance. A write made through the exposed name is reported under it already.
            if (container._exposedForwardDepth == 0 && (container.mExposedVariables ?? containerGraph?.ExposedVariables)?.Count > 0 &&
                container.FindExposedNameOf(instance.Name, propertyName) is string exposedName &&
                container.GetReferenceAudience(exposedName, forFormsProperty) != ReferenceAudience.None)
            {
                audience |= ReferenceAudience.ExposedName;
            }
        }
        return audience;
    }

    // False when no reference can read a variable of this element: it has no rows of its own (not fully
    // created, or a standard element, which holds none) and no fully created container. Every child set in
    // a generated constructor is in this case (#8615), so the report paths check it
    // first, with field reads only, instead of a call per set.
    private bool MayHaveReferenceAudience
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        get => (IsFullyCreated && ElementSave is ElementSave element && element is not StandardElementSave)
            || (mWhatContainsThis is GraphicalUiElement container && container.IsFullyCreated);
    }

    // False when neither this element's rows nor its container's exist, so no name can have an audience. A color
    // set reports five names (FillColor and its channels); this validates each graph once instead of once per name.
    private bool HasReferenceRowsToNotify()
    {
        if (IsFullyCreated && ElementSave is ElementSave element && element is not StandardElementSave
            && GetReferenceGraph() is VariableReferenceGraph graph && graph.HasRows)
        {
            return true;
        }
        if (mWhatContainsThis is GraphicalUiElement container && container.IsFullyCreated)
        {
            VariableReferenceGraph? containerGraph = container.GetReferenceGraph();
            // An exposed name reports to whatever reads the container, which this does not walk.
            if (containerGraph?.HasRows == true || (container.mExposedVariables ?? containerGraph?.ExposedVariables)?.Count > 0)
            {
                return true;
            }
        }
        return false;
    }

    // Greater than zero while this element forwards a write made through an exposed name to an instance.
    private int _exposedForwardDepth;

    // Generated visuals expose names as C# properties and don't fill mExposedVariables, so theirs come from the element.
    private Dictionary<string, string>? ExposedVariables =>
        mExposedVariables ?? GetReferenceGraph(trustCached: true)?.ExposedVariables;

    // The name this element exposes instanceName.memberName under, or null. Allocates nothing.
    private string? FindExposedNameOf(string instanceName, string memberName)
    {
        if (ExposedVariables is not { } exposedVariables)
        {
            return null;
        }
        foreach (KeyValuePair<string, string> exposed in exposedVariables)
        {
            string underlying = exposed.Value;
            if (underlying.Length == instanceName.Length + 1 + memberName.Length
                && underlying[instanceName.Length] == '.'
                && string.CompareOrdinal(underlying, 0, instanceName, 0, instanceName.Length) == 0
                && string.CompareOrdinal(underlying, instanceName.Length + 1, memberName, 0, memberName.Length) == 0)
            {
                return exposed.Key;
            }
        }
        return null;
    }

    [Flags]
    private enum ReferenceAudience
    {
        None = 0,
        Self = 1,
        Container = 2,
        ExposedName = 4
    }

    // The typed properties report their own changes so that code such as element.X = 5 updates the
    // references that read X. Nothing is boxed unless a reference reads the property.
    /// <summary>
    /// Reports a typed property that was just assigned, reading its new value, to the variable references
    /// that read it. Nothing is read or boxed unless a reference reads the property. Subclasses call this
    /// from a setter that does not raise <see cref="PropertyChanged"/>.
    /// </summary>
    /// <param name="propertyName">The variable name, such as <c>Text</c>.</param>
    protected void ReportTypedPropertyChanged(string propertyName)
    {
#if !FRB
        // The property reader is not part of the FlatRedBall build.
        if (MayHaveReferenceAudience && GetReferenceAudience(propertyName) != ReferenceAudience.None &&
            this.TryGetPropertyExact(propertyName, out object? value))
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
#endif
    }

    /// <summary>
    /// Reports a typed property that was just assigned, with the value the caller already has, to the variable
    /// references that read it. For a property whose value cannot be read back by name (a file path whose runtime
    /// holds only the loaded document).
    /// </summary>
    protected void ReportTypedPropertyChanged(string propertyName, string? value)
    {
        if (MayHaveReferenceAudience && GetReferenceAudience(propertyName) != ReferenceAudience.None)
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
    }

    private void ReportTypedPropertyChanged(string propertyName, float value)
    {
        if (MayHaveReferenceAudience && GetReferenceAudience(propertyName) != ReferenceAudience.None)
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
    }

    private void ReportTypedPropertyChanged(string propertyName, bool value)
    {
        if (MayHaveReferenceAudience && GetReferenceAudience(propertyName) != ReferenceAudience.None)
        {
            ReportReferenceSourceChanged(propertyName, value);
        }
    }

    // Reports a variable that was just written to the elements whose references read it.
    private void ReportReferenceSourceChanged(string propertyName, object? value)
    {
        ReferenceAudience audience = GetReferenceAudience(propertyName);
        if ((audience & ReferenceAudience.Self) != 0)
        {
            QueueReferenceChange(this, propertyName, value);
        }
        if ((audience & ReferenceAudience.Container) != 0)
        {
            // The name as the container's row reads it, so a setter called every frame builds no string.
            GraphicalUiElement container = mWhatContainsThis!;
            string instanceName = ((InstanceSave)Tag!).Name;
            string qualifiedName = container.GetReferenceGraph()?.FindReadName(instanceName, propertyName,
                ElementSaveExtensions.CustomEvaluateExpression == null) ?? instanceName + "." + propertyName;
            QueueReferenceChange(container, qualifiedName, value);
        }
        if ((audience & ReferenceAudience.ExposedName) != 0)
        {
            GraphicalUiElement container = mWhatContainsThis!;
            string exposedName = container.FindExposedNameOf(((InstanceSave)Tag!).Name, propertyName)!;

            // SetProperty reports even when the value is the same, and a Forms control sets its visual that
            // way, so a value the exposed name was last reported with is not reported again. Not inside a state batch, where the last report is still queued.
            bool unchanged = _stateBatchDepth == 0 && container._referenceInputs != null &&
                container._referenceInputs.TryGetValue(exposedName, out object? last) && Equals(last, value);
            if (!unchanged)
            {
                container.ReportReferenceSourceChanged(exposedName, value);
            }
        }
    }

    private static void QueueReferenceChange(GraphicalUiElement root, string name, object? value)
    {
        if (_stateBatchDepth > 0)
        {
            List<PendingReferenceChange> pending = _pendingReferenceChanges ??= new List<PendingReferenceChange>();
            pending.Add(new PendingReferenceChange { Root = root, Name = name, Value = value });
        }
        else
        {
            root.NotifyVariableChanged(name, value);
        }
    }

    private static void FlushPendingReferenceChanges()
    {
        List<PendingReferenceChange>? pending = _pendingReferenceChanges;
        while (pending != null && pending.Count > 0)
        {
            GraphicalUiElement root = pending[0].Root;
            List<DataTypes.Variables.VariableSave> changed = new List<DataTypes.Variables.VariableSave>();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Root != root)
                {
                    continue;
                }

                // A variable set twice in one state keeps its last value, which comes last in pending.
                bool alreadyListed = false;
                for (int j = 0; j < changed.Count; j++)
                {
                    if (changed[j].Name == pending[i].Name)
                    {
                        alreadyListed = true;
                        break;
                    }
                }
                if (!alreadyListed)
                {
                    changed.Add(new DataTypes.Variables.VariableSave { Name = pending[i].Name, Value = pending[i].Value, SetsValue = true });
                }
                pending.RemoveAt(i);
            }
            changed.Reverse();
            root.NotifyVariablesChanged(changed);
        }
    }

    // The applied category states with reference lines, as (category, state), the last applied one last. By name, since a
    // hot reload replaces the state objects. Null until such a state is applied.
    private List<KeyValuePair<string, string>>? _pickedReferenceStates;
    private bool _pickedReferenceStatesChanged;

    // Called before a state's values are applied, so the default-state lines its own lines override don't run for the
    // values it sets, and the ones overridden by the state it replaces run again. A state the element's own default state
    // picks is not kept: that default state is applied over it.
    private void TrackPickedReferenceState(StateSave state)
    {
        if (_referenceLoadDepth > 0 || mCategories == null
            || (_pickedReferenceStates == null && !VariableReferenceGraph.HasReferenceLines(state)))
        {
            return;
        }

        foreach (KeyValuePair<string, StateSaveCategory> category in mCategories)
        {
            if (!category.Value.States.Contains(state))
            {
                continue;
            }
            bool hasLines = VariableReferenceGraph.HasReferenceLines(state);
            int count = _pickedReferenceStates?.Count ?? 0;
            if (hasLines && count > 0 && _pickedReferenceStates![count - 1].Key == category.Key
                && _pickedReferenceStates[count - 1].Value == state.Name)
            {
                return;
            }
            if (hasLines || IsPickedReferenceState(category.Key))
            {
                ReplacePickedReferenceState(category.Key, hasLines ? state.Name : null, state, null);
            }
            return;
        }
    }

    // Puts the lines of another state (null for none) in force for the category. A variable whose line ends takes the value
    // of the line now in force, unless newState stores one for it. storedPrefix: where newState names this visual's variables
    // (One. for an instance), or null when they are its own.
    private void ReplacePickedReferenceState(string categoryName, string? pickedStateName, StateSave newState,
        string? storedPrefix)
    {
        VariableReferenceGraph? before = GetReferenceGraph(trustCached: true);
        SetPickedReferenceState(categoryName, pickedStateName);

        VariableReferenceGraph? after = GetReferenceGraph();
        if (before == null || after == null || before == after)
        {
            return;
        }

        foreach (VariableReferenceGraph.LineTarget target in before.PickedTargets)
        {
            StateSave? writer = after.GetWriter(target);
            if (writer == before.GetWriter(target))
            {
                continue;
            }
            if (FindStoredVariable(newState, target, storedPrefix) == null)
            {
                RunLineInForce(target);
            }
        }
    }

    private void SetPickedReferenceState(string categoryName, string? pickedStateName)
    {
        ForgetPickedReferenceState(categoryName);
        if (pickedStateName != null)
        {
            (_pickedReferenceStates ??= new List<KeyValuePair<string, string>>())
                .Add(new KeyValuePair<string, string>(categoryName, pickedStateName));
            _pickedReferenceStatesChanged = true;
        }
    }

    // A line reading another element never runs for a change in this one (see NotifyVariablesChanged).
    private bool TryFindLocalLineInForce(in VariableReferenceGraph.LineTarget target, [NotNullWhen(true)] out GraphicalUiElement? owner,
        [NotNullWhen(true)] out ReferenceRow? row) =>
        TryFindLineInForce(target.InstanceName, target.VariableName, out owner, out row) && row.ElementReads.Count == 0;

    private void RunLineInForce(in VariableReferenceGraph.LineTarget target)
    {
        if (TryFindLocalLineInForce(target, out GraphicalUiElement? owner, out ReferenceRow? row))
        {
            owner.RunLineAndReaders(row);
        }
    }

    // Categories in which the state the element's Default picks was applied or recorded, or the Default picks none.
    private HashSet<string>? _settledDefaultPicks;

    private bool IsDefaultPickPending(string categoryName)
    {
        if (ElementSave == null || _settledDefaultPicks?.Contains(categoryName) == true
            || !TryGetCategory(categoryName, out StateSaveCategory? category))
        {
            return false;
        }
        if (FindExplicitVariable(ElementSave, categoryName + "State")?.Value is string picked
            && category.States.FindByName(picked) != null)
        {
            return true;
        }
        (_settledDefaultPicks ??= new HashSet<string>()).Add(categoryName);
        return false;
    }

    // Puts a state's lines in force after generated code has set its values, and leaves the values that applying the state by
    // name gives. The lines in force while the values were set can have run over them.
    private void TrackRecordedReferenceState(string categoryName, StateSave state)
    {
        bool hasLines = VariableReferenceGraph.HasReferenceLines(state);
        if (!hasLines && !HasPickedReferenceStates)
        {
            return;
        }

        VariableReferenceGraph? before = GetReferenceGraph(trustCached: true);
        if (hasLines || IsPickedReferenceState(categoryName))
        {
            SetPickedReferenceState(categoryName, hasLines ? state.Name : null);
        }
        VariableReferenceGraph? after = GetReferenceGraph();
        if (before == null || after == null)
        {
            return;
        }

        // Taken while in use, because a line that runs can record another state.
        HashSet<(GraphicalUiElement? Owner, string VariableName)> changed = s_changedVariables
            ?? new HashSet<(GraphicalUiElement? Owner, string VariableName)>();
        s_changedVariables = null;
        FindChangedVariables(state, changed);
        foreach (VariableReferenceGraph.LineTarget target in before.PickedTargets)
        {
            if (FindStoredVariable(state, target, null) is { } stored)
            {
                SettleStoredVariable(target, stored, changed);
            }
            else if (after.GetWriter(target) != before.GetWriter(target))
            {
                RunLineInForce(target);
            }
        }
        foreach (VariableReferenceGraph.LineTarget target in after.PickedTargets)
        {
            if (!before.PickedStateWrites(target.InstanceName, target.VariableName)
                && FindStoredVariable(state, target, null) is { } stored)
            {
                SettleStoredVariable(target, stored, changed);
            }
        }
        changed.Clear();
        s_changedVariables = changed;
    }

    [ThreadStatic]
    private static HashSet<(GraphicalUiElement? Owner, string VariableName)>? s_changedVariables;

    // A stored value stands unless setting the state's values changed what the line in force reads.
    private void SettleStoredVariable(in VariableReferenceGraph.LineTarget target, VariableSave stored,
        HashSet<(GraphicalUiElement? Owner, string VariableName)> changed)
    {
        if (TryFindLocalLineInForce(target, out GraphicalUiElement? owner, out ReferenceRow? row)
            && owner.GetReferenceGraph()!.IsRowDrivenBy(row, changed, owner))
        {
            owner.RunLineAndReaders(row);
            return;
        }
        (GraphicalUiElement? written, string variableName) = ResolveVariable(stored.Name);
        // An event handler can have set the variable after the state did, and its value stays.
        TypedVariables typedVariable = GetTypedVariable(variableName);
        if (written != null && (typedVariable == TypedVariables.None || (written._changedByLine & typedVariable) != 0))
        {
            written.SetProperty(variableName, stored.Value);
        }
    }

    /// <summary>
    /// Ends the lines of the category's applied state, for values about to be applied that replace it without being a state of
    /// the category (an animation tick, an interpolation). <paramref name="valuesOwner"/> is the visual that
    /// <paramref name="values"/> is applied to: this one or one that contains it.
    /// </summary>
    internal void EndPickedReferenceState(string categoryName, StateSave values, GraphicalUiElement valuesOwner)
    {
        if (!IsPickedReferenceState(categoryName))
        {
            return;
        }
        string? prefix = null;
        for (GraphicalUiElement? visual = this; visual != null && visual != valuesOwner; visual = visual.ElementGueContainingThis)
        {
            prefix = (visual.Tag as InstanceSave)?.Name + "." + prefix;
        }
        ReplacePickedReferenceState(categoryName, null, values, prefix);
    }

    // The value the state stores for the variable, under its own name or the name it is exposed under.
    private VariableSave? FindStoredVariable(StateSave state, in VariableReferenceGraph.LineTarget target, string? prefix)
    {
        string name = prefix == null ? target.WrittenName : prefix + target.WrittenName;
        string? exposedName = target.InstanceName == null ? null : FindExposedNameOf(target.InstanceName, target.VariableName);
        if (exposedName != null && prefix != null)
        {
            exposedName = prefix + exposedName;
        }
        foreach (VariableSave variable in state.Variables)
        {
            if ((variable.Name == name || (exposedName != null && variable.Name == exposedName))
                && variable.IsAppliedWhenStateApplies(state))
            {
                return variable;
            }
        }
        return null;
    }

    // Finds the line in force for a variable of this visual (or of an instance in it): one outside it, its own, or one inside.
    private bool TryFindLineInForce(string? instanceName, string variableName, [NotNullWhen(true)] out GraphicalUiElement? owner,
        [NotNullWhen(true)] out ReferenceRow? row)
    {
        if (mWhatContainsThis is { } container && Tag is InstanceSave instance
            && IsWrittenFromOutside(instanceName, variableName))
        {
            string outsideName = string.IsNullOrEmpty(instanceName) ? variableName : FindExposedNameOf(instanceName!, variableName)!;
            return container.TryFindLineInForce(instance.Name, outsideName, out owner, out row);
        }

        owner = null;
        row = null;
        // Its own load runs its lines when it is done.
        if (_referenceLoadDepth > 0 || GetReferenceGraph() is not { } graph)
        {
            return false;
        }
        if (graph.Writes(instanceName, variableName))
        {
            owner = this;
            row = graph.FindRowWriting(instanceName, variableName);
            return row != null;
        }
        if (instanceName != null)
        {
            return GetGraphicalUiElementByName(instanceName)?.TryFindLineInForce(null, variableName, out owner, out row) == true;
        }
        if (ExposedVariables is { } exposedVariables && exposedVariables.TryGetValue(variableName, out string? underlying)
            && underlying.IndexOf('.') is var dot and > 0)
        {
            return TryFindLineInForce(underlying.Substring(0, dot), underlying.Substring(dot + 1), out owner, out row);
        }
        return false;
    }

    private void RunLineAndReaders(ReferenceRow row)
    {
        List<ReferenceRow> rows = s_liveLayoutRows ?? new List<ReferenceRow>();
        s_liveLayoutRows = null;
        try
        {
            GetReferenceGraph()!.FindRowAndReaders(row, rows, ElementSaveExtensions.CustomEvaluateExpression == null, this);
            ApplyRowsWithLiveInputs(ElementSave!, rows);
        }
        finally
        {
            rows.Clear();
            s_liveLayoutRows = rows;
        }
    }

    private void ForgetPickedReferenceState(string categoryName)
    {
        for (int i = 0; i < (_pickedReferenceStates?.Count ?? 0); i++)
        {
            if (_pickedReferenceStates![i].Key == categoryName)
            {
                _pickedReferenceStates.RemoveAt(i);
                _pickedReferenceStatesChanged = true;
                return;
            }
        }
    }

    private bool IsPickedReferenceState(string categoryName)
    {
        for (int i = 0; i < (_pickedReferenceStates?.Count ?? 0); i++)
        {
            if (_pickedReferenceStates![i].Key == categoryName)
            {
                return true;
            }
        }
        return false;
    }

    // Applying the default state over everything (a build, RefreshStyles) leaves no category state applied.
    internal void ForgetPickedReferenceStates()
    {
        if (_pickedReferenceStates?.Count > 0)
        {
            _pickedReferenceStates.Clear();
            _pickedReferenceStatesChanged = true;
        }
    }

    private VariableReferenceGraph GetPickedReferenceGraph(ElementSave element)
    {
        // Rented, so changing between states with lines allocates nothing once their graphs exist.
        List<StateSave> states = s_pickedStates ?? new List<StateSave>();
        s_pickedStates = null;
        foreach (KeyValuePair<string, string> picked in _pickedReferenceStates!)
        {
            if (TryGetCategory(picked.Key, out StateSaveCategory? category)
                && category.States.FindByName(picked.Value) is { } state)
            {
                states.Add(state);
            }
        }
        VariableReferenceGraph graph = VariableReferenceGraph.GetFor(element, states);
        states.Clear();
        s_pickedStates = states;
        return graph;
    }

    [ThreadStatic] private static List<StateSave>? s_pickedStates;

    internal bool HasPickedReferenceStates => _pickedReferenceStates?.Count > 0;

    /// <summary>
    /// Whether a line of an applied category state writes the variable, so the default-state line for it does not run.
    /// </summary>
    internal bool IsWrittenByPickedState(string? instanceName, string variableName)
    {
        if (!HasPickedReferenceStates || GetReferenceGraph() is not { } graph)
        {
            return false;
        }
        // The graph lists what an exposed name's line writes under the instance's variable.
        if (string.IsNullOrEmpty(instanceName) && ExposedVariables is { } exposedVariables
            && exposedVariables.TryGetValue(variableName, out string? underlying) && underlying.IndexOf('.') is var dot and > 0)
        {
            return graph.PickedStateWrites(underlying.Substring(0, dot), underlying.Substring(dot + 1));
        }
        return graph.PickedStateWrites(instanceName, variableName);
    }

    /// <summary>
    /// Whether a line of the element that holds this instance, or of one further out through exposed names, writes the
    /// variable. Such a line is more specific than any line of this element.
    /// </summary>
    internal bool IsWrittenFromOutside(string? instanceName, string variableName)
    {
        GraphicalUiElement? container = mWhatContainsThis;
        if (container == null || Tag is not InstanceSave instance)
        {
            return false;
        }

        // Only the element's own variables and the ones it exposes can be written from outside.
        string? outsideName = string.IsNullOrEmpty(instanceName) ? variableName : FindExposedNameOf(instanceName!, variableName);
        if (outsideName == null)
        {
            return false;
        }

        // Trusted: whatever reported the change that got here has validated it.
        VariableReferenceGraph? graph = container.GetReferenceGraph(trustCached: true);
        if (graph != null && graph.Writes(instance.Name, outsideName))
        {
            return true;
        }
        // One further out, by the name the container exposes the variable under.
        return container.IsWrittenFromOutside(instance.Name, outsideName);
    }

    private VariableReferenceGraph? GetReferenceGraph(bool trustCached = false)
    {
        ElementSave? element = ElementSave;
        // Standard elements (Sprite, Text, ...) hold the styling rows ApplyAllVariableReferences
        // applies explicitly, not component-local ones.
        if (element == null || element is StandardElementSave)
        {
            return null;
        }

        VariableReferenceGraph? graph = _referenceGraph;
        // A Forms property setter can run on every frame and almost never has a reader, and validating the graph walks every
        // reference list of the element. It trusts the graph it has; a row added since is found by the next path that validates.
        if (trustCached && graph != null && !_pickedReferenceStatesChanged)
        {
            return graph;
        }
        if (_stateBatchDepth > 0)
        {
            if (graph != null && !_pickedReferenceStatesChanged && _graphValidatedInBatch == s_stateBatch && graph.IsFor(element))
            {
                return graph;
            }
            _graphValidatedInBatch = s_stateBatch;
        }
        if (graph == null || _pickedReferenceStatesChanged || !graph.IsCurrent(element))
        {
            bool readParent = graph?.ReadsOwnParent == true;
            graph = _pickedReferenceStates == null
                ? VariableReferenceGraph.GetFor(element)
                : GetPickedReferenceGraph(element);
            _pickedReferenceStatesChanged = false;
            _referenceGraph = graph;
            if (readParent != graph.ReadsOwnParent)
            {
                ChangeReferenceParent(readParent ? _parent : null, graph.ReadsOwnParent ? _parent : null);
            }
            bool hadLiveLayoutRows = _hasLiveLayoutRows;
            _hasLiveLayoutRows = graph.HasLiveLayoutRows;
            _hasSiblingIndexRows = graph.HasSiblingIndexRows;
            if (_hasLiveLayoutRows && !hadLiveLayoutRows)
            {
                // A layout of this element or of anything it contains queues these rows now, which placing a
                // converged subtree instead of laying it out would skip.
                MarkLayoutInputChanged();
                ClearSubtreeLayoutCleanDownward(UnlimitedDepth);
            }
        }
        return graph;
    }

    #endregion

    // A standard variable that no member of this visual holds (HasEvents on a non-interactive visual):
    // kept where a reference reads it, as the reflection fallback kept it, without
    // the reflection lookup or the walk of the element's states (#8615).
    internal void RecordVariableWithoutMember(string propertyName, object? value)
    {
        if (ElementSave != null)
        {
            RecordReferenceInput(propertyName, value);
        }
    }

    private bool TrySetValueOnThis(string propertyName, object? value)
    {
        bool toReturn = false;
        try
        {
            switch (propertyName)
            {
                case "AutoGridHorizontalCells":
                    this.AutoGridHorizontalCells = (int)value!;
                    toReturn = true;
                    break;
                case "AutoGridVerticalCells":
                    this.AutoGridVerticalCells = (int)value!;
                    toReturn = true;
                    break;
                case "ChildrenLayout":
                case "Children Layout":
                    this.ChildrenLayout = ToEnum<ChildrenLayout>(value);
                    toReturn = true;
                    break;
                case "ClipsChildren":
                case "Clips Children":
                    this.ClipsChildren = (bool)value!;
                    toReturn = true;
                    break;
                case "ClipMode":
                case "Clip Mode":
                    this.ClipModeCore = ToEnum<global::RenderingLibrary.ClipMode>(value);
                    toReturn = true;
                    break;
#if !FRB && (NET6_0_OR_GREATER || NETSTANDARD2_1)
                case "ExposeChildrenEvents":
                    {
                        if (this is InteractiveGue interactiveGue)
                        {
                            interactiveGue.ExposeChildrenEvents = (bool)value!;
                        }
                        else
                        {
                            RecordVariableWithoutMember(propertyName, value);
                        }
                        toReturn = true;
                    }
                    break;
#endif
                case "FlipHorizontal":
                    this.FlipHorizontal = (bool)value!;
                    toReturn = true;
                    break;
#if !FRB && (NET6_0_OR_GREATER || NETSTANDARD2_1)
                case "HasEvents":
                    {
                        if (this is InteractiveGue interactiveGue)
                        {
                            interactiveGue.HasEvents = (bool)value!;
                        }
                        else
                        {
                            RecordVariableWithoutMember(propertyName, value);
                        }
                        toReturn = true;
                    }
                    break;
                case "RaiseChildrenEventsOutsideOfBounds":
                    {
                        if (this is InteractiveGue interactiveGue)
                        {
                            interactiveGue.RaiseChildrenEventsOutsideOfBounds = (bool)value!;
                        }
                        else
                        {
                            RecordVariableWithoutMember(propertyName, value);
                        }
                        toReturn = true;
                    }
                    break;
#endif
                // Every standard element lists it; it configures the tool, so nothing on a visual holds it
                // and, being a list, no reference reads it.
                case "VariableReferences":
                    toReturn = true;
                    break;
                case "Height":
                    this.Height = (float)value!;
                    toReturn = true;
                    break;
                case "HeightUnits":
                case "Height Units":
                    this.HeightUnits = ToEnum<DimensionUnitType>(value);
                    toReturn = true;
                    break;
                case nameof(IgnoredByParentSize):
                    this.IgnoredByParentSize = (bool)value!;
                    toReturn = true;
                    break;
                case nameof(IgnoredByParentLayout):
                    this.IgnoredByParentLayout = (bool)value!;
                    toReturn = true;
                    break;
                case nameof(MaxHeight):
                    this.MaxHeight = (float?)value;
                    toReturn = true;
                    break;
                case nameof(MaxWidth):
                    this.MaxWidth = (float?)value;
                    toReturn = true;
                    break;
                case nameof(MinHeight):
                    this.MinHeight = (float?)value;
                    toReturn = true;
                    break;
                case nameof(MinWidth):
                    this.MinWidth = (float?)value;
                    toReturn = true;
                    break;
                case "Parent":
                    {
                        // Empty is directly in the containing element; null sets nothing.
                        if (value is string parentName && mWhatContainsThis != null)
                        {
                            var newParent = parentName.Length == 0
                                ? mWhatContainsThis
                                : mWhatContainsThis.GetGraphicalUiElementByName(parentName);
                            if (newParent != null)
                            {
                                SetParentFromVariable(newParent);
                            }
                        }
                        toReturn = true;
                    }
                    break;
                case "Rotation":
                    this.Rotation = (float)value!;
                    toReturn = true;
                    break;
                case "StackSpacing":
                    this.StackSpacing = (float)value!;
                    toReturn = true;
                    break;
                case "TextureLeft":
                case "Texture Left":
                    this.TextureLeft = (int)value!;
                    toReturn = true;
                    break;
                case "TextureTop":
                case "Texture Top":
                    this.TextureTop = (int)value!;
                    toReturn = true;
                    break;
                case "TextureWidth":
                case "Texture Width":
                    this.TextureWidth = (int)value!;
                    toReturn = true;
                    break;
                case "TextureHeight":
                case "Texture Height":
                    this.TextureHeight = (int)value!;
                    toReturn = true;

                    break;
                case "TextureWidthScale":
                case "Texture Width Scale":
                    this.TextureWidthScale = (float)value!;
                    toReturn = true;
                    break;
                case "TextureHeightScale":
                case "Texture Height Scale":
                    this.TextureHeightScale = (float)value!;
                    toReturn = true;
                    break;
                case "TextureAddress":
                case "Texture Address":
                    this.TextureAddress = ToEnum<Gum.Managers.TextureAddress>(value);
                    toReturn = true;
                    break;
                case "Visible":
                    this.Visible = (bool)value!;
                    toReturn = true;
                    break;
                case "Width":
                    this.Width = (float)value!;
                    toReturn = true;
                    break;
                case "WidthUnits":
                case "Width Units":
                    this.WidthUnits = ToEnum<DimensionUnitType>(value);
                    toReturn = true;
                    break;
                case "X":
                    this.X = (float)value!;
                    toReturn = true;
                    break;
                case "XOrigin":
                case "X Origin":
                    this.XOrigin = ToEnum<HorizontalAlignment>(value);
                    toReturn = true;
                    break;
                case "XUnits":
                case "X Units":
                    this.XUnits = UnitConverter.ConvertToGeneralUnit(value!);
                    toReturn = true;
                    break;
                case "Y":
                    this.Y = (float)value!;
                    toReturn = true;
                    break;
                case "YOrigin":
                case "Y Origin":
                    this.YOrigin = ToEnum<VerticalAlignment>(value);
                    toReturn = true;
                    break;
                case "YUnits":
                case "Y Units":

                    this.YUnits = UnitConverter.ConvertToGeneralUnit(value!);
                    toReturn = true;
                    break;
                case "Wrap":
                    this.Wrap = (bool)value!;
                    toReturn = true;
                    break;
                case "WrapsChildren":
                case "Wraps Children":
                    this.WrapsChildren = (bool)value!;
                    toReturn = true;
                    break;
                case "ReversesChildren":
                case "Reverses Children":
                    this.ReversesChildren = (bool)value!;
                    toReturn = true;
                    break;

                // No Font/FontSize/CustomFontFile/UseCustomFont cases here by design: those properties
                // exist on GraphicalUiElement only under #if FRB (see the Font/Text region below). Every
                // other backend owns them on TextRuntime and dispatches via CustomSetPropertyOnRenderable,
                // so there is no backend-agnostic property here to route them to (see issue #4088).
            }

            if (!toReturn)
            {
                var propertyNameLength = propertyName.Length;
                if (propertyNameLength > 5
                    && propertyName[propertyNameLength - 1] == 'e'
                    && propertyName[propertyNameLength - 2] == 't'
                    && propertyName[propertyNameLength - 3] == 'a'
                    && propertyName[propertyNameLength - 4] == 't'
                    && propertyName[propertyNameLength - 5] == 'S'
                    && value is string)
                {
                    var valueAsString = (string)value;

                    if (TryGetCategoryByPrefix(propertyName, propertyNameLength - "State".Length,
                        out string? categoryName, out StateSaveCategory? category))
                    {
                        var state = category.States.FindByName(valueAsString);
                        if (state != null)
                        {
                            ApplyState(state);
                            RecordAppliedCategoryState(categoryName, valueAsString);
                            toReturn = true;
                        }
                    }
                }
            }
        }
        catch (InvalidCastException innerException)
        {
            // There could be some rogue value set to the incorrect type, or maybe
            // a new type or plugin initialized the default to the wrong type. We don't
            // want to blow up if this happens
            // Update October 12, 2023
            // This swallowed exception caused
            // problems for myself and arcnor. I 
            // am concerned there may be other exceptions
            // being swallowed, but maybe we should push those
            // errors up and let the callers handle it.
#if FULL_DIAGNOSTICS
            throw new InvalidCastException($"Trying to set property {propertyName} to a value of {value} of type {value?.GetType()} on {Name}", innerException);
#endif
        }
        return toReturn;
    }

    /// <summary>
    /// Coerces a data-driven value to the enum type <typeparamref name="T"/> for the hardcoded
    /// property switch in <see cref="TrySetValueOnThis"/>. ApplyState/SetProperty feed values that
    /// may arrive already boxed as the enum, as a string name (variable references and hand-written
    /// .gumx files), or as the underlying int (.gumx serializes enums as int). A plain cast throws
    /// on the latter two, which under FULL_DIAGNOSTICS tears down the editor. This mirrors
    /// <see cref="SetPropertyThroughReflection"/>'s enum handling so the GUE-property path is as
    /// tolerant as the renderable path; a genuinely invalid value still throws (surfaced under
    /// FULL_DIAGNOSTICS, skipped in release by the surrounding catch).
    /// </summary>
    // An enum variable as the reflection fallback converts it: by value, or by name ignoring case.
    internal static T ToEnum<T>(object? value) where T : struct, Enum =>
        value is T typed ? typed
        : value is string name ? (T)Enum.Parse(typeof(T), name, ignoreCase: true)
        : (T)Enum.ToObject(typeof(T), value!);

    public void ApplyStateRecursive(string categoryName, string stateName)
    {
        if (mCategories != null && mCategories.TryGetValue(categoryName, out var category))
        {

            var state = category.States.FindByName(stateName);
            if (state != null)
            {
                ApplyState(state);
            }
        }

        if (Children != null)
        {
            foreach (GraphicalUiElement child in this.Children)
            {
                child.ApplyStateRecursive(categoryName, stateName);
            }

        }
        else
        {
            foreach (var item in this.mWhatThisContains)
            {
                item.ApplyStateRecursive(categoryName, stateName);
            }
        }
    }

    public void ApplyState(string name)
    {
        if (mStates != null && mStates.TryGetValue(name, out var state))
        {

            ApplyState(state);

        }


        // This is a little dangerous because it's ambiguous.
        // Technically categories could have same-named states.
        foreach (var category in (mCategories ?? EmptyCategories).Values)
        {
            var foundState = category.States.FindByName(name);

            if (foundState != null)
            {
                ApplyState(foundState);
            }
        }
    }

    public void ApplyState(string categoryName, string stateName)
    {
        if (mCategories != null && mCategories.TryGetValue(categoryName, out var category))
        {

            var state = category.States.FindByName(stateName);

            if (state != null)
            {
                ApplyState(state);
                RecordAppliedCategoryState(categoryName, stateName);
            }
        }
    }

    // Finds the category whose key equals the first prefixLength characters of text, the same match
    // as mCategories.TryGetValue(text.Substring(0, prefixLength)) without building that string.
    // Forms sets "<Category>State" on every hover and press, so the Substring was a per-change allocation.
    private bool TryGetCategoryByPrefix(string text, int prefixLength,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? categoryName,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StateSaveCategory? category)
    {
        foreach (KeyValuePair<string, StateSaveCategory> pair in mCategories ?? EmptyCategories)
        {
            string key = pair.Key;
            if (key.Length == prefixLength && string.CompareOrdinal(key, 0, text, 0, prefixLength) == 0)
            {
                categoryName = key;
                category = pair.Value;
                return true;
            }
        }
        categoryName = null;
        category = null;
        return false;
    }

    /// <summary>Greater than zero while <c>SetGraphicalUiElement</c> is building an element on this thread.</summary>
    [System.ThreadStatic]
    internal static int BuildDepth;

    /// <summary>
    /// Returns the name of the state last applied in the category through <see cref="ApplyState(string, string)"/>
    /// or <c>SetProperty("&lt;Category&gt;State", name)</c>, or null if none was applied. Generated
    /// <c>&lt;Category&gt;State</c> properties read it.
    /// </summary>
    public string? GetAppliedState(string categoryName)
    {
        if (_appliedCategoryStates != null && _appliedCategoryStates.TryGetValue(categoryName, out string? stateName))
        {
            return stateName;
        }
        return null;
    }

    /// <summary>
    /// Finds the category with the given name. Unlike reading <see cref="Categories"/>, this does not copy
    /// categories shared with other instances, so it allocates nothing.
    /// </summary>
    internal bool TryGetCategory(string categoryName, [NotNullWhen(true)] out StateSaveCategory? category)
    {
        category = null;
        return mCategories != null && mCategories.TryGetValue(categoryName, out category);
    }

    /// <summary>
    /// Records the state as applied in the category without applying it, so <see cref="GetAppliedState"/>
    /// returns it. Generated Fully In Code <c>&lt;Category&gt;State</c> setters call it after setting the
    /// state's values in code; other code should call <see cref="ApplyState(string, string)"/>. The state's variable
    /// reference lines then replace those of the default state, as when the state is applied by name.
    /// </summary>
    public void RecordAppliedState(string categoryName, string stateName)
    {
        // A generated constructor records the state the element's Default picks, and that Default's lines win over the state's.
        // The constructor of a derived class does so after its base class finished creating the visual.
        bool isConstructing = !IsFullyCreated || IsDefaultPickPending(categoryName);
        RecordAppliedCategoryState(categoryName, stateName);
        if (!isConstructing && TryGetCategory(categoryName, out StateSaveCategory? category)
            && category.States.FindByName(stateName) is { } state)
        {
            TrackRecordedReferenceState(categoryName, state);
        }
    }

    internal Dictionary<string, string>? AppliedCategoryStates => _appliedCategoryStates;

    internal bool IsBuildTimeCategoryState(string categoryName) => _buildTimeCategoryStates?.Contains(categoryName) == true;

    /// <summary>Records the state the project picks after a hot reload, or that it picks none, without applying anything.</summary>
    internal void RecordProjectPick(string categoryName, string? stateName)
    {
        if (stateName != null)
        {
            (_appliedCategoryStates ??= new Dictionary<string, string>())[categoryName] = stateName;
            return;
        }
        _appliedCategoryStates?.Remove(categoryName);
        _buildTimeCategoryStates?.Remove(categoryName);
        ForgetPickedReferenceState(categoryName);
    }

    private void RecordAppliedCategoryState(string categoryName, string stateName)
    {
        _appliedCategoryStates ??= new Dictionary<string, string>();
        bool sameAsBefore = _appliedCategoryStates.TryGetValue(categoryName, out string? before) && before == stateName;
        _appliedCategoryStates[categoryName] = stateName;
        if (IsDefaultPickPending(categoryName) && IsStateAssignedBy(ElementSave!, categoryName + "State", stateName))
        {
            (_settledDefaultPicks ??= new HashSet<string>()).Add(categoryName);
        }
        // A state applied before the instance joined its container, or while an element is still being built
        // (a Forms control setting its ScrollBar's orientation), is part of the build, which the container's values then override.
        // Applying the same state again later (a control refreshing its orientation) is not a new decision.
        _buildTimeCategoryStates ??= new HashSet<string>();
        if (ElementGueContainingThis == null || BuildDepth > 0) { _buildTimeCategoryStates.Add(categoryName); }
        else if (!sameAsBefore) { _buildTimeCategoryStates.Remove(categoryName); }
    }

    /// <summary>
    /// Re-applies, on this element and its descendants, the state last applied in each category.
    /// States are looked up by name in the current categories, so a state the edited file changed
    /// applies its new values, and a state or category that no longer exists is skipped.
    /// </summary>
    /// <param name="skipCodeCreated">Skips visuals made in code (no element, no instance).</param>
    /// <param name="reapplies">
    /// When given, only the state variables it accepts are applied again (and only their explicit values put back
    /// over them); the rest keep their live values, such as one set in code. A state with an <c>Apply</c> delegate
    /// is applied in full.
    /// </param>
    internal void ReapplyAppliedCategoryStatesRecursive(bool skipCodeCreated = false,
        Func<GraphicalUiElement, string, StateSave, VariableSave, bool>? reapplies = null)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].ReapplyAppliedCategoryStatesRecursive(skipCodeCreated, reapplies);
        }

        // A visual made in code (no element, no instance) took its states from code, which a reload does not touch.
        // Re-applying one would replace the values its container gave it (a ScrollViewer sizing its bars), and no
        // project value can have changed for it (#8130, #8131).
        bool isCodeCreated = skipCodeCreated && ElementSave == null && Tag is not InstanceSave;
        if (_appliedCategoryStates != null && !isCodeCreated)
        {
            foreach (KeyValuePair<string, string> applied in _appliedCategoryStates.ToArray())
            {
                // Re-applying is not a new decision about the state, so a build-time state stays one.
                bool isBuildTime = _buildTimeCategoryStates?.Contains(applied.Key) == true;
                // Neither is it one for the lines: one the default state picked stays under that default state's lines.
                bool isUnderDefaultState = ElementSave != null && !IsPickedReferenceState(applied.Key)
                    && IsStateAssignedBy(ElementSave, applied.Key + "State", applied.Value);
                if (!isUnderDefaultState && TryGetCategory(applied.Key, out StateSaveCategory? appliedCategory)
                    && appliedCategory.States.FindByName(applied.Value) is { } appliedState)
                {
                    TrackPickedReferenceState(appliedState);
                }
                if (reapplies != null && TryGetCategory(applied.Key, out StateSaveCategory? category)
                    && category.States.FindByName(applied.Value) is { Apply: null } state)
                {
                    StateSave subset = new StateSave { Name = state.Name, ParentContainer = state.ParentContainer };
                    foreach (VariableSave variable in state.Variables)
                    {
                        if (reapplies(this, applied.Key, state, variable))
                        {
                            subset.Variables.Add(variable);
                        }
                    }
                    subset.VariableLists.AddRange(state.VariableLists);
                    if (subset.Variables.Count > 0 || subset.VariableLists.Count > 0)
                    {
                        ApplyState(subset);
                        ReassertContainerOverrides(applied.Key, applied.Value, subset);
                    }
                    continue;
                }
                ApplyState(applied.Key, applied.Value);
                if (isBuildTime) { _buildTimeCategoryStates!.Add(applied.Key); }
                if (isUnderDefaultState) { ForgetPickedReferenceState(applied.Key); }
                ReassertContainerOverrides(applied.Key, applied.Value);
            }
        }
    }

    // A state applied by name overwrites the explicit values the elements gave this visual (a ListBox
    // sizing its ScrollBar, a screen sizing the ListBox). Building applies a state first and the explicit
    // values of the element that assigns it, and of every container outside that, after it. So re-applying
    // the state must put those values back, innermost first so the outermost one wins. A build-time state
    // (applied before the instance joined its container) is under every container; a state a project
    // element assigns (`Widget1.LookState` in a screen) is under that element and the ones outside it (#9305).
    // A state code applied at runtime (Highlighted on hover) is neither, and keeps beating those values.
    private HashSet<string>? _buildTimeCategoryStates;

    // appliedVariables, when given, is the part of the state that was applied; only its values are put back.
    internal void ReassertContainerOverrides(string categoryName, string stateName, StateSave? appliedVariables = null)
    {
        if (mCategories == null || !mCategories.TryGetValue(categoryName, out StateSaveCategory? category)
            || category.States.FindByName(stateName) is not { } fullState)
        {
            return;
        }
        StateSave state = appliedVariables ?? fullState;

        string stateVariable = categoryName + "State";
        bool reassert = false;
        if (ElementSave != null && IsStateAssignedBy(ElementSave, stateVariable, stateName))
        {
            reassert = true;
            ReassertExplicitValues(state, ElementSave, "");
        }

        if (Tag is not InstanceSave instance)
        {
            return;
        }

        reassert |= _buildTimeCategoryStates?.Contains(categoryName) == true;
        string path = instance.Name;
        GraphicalUiElement? container = ElementGueContainingThis;
        ElementSave? containerElement = container?.ElementSave ?? instance.ParentContainer;
        while (containerElement != null)
        {
            bool assignedHere = !reassert && IsStateAssignedBy(containerElement, path + "." + stateVariable, stateName);
            reassert |= assignedHere;
            // A build orders a state assignment before the element's other values only for a direct instance
            // (StateApplyOrder); a nested one (Holder1.W.LookState) applies in list order, so the assigning
            // element's values are left as the state set them.
            if (reassert && !(assignedHere && path.Contains('.')))
            {
                ReassertPickedStates(state, categoryName, stateName, containerElement, path + ".");
                ReassertExplicitValues(state, containerElement, path + ".");
            }

            if (container?.Tag is not InstanceSave containerInstance)
            {
                break;
            }
            path = containerInstance.Name + "." + path;
            container = container.ElementGueContainingThis;
            containerElement = container?.ElementSave ?? containerInstance.ParentContainer;
        }
    }

    private static Stack<StateSave> GetDefaultStatesBaseFirst(ElementSave? element)
    {
        Stack<StateSave> baseFirst = new Stack<StateSave>();
        for (ElementSave? current = element; current != null; current = ObjectFinder.Self.GetBaseElement(current))
        {
            if (current.DefaultState is { } defaultState)
            {
                baseFirst.Push(defaultState);
            }
        }
        return baseFirst;
    }

    // The states of other categories that the element picks for this visual apply over the state, except those it picks
    // before the state itself.
    private void ReassertPickedStates(StateSave state, string categoryName, string stateName, ElementSave element, string prefix)
    {
        Dictionary<string, object?>? values = null;
        foreach (StateSave defaultState in GetDefaultStatesBaseFirst(element))
        {
            StateApplyOrder order = StateApplyOrder.Rent();
            try
            {
                order.Fill(defaultState, element);
                foreach (VariableSave pick in order.Ordered)
                {
                    if (pick.Value is not string pickedName || !pick.IsAppliedWhenStateApplies(defaultState)
                        || !pick.Name.EndsWith("State", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    string path = ElementSaveExtensionMethods.GetPathBehindExposed(element, pick.Name);
                    if (!path.StartsWith(prefix, StringComparison.Ordinal) || !path.EndsWith("State", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    string pickedCategory = path.Substring(prefix.Length, path.Length - prefix.Length - "State".Length);
                    if (pickedCategory == categoryName)
                    {
                        if (pickedName == stateName)
                        {
                            values?.Clear();
                        }
                        continue;
                    }
                    // A state code applied since is not the one the project picks.
                    if (GetAppliedState(pickedCategory) != pickedName || !TryGetCategory(pickedCategory, out StateSaveCategory? category)
                        || category.States.FindByName(pickedName) is not { } picked)
                    {
                        continue;
                    }
                    foreach (VariableSave variable in picked.Variables)
                    {
                        if (variable.IsAppliedWhenStateApplies(picked)
                            && state.Variables.Any(own => own.Name == variable.Name && own.IsAppliedWhenStateApplies(state)))
                        {
                            (values ??= new Dictionary<string, object?>())[variable.Name] = variable.Value;
                        }
                    }
                }
            }
            finally
            {
                StateApplyOrder.Return(order);
            }
        }

        if (values != null)
        {
            foreach (KeyValuePair<string, object?> value in values)
            {
                SetProperty(value.Key, value.Value);
            }
        }
    }

    private void ReassertExplicitValues(StateSave state, ElementSave element, string prefix)
    {
        foreach (VariableSave variable in state.Variables)
        {
            if (variable.IsAppliedWhenStateApplies(state)
                && FindExplicitVariable(element, prefix + variable.Name) is { } overridden)
            {
                // An explicit nullable null is an override too (#7662).
                SetProperty(variable.Name, overridden.Value);
            }
        }
    }

    /// <summary>
    /// The value the project gives this visual's variable: the outermost element that sets it wins. States picked by
    /// a category and values set through an exposed name are not looked at.
    /// </summary>
    internal object? FindProjectValue(string variableName) =>
        FindContainerValue(variableName) ?? ElementSave?.DefaultState?.GetValueRecursive(variableName);

    /// <summary>
    /// The value the elements around this visual give its variable, as <see cref="FindProjectValue"/> finds it.
    /// </summary>
    private object? FindContainerValue(string variableName)
    {
        if (Tag is not InstanceSave instance)
        {
            return null;
        }
        object? value = null;
        string path = instance.Name;
        GraphicalUiElement? container = ElementGueContainingThis;
        ElementSave? containerElement = container?.ElementSave ?? instance.ParentContainer;
        while (containerElement != null)
        {
            value = FindExplicitVariable(containerElement, path + "." + variableName)?.Value ?? value;
            if (container?.Tag is not InstanceSave containerInstance)
            {
                break;
            }
            path = containerInstance.Name + "." + path;
            container = container.ElementGueContainingThis;
            containerElement = container?.ElementSave ?? containerInstance.ParentContainer;
        }
        return value;
    }

    private static bool IsStateAssignedBy(ElementSave element, string name, string stateName) =>
        FindExplicitVariable(element, name)?.Value as string == stateName;

    // Only a value an element (or one of its base types) writes for the path counts as an override. The
    // instance's own base component default, which GetValueRecursive falls back to, is not one: putting it
    // back would replace what the instance's state set (a standalone ScrollBar's Vertical Height).
    private static VariableSave? FindExplicitVariable(ElementSave element, string name)
    {
        for (ElementSave? current = element; current != null; current = ObjectFinder.Self.GetBaseElement(current))
        {
            StateSave? defaultState = current.DefaultState;
            if (defaultState == null)
            {
                continue;
            }
            foreach (VariableSave variable in defaultState.Variables)
            {
                if (variable.IsAppliedWhenStateApplies(defaultState) && (variable.Name == name || IsExposedParentAt(element, variable, name)))
                {
                    return variable;
                }
            }
        }
        return null;
    }

    // Whether the variable sets the Parent at path under an exposed name (Card1.IconParent for Card1.Icon.Parent).
    private static bool IsExposedParentAt(ElementSave element, VariableSave variable, string path) =>
        variable.Value is string
        && path.EndsWith(".Parent", StringComparison.Ordinal)
        && (string.IsNullOrEmpty(variable.SourceObject) || path.StartsWith(variable.SourceObject + ".", StringComparison.Ordinal))
        && ElementSaveExtensionMethods.GetPathBehindExposed(element, variable.Name) == path;

    /// <summary>
    /// Every Parent a build of the whole tree sets on this element's own instances, in the order it sets them: each
    /// default state's from this element outward, with the states they pick where they pick them, then those of the
    /// states only code applied.
    /// </summary>
    internal List<(string Instance, string Parent)> GetInstanceParentsInBuildOrder()
    {
        // The instance names from the visual being read down to this element, each with a dot.
        List<(GraphicalUiElement Visual, string Path)> inside = new List<(GraphicalUiElement, string)>();
        List<(string, string)> parents = new List<(string, string)>();
        HashSet<(GraphicalUiElement, string, string)> picked = new HashSet<(GraphicalUiElement, string, string)>();

        void AddState(int visualIndex, string categoryName, string stateName)
        {
            GraphicalUiElement visual = inside[visualIndex].Visual;
            if (visual.ElementSave is { } element && visual.TryGetCategory(categoryName, out StateSaveCategory? category)
                && category.States.FindByName(stateName) is { } state)
            {
                AddVariables(state, element, visualIndex);
            }
        }

        // The states the visual is in that no other state picks: from its own build, or applied by code later.
        void AddAppliedStates(int visualIndex, bool isBuildTime)
        {
            GraphicalUiElement visual = inside[visualIndex].Visual;
            if (visual._appliedCategoryStates == null)
            {
                return;
            }
            foreach (KeyValuePair<string, string> applied in visual._appliedCategoryStates)
            {
                if ((visual._buildTimeCategoryStates?.Contains(applied.Key) == true) == isBuildTime
                    && !picked.Contains((visual, applied.Key, applied.Value)))
                {
                    AddState(visualIndex, applied.Key, applied.Value);
                }
            }
        }

        void AddVariables(StateSave state, ElementSave element, int visualIndex)
        {
            const string parentSuffix = ".Parent";
            const string stateSuffix = "State";
            string prefix = inside[visualIndex].Path;
            string firstInstance = prefix.Length == 0 ? "" : prefix.Substring(0, prefix.IndexOf('.'));
            StateApplyOrder order = StateApplyOrder.Rent();
            try
            {
                order.Fill(state, element);
                foreach (VariableSave variable in order.Ordered)
                {
                    if (variable.Value is not string value || !variable.IsAppliedWhenStateApplies(state)
                        || (firstInstance.Length > 0 && !string.IsNullOrEmpty(variable.SourceObject) && variable.SourceObject != firstInstance))
                    {
                        continue;
                    }
                    string path = ElementSaveExtensionMethods.GetPathBehindExposed(element, variable.Name);
                    int lastDot = path.LastIndexOf('.');
                    string owner = path.Substring(0, lastDot + 1);
                    if (path.EndsWith(parentSuffix, StringComparison.Ordinal))
                    {
                        string instance = path.Substring(0, lastDot);
                        if (instance.StartsWith(prefix, StringComparison.Ordinal) && instance.IndexOf('.', prefix.Length) < 0)
                        {
                            parents.Add((instance.Substring(prefix.Length), value));
                        }
                    }
                    else if (path.EndsWith(stateSuffix, StringComparison.Ordinal) && prefix.StartsWith(owner, StringComparison.Ordinal))
                    {
                        // The state of this element, or of one between it and the visual being read.
                        int pickedIndex = inside.FindIndex(item => item.Path == prefix.Substring(owner.Length));
                        string categoryName = path.Substring(lastDot + 1, path.Length - lastDot - 1 - stateSuffix.Length);
                        if (pickedIndex >= 0)
                        {
                            picked.Add((inside[pickedIndex].Visual, categoryName, value));
                            AddState(pickedIndex, categoryName, value);
                        }
                    }
                }
            }
            finally
            {
                StateApplyOrder.Return(order);
            }
        }

        // How many parents each visual and the ones inside it set.
        List<int> counts = new List<int>();
        string pathToThis = "";
        for (GraphicalUiElement? visual = this; visual != null; visual = visual.ElementGueContainingThis)
        {
            inside.Add((visual, pathToThis));
            foreach (StateSave state in GetDefaultStatesBaseFirst(visual.ElementSave))
            {
                AddVariables(state, visual.ElementSave!, inside.Count - 1);
            }
            counts.Add(parents.Count);
            if (visual.Tag is not InstanceSave instance)
            {
                break;
            }
            pathToThis = instance.Name + "." + pathToThis;
        }

        // Known only now that every pick is read. The outermost goes first, so the inner counts still hold.
        for (int i = inside.Count - 1; i >= 0; i--)
        {
            int start = parents.Count;
            AddAppliedStates(i, isBuildTime: true);
            List<(string, string)> added = parents.GetRange(start, parents.Count - start);
            parents.RemoveRange(start, added.Count);
            parents.InsertRange(counts[i], added);
        }
        for (int i = 0; i < inside.Count; i++)
        {
            AddAppliedStates(i, isBuildTime: false);
        }
        return parents;
    }

    internal static readonly Dictionary<string, StateSaveCategory> EmptyCategories = new();
    HashSet<StateSave>? statesInStack;
    public virtual void ApplyState(DataTypes.Variables.StateSave state)
    {
        if (statesInStack != null && statesInStack.Contains(state))
        {
            return; // don't do anything, this would cause infinite recursion
        }
#if FULL_DIAGNOSTICS
        // Dynamic states can be applied in code. It is cumbersome for the user to
        // specify the ParentContainer, especially if the state is to be reused. 
        // I'm removing this to see if it causes problems:
        //if (state.ParentContainer == null)
        //{
        //    throw new InvalidOperationException("State.ParentContainer is null - did you remember to initialize the state?");
        //}
#endif
        (statesInStack ??= new HashSet<StateSave>()).Add(state);
        TrackPickedReferenceState(state);
        if (_stateBatchDepth++ == 0)
        {
            s_stateBatch = System.Threading.Interlocked.Increment(ref s_lastStateBatch);
        }
        try
        {

            if (state.Apply != null)
            {
                state.Apply();
            }
            else
            {
                ApplyStateVariables(state);
            }

        }
        finally
        {
            statesInStack!.Remove(state);
            _stateBatchDepth--;
        }

        if (_stateBatchDepth == 0)
        {
            FlushPendingReferenceChanges();
        }

    }

    // Kept out of ApplyState so the closure capturing state is allocated only on this path; a state
    // with an Apply delegate (every Forms control's default visual) then allocates nothing.
    private void ApplyStateVariables(DataTypes.Variables.StateSave state)
    {
        bool didSuspend = false;
        // Also check this.IsLayoutSuspended: a state's own Variables can include a category-state
        // assignment (e.g. "ButtonCategoryState" = "Highlighted"), which TrySetValueOnThis resolves
        // by calling ApplyState AGAIN on this same instance, nested inside this loop. Without this
        // check, that nested call would see IsAllLayoutSuspended still false, suspend/resume on its
        // own, and its ResumeLayout would prematurely clear mIsLayoutSuspended -- and flush any
        // deferred font load -- before THIS (outer) call finishes applying its own remaining
        // variables (#4567). Skipping suspend/resume when already suspended lets the nested call's
        // variables apply under the outer suspension, so only the outermost ApplyState flushes.
        if (GraphicalUiElement.IsAllLayoutSuspended == false && this.IsLayoutSuspended == false)
        {
            didSuspend = true;
            this.SuspendLayout(true);
        }

        // SuspendLayout(true) suspended this element and every descendant. If a variable throws
        // (a custom setter, an event handler), none of them may stay suspended: every later
        // UpdateLayout early-outs for a suspended element, so it would never lay out again.
        bool appliedAllVariables = false;
        StateApplyOrder applyOrder = StateApplyOrder.Rent();
        _parentBatchDepth++;
        try
        {
            List<VariableSave> ordered = applyOrder.Ordered;
            applyOrder.Fill(state, ElementSave);

            int variableCount = ordered.Count;
            for (int i = 0; i < variableCount; i++)
            {
                var variable = ordered[i];
                if (variable.IsAppliedWhenStateApplies(state))
                {
                    // SourceObject and the root name are the halves SetPropertyCore would cut from Name.
                    this.SetProperty(variable.Name, variable.SourceObject, variable.GetRootName(), variable.Value);
                }
            }

            foreach (var variableList in state.VariableLists)
            {
                this.SetProperty(variableList.Name, variableList.SourceObject, variableList.GetRootName(), variableList.ValueAsIList);
            }

            ApplyWaitingParents();
            appliedAllVariables = true;
        }
        finally
        {
            EndParentBatch();
            StateApplyOrder.Return(applyOrder);
            if (didSuspend)
            {
                if (appliedAllVariables)
                {
                    this.ResumeLayout(true);
                }
                else
                {
                    // Lift the suspension without flushing: the flush would run layout (and the same
                    // throwing setter) while the original exception is unwinding. The dirty state is
                    // kept, so the next layout of these elements catches up.
                    this.ClearLayoutSuspensionRecursive();
                }
            }
        }
    }

    public void ApplyState(List<DataTypes.Variables.VariableSaveValues> variableSaveValues)
    {
        // Same rule as ApplyState(StateSave): under an outer suspension, leave the flush to it.
        bool didSuspend = false;
        if (GraphicalUiElement.IsAllLayoutSuspended == false && this.IsLayoutSuspended == false)
        {
            didSuspend = true;
            this.SuspendLayout(true);
        }

        bool appliedAllVariables = false;
        _parentBatchDepth++;
        try
        {
            foreach (var variable in variableSaveValues)
            {
                if (variable.Value != null && !VariableSaveExtensionMethods.IsOwnEmptyParent(variable.Name, variable.Value))
                {
                    this.SetProperty(variable.Name, variable.Value);
                }
            }

            ApplyWaitingParents();
            appliedAllVariables = true;
        }
        finally
        {
            EndParentBatch();
            if (didSuspend)
            {
                if (appliedAllVariables)
                {
                    this.ResumeLayout(true);
                }
                else
                {
                    // See ApplyState(StateSave): lift the suspension without flushing while unwinding.
                    this.ClearLayoutSuspensionRecursive();
                }
            }
        }
    }


    public void SetGueValues(IVariableFinder rvf)
    {

        this.SuspendLayout();

        this.Width = rvf.GetValue<float>("Width");
        this.Height = rvf.GetValue<float>("Height");

        this.HeightUnits = rvf.GetValue<DimensionUnitType>("HeightUnits");
        this.WidthUnits = rvf.GetValue<DimensionUnitType>("WidthUnits");

        this.XOrigin = rvf.GetValue<HorizontalAlignment>("XOrigin");
        this.YOrigin = rvf.GetValue<VerticalAlignment>("YOrigin");

        this.X = rvf.GetValue<float>("X");
        this.Y = rvf.GetValue<float>("Y");

        this.XUnits = UnitConverter.ConvertToGeneralUnit(rvf.GetValue<PositionUnitType>("XUnits"));
        this.YUnits = UnitConverter.ConvertToGeneralUnit(rvf.GetValue<PositionUnitType>("YUnits"));

        this.TextureWidth = rvf.GetValue<int>("TextureWidth");
        this.TextureHeight = rvf.GetValue<int>("TextureHeight");
        this.TextureLeft = rvf.GetValue<int>("TextureLeft");
        this.TextureTop = rvf.GetValue<int>("TextureTop");

        this.TextureWidthScale = rvf.GetValue<float>("TextureWidthScale");
        this.TextureHeightScale = rvf.GetValue<float>("TextureHeightScale");

        this.Wrap = rvf.GetValue<bool>("Wrap");

        this.TextureAddress = rvf.GetValue<TextureAddress>("TextureAddress");

        this.ChildrenLayout = rvf.GetValue<ChildrenLayout>("ChildrenLayout");
        this.WrapsChildren = rvf.GetValue<bool>("WrapsChildren");
        this.ReversesChildren = rvf.GetValue<bool>("ReversesChildren");
        this.ClipsChildren = rvf.GetValue<bool>("ClipsChildren");
        this.ClipModeCore = rvf.GetValue<global::RenderingLibrary.ClipMode>("ClipMode");

        if (this.ElementSave != null)
        {
            foreach (var category in ElementSave.Categories)
            {
                string? valueOnThisState = rvf.GetValue<string>(category.Name + "State");

                if (!string.IsNullOrEmpty(valueOnThisState))
                {
                    this.ApplyState(valueOnThisState);
                }
            }
        }

        this.ResumeLayout();
    }

    #endregion
}
