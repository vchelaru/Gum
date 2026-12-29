using Gum.Logic;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Tool-only apply pass for <see cref="BehaviorSave.ToolOnlyVariableReferences"/>.
/// For the supplied state, walks the element's own behaviors plus the behaviors of
/// each instance's base component and writes the resolved value of every reference
/// line back into the state — qualifying the left-hand side with the instance name
/// when the reference comes from an instance's component.
///
/// Strictly tool-only by design: never invoked from runtime apply paths or generated
/// code. The runtime equivalent for these properties is the Forms control's own
/// setter (e.g. <c>FrameworkElement.IsEnabled</c>'s <c>UpdateState()</c> call), so
/// applying these references at runtime would double-write the visual state.
/// </summary>
public static class BehaviorToolOnlyReferencesApplier
{
    private static readonly BehaviorAncestorFinder AncestorFinder = new BehaviorAncestorFinder();

    // A ScrollViewer picks its scroll bar state again on each layout, over the one a state sets through an exposed variable.
    private const string CategoryAppliedOnEachLayout = "ScrollBarVisibility";

    // Keyed by a behavior's line as written, so there are as many entries as different lines.
    private static readonly ConcurrentDictionary<string, IReadOnlyList<string>> IdentifiersByLine = new ConcurrentDictionary<string, IReadOnlyList<string>>();

    /// <param name="element">The element whose lines apply.</param>
    /// <param name="stateSave">The state the lines read from and write into.</param>
    /// <param name="skipsInherited">Whether the state is left as it is where it already gives the value: stored, inherited or resting.</param>
    /// <param name="storedValues">Which stored values the lines may replace; null for all.</param>
    /// <returns>How many components' behavior lines were evaluated, so a caller can count its work.</returns>
    public static int Apply(ElementSave element, StateSave stateSave, bool skipsInherited = false, StoredValuesToKeep? storedValues = null) =>
        ApplyTo(element, stateSave, includeElement: true, includeInstance: _ => true, written: null, skipsInherited: skipsInherited,
            getStoredValuesToKeep: _ => storedValues);

    /// <summary>
    /// The values <paramref name="element"/>'s lines give now that the tool writes into its default state itself: for the
    /// element, every line; for an instance, only a line that reads a value the element sets or the instance's place,
    /// since the rest resolve to what the instance shows without a stored value. A state the category lacks is in it too:
    /// older versions stored it.
    /// </summary>
    public static IReadOnlyList<(string Name, object Value)> GetValuesTheLinesStore(ElementSave element)
    {
        List<(string Name, object Value)> values = new List<(string Name, object Value)>();
        if (element.DefaultState is not { } state)
        {
            return values;
        }

        TabPlaces tabs = new TabPlaces(InstancePlaces.GetChainBaseFirst(element));
        foreach (InstanceSave? instance in element.Instances.Prepend<InstanceSave?>(null))
        {
            if ((instance == null ? element : ObjectFinder.Self.GetElementSave(instance)) is not ComponentSave component)
            {
                continue;
            }
            Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance);
            foreach ((string left, string right) in GetReferenceLines(component))
            {
                if ((instance != null || !IsValueBesideNull(right)) &&
                    EvaluateLine(left, right, instance, state, fallback, tabs) is { } line &&
                    (instance == null || GetLineUse(right, instance, state, line.IsResting).ReadsSetValue))
                {
                    values.Add((line.EffectiveLeft, line.Value));
                }
            }
        }
        return values;
    }

    /// <summary>
    /// How the line <paramref name="right"/> applies in <paramref name="stateSave"/>. A set value is a Forms value the state
    /// sets or, for an instance, a base of the element, or the instance's place.
    /// </summary>
    private static BehaviorLineUse GetLineUse(string right, InstanceSave? instance, StateSave stateSave, bool isResting)
    {
        HashSet<string> names = ReadIdentifiers(right).Select(name => instance == null ? name : $"{instance.Name}.{name}").ToHashSet();
        IEnumerable<StateSave?> states = instance != null && stateSave.ParentContainer is { } container
            ? ObjectFinder.Self.GetBaseElements(container).Select(item => item.DefaultState).Prepend(stateSave)
            : new[] { stateSave };
        bool readsPlace = instance != null && (right.Contains('@') || SiblingDependentReferences.PlaceInBehaviorLine.IsMatch(right));
        bool readsSetValue = readsPlace ||
            states.Any(state => state?.Variables.Any(item => item.SetsValue && item.Value != null && names.Contains(item.Name)) == true);
        return new BehaviorLineUse(instance != null, isResting, readsPlace, readsSetValue, names);
    }

    private static int ApplyTo(ElementSave element, StateSave stateSave, bool includeElement, Func<InstanceSave, bool> includeInstance,
        ISet<string>? written, ICollection<string>? keptNames = null, bool skipsInherited = false,
        Func<InstanceSave?, StoredValuesToKeep?>? getStoredValuesToKeep = null)
    {
        // Tool-only references exist solely to drive the element's resting design-time
        // wireframe preview from FormsProperty values, and that resting preview is the
        // default (uncategorized) state. Materializing into a categorized state bakes a
        // category selector into a state it doesn't belong to - including the selector's
        // own category, which produces a self-referential/circular state that re-drives
        // the category back to its FormsProperty value on preview, clobbering the state's
        // authored values (issue #3055). Since the references evaluate from single-valued
        // FormsProperties, they resolve identically in every state anyway, so restricting
        // to the default state loses nothing.
        if (element.DefaultState == null || stateSave != element.DefaultState)
        {
            return 0;
        }

        // The lines write category states and visuals, never a tab's place or a SelectedIndex, so these hold for the pass.
        TabPlaces tabs = new TabPlaces(InstancePlaces.GetChainBaseFirst(element));
        int passes = 0;
        if (includeElement && element is ComponentSave component)
        {
            ApplyBehaviorsOf(component, instance: null, stateSave, written, keptNames, skipsInherited,
                storedValues: getStoredValuesToKeep?.Invoke(null));
            passes++;
        }

        foreach (InstanceSave instance in element.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is ComponentSave instanceComponent && includeInstance(instance))
            {
                ApplyBehaviorsOf(instanceComponent, instance, stateSave, written, keptNames, skipsInherited, tabs,
                    getStoredValuesToKeep?.Invoke(instance));
                passes++;
            }
        }
        return passes;
    }

    /// <summary>
    /// <see cref="Apply"/> for the instances an edit can change the lines of: the instances <paramref name="changedNames"/>
    /// name (<c>Instance.Member</c>) and the instances inside them, whose <c>FindAncestor</c> lines read them. Every
    /// other instance keeps its saved values as they are, even one whose lines would now derive something else (#8753).
    /// A change to the element's own variable can reach any instance, so it applies the whole element. Every name
    /// the lines write or remove is added to <paramref name="changedNames"/>. A name in <paramref name="keptNames"/>
    /// keeps its stored value whatever its line derives.
    /// <para>With <paramref name="skipsInherited"/>, for an element that inherits what changed, a value it already inherits
    /// is not stored, and a change to its own variable reaches only its own lines.</para>
    /// </summary>
    /// <returns>How many components' behavior lines were evaluated, so a caller can count its work.</returns>
    public static int ApplyAffectedBy(ElementSave element, StateSave stateSave, ISet<string> changedNames,
        ICollection<string>? keptNames = null, bool skipsInherited = false)
    {
        HashSet<string> touched = new HashSet<string>();
        bool elementChanged = false;
        foreach (string name in changedNames)
        {
            string? instanceName = VariableSave.GetSourceObject(name);
            if (string.IsNullOrEmpty(instanceName))
            {
                elementChanged = true;
                continue;
            }
            // A variable inside an instance (Row1.Button.IsEnabled) belongs to the instance it starts with.
            touched.Add(instanceName.Split('.')[0]);
        }

        if (!elementChanged && touched.Count == 0)
        {
            return 0;
        }

        return ApplyTo(element, stateSave, includeElement: elementChanged,
            includeInstance: instance => (elementChanged && !skipsInherited) || IsOrIsInside(instance.Name, touched, stateSave),
            written: changedNames, keptNames, skipsInherited,
            // Without skipsInherited, an instance the edit does not name is reached by the element's own value only.
            getStoredValuesToKeep: instance => instance == null || IsOrIsInside(instance.Name, touched, stateSave)
                ? null : StoredValuesToKeep.AfterChangeOf(changedNames.ToList()));
    }

    /// <summary>
    /// <see cref="Apply"/> for <paramref name="instance"/> only, such as one just added, which no edit has named yet.
    /// </summary>
    public static void ApplyToInstance(ElementSave element, InstanceSave instance, StateSave stateSave) =>
        ApplyTo(element, stateSave, includeElement: false, includeInstance: item => item == instance, written: null);

    /// <summary>
    /// <see cref="Apply"/> for the instances <paramref name="includeInstance"/> accepts, leaving the state as it is where it
    /// already gives the value and where <paramref name="storedValues"/> keeps it.
    /// </summary>
    public static void ApplyToInstances(ElementSave element, StateSave stateSave, Func<InstanceSave, bool> includeInstance,
        StoredValuesToKeep storedValues) =>
        ApplyTo(element, stateSave, includeElement: false, includeInstance, written: null, skipsInherited: true,
            getStoredValuesToKeep: _ => storedValues);

    /// <summary>Whether the instance or anything it is inside, by <c>Parent</c>, is in <paramref name="touched"/>.</summary>
    internal static bool IsOrIsInside(string instanceName, ISet<string> touched, StateSave stateSave)
    {
        HashSet<string> visited = new HashSet<string>();
        string? current = instanceName;
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            if (touched.Contains(current))
            {
                return true;
            }
            // A slot path (TabControl1.TabStripInstance) is inside the instance it starts with.
            string? parent = stateSave.GetValueRecursive($"{current}.Parent") as string;
            current = parent == null ? null : parent.Split('.')[0];
        }
        return false;
    }

    /// <summary>
    /// Applies only the lines the edit of <paramref name="changedMember"/> on <paramref name="instance"/> (null for
    /// the element itself) can change, so a drag tick costs what the one edited instance costs, not every
    /// behavior instance of the element. Same writes as <see cref="Apply"/> for that instance.
    /// </summary>
    /// <returns>How many components' behavior lines were evaluated: 0 or 1.</returns>
    public static int ApplyDrivenBy(ElementSave element, InstanceSave? instance, string changedMember, StateSave stateSave)
    {
        if (element.DefaultState == null || stateSave != element.DefaultState ||
            GetUnderlyingMembersDrivenBy(element, instance, changedMember).Count == 0)
        {
            return 0;
        }

        ComponentSave? component = instance != null
            ? ObjectFinder.Self.GetElementSave(instance) as ComponentSave
            : element as ComponentSave;
        if (component == null)
        {
            return 0;
        }
        ApplyBehaviorsOf(component, instance, stateSave, written: null);
        return 1;
    }

    /// <summary>
    /// What each Forms control instance's behavior derives from the Forms values the author set on it
    /// (<c>Play.ButtonCategoryState</c> from <c>Play.IsEnabled</c>, a ProgressBar's fill width from its Value).
    /// An instance's authored Forms values win over visual state values, so the canvas applies these after the
    /// selected state (#6860). They also cover a derived value the saved data lacks, such as a project saved
    /// before its behavior declared the line (#8735). They are evaluated against the default state with
    /// <paramref name="selectedState"/> on top, so the project data is not touched. The element's own derived
    /// values are not included: viewed on its own, the clicked state wins (#6851).
    /// </summary>
    public static StateSave GetInstanceFormsDerivedValues(ElementSave element, StateSave? selectedState, FormsSetterStates? setterStates = null)
    {
        StateSave toReassert = new StateSave { Name = "FormsDerived", ParentContainer = element };
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return toReassert;
        }

        StateSave effective = MergeSelectedOverDefault(element, defaultState, selectedState);
        ValuesInEffect values = new ValuesInEffect(effective, defaultState.Variables, Array.Empty<VariableSave>(),
            selectedState == null || selectedState == defaultState ? Array.Empty<VariableSave>() : selectedState.Variables);
        TabPlaces tabs = GetTabPlaces(element, selectedState);
        CanvasPass pass = new CanvasPass();

        foreach (InstanceSave instance in element.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is not ComponentSave instanceComponent)
            {
                continue;
            }

            Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(instanceComponent, instance);
            foreach ((string left, string right, StateSaveCategory? category) in pass.GetLines(instanceComponent))
            {
                // Only a Forms value the author set counts: with every Forms property at its default, a state
                // that sets the category state is the author choosing that look.
                IReadOnlyList<string> readNames = ReadIdentifiers(right).Select(identifier => $"{instance.Name}.{identifier}").ToList();
                bool formsValueAuthored = readNames.Any(name => effective.Variables.Any(item => item.Name == name && item.SetsValue && item.Value != null));
                if (!formsValueAuthored)
                {
                    continue;
                }

                EvaluatedLine? line = EvaluateLine(left, right, instance, effective, fallback, tabs, pass);
                if (line != null)
                {
                    bool isStoredBySelected = selectedState != null && selectedState != defaultState &&
                        selectedState.Variables.Any(item => item.Name == line.EffectiveLeft && item.SetsValue);
                    if (setterStates != null && category != null && FormsSetterProperties.Categories.Contains(category.Name) &&
                        (!isStoredBySelected || Equals(FindSetValue(effective, line.EffectiveLeft), line.Value)))
                    {
                        // What a game makes of the property and a stored state is on the canvas already, under the instance's values.
                        continue;
                    }
                    object value = GetValueInGame(line.Value, instanceComponent, category, left, right, values, instance.Name + ".", fallback,
                        isStoredBySelected);
                    toReassert.SetValue(line.EffectiveLeft, value, instance);
                }
            }
        }

        return toReassert;
    }

    /// <summary>
    /// What the behaviors of buttons (and other Forms controls) nested inside <paramref name="element"/>'s component
    /// instances derive from a Forms value the element's instance sets through an exposed variable (#7641):
    /// <c>OptionsRow1.IsEnabled = false</c>, with OptionsRow exposing its button's IsEnabled, gives
    /// <c>OptionsRow1.ButtonInstance1.ButtonCategoryState = Disabled</c>. Follows the exposure at every level of
    /// nesting. The result is for the in-memory canvas only; it is never merged into saved data. The values are read
    /// from the element's Default state with <paramref name="selectedState"/> on top.
    /// </summary>
    public static StateSave GetValuesThroughExposedVariables(ElementSave element, StateSave? selectedState)
    {
        StateSave result = new StateSave { Name = "FormsExposed", ParentContainer = element };
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return result;
        }

        StateSave effective = MergeSelectedOverDefault(element, defaultState, selectedState);
        ValuesInEffect values = GetValuesInEffect(element, selectedState != null && selectedState != defaultState
            ? selectedState.Variables
            : Enumerable.Empty<VariableSave>());
        CanvasPass pass = new CanvasPass();

        foreach (InstanceSave instance in element.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is ComponentSave component)
            {
                CollectValuesThroughExposedVariables(effective, instance.Name, GetValuesOf(instance, values.Applied), component,
                    instance.Name, result, pass, depth: 0);
            }
        }

        return result;
    }

    /// <summary>The variables <paramref name="component"/> exposes, with their exposed names.</summary>
    private static List<VariableSave> GetExposures(ComponentSave component)
    {
        // An exposure a base component declares is visible through every component derived from it, and the
        // derived component's own declaration of the same variable wins (derived first, first name kept).
        List<VariableSave> exposures = new List<VariableSave>();
        foreach (StateSave? chainState in new[] { component.DefaultState }.Concat(ObjectFinder.Self.GetBaseElements(component).Select(item => item.DefaultState)))
        {
            foreach (VariableSave candidate in chainState?.Variables.Where(item => !string.IsNullOrEmpty(item.ExposedAsName)) ?? Enumerable.Empty<VariableSave>())
            {
                if (!exposures.Any(item => item.Name == candidate.Name))
                {
                    exposures.Add(candidate);
                }
            }
        }
        return exposures;
    }

    /// <summary>
    /// <paramref name="suppliedValues"/> holds the values the owner of <paramref name="component"/>'s instance sets, by exposed name behind <paramref name="suppliedPrefix"/>.
    /// <paramref name="setByOwner"/> holds everything the owner sets for the instance, the states it puts it in included.
    /// </summary>
    private static void CollectValuesThroughExposedVariables(StateSave suppliedValues, string suppliedPrefix, List<VariableSave> setByOwner,
        ComponentSave component, string outputPrefix, StateSave result, CanvasPass pass, int depth)
    {
        StateSave? componentDefault = component.DefaultState;
        if (componentDefault == null || depth > 16)
        {
            return;
        }

        List<VariableSave> exposures = GetExposures(component);
        ValuesInEffect componentValues = setByOwner.Count == 0 ? pass.GetValuesInEffect(component) : GetValuesInEffect(component, setByOwner);
        HashSet<string>? setByPickedStates = null;
        foreach (InstanceSave inner in component.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(inner.BaseType) is not ComponentSave innerComponent)
            {
                continue;
            }

            StateSave innerState = new StateSave { Name = "Exposed", ParentContainer = innerComponent };
            foreach (VariableSave exposure in exposures.Where(item => item.SourceObject == inner.Name))
            {
                string suppliedName = suppliedPrefix.Length == 0 ? exposure.ExposedAsName! : $"{suppliedPrefix}.{exposure.ExposedAsName}";
                VariableSave? supplied = suppliedValues.Variables.FirstOrDefault(item => item.Name == suppliedName && item.SetsValue && item.Value != null);
                if (supplied != null)
                {
                    innerState.Variables.Add(new VariableSave { Name = exposure.GetRootName(), Type = supplied.Type, Value = supplied.Value, SetsValue = true });
                }
            }

            if (innerState.Variables.Count == 0)
            {
                continue;
            }

            // A value the owner does not set comes from the component holding the control (IsChecked beside an exposed IsEnabled).
            ValuesInEffect innerValues = componentValues.GetInside(inner, innerComponent, innerState.Variables);
            setByPickedStates ??= GetNamesSetByPickedStates(component, componentValues, suppliedValues, suppliedPrefix);
            Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(innerComponent, instance: null);
            foreach ((string left, string right, StateSaveCategory? category) in pass.GetLines(innerComponent))
            {
                if (!ReadIdentifiers(right).Any(identifier => innerState.Variables.Any(item => item.Name == identifier)) ||
                    (category != null && FormsSetterProperties.Categories.Contains(category.Name)))
                {
                    continue;
                }

                // A state of the component stores this category state too. Which one a game applies last is not known, so only
                // the exposed values count.
                bool isOrderKnown = category == null || !setByPickedStates.Contains($"{inner.Name}.{left}");
                EvaluatedLine? line = EvaluateLine(left, right, instance: null, isOrderKnown ? innerValues.State : innerState, fallback, pass: pass);
                if (line != null)
                {
                    result.Variables.Add(new VariableSave
                    {
                        Name = $"{outputPrefix}.{inner.Name}.{left}",
                        Type = ResolveLeftSideType(left, instance: null, innerState) ?? "string",
                        Value = isOrderKnown
                            ? GetValueInGame(line.Value, innerComponent, category, left, right, innerValues, prefix: "", fallback,
                                isStoredBySelected: innerState.Variables.Any(item => item.Name == left))
                            : line.Value,
                        SetsValue = true
                    });
                }
            }

            CollectValuesThroughExposedVariables(innerState, "", innerValues.Applied.ToList(), innerComponent, $"{outputPrefix}.{inner.Name}", result, pass, depth + 1);
        }
    }

    /// <summary>
    /// The category state each Forms control instance in <paramref name="element"/> shows in a running game, where the
    /// control always applies one on creation (<c>ButtonCategoryState = IsEnabled ? ...</c> evaluated with the Forms
    /// defaults gives Enabled). Covers the element's own instances and the instances nested inside its component
    /// instances, at any depth. The control's Forms values, set or at their defaults, win over a category state stored in a
    /// Default state, as the control applies its own state last (#9717, #9747). A stored category state is kept, and left out
    /// of the result, when one of these holds. For a category of the last kind the result is always empty: its state goes under
    /// the instance's values, not over them.
    /// <list type="bullet">
    /// <item>a non-default <paramref name="selectedState"/> stores it, unless the same state also changes a Forms value the
    /// line reads: a game applies that state after creating the control;</item>
    /// <item>a category state of the component holding the control stores it (a Slider's for its thumb) and no Forms value
    /// the line reads is set;</item>
    /// <item>no control applies the category last: one only a property setter applies, or one of a behavior without a Forms control.</item>
    /// </list>
    /// For a tab or page, its tab control always decides; the tabs inside a tab control's own component are covered too.
    /// For the in-memory canvas only; the project data is not touched.
    /// </summary>
    public static StateSave GetFormsDefaultCategoryStates(ElementSave element, StateSave? selectedState) =>
        GetFormsDefaultCategoryStates(element, selectedState, element.Instances, isDeep: true);

    private static StateSave GetFormsDefaultCategoryStates(ElementSave element, StateSave? selectedState,
        IEnumerable<InstanceSave> instances, bool isDeep)
    {
        StateSave result = new StateSave { Name = "FormsDefaultCategories", ParentContainer = element };
        if (element.DefaultState == null)
        {
            return result;
        }

        IEnumerable<VariableSave> onTop = selectedState != null && selectedState != element.DefaultState
            ? selectedState.Variables
            : Enumerable.Empty<VariableSave>();
        CollectFormsDefaultCategoryStates(instances, GetValuesInEffect(element, onTop), GetNamesSetBy(element, onTop),
            new Lazy<ValuesInEffect>(() => GetValuesInEffect(element, Enumerable.Empty<VariableSave>())),
            GetTabPlaces(element, selectedState), outputPrefix: "", result, new CanvasPass(), depth: 0, isDeep);
        return result;
    }

    /// <summary>The tabs of <paramref name="element"/> shown on its own, its own strip included, with <paramref name="stateOnTop"/> applied.</summary>
    private static TabPlaces GetTabPlaces(ElementSave element, StateSave? stateOnTop)
    {
        StateSave? onTop = stateOnTop == element.DefaultState ? null : stateOnTop;
        return new TabPlaces(InstancePlaces.GetChainBaseFirst(element), onTop, ShownTabs.FindOwn(element, onTop));
    }

    /// <summary>
    /// The values in effect inside <paramref name="element"/>: its bases' Default states (root-most first), its own
    /// Default, the category states those values and <paramref name="onTop"/> select, then <paramref name="onTop"/>
    /// (the selected state, or what an owner sets for an instance of the element) last.
    /// </summary>
    private static ValuesInEffect GetValuesInEffect(ElementSave element, IEnumerable<VariableSave> onTop)
    {
        List<VariableSave> defaults = new List<VariableSave>();
        List<VariableSave> pickedByDefaults = new List<VariableSave>();
        StateSave inEffect = new StateSave { Name = "InEffect", ParentContainer = element };
        List<ElementSave> bases = ObjectFinder.Self.GetBaseElements(element);
        for (int i = bases.Count - 1; i >= 0; i--)
        {
            defaults.AddRange(bases[i].DefaultState?.Variables ?? Enumerable.Empty<VariableSave>());
        }
        defaults.AddRange(element.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>());
        SetValuesOn(inEffect, defaults);

        List<VariableSave> onTopList = onTop.ToList();
        if (onTopList.Count > 0 && element is ComponentSave component)
        {
            onTopList.AddRange(GetStatesPickedThroughExposures(component, onTopList));
        }
        List<VariableSave> applied = new List<VariableSave>(defaults);
        HashSet<string> setByDefaults = new HashSet<string>(defaults.Where(item => item.SetsValue && item.Value != null).Select(item => item.Name));
        foreach (StateSaveCategory category in InheritedCategories.GetCategories(element))
        {
            string selectorName = category.Name + "State";
            StateSave? own = category.States.FirstOrDefault(item => item.Name == FindSetValue(inEffect, selectorName) as string);
            List<StateSave> picked = onTopList.Where(item => item.Name == selectorName && item.SetsValue)
                .Select(item => category.States.FirstOrDefault(state => state.Name == item.Value as string)).OfType<StateSave>().ToList();
            // A game applies every state picked on the way, and a control keeps the properties a later one does not set.
            // A property the Default sets itself is set again after the state it picks.
            if (own != null)
            {
                pickedByDefaults.AddRange(own.Variables);
                applied.AddRange(own.Variables.Where(item => IsControlState(element, item) ? picked.Count == 0 : !setByDefaults.Contains(item.Name)));
            }
            for (int i = 0; i < picked.Count; i++)
            {
                applied.AddRange(picked[i].Variables.Where(item => i == picked.Count - 1 || !IsControlState(element, item)));
            }
        }
        applied.AddRange(onTopList);
        SetValuesOn(inEffect, applied);
        return new ValuesInEffect(inEffect, defaults, pickedByDefaults, onTopList) { Applied = applied };
    }

    /// <summary>Whether <paramref name="variable"/> of a state of <paramref name="element"/> stores a state a control's behavior line picks.</summary>
    private static bool IsControlState(ElementSave element, VariableSave variable) =>
        variable.SourceObject is { Length: > 0 } instanceName && variable.GetRootName().EndsWith("State", StringComparison.Ordinal) &&
        element.Instances.FirstOrDefault(item => item.Name == instanceName) is { } instance &&
        ObjectFinder.Self.GetElementSave(instance.BaseType) is ComponentSave component &&
        GetReferenceLines(component).Any(line => line.Left == variable.GetRootName());

    /// <summary>
    /// The states of components inside <paramref name="component"/> that <paramref name="supplied"/> picks by an exposed name,
    /// by the name inside it (Row1.RowModeState). A state its control picks by itself is left to the exposed-variable pass.
    /// </summary>
    private static List<VariableSave> GetStatesPickedThroughExposures(ComponentSave component, IReadOnlyList<VariableSave> supplied)
    {
        List<VariableSave> result = new List<VariableSave>();
        foreach (VariableSave exposure in GetExposures(component))
        {
            List<VariableSave> picks = supplied.Where(item => item.Name == exposure.ExposedAsName && item.SetsValue && item.Value is string).ToList();
            if (picks.Count == 0 ||
                component.Instances.FirstOrDefault(item => item.Name == exposure.SourceObject) is not { } instance ||
                ObjectFinder.Self.GetElementSave(instance.BaseType) is not ComponentSave inner)
            {
                continue;
            }

            string innerName = exposure.GetRootName();
            if (InheritedCategories.GetCategories(inner).Any(item => item.Name + "State" == innerName) &&
                !GetReferenceLines(inner).Any(line => line.Left == innerName))
            {
                result.AddRange(picks.Select(item => new VariableSave { Name = exposure.Name, Type = exposure.Type, Value = item.Value, SetsValue = true }));
            }
        }
        return result;
    }

    /// <summary>
    /// The names in <paramref name="component"/> set by its category states that its own values or the
    /// <paramref name="supplied"/> ones (behind <paramref name="suppliedPrefix"/>) select.
    /// </summary>
    private static HashSet<string> GetNamesSetByPickedStates(ComponentSave component, ValuesInEffect componentValues,
        StateSave supplied, string suppliedPrefix)
    {
        string prefix = suppliedPrefix.Length == 0 ? "" : suppliedPrefix + ".";
        HashSet<string> names = new HashSet<string>(componentValues.PickedByDefaults.Where(item => item.SetsValue && item.Value != null).Select(item => item.Name));
        foreach (StateSaveCategory category in InheritedCategories.GetCategories(component))
        {
            if (supplied.Variables.FirstOrDefault(item => item.Name == $"{prefix}{category.Name}State" && item.SetsValue)?.Value is string stateName &&
                category.States.FirstOrDefault(item => item.Name == stateName) is { } state)
            {
                names.UnionWith(state.Variables.Where(item => item.SetsValue && item.Value != null).Select(item => item.Name));
            }
        }
        return names;
    }

    /// <summary>The names <paramref name="variables"/> set in <paramref name="element"/>, with those set by the category states they select.</summary>
    private static HashSet<string> GetNamesSetBy(ElementSave element, IEnumerable<VariableSave> variables)
    {
        StateSave set = new StateSave { Name = "Set", ParentContainer = element };
        SetValuesOn(set, variables);
        HashSet<string> names = new HashSet<string>(set.Variables.Select(item => item.Name));
        foreach (StateSaveCategory category in InheritedCategories.GetCategories(element))
        {
            object? selected = set.Variables.FirstOrDefault(item => item.Name == category.Name + "State")?.Value;
            if (selected is string stateName && category.States.FirstOrDefault(item => item.Name == stateName) is { } categoryState)
            {
                names.UnionWith(categoryState.Variables.Where(item => item.SetsValue && item.Value != null).Select(item => item.Name));
            }
        }
        return names;
    }

    /// <summary>What <paramref name="ownerVariables"/> hold for <paramref name="instance"/>, by the names inside it.</summary>
    private static List<VariableSave> GetValuesOf(InstanceSave instance, IEnumerable<VariableSave> ownerVariables)
    {
        string prefix = instance.Name + ".";
        return ownerVariables
            .Where(item => item.Name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(item =>
            {
                VariableSave inner = item.Clone();
                inner.Name = item.Name.Substring(prefix.Length);
                return inner;
            }).ToList();
    }

    /// <summary>Copies each variable of <paramref name="variables"/> that sets a value onto <paramref name="target"/>, replacing one of the same name.</summary>
    private static void SetValuesOn(StateSave target, IEnumerable<VariableSave>? variables)
    {
        List<VariableSave> setting = (variables ?? Enumerable.Empty<VariableSave>())
            .Where(item => item.SetsValue && item.Value != null).ToList();
        // The last one of a name wins, so the names are taken from the end.
        HashSet<string> names = new HashSet<string>();
        List<VariableSave> added = Enumerable.Reverse(setting).Where(item => names.Add(item.Name)).Select(item => item.Clone()).ToList();
        added.Reverse();
        target.Variables.RemoveAll(item => names.Contains(item.Name));
        target.Variables.AddRange(added);
    }

    /// <summary>A copy of <paramref name="defaultState"/> with <paramref name="selectedState"/> (when it is another state) merged on top.</summary>
    private static StateSave MergeSelectedOverDefault(ElementSave element, StateSave defaultState, StateSave? selectedState)
    {
        StateSave effective = defaultState.Clone();
        effective.ParentContainer = element;
        if (selectedState != null && selectedState != defaultState)
        {
            effective.MergeIntoThis(selectedState);
        }
        return effective;
    }

    /// <param name="instances">The instances to visit, all of one owner.</param>
    /// <param name="ownerValues">Every value in effect inside the owner (<see cref="GetValuesInEffect"/>).</param>
    /// <param name="setBySelectedState">The names in <paramref name="ownerValues"/> that a selected non-default state sets.</param>
    /// <param name="valuesBefore">The values in effect inside the owner without the selected state.</param>
    /// <param name="tabs">Where the owner's tabs are.</param>
    /// <param name="outputPrefix">The owner's instance path from the top element, ending in a dot; empty for the top element.</param>
    /// <param name="result">Gets one value per instance category-state line.</param>
    /// <param name="pass">What this walk already worked out for each component.</param>
    /// <param name="depth">How deep the owner is nested; the walk stops past 16 so a component containing itself ends.</param>
    /// <param name="isDeep">Whether to visit the instances inside those too.</param>
    private static void CollectFormsDefaultCategoryStates(IEnumerable<InstanceSave> instances, ValuesInEffect ownerValues,
        HashSet<string> setBySelectedState, Lazy<ValuesInEffect> valuesBefore, TabPlaces tabs, string outputPrefix, StateSave result,
        CanvasPass pass, int depth, bool isDeep)
    {
        if (depth > 16)
        {
            return;
        }

        StateSave ownerState = ownerValues.State;
        foreach (InstanceSave instance in instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance.BaseType) is not ComponentSave component)
            {
                continue;
            }

            string instancePath = outputPrefix + instance.Name;
            StateSave? componentDefault = component.DefaultState;
            if (componentDefault != null)
            {
                Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance);
                foreach ((string left, string right, StateSaveCategory? category) in pass.GetLines(component))
                {
                    if (category == null || category.States.Count == 0 || !IsAppliedAfterStoredValues(component, left, category))
                    {
                        continue;
                    }

                    string outputName = $"{instancePath}.{left}";
                    string ownerName = $"{instance.Name}.{left}";
                    // The stored state of a tab is the one of the default state, saved by an older version perhaps.
                    object? stored = ownerState.Variables.FirstOrDefault(item => item.Name == ownerName)?.Value;
                    bool isSetBySelected = setBySelectedState.Contains(ownerName);
                    object? pickedByOwner = null;
                    if (ownerValues.IsStoredByExposedPick(ownerName))
                    {
                        isSetBySelected = isSetBySelected && category.Name != CategoryAppliedOnEachLayout;
                        if (!isSetBySelected && !ownerValues.IsStoredWithoutPick(ownerName))
                        {
                            // Picked through more than one component: the control's own state comes last.
                            pickedByOwner = stored;
                            stored = null;
                        }
                    }
                    if ((stored != null || isSetBySelected) && AncestorFinder.ReplaceTabIndexes(right, instance, tabs) != null)
                    {
                        stored = null;
                        isSetBySelected = false;
                    }
                    bool isReplacedBySelected = isSetBySelected &&
                        ReadIdentifiers(right).Any(name => setBySelectedState.Contains($"{instance.Name}.{name}") &&
                            ownerValues.IsSetBesideStored(ownerName, $"{instance.Name}.{name}") &&
                            IsChanged(name, component, instance.Name + ".", valuesBefore.Value, ownerValues, fallback));
                    if ((isSetBySelected && !isReplacedBySelected) ||
                        (!isSetBySelected && stored != null && !ReplacesStoredState(component, left, right, category, ownerValues, instance.Name + ".")))
                    {
                        continue;
                    }

                    if (EvaluateLine(left, right, instance, ownerState, fallback, tabs, pass)?.Value is string stateName)
                    {
                        if (stored != null && !isReplacedBySelected && stateName == GetDeclaredDefault(component, right) as string &&
                            ReadIdentifiers(right).Any(name => ownerValues.IsUncertain($"{instance.Name}.{name}")))
                        {
                            continue;
                        }
                        stateName = GetStateInGame(category, stateName, component, right, ownerValues, instance.Name + ".", fallback, stored ?? pickedByOwner);
                        result.Variables.Add(new VariableSave
                        {
                            Name = outputName,
                            Type = ResolveLeftSideType(left, instance: null, componentDefault) ?? "string",
                            Value = stateName,
                            SetsValue = true
                        });
                    }
                }

                if (!isDeep)
                {
                    continue;
                }

                // What the owner sets for this instance (Row1.RowModeState, Row1.Play.IsEnabled) applies inside it.
                string ownerPrefix = instance.Name + ".";
                List<VariableSave> setByOwner = GetValuesOf(instance, ownerValues.Applied);
                HashSet<string> setThroughExposures = ownerValues.GetNamesSetThroughExposures(instance);
                StateSave onTop = new StateSave { Name = "SetByOwner", ParentContainer = component, Variables = GetValuesOf(instance, ownerState.Variables) };
                TabPlaces tabsInside = new TabPlaces(InstancePlaces.GetChainBaseFirst(component), onTop,
                    ShownTabs.IsTabControl(component) ? tabs.GetTabControl(instance.Name) : null, (tabs, instance.Name));
                HashSet<string> setInsideBySelectedState = GetNamesSetBy(component,
                    setByOwner.Where(item => setBySelectedState.Contains(ownerPrefix + item.Name)));
                if (setInsideBySelectedState.Count > 0)
                {
                    setInsideBySelectedState.UnionWith(GetExposures(component)
                        .Where(item => setInsideBySelectedState.Contains(item.ExposedAsName!) && item.GetRootName() != CategoryAppliedOnEachLayout + "State")
                        .Select(item => item.Name).ToList());
                }
                ValuesInEffect valuesInside = GetValuesInside(component, setByOwner, setThroughExposures, pass);
                Lazy<ValuesInEffect> valuesInsideBefore = new Lazy<ValuesInEffect>(() => GetValuesInside(component,
                    GetValuesOf(instance, valuesBefore.Value.Applied), valuesBefore.Value.GetNamesSetThroughExposures(instance), pass));
                CollectFormsDefaultCategoryStates(component.Instances, valuesInside, setInsideBySelectedState, valuesInsideBefore,
                    tabsInside, instancePath + ".", result, pass, depth + 1, isDeep);
            }
        }
    }

    private static ValuesInEffect GetValuesInside(ComponentSave component, List<VariableSave> setByOwner, HashSet<string> setThroughExposures,
        CanvasPass pass) =>
        setByOwner.Count == 0 && setThroughExposures.Count == 0
            ? pass.GetValuesInEffect(component)
            : GetValuesInEffect(component, setByOwner) with { SetThroughExposures = setThroughExposures };

    /// <summary>
    /// Whether <paramref name="property"/> of a control has another value in <paramref name="after"/> than in
    /// <paramref name="before"/>. A game's setter does nothing for the value the control already has.
    /// </summary>
    private static bool IsChanged(string property, ComponentSave component, string prefix, ValuesInEffect before, ValuesInEffect after,
        Func<string, object?> fallback)
    {
        object? GetValue(ValuesInEffect values) => FindSetValue(values.State, prefix + property) ?? GetValueOnComponent(component, property) ?? fallback(property);
        return GetValue(before)?.ToString() != GetValue(after)?.ToString();
    }

    /// <summary>Whether a game's control applies <paramref name="category"/> after an instance's stored values.</summary>
    private static bool IsAppliedAfterStoredValues(ComponentSave component, string left, StateSaveCategory category) =>
        !FormsSetterProperties.Categories.Contains(category.Name) && IsAppliedByControl(component, left);

    /// <summary>
    /// Whether a game's control applies the category state <paramref name="left"/> names. False for a line of a behavior no
    /// Forms control stands behind (TreeViewBehavior): nothing applies that category.
    /// </summary>
    private static bool IsAppliedByControl(ComponentSave component, string left) =>
        FormsBehaviorChain.GetBehaviors(component).Any(behavior => StandardFormsBehaviorNames.All.Contains(behavior.Name) &&
            GetReferenceLines(behavior).Any(line => line.Left == left));

    /// <summary>
    /// Whether a game's control replaces the category state stored for an instance of <paramref name="component"/> as it applies
    /// its own state last. A state a component's category state stores for a control inside it (a Slider's for its thumb) stays
    /// when no Forms property the line reads is set. A category only a setter applies is up to <see cref="FormsSetterStates"/>.
    /// What the owner sets for the instance is in <paramref name="ownerValues"/>, with names starting with <paramref name="prefix"/>.
    /// </summary>
    private static bool ReplacesStoredState(ComponentSave component, string left, string right,
        StateSaveCategory category, ValuesInEffect ownerValues, string prefix)
    {
        return IsAppliedAfterStoredValues(component, left, category) && ReadIdentifiers(right).Any(name =>
            ownerValues.State.Variables.Any(item => item.Name == prefix + name && item.Value != null) ||
            GetValueOnComponent(component, name) != null || ownerValues.IsStoredDirectly(prefix + left));
    }

    /// <summary>
    /// Whether a new control applies the state its properties pick. A Slider's visual starts out horizontal, so a Slider applies
    /// only a vertical state (Slider.ReactToVisualChanged) and a size set on the component shows.
    /// </summary>
    internal static bool IsAppliedToNewControl(ComponentSave component, string left, object? value) =>
        value as string != "Horizontal" || left != "OrientationCategoryState" ||
        !FormsBehaviorChain.GetBehaviors(component).Any(item => item.Name == StandardFormsBehaviorNames.SliderBehaviorName);

    /// <summary>
    /// The lines of <paramref name="component"/> that pick a state only a property setter applies, and the ones for what the
    /// control places itself after that state (<see cref="IsValueBesideNull"/>).
    /// </summary>
    internal static IReadOnlyList<SetterLine> GetSetterLines(ComponentSave component)
    {
        List<SetterLine> lines = new List<SetterLine>();
        foreach ((string left, string right) in component.DefaultState == null ? Enumerable.Empty<(string, string)>() : GetReferenceLines(component))
        {
            StateSaveCategory? category = GetCategoryWrittenBy(component, left);
            if (category == null ? IsValueBesideNull(right) : FormsSetterProperties.Categories.Contains(category.Name))
            {
                Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance: null);
                lines.Add(new SetterLine(component, left, right, category,
                    ReadIdentifiers(right).ToDictionary(name => name, name => GetValueOnComponent(component, name) ?? fallback(name))));
            }
        }
        return lines;
    }

    /// <summary>
    /// The state the setters give with <paramref name="properties"/>, or null when the category lacks it. For a line without a
    /// category, its value.
    /// </summary>
    internal static object? GetSetterValue(SetterLine line, IReadOnlyDictionary<string, object?> properties)
    {
        StateSave state = new StateSave { Name = "Properties", ParentContainer = line.Component };
        state.Variables.AddRange(properties.Where(item => item.Value != null)
            .Select(item => new VariableSave { Name = item.Key, Value = item.Value, SetsValue = true }));
        Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(line.Component, instance: null);
        object? value = EvaluateLine(line.Left, line.Right, instance: null, state, fallback)?.Value;
        if (line.Category == null)
        {
            return value;
        }
        if (value is not string stateName || !HasState(line.Category, stateName))
        {
            return null;
        }
        ValuesInEffect values = new ValuesInEffect(state, state.Variables, Array.Empty<VariableSave>(), Array.Empty<VariableSave>());
        return GetStateInGame(line.Category, stateName, line.Component, line.Right, values, prefix: "", fallback, stored: null);
    }

    /// <summary>The component's own value of what <paramref name="line"/> sets, or null when a state the setters apply sets it.</summary>
    internal static object? GetOwnValue(SetterLine line)
    {
        bool isSetByState = InheritedCategories.GetCategories(line.Component).Any(category =>
            FormsSetterProperties.Categories.Contains(category.Name) &&
            category.States.Any(item => FindSetValue(item, line.Left) != null));
        return isSetByState ? null : line.Component.DefaultState!.GetValueRecursive(line.Left);
    }

    /// <summary>
    /// The properties that change what <paramref name="line"/> gives. While a line without a category gives null, those are
    /// the ones in its condition.
    /// </summary>
    internal static IEnumerable<string> GetPropertiesInUse(SetterLine line, bool givesValue) =>
        line.Category != null || givesValue ? line.Properties.Keys : line.Properties.Keys.Except(ReadIdentifiersOfValue(line.Right));

    /// <summary>A line of <see cref="GetSetterLines"/>, with the properties it reads as the component sets them.</summary>
    internal sealed record SetterLine(ComponentSave Component, string Left, string Right, StateSaveCategory? Category,
        IReadOnlyDictionary<string, object?> Properties);

    /// <summary>The value <paramref name="component"/> or the nearest of its bases sets for <paramref name="name"/>, or null.</summary>
    private static object? GetValueOnComponent(ComponentSave component, string name) =>
        new ElementSave[] { component }.Concat(ObjectFinder.Self.GetBaseElements(component))
            .Select(element => element.DefaultState?.Variables.FirstOrDefault(item => item.Name == name && item.SetsValue)?.Value)
            .FirstOrDefault(value => value != null);

    /// <summary>
    /// <paramref name="value"/>, or what <see cref="GetStateInGame"/> gives when the line picks a state of <paramref name="category"/>.
    /// What the owner sets for the control is in <paramref name="values"/>, with names starting with <paramref name="prefix"/>.
    /// </summary>
    private static object GetValueInGame(object value, ComponentSave component, StateSaveCategory? category, string left, string right,
        ValuesInEffect values, string prefix, Func<string, object?> fallback, bool isStoredBySelected)
    {
        if (value is not string stateName || category == null)
        {
            return value;
        }

        object? stored = values.State.Variables.FirstOrDefault(item => item.Name == prefix + left && item.SetsValue)?.Value;
        // The stored state is the one the line gives, and a game leaves it.
        if (stored is string storedName && storedName == stateName &&
            (isStoredBySelected || !ReplacesStoredState(component, left, right, category, values, prefix)))
        {
            return value;
        }
        return GetStateInGame(category, stateName, component, right, values, prefix, fallback, stored);
    }

    /// <summary>
    /// The state a game's control shows where a behavior line gives <paramref name="stateName"/>, with
    /// <paramref name="stored"/> the category state stored for it. The saved value stays what the line
    /// gives, or nothing for a state the category lacks.
    /// </summary>
    private static string GetStateInGame(StateSaveCategory category, string stateName, ComponentSave component, string right,
        ValuesInEffect values, string prefix, Func<string, object?> fallback, object? stored)
    {
        // TextBoxBase picks it for AcceptsReturn alone, when the visual has the state.
        const string multiNoWrap = "MultiNoWrap";
        if (category.Name == "LineModeCategory" && stateName == "Multi" && HasState(category, multiNoWrap))
        {
            const string property = "TextWrapping";
            object? wrapping = values.State.Variables.FirstOrDefault(item => item.Name == prefix + property && item.SetsValue)?.Value
                ?? GetValueOnComponent(component, property)
                ?? fallback(property);
            return wrapping?.ToString() == "Wrap" || values.IsSetTwiceByDefaults(prefix + property) ? stateName : multiNoWrap;
        }

        if (HasState(category, stateName))
        {
            return stateName;
        }

        // A state the category lacks changes nothing: the stored one stays, or the one of the control's default values.
        return stored is string storedName && HasState(category, storedName)
            ? storedName
            : GetDeclaredDefault(component, right) as string ?? stateName;
    }

    private static bool HasState(StateSaveCategory category, string name) => category.States.Any(item => item.Name == name);

    /// <summary>What <paramref name="right"/> gives with every Forms property at the default its behavior declares, ignoring what the component sets.</summary>
    private static object? GetDeclaredDefault(ComponentSave component, string right) =>
        EvaluatedSyntax.FromSyntaxNodeUsingDefaultsOnly(EvaluatedSyntax.ParseRightSide(right),
            FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance: null))?.Value;

    /// <summary>The category whose state variable <paramref name="left"/> names, or null when it names none.</summary>
    private static StateSaveCategory? GetCategoryWrittenBy(ComponentSave component, string left) =>
        InheritedCategories.GetCategories(component).FirstOrDefault(category => category.Name + "State" == left);

    /// <summary>
    /// The category states a running game has applied on top of <paramref name="element"/>'s Default values:
    /// each category-state reference line of its behaviors (<c>ButtonCategoryState = IsEnabled ? ...</c>)
    /// evaluated against the Default state, with unset Forms values at their declared defaults. The
    /// canvas layers these on a Default selection (#6857); the project data is not touched. A category no Forms
    /// control applies is left out.
    /// </summary>
    public static IReadOnlyList<StateSave> GetActiveCategoryStates(ElementSave element) =>
        GetActiveCategories(element).Select(item => item.State).ToList();

    /// <summary>
    /// For each variable a forced category state sets over the values of <paramref name="selectedState"/> in a game,
    /// the category that sets it, keyed by the variable's name in <paramref name="element"/> (<c>Ring.Visible</c>,
    /// or <c>ButtonInstance.FocusVisible</c> for an instance's exposed variable; <c>FocusVisible</c> for the element's own).
    /// These are the states the canvas layers on top: <see cref="GetActiveCategoryStates"/> on a Default selection, and the state
    /// <see cref="GetFormsDefaultCategoryStates"/> picks for each Forms control instance, without the ones a game applies
    /// before the values, or never. A value set in <paramref name="selectedState"/> for one of these names never shows.
    /// </summary>
    /// <param name="element">The edited element.</param>
    /// <param name="selectedState">The edited state; null for Default.</param>
    /// <param name="instance">The only instance to look up, or null for the element's own variables. A state forced on
    /// <paramref name="element"/> counts for both.</param>
    public static IReadOnlyDictionary<string, StateSaveCategory> GetVariablesSetByForcedCategories(ElementSave element, StateSave? selectedState,
        InstanceSave? instance)
    {
        Dictionary<string, StateSaveCategory> result = new Dictionary<string, StateSaveCategory>();
        if (element.DefaultState == null)
        {
            return result;
        }

        if (selectedState == null || selectedState == element.DefaultState)
        {
            foreach ((StateSaveCategory category, StateSave state) in GetActiveCategories(element))
            {
                foreach (VariableSave variable in state.Variables.Where(item => item.SetsValue))
                {
                    result.TryAdd(variable.Name, category);
                }
            }
        }

        // The exposed names count in Default only: a state applied after the control picked its own shows its value.
        bool isDefault = selectedState == null || selectedState == element.DefaultState;
        List<VariableSave> exposures = isDefault && instance == null ? ExposedVariableLookup.GetExposures(element) : new List<VariableSave>();
        foreach (VariableSave exposure in exposures)
        {
            if (result.TryGetValue(exposure.Name, out StateSaveCategory? category))
            {
                result.TryAdd(exposure.ExposedAsName!, category);
            }
        }

        InstanceSave[] instances = instance != null
            ? new[] { instance }
            : element.Instances.Where(item => exposures.Any(exposure => exposure.SourceObject == item.Name)).ToArray();
        foreach (InstanceSave item in instances)
        {
            if (ObjectFinder.Self.GetElementSave(item) is not ComponentSave component || component.DefaultState == null)
            {
                continue;
            }
            bool exposesInnerInstances = isDefault && ExposedVariableLookup.GetExposures(component)
                .Any(exposure => component.GetInstance(exposure.SourceObject!) is { } inner && ObjectFinder.Self.GetElementSave(inner) is ComponentSave);
            if (exposesInnerInstances || GetReferenceLines(component).Any())
            {
                AddVariablesSetInside(element, instance, item, selectedState, exposesInnerInstances, result);
            }
        }

        return result;
    }

    // The variables of element's rows that the states picked for the control behind item set, and with isDeep the controls inside it.
    private static void AddVariablesSetInside(ElementSave element, InstanceSave? selectedInstance, InstanceSave item, StateSave? selectedState,
        bool isDeep, Dictionary<string, StateSaveCategory> result)
    {
        foreach (VariableSave picked in GetFormsDefaultCategoryStates(element, selectedState, new[] { item }, isDeep).Variables)
        {
            // Such as One.Inner.ButtonCategoryState. The containers are the elements holding One and Inner.
            string[] path = picked.Name.Split('.');
            List<ElementSave> containers = new List<ElementSave> { element };
            foreach (string name in path.SkipLast(1))
            {
                if (containers.Last().GetInstance(name) is { } inner && ObjectFinder.Self.GetElementSave(inner) is { } type)
                {
                    containers.Add(type);
                }
            }
            if (containers.Count != path.Length || containers.Last() is not ComponentSave component || picked.Value is not string stateName ||
                GetCategoryWrittenBy(component, path.Last()) is not { } category ||
                category.States.FirstOrDefault(state => state.Name == stateName) is not { } pickedState)
            {
                continue;
            }

            foreach (VariableSave variable in pickedState.Variables.Where(variable => variable.SetsValue))
            {
                // A row shows the component's own variables and the ones it exposes, at every level.
                string? shownName = GetShownName(component, variable.Name);
                for (int i = path.Length - 2; i > 0 && shownName != null; i--)
                {
                    shownName = GetShownName(containers[i], $"{path[i]}.{shownName}");
                }
                if (shownName != null && selectedInstance == null)
                {
                    shownName = GetShownName(element, $"{path[0]}.{shownName}");
                }
                if (shownName != null)
                {
                    result.TryAdd(selectedInstance == null ? shownName : $"{selectedInstance.Name}.{shownName}", category);
                }
            }
        }
    }

    // The name an instance of element shows variableName by, or null when it doesn't.
    private static string? GetShownName(ElementSave element, string variableName) =>
        variableName.Contains('.')
            ? ExposedVariableLookup.GetExposures(element).FirstOrDefault(item => item.Name == variableName)?.ExposedAsName
            : variableName;

    private static List<(StateSaveCategory Category, StateSave State)> GetActiveCategories(ElementSave element)
    {
        List<(StateSaveCategory Category, StateSave State)> active = new List<(StateSaveCategory, StateSave)>();
        StateSave? defaultState = element.DefaultState;
        if (element is not ComponentSave component || defaultState == null)
        {
            return active;
        }

        // A value the Forms control assigns (a reference line that is not a category state) belongs to
        // Default, so a category state does not override it, whether it sets it by value or by a reference row (#6908).
        HashSet<string> formsAssigned = new HashSet<string>();
        // What the control places after its state is not stored in Default, so the state carries it.
        Dictionary<string, object> placed = new Dictionary<string, object>();
        Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance: null);
        ValuesInEffect values = new ValuesInEffect(defaultState, defaultState.Variables,
            Array.Empty<VariableSave>(), Array.Empty<VariableSave>());
        foreach ((string left, string right) in GetReferenceLines(component))
        {
            StateSaveCategory? category = GetCategoryWrittenBy(component, left);
            if (category == null || category.States.Count == 0)
            {
                formsAssigned.Add(left);
                if (IsValueBesideNull(right) && EvaluateLine(left, right, instance: null, defaultState, fallback) is { } line)
                {
                    placed[left] = line.Value;
                }
                continue;
            }

            if (IsAppliedByControl(component, left) &&
                EvaluateLine(left, right, instance: null, defaultState, fallback)?.Value is string stateName &&
                GetStateInGame(category, stateName, component, right, values, prefix: "", fallback, stored: null) is { } shownName &&
                IsAppliedToNewControl(component, left, shownName) &&
                category.States.FirstOrDefault(item => item.Name == shownName) is { } state)
            {
                active.Add((category, state));
            }
        }

        for (int i = 0; i < active.Count; i++)
        {
            StateSave withoutFormsValues = active[i].State.Clone();
            withoutFormsValues.ParentContainer = element;
            SelectedStateReferenceMerger.RemoveSettersOf(withoutFormsValues, formsAssigned);
            foreach ((string left, object value) in placed.Where(item => FindSetValue(active[i].State, item.Key) != null))
            {
                withoutFormsValues.SetValue(left, value);
            }
            active[i] = (active[i].Category, withoutFormsValues);
        }

        return active;
    }

    /// <summary>
    /// Returns the underlying (visual) variable names that the relevant element's behavior
    /// <see cref="BehaviorSave.ToolOnlyVariableReferences"/> drive from <paramref name="changedMember"/> -
    /// i.e. the left-hand sides of reference lines whose right-hand side reads
    /// <paramref name="changedMember"/>. For a StackPanel, "Spacing" yields ["StackSpacing"] (from
    /// <c>StackSpacing = Spacing</c>) and "Orientation" yields ["ChildrenLayout"] (from
    /// <c>ChildrenLayout = Orientation == ...</c>).
    ///
    /// Forms-promotion aliases (Spacing, Orientation) are not themselves visual properties, so the
    /// wireframe preview cannot push them onto a live <c>GraphicalUiElement</c>. This lets the editor
    /// resolve the underlying visual variable(s) - which the state-level <see cref="Apply"/> has already
    /// materialized - so scrubbing an alias updates the preview incrementally instead of forcing a full
    /// rebuild (issue #3191). Returns an empty list when the changed member drives no reference.
    /// </summary>
    /// <param name="element">The element being edited (the container of <paramref name="instance"/>, or
    /// the behavior-carrying component itself when <paramref name="instance"/> is null).</param>
    /// <param name="instance">The instance whose variable changed, or null for an element-level edit.</param>
    /// <param name="changedMember">The unqualified name of the variable that changed (e.g. "Spacing").</param>
    public static IReadOnlyList<string> GetUnderlyingMembersDrivenBy(ElementSave element, InstanceSave? instance, string changedMember)
    {
        if (string.IsNullOrEmpty(changedMember))
        {
            return Array.Empty<string>();
        }

        ComponentSave? component = instance != null
            ? ObjectFinder.Self.GetElementSave(instance) as ComponentSave
            : element as ComponentSave;

        if (component == null)
        {
            return Array.Empty<string>();
        }

        List<string>? driven = null;

        foreach ((string left, string right) in GetReferenceLines(component))
        {
            if (!RightSideReadsIdentifier(right, changedMember))
            {
                continue;
            }

            driven ??= new List<string>();
            if (!driven.Contains(left))
            {
                driven.Add(left);
            }
        }

        if (driven == null)
        {
            return Array.Empty<string>();
        }

        return driven;
    }

    /// <summary>
    /// Returns true if <paramref name="right"/> (the right-hand side of a reference assignment) reads
    /// <paramref name="identifier"/> as a bare identifier. Parsed with Roslyn so an identifier that only
    /// appears inside a string literal (e.g. <c>Foo == "Spacing"</c>) does not count as a read.
    /// </summary>
    private static bool RightSideReadsIdentifier(string right, string identifier) =>
        right.Contains(identifier, StringComparison.Ordinal) && ReadIdentifiers(right).Contains(identifier);

    /// <summary>
    /// The bare identifiers <paramref name="right"/> reads, each once, parsed with Roslyn so a name that only appears
    /// inside a string literal (e.g. <c>Foo == "Spacing"</c>) does not count as a read.
    /// </summary>
    private static IReadOnlyList<string> ReadIdentifiers(string right) =>
        IdentifiersByLine.GetOrAdd(right, line => EvaluatedSyntax.ParseRightSide(line).DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Where(id => !EvaluatedSyntax.IsFunctionName(id))
            .Select(id => id.Identifier.ValueText)
            .Distinct()
            .ToList());

    /// <summary>
    /// The left and right side of every active line of every linked behavior's
    /// <see cref="BehaviorSave.ToolOnlyVariableReferences"/> (blank, commented and assignment-less lines skipped).
    /// </summary>
    private static IEnumerable<(string Left, string Right)> GetReferenceLines(ComponentSave component)
    {
        // A component derived from a Forms control behaves as that control, so the base chain's behaviors count.
        foreach (BehaviorSave behavior in FormsBehaviorChain.GetBehaviors(component))
        {
            foreach ((string left, string right) in GetReferenceLines(behavior))
            {
                yield return (left, right);
            }
        }
    }

    private static IEnumerable<(string Left, string Right)> GetReferenceLines(BehaviorSave behavior)
    {
        foreach (string referenceLine in behavior.ToolOnlyVariableReferences)
        {
            if (string.IsNullOrWhiteSpace(referenceLine) || referenceLine.TrimStart().StartsWith("//"))
            {
                continue;
            }

            int equalsIndex = referenceLine.IndexOf('=');
            if (equalsIndex < 0)
            {
                continue;
            }

            string left = referenceLine.Substring(0, equalsIndex).Trim();
            if (left.Length > 0)
            {
                yield return (left, referenceLine.Substring(equalsIndex + 1).Trim());
            }
        }
    }

    /// <summary>True when the right side of a behavior line of any instance in <paramref name="element"/> matches <paramref name="pattern"/>.</summary>
    public static bool AnyInstanceLineMatches(ElementSave element, System.Text.RegularExpressions.Regex pattern) =>
        element.Instances.Any(instance => HasLineMatching(instance, pattern));

    /// <summary>
    /// <see cref="Apply"/> for the instances with a behavior line whose right side matches <paramref name="pattern"/>
    /// and that <paramref name="includeInstance"/> accepts (null for all).
    /// </summary>
    /// <param name="element">The element whose instances' lines apply.</param>
    /// <param name="stateSave">The state the lines read from and write into.</param>
    /// <param name="pattern">What a right side has to contain.</param>
    /// <param name="includeInstance">Limits the instances; null for all.</param>
    /// <param name="skipsInherited">Whether the state is left as it is where it already gives the value: stored, inherited or resting.</param>
    public static void ApplyToInstancesWithLineMatching(ElementSave element, StateSave stateSave,
        System.Text.RegularExpressions.Regex pattern, Func<InstanceSave, bool>? includeInstance, bool skipsInherited = false) =>
        ApplyTo(element, stateSave, includeElement: false,
            includeInstance: instance => includeInstance?.Invoke(instance) != false && HasLineMatching(instance, pattern),
            written: null, skipsInherited: skipsInherited);

    /// <summary>
    /// Removes what the <c>FindAncestor</c> lines of <paramref name="instance"/> wrote when it has no such ancestor
    /// any more. Such a line derives nothing, so the value of the old place (a tab's <c>Selected</c>, a page's
    /// hidden <c>Unselected</c>) would stay with no way to change it.
    /// </summary>
    public static void RemoveValuesWithoutAncestor(InstanceSave instance, StateSave stateSave)
    {
        if (ObjectFinder.Self.GetElementSave(instance) is ComponentSave component)
        {
            foreach ((string left, string right) in GetReferenceLines(component))
            {
                if (AncestorFinder.Resolve(right, instance, stateSave) == null)
                {
                    RemoveValue(stateSave, $"{instance.Name}.{left}");
                }
            }
        }
    }

    /// <summary>The (unqualified) variables that the lines of <paramref name="instance"/> matching <paramref name="pattern"/> write.</summary>
    public static ISet<string> GetVariableNamesWrittenByLinesMatching(InstanceSave instance, System.Text.RegularExpressions.Regex pattern) =>
        ObjectFinder.Self.GetElementSave(instance) is ComponentSave component
            ? new HashSet<string>(GetReferenceLines(component).Where(line => pattern.IsMatch(line.Right)).Select(line => line.Left))
            : new HashSet<string>();

    /// <summary>Removes the value of <paramref name="name"/> from <paramref name="stateSave"/>; an exposed variable's entry stays, without a value.</summary>
    /// <returns>Whether there was a value.</returns>
    public static bool RemoveValue(StateSave stateSave, string name)
    {
        VariableSave? stored = stateSave.Variables.FirstOrDefault(variable => variable.Name == name);
        if (stored == null)
        {
            return false;
        }
        if (string.IsNullOrEmpty(stored.ExposedAsName))
        {
            stateSave.Variables.Remove(stored);
            return true;
        }
        // The entry also holds the exposure, so only its value goes.
        bool hadValue = stored.SetsValue || stored.Value != null;
        stored.Value = null;
        stored.SetsValue = false;
        return hadValue;
    }

    /// <summary>Whether a line of any behavior in the project reads <paramref name="name"/> on its right side.</summary>
    internal static bool IsReadByAnyLine(string name) =>
        ObjectFinder.Self.GumProjectSave?.Behaviors.Any(behavior =>
            GetReferenceLines(behavior).Any(line => RightSideReadsIdentifier(line.Right, name))) == true;

    /// <summary>
    /// Whether the default state of <paramref name="element"/> stores a value that a line of <paramref name="instance"/> reads
    /// or writes. Without one, the instance shows what its component gives.
    /// </summary>
    internal static bool StoresValueOfALine(ElementSave element, InstanceSave instance)
    {
        string prefix = instance.Name + ".";
        List<string> stored = element.DefaultState?.Variables
            .Where(item => item.Value != null && item.Name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(item => item.Name.Substring(prefix.Length)).ToList() ?? new List<string>();
        return stored.Count > 0 && ObjectFinder.Self.GetElementSave(instance) is ComponentSave component &&
            GetReferenceLines(component).Any(line => stored.Any(name => name == line.Left || RightSideReadsIdentifier(line.Right, name)));
    }

    private static bool HasLineMatching(InstanceSave instance, System.Text.RegularExpressions.Regex pattern) =>
        ObjectFinder.Self.GetElementSave(instance) is ComponentSave component &&
        GetReferenceLines(component).Any(line => pattern.IsMatch(line.Right));

    /// <summary>The (unqualified) variables the active reference lines of <paramref name="behavior"/> write.</summary>
    public static ISet<string> GetDrivenVariableNames(BehaviorSave behavior) =>
        new HashSet<string>(GetReferenceLines(behavior).Select(line => line.Left));

    /// <summary>The (unqualified) variables the active reference lines of <paramref name="component"/>'s behaviors write.</summary>
    public static ISet<string> GetDrivenVariableNames(ComponentSave component) =>
        new HashSet<string>(GetReferenceLines(component).Select(line => line.Left));

    /// <summary>
    /// The Forms properties of <paramref name="component"/> that its behaviors' lines compute
    /// <paramref name="variableName"/> (its own name, or the name it is exposed as) from, in name order. One that a line only
    /// tests (<c>Orientation == "Horizontal" ? Value : 0</c>) is left out unless the line reads no other.
    /// </summary>
    public static IReadOnlyList<string> GetFormsPropertiesDriving(ComponentSave component, string variableName)
    {
        string storedName = ObjectFinder.Self.GetBaseElements(component).Prepend(component)
            .SelectMany(element => element.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>())
            .FirstOrDefault(variable => variable.ExposedAsName == variableName)?.Name ?? variableName;
        return GetReferenceLines(component)
            .Where(line => line.Left == storedName)
            .SelectMany(line => ReadIdentifiersOfValue(line.Right) is { Count: > 0 } ofValue ? ofValue : ReadIdentifiers(line.Right))
            .Where(name => FormsBehaviorChain.FindFormsPropertyDeclaration(component, name) != null)
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    // The names in a line's branches, without those in its conditions.
    private static IReadOnlyList<string> ReadIdentifiersOfValue(string right)
    {
        ExpressionSyntax syntax = EvaluatedSyntax.ParseRightSide(right);
        while (syntax is ParenthesizedExpressionSyntax parenthesized)
        {
            syntax = parenthesized.Expression;
        }
        return syntax is ConditionalExpressionSyntax conditional
            ? ReadIdentifiersOfValue(conditional.WhenTrue.ToString()).Concat(ReadIdentifiersOfValue(conditional.WhenFalse.ToString())).ToList()
            : ReadIdentifiers(syntax.ToString());
    }

    /// <param name="component">The component whose behaviors' lines are evaluated.</param>
    /// <param name="instance">The instance of <paramref name="component"/> the lines write through, or null for the component itself.</param>
    /// <param name="stateSave">The state the lines read from and write into.</param>
    /// <param name="written">Gets each name whose stored value this pass changed or removed; null when no caller asks.</param>
    /// <param name="keptNames">Names (qualified) whose stored value the lines leave alone.</param>
    /// <param name="skipsInherited">Whether the state is left as it is where it already gives the value: stored, inherited or resting.</param>
    /// <param name="tabs">Where the tabs of the instance's element are; null to compute it when a line reads it.</param>
    /// <param name="storedValues">Which stored values the lines may replace; null for all.</param>
    private static void ApplyBehaviorsOf(ComponentSave component, InstanceSave? instance, StateSave stateSave, ISet<string>? written,
        ICollection<string>? keptNames = null, bool skipsInherited = false, TabPlaces? tabs = null,
        StoredValuesToKeep? storedValues = null)
    {
        Func<string, object?> fallback = FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance);

        // Two behaviors can write the same variable; a resting line must not undo what an earlier line
        // of this pass wrote, whichever behavior comes first.
        HashSet<string> writtenThisPass = new HashSet<string>();

        foreach ((string left, string right) in GetReferenceLines(component))
        {
            if (keptNames?.Contains(instance == null ? left : $"{instance.Name}.{left}") == true)
            {
                continue;
            }
            if (instance == null && IsValueBesideNull(right))
            {
                // What the element stores here is the author's. FormsSetterStates shows the line's value.
                continue;
            }
            EvaluatedLine? line = EvaluateLine(left, right, instance, stateSave, fallback, tabs);
            if (line == null)
            {
                // The variable is hidden on an instance, so a value stored there is the line's.
                if (IsValueBesideNull(right) && RemoveValue(stateSave, $"{instance!.Name}.{left}"))
                {
                    written?.Add($"{instance.Name}.{left}");
                }
                continue;
            }

            object? value = line.Value;
            bool isResting = line.IsResting;
            StateSaveCategory? category = GetCategoryWrittenBy(component, left);
            if (category != null && line.Value is string stateName && !HasState(category, stateName))
            {
                // A game ignores a state the category lacks, so the line counts as resting (#9937).
                isResting = true;
                value = instance == null && GetDeclaredDefault(component, right) is string restingName && HasState(category, restingName)
                    ? restingName
                    : null;
            }

            // Skip materializing a value identical to the resting wireframe — the value the
            // reference produces when nothing is authored and every identifier resolves to its
            // FormsProperty default. When the authored result matches that resting value, the
            // assignment carries no information beyond the resting preview, so writing it only
            // spams the state — e.g. every Forms-control instance's
            // "<Instance>.<X>CategoryState = Enabled" in a screen that overrode nothing
            // (issue #3080). Only authored deviations from rest (IsEnabled = false, a checked
            // CheckBox, etc.) are worth materializing.
            if (isResting && writtenThisPass.Contains(line.EffectiveLeft))
            {
                continue;
            }

            if (skipsInherited && ShowsWithoutChange(line.EffectiveLeft, value, isResting, stateSave))
            {
                if (!isResting)
                {
                    writtenThisPass.Add(line.EffectiveLeft);
                }
                continue;
            }

            if (storedValues != null && KeepsValueInEffect(storedValues, line, GetLineUse(right, instance, stateSave, isResting), stateSave))
            {
                continue;
            }

            if (isResting)
            {
                // The reference resolves to its resting (default) value, so the target belongs at its
                // default. For an instance - where the reference owns the (hidden) variable - remove any
                // value materialized while the driver was non-default so it resets to default instead of
                // persisting stale after the driver returns to default (e.g. ChildrenLayout =
                // LeftToRightStack left behind when Orientation goes Horizontal -> Vertical). The element's
                // own default state (instance == null) holds the authored baseline, so leave it alone -
                // issue #3080 only suppressed the write; it never cleaned up a prior one.
                VariableSave? stale = stateSave.Variables.FirstOrDefault(v => v.Name == line.EffectiveLeft);
                if (instance != null)
                {
                    if (RemoveValue(stateSave, line.EffectiveLeft))
                    {
                        written?.Add(line.EffectiveLeft);
                    }
                }
                else if (value == null)
                {
                    // The category lacks the resting state too, so a stored state it has is the author's.
                    if (stale?.Value is string storedName && !HasState(category!, storedName) && RemoveValue(stateSave, line.EffectiveLeft))
                    {
                        written?.Add(line.EffectiveLeft);
                    }
                }
                else if (!IsAppliedToNewControl(component, left, value))
                {
                    // Stored, a game would apply the state. The entry of a category stays, as the template has it.
                    if (stale?.Value != null)
                    {
                        stale.Value = null;
                        if (category == null)
                        {
                            stateSave.Variables.Remove(stale);
                        }
                        written?.Add(line.EffectiveLeft);
                    }
                }
                else if (stale != null && !Equals(stale.Value, value))
                {
                    // Only a value the reference wrote can be here (the variable is derived, never authored
                    // apart from it), written while the driver was off its default; once the driver is back
                    // the baseline is the resting value, which the instances without an override read.
                    stale.Value = value;
                    written?.Add(line.EffectiveLeft);
                }
                continue;
            }

            if (written != null && !ElementSaveExtensions.ValueEquality(stateSave.Variables.FirstOrDefault(v => v.Name == line.EffectiveLeft)?.Value, line.Value))
            {
                written.Add(line.EffectiveLeft);
            }
            // The variable keeps its author's form where such a line gives null, so its type is saved as the Variables tab
            // saves it. Under the full name an enum comes back as a string, which the canvas refuses for a unit.
            string? typeName = line.Value is Enum && IsValueBesideNull(right) ? line.Value.GetType().Name : null;
            stateSave.SetValue(line.EffectiveLeft, line.Value, instance, typeName);
            writtenThisPass.Add(line.EffectiveLeft);
        }
    }

    /// <summary>
    /// Whether a line is <c>condition ? null : value</c>. Where such a line gives null it writes nothing, and the variable
    /// keeps the value it has without the behavior.
    /// </summary>
    private static bool IsValueBesideNull(string right) =>
        EvaluatedSyntax.ParseRightSide(right) is ConditionalExpressionSyntax { WhenTrue: LiteralExpressionSyntax literal } &&
        literal.IsKind(SyntaxKind.NullLiteralExpression);

    /// <summary>
    /// Whether <paramref name="storedValues"/> keeps the value the state stores for <paramref name="line"/> or, where it stores
    /// none and sets no Forms value the line reads, the one a base of the element stores.
    /// </summary>
    private static bool KeepsValueInEffect(StoredValuesToKeep storedValues, EvaluatedLine line, BehaviorLineUse use, StateSave stateSave)
    {
        if (FindSetValue(stateSave, line.EffectiveLeft) is { } stored)
        {
            return storedValues.Keeps(line.EffectiveLeft, stored, use);
        }
        if (stateSave.ParentContainer is not { } container || use.ReadNames.Any(name => FindSetValue(stateSave, name) != null))
        {
            return false;
        }
        foreach (ElementSave owner in ObjectFinder.Self.GetBaseElements(container))
        {
            if (FindSetValue(owner.DefaultState, line.EffectiveLeft) is { } inherited)
            {
                return storedValues.KeepsInherited(line.EffectiveLeft, inherited, owner, use);
            }
        }
        return false;
    }

    private static object? FindSetValue(StateSave? state, string name) =>
        state?.Variables.FirstOrDefault(item => item.Name == name && item.SetsValue)?.Value;

    /// <summary>
    /// Whether the variable <paramref name="name"/> already has <paramref name="value"/>, what its line gives, with
    /// <paramref name="stateSave"/> as it is: stored, inherited, or, for a resting value, given by nothing at all. A valueless entry
    /// (<c>SetsValue="false"</c>, or an exposure) stores nothing.
    /// </summary>
    private static bool ShowsWithoutChange(string name, object? value, bool isResting, StateSave stateSave)
    {
        object? shown = stateSave.Variables.FirstOrDefault(v => v.Name == name)?.Value
            ?? stateSave.GetValueRecursive(name, ignoreOwnValue: true);
        return shown == null ? isResting : ElementSaveExtensions.ValueEquality(shown, value);
    }

    /// <summary>
    /// What one walk over an element works out once for each component, however many instances it has. It holds no data
    /// after the walk, so an edit never meets an old value.
    /// </summary>
    private sealed class CanvasPass
    {
        private readonly Dictionary<ComponentSave, List<ControlLine>> _lines = new Dictionary<ComponentSave, List<ControlLine>>();
        private readonly Dictionary<ComponentSave, ValuesInEffect> _valuesInEffect = new Dictionary<ComponentSave, ValuesInEffect>();
        private readonly Dictionary<(string Right, string? InstanceName), ExpressionSyntax> _expressions = new Dictionary<(string, string?), ExpressionSyntax>();

        public IReadOnlyList<ControlLine> GetLines(ComponentSave component)
        {
            if (!_lines.TryGetValue(component, out List<ControlLine>? lines))
            {
                lines = GetReferenceLines(component).Select(line => new ControlLine(line.Left, line.Right,
                    GetCategoryWrittenBy(component, line.Left))).ToList();
                _lines[component] = lines;
            }
            return lines;
        }

        /// <summary>The values in effect inside <paramref name="component"/> when its owner sets none. Not to be changed.</summary>
        public ValuesInEffect GetValuesInEffect(ComponentSave component)
        {
            if (!_valuesInEffect.TryGetValue(component, out ValuesInEffect? values))
            {
                values = BehaviorToolOnlyReferencesApplier.GetValuesInEffect(component, Enumerable.Empty<VariableSave>());
                _valuesInEffect[component] = values;
            }
            return values;
        }

        public ExpressionSyntax Parse(string right, string? instanceName)
        {
            if (!_expressions.TryGetValue((right, instanceName), out ExpressionSyntax? expression))
            {
                expression = ParseLine(right, instanceName);
                _expressions[(right, instanceName)] = expression;
            }
            return expression;
        }
    }

    /// <summary>
    /// The values in effect inside an element, merged in <see cref="State"/>, and where some of them come from: the
    /// Default states, the category states those pick, and what the owner or the selected state sets.
    /// </summary>
    private sealed record ValuesInEffect(StateSave State, IReadOnlyList<VariableSave> Defaults, IReadOnlyList<VariableSave> PickedByDefaults,
        IReadOnlyList<VariableSave> OnTop)
    {
        /// <summary>What <see cref="State"/> is merged from, in the order a game applies it; a name can be in it more than once.</summary>
        public IReadOnlyList<VariableSave> Applied { get; init; } = Array.Empty<VariableSave>();

        /// <summary>The names of the element's own variables that the component around it sets through an exposed name.</summary>
        public HashSet<string> SetThroughExposures { get; init; } = new HashSet<string>();

        /// <summary>What an owner sets inside <paramref name="inner"/> through this component's exposed names.</summary>
        public HashSet<string> GetNamesSetThroughExposures(InstanceSave inner)
        {
            if ((OnTop.Count == 0 && SetThroughExposures.Count == 0) || State.ParentContainer is not ComponentSave component)
            {
                return new HashSet<string>();
            }
            return new HashSet<string>(GetExposures(component)
                .Where(item => item.SourceObject == inner.Name && IsSetByOwner(item.ExposedAsName!)).Select(item => item.GetRootName()));
        }

        /// <summary>Whether a category state that an owner picked through an exposed name stores <paramref name="name"/>.</summary>
        public bool IsStoredByExposedPick(string name) =>
            SetThroughExposures.Count > 0 && State.ParentContainer is ElementSave element &&
            InheritedCategories.GetCategories(element).Any(category => SetThroughExposures.Contains(category.Name + "State") &&
                category.States.FirstOrDefault(item => item.Name == FindLast(OnTop, category.Name + "State") as string)?.Variables
                    .Any(item => item.Name == name && item.SetsValue && item.Value != null) == true);

        /// <summary>Whether <paramref name="name"/> is set by anything but a state picked on top.</summary>
        public bool IsStoredWithoutPick(string name) =>
            FindLast(Defaults, name) != null || FindLast(PickedByDefaults, name) != null || FindLast(OnTop, name) != null;

        /// <summary>Whether the value of <paramref name="name"/> comes from a Default state or the owner, not from a category state picked here.</summary>
        public bool IsStoredDirectly(string name) =>
            FindLast(OnTop, name) != null || (FindLast(Defaults, name) != null &&
                !Applied.Skip(Defaults.Count).Any(item => item.Name == name && item.SetsValue && item.Value != null));

        /// <summary>
        /// Whether a game sets <paramref name="property"/> after the category state <paramref name="storedName"/>: the state picked on
        /// top that stores it, or the owner itself, sets both, and a state's plain variables come after its category states.
        /// </summary>
        public bool IsSetBesideStored(string storedName, string property)
        {
            if (FindLast(OnTop, storedName) != null)
            {
                return FindLast(OnTop, property) != null;
            }
            return State.ParentContainer is ElementSave element && InheritedCategories.GetCategories(element).Any(category =>
                FindLast(OnTop, category.Name + "State") is string picked &&
                category.States.FirstOrDefault(item => item.Name == picked)?.Variables is { } variables &&
                FindLast(variables, storedName) != null && (FindLast(variables, property) ?? FindLast(OnTop, property)) != null);
        }

        private bool IsSetByOwner(string exposedName) =>
            SetThroughExposures.Contains(exposedName) || FindLast(OnTop, exposedName) != null;

        /// <summary>
        /// Whether a game may use another value for <paramref name="property"/> than <see cref="State"/> has: the Default
        /// states and a state they pick set it differently, or the owner sets it through an exposed variable.
        /// </summary>
        public bool IsUncertain(string property) =>
            IsSetTwiceByDefaults(property) || (OnTop.Count + SetThroughExposures.Count > 0 && State.ParentContainer is ComponentSave component &&
                GetExposures(component).Any(item => item.Name == property && IsSetByOwner(item.ExposedAsName!)));

        /// <summary>Whether the Default states and a state they pick set <paramref name="property"/> differently.</summary>
        public bool IsSetTwiceByDefaults(string property) =>
            FindLast(PickedByDefaults, property) is { } picked && FindLast(Defaults, property) is { } own && IsOtherValue(picked, own);

        /// <summary>What these hold for <paramref name="inner"/>, by the names inside it, with <paramref name="onTop"/> last.</summary>
        public ValuesInEffect GetInside(InstanceSave inner, ComponentSave innerComponent, IReadOnlyList<VariableSave> onTop)
        {
            StateSave state = new StateSave { Name = "Inside", ParentContainer = innerComponent };
            SetValuesOn(state, GetValuesOf(inner, State.Variables));
            SetValuesOn(state, onTop);
            return new ValuesInEffect(state, GetValuesOf(inner, Defaults), GetValuesOf(inner, PickedByDefaults), onTop)
            {
                Applied = GetValuesOf(inner, Applied).Concat(onTop).ToList()
            };
        }

        private static object? FindLast(IReadOnlyList<VariableSave> step, string name) =>
            step.LastOrDefault(item => item.Name == name && item.SetsValue && item.Value != null)?.Value;

        // An enum loaded as its number has no name to compare with.
        private static bool IsOtherValue(object value, object? current) =>
            value is int == current is int && value.ToString() != current?.ToString();
    }

    /// <summary>A behavior line of a control's component, with the category whose state it picks, or null when it sets something else.</summary>
    private sealed record ControlLine(string Left, string Right, StateSaveCategory? Category);

    /// <summary>One reference line evaluated against a state: where it writes, what it resolves to, and whether that is the resting value.</summary>
    private sealed class EvaluatedLine
    {
        public string EffectiveLeft { get; init; } = "";
        public object Value { get; init; } = null!;
        public bool IsResting => LazyIsResting.Value;

        /// <summary>Evaluates the line a second time, so only a caller that needs it pays.</summary>
        public Lazy<bool> LazyIsResting { get; init; } = null!;
    }

    /// <summary>
    /// Evaluates one reference line against <paramref name="stateSave"/>, coerced to the left-hand variable's
    /// declared type. The "resting" value is what the line resolves to when nothing is authored and every
    /// identifier resolves to its FormsProperty default; the throwaway-element ceremony required to evaluate
    /// "with nothing authored" lives in FromSyntaxNodeUsingDefaultsOnly (issue #3082).
    /// </summary>
    private static EvaluatedLine? EvaluateLine(string left, string right, InstanceSave? instance, StateSave stateSave, Func<string, object?> fallback,
        TabPlaces? tabs = null, CanvasPass? pass = null)
    {
        bool isReplaced = false;
        if (instance != null)
        {
            if (tabs == null && (instance.ParentContainer ?? stateSave.ParentContainer) is { } container)
            {
                tabs = new TabPlaces(InstancePlaces.GetChainBaseFirst(container));
            }
            if (tabs != null && AncestorFinder.ReplaceTabIndexes(right, instance, tabs) is { } withTabIndexes)
            {
                right = withTabIndexes;
                isReplaced = true;
            }
            if (AncestorFinder.ReplaceIndexOutsideSlots(right, instance, stateSave) is { } withoutIndex)
            {
                right = withoutIndex;
                isReplaced = true;
            }
            // FindAncestor runs first so an ancestor name that is not an identifier (tab-control) is still
            // encoded by ResolveOwnerPrefix, which also turns @Index into Owner.Index.
            string? withAncestors = AncestorFinder.Resolve(right, instance, stateSave);
            if (withAncestors == null)
            {
                return null;
            }
            right = ElementSaveExtensions.ResolveOwnerPrefix(
                withAncestors, instance.Name, ElementSaveExtensions.GetReferencableInstanceNames(instance.ParentContainer));
        }

        ExpressionSyntax rightSyntax = pass?.Parse(right, instance?.Name) ?? ParseLine(right, instance?.Name);
        EvaluatedSyntax? evaluated = EvaluatedSyntax.FromSyntaxNode(rightSyntax, stateSave, fallback);
        if (evaluated?.Value == null)
        {
            return null;
        }

        string effectiveLeft = instance == null ? left : $"{instance.Name}.{left}";

        // A line that reads Index has no resting value, so neither has one whose Index or SelectedIndex was replaced.
        object evaluatedValue = evaluated.Value;
        Lazy<bool> isResting = new Lazy<bool>(() => !isReplaced &&
            EvaluatedSyntax.FromSyntaxNodeUsingDefaultsOnly(rightSyntax, fallback) is { } resting && Equals(resting.Value, evaluatedValue));

        // Coerce the evaluated value to the left-hand variable's declared type - the same step the
        // state-level VariableReferences apply path performs via EvaluatedSyntax.CastTo (see
        // ApplyVariableReferencesOnSpecificOwner). The tool-only applier evaluates the RHS directly, so
        // without this an enum-typed target like ChildrenLayout would store the raw string a ternary
        // produces instead of the boxed enum (which the typed wireframe setter and int-on-disk serializer require).
        string? leftSideType = ElementSaveExtensions.GetReferenceCastType(ResolveLeftSideType(effectiveLeft, instance, stateSave),
            effectiveLeft, instance?.ParentContainer ?? stateSave.ParentContainer);
        if (leftSideType != null)
        {
            evaluated.CastTo(leftSideType);
        }

        return new EvaluatedLine { EffectiveLeft = effectiveLeft, Value = evaluated.Value!, LazyIsResting = isResting };
    }

    /// <summary>Parses <paramref name="right"/>, with its bare names qualified with <paramref name="instanceName"/> when there is one.</summary>
    private static ExpressionSyntax ParseLine(string right, string? instanceName) =>
        EvaluatedSyntax.ParseRightSide(instanceName == null ? right : QualifyBareIdentifiersWithInstance(right, instanceName));

    private static string? ResolveLeftSideType(string qualifiedLeftName, InstanceSave? instance, StateSave stateSave)
    {
        VariableSave? variableOnState = stateSave.Variables.FirstOrDefault(item => item.Name == qualifiedLeftName);
        if (variableOnState?.Type != null)
        {
            return variableOnState.Type;
        }

        ElementSave? elementOwningInstance = instance?.ParentContainer ?? stateSave.ParentContainer;
        return elementOwningInstance == null
            ? null
            : ObjectFinder.Self.GetRootVariable(qualifiedLeftName, elementOwningInstance)?.Type;
    }

    /// <summary>
    /// Re-writes the right-hand side of an assignment so every bare identifier becomes
    /// <c>{instanceName}.{identifier}</c>, leaving qualified names and member-access
    /// expressions alone. Behavior references name the instance's own Forms properties, so they are
    /// qualified here; the Variable References grid leaves bare names as typed.
    /// </summary>
    private static string QualifyBareIdentifiersWithInstance(string right, string instanceName)
    {
        ExpressionSyntax tree = EvaluatedSyntax.ParseRightSide(right);

        var bareIdentifiers = tree.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Where(id => !EvaluatedSyntax.IsFunctionName(id)
                         && id.Parent is not MemberAccessExpressionSyntax
                         && id.Parent is not AliasQualifiedNameSyntax)
            .ToList();

        SyntaxNode rewritten = tree.ReplaceNodes(
            bareIdentifiers,
            (node, _) => SyntaxFactory.IdentifierName($"{instanceName}.{node}"));

        return rewritten.ToString();
    }
}
