using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.DataTypes.Variables;

namespace Gum.DataTypes
{
    public static class GumProjectSaveExtensionMethods
    {
        /// <summary>
        /// Initializes the GumProjectSave for editing in Gum.  This means
        /// adding any variables that are necessary, fixing enumerations, and
        /// checking for other errors.
        /// </summary>
        /// <param name="gumProjectSave">The GumProjectSave</param>
        /// <param name="tolerateMissingDefaultStates">Whether to tolerate missing default states. If false, 
        /// exceptions are thrown if there is a missing standard state. If true, missing states will not throw an exception.</param>
        /// <summary>
        /// Initializes a loaded project's elements (adding any missing default-state variables, parenting
        /// states, applying the Version&lt;1 SetsValue fixup, etc.), returning whether anything changed so
        /// the caller can decide to re-save.
        /// </summary>
        /// <param name="modifications">
        /// Optional. When provided, each element this call modifies appends a short reason (e.g.
        /// "Standard:Container", "Component:Button") so a caller can report <em>why</em> a freshly-loaded
        /// project was considered dirty. The bool return is unchanged; pass null (default) to ignore.
        /// </param>
        public static bool Initialize(this GumProjectSave gumProjectSave, bool tolerateMissingDefaultStates = false,
            ICollection<string>? modifications = null)
        {
            bool wasModified = false;

            SortElementAndBehaviors(gumProjectSave);

            // Data migrations that change what a legacy file renders as belong here, not in a
            // tool-only load step: the tool and every runtime (GumService, hot reload) call
            // Initialize, so a game draws what the tool shows without the project being re-saved.
            if (gumProjectSave.MigrateCircleRadiusToWidthHeight())
            {
                wasModified = true;
                modifications?.Add(nameof(MigrateCircleRadiusToWidthHeight));
            }

#if !FRB
            if (gumProjectSave.MigrateScrollBarOrientationStateToProperty())
            {
                wasModified = true;
                modifications?.Add(nameof(MigrateScrollBarOrientationStateToProperty));
            }
#endif

            // Do StandardElements first
            // because the values here are
            // used by components to set their
            // ignored enum values.
            foreach (StandardElementSave standardElementSave in gumProjectSave.StandardElements)
            {
                try
                {
                    StateSave? stateSave = StandardElementsManager.Self.GetDefaultStateFor(standardElementSave.Name);
                    // Skip back-filling variables newer than the loaded project's version so an
                    // older project (e.g. a pre-v3 FRB1 project pinned to an older Gum runtime) is
                    // left byte-stable rather than injected with standard variables its generated
                    // runtime code can't compile against. See FlatRedBall issue #1881.
                    StateSave? effectiveDefaultState = FilterDefaultStateForProjectVersion(stateSave, gumProjectSave.Version);
                    // this will result in extra variables being
                    // added
                    List<string>? standardElementAdded = modifications != null ? new List<string>() : null;
                    if (standardElementSave.Initialize(effectiveDefaultState, modifications: standardElementAdded))
                    {
                        wasModified = true;
                        modifications?.Add($"Standard:{standardElementSave.Name}{FormatAddedVariables(standardElementAdded)}");
                    }

                    if(stateSave != null)
                    {
                        stateSave.ParentContainer = standardElementSave;
                    }

                }
                catch
                {
                    if (!tolerateMissingDefaultStates)
                    {
                        throw;
                    }
                    else
                    {
                        // we tolerate them, we want to make sure they have a parent container at least:
                        if(standardElementSave.DefaultState != null && 
                            standardElementSave.DefaultState.ParentContainer == null)
                        {
                            standardElementSave.DefaultState.ParentContainer = standardElementSave;
                        }
                    }
                }
            }

            foreach (ScreenSave screenSave in gumProjectSave.Screens)
            {
                var stateSave = StandardElementsManager.Self.GetDefaultStateFor("Screen");
                List<string>? screenAdded = modifications != null ? new List<string>() : null;
                if (screenSave.Initialize(stateSave, tolerateMissingDefaultStates, modifications: screenAdded))
                {
                    wasModified = true;
                    modifications?.Add($"Screen:{screenSave.Name}{FormatAddedVariables(screenAdded)}");
                }
            }



            foreach (ComponentSave componentSave in gumProjectSave.Components)
            {
                // June 27, 2012
                // We used to pass
                // null here because
                // passing a non-null
                // variable meant replacing
                // the existing StateSave with
                // the argument StateSave.  However,
                // now when the type of a Component is
                // changed, old values are not removed, but
                // are rather preserved so that changing the
                // type doesn't wipe out old values.
                //componentSave.Initialize(null);

                // October 17, 2017
                // We used to pass in
                // the base StandardElementSave
                // to copy the variables to the Component.
                // This is redundant. It adds data, makes things
                // slower...I just don't think we need it. It's especially
                // bad at runtime in games that are redundantly setting variables
                // which may result in reflection.
                //StateSave defaultStateSave = null;
                //StandardElementSave ses = ObjectFinder.Self.GetRootStandardElementSave(componentSave);
                //if (ses != null)
                //{
                //    defaultStateSave = ses.DefaultState;
                //}

                List<string>? defaultStateAdded = modifications != null ? new List<string>() : null;
                if (componentSave.Initialize(new StateSave { Name = "Default" }, tolerateMissingDefaultStates, modifications: defaultStateAdded))
                {
                    wasModified = true;
                    modifications?.Add($"Component:{componentSave.Name} (default-state init{FormatAddedVariables(defaultStateAdded)})");
                }

                List<string>? componentBaseAdded = modifications != null ? new List<string>() : null;
                if (componentSave.Initialize(StandardElementsManager.Self.GetDefaultStateFor("Component"), tolerateMissingDefaultStates, modifications: componentBaseAdded))
                {
                    wasModified = true;
                    modifications?.Add($"Component:{componentSave.Name} (Component-base init{FormatAddedVariables(componentBaseAdded)})");
                }
            }

            if (gumProjectSave.RepairMissingDefinedByBaseInstances())
            {
                wasModified = true;
                modifications?.Add(nameof(RepairMissingDefinedByBaseInstances));
            }

            foreach (var behavior in gumProjectSave.Behaviors)
            {

                if (behavior.Initialize())
                {
                    wasModified = true;
                    modifications?.Add($"Behavior:{behavior.Name}");
                }
            }

            if (gumProjectSave.Version < 1)
            {
                // This means that all default variables have SetValue = false
                // We need to fix that
                foreach (StandardElementSave standardElementSave in gumProjectSave.StandardElements)
                {
                    var defaultState = standardElementSave.DefaultState!;

                    foreach (var variable in defaultState.Variables)
                    {
                        if (variable.IsState(standardElementSave) == false)
                        {
                            variable.SetsValue = true;
                        }
                    }
                }

                foreach (var component in gumProjectSave.Components)
                {
                    // We only want to do this on components that don't inherit from other components:
                    var baseComponent = ObjectFinder.Self.GetComponent(component.BaseType);

                    if (baseComponent == null)
                    {

                        var defaultState = component.DefaultState!;


                        foreach (var variable in defaultState.Variables)
                        {
                            if (variable.IsState(component) == false)
                            {
                                variable.SetsValue = true;
                            }
                        }
                    }
                }
                gumProjectSave.Version = 1;
                wasModified = true;
                modifications?.Add("VersionUpgradeBelow1");
            }

            return wasModified;
        }

        // Formats the variable names a component-Initialize pass back-filled, for the load-modification
        // diagnostics (empty when nothing was added or when detail collection was not requested).
        private static string FormatAddedVariables(List<string>? added)
        {
            if (added == null || added.Count == 0)
            {
                return "";
            }
            return "; added: " + string.Join(", ", added);
        }

        /// <summary>
        /// Sorts the project's elements, behaviors, and their reference lists by name; see
        /// <see cref="GumProjectSave.SortElementsAndReferencesByName"/>.
        /// </summary>
        public static void SortElementAndBehaviors(this GumProjectSave gumProjectSave) =>
            gumProjectSave.SortElementsAndReferencesByName();

        /// <summary>
        /// Adds any Standard Elements that have been created since the project was last saved.  This should be called
        /// when the project is first loaded.
        /// </summary>
        /// <param name="gumProjectSave">The gum project to add to</param>
        public static bool AddNewStandardElementTypes(this GumProjectSave gumProjectSave)
        {
            bool modified = false;
            foreach(string typeName in StandardElementsManager.Self.SeedableStandardTypes)
            {
                if (!gumProjectSave.StandardElements.ContainsName(typeName))
                {
                    StandardElementsManager.Self.AddStandardElementSaveInstance(
                        gumProjectSave, typeName);
                    modified = true;
                }
            }
            return modified;
        }

        /// <summary>
        /// Collapses variables and variable lists stored more than once in a state when nothing is lost by it: the
        /// entries are identical, or an entry holds no value. Entries with different values all stay, for the user to
        /// pick one (GUM0022). Returns whether anything was removed.
        /// </summary>
        public static bool RemoveDuplicateVariables(this GumProjectSave gumProjectSave)
        {
            bool didChange = false;
            foreach (StateSave state in gumProjectSave.AllElements.SelectMany(element => element.AllStates)
                .Concat(gumProjectSave.Behaviors.SelectMany(behavior => behavior.AllStates)))
            {
                didChange |= RemoveRedundant(state.Variables, variable => variable.Name, HoldsNothing, AreSame);
                didChange |= RemoveRedundant(state.VariableLists, list => list.Name, _ => false, AreSame);
            }
            return didChange;
        }

        private static bool RemoveRedundant<T>(List<T> items, Func<T, string> getName, Func<T, bool> holdsNothing, Func<T, T, bool> areSame)
        {
            HashSet<string> names = new HashSet<string>();
            HashSet<string> duplicateNames = new HashSet<string>();
            foreach (T item in items)
            {
                string name = getName(item);
                if (!string.IsNullOrEmpty(name) && !names.Add(name))
                {
                    duplicateNames.Add(name);
                }
            }

            bool didChange = false;
            foreach (string name in duplicateNames)
            {
                List<T> kept = new List<T>();
                // From the end, so the last entry, the one that applies, is the one that stays.
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (getName(items[i]) != name)
                    {
                        continue;
                    }
                    T item = items[i];
                    bool anotherRemains = kept.Count > 0 || items.Take(i).Any(other => getName(other) == name);
                    if ((holdsNothing(item) && anotherRemains) || kept.Any(other => areSame(item, other)))
                    {
                        items.RemoveAt(i);
                        didChange = true;
                    }
                    else
                    {
                        kept.Add(item);
                    }
                }
            }
            return didChange;
        }

        private static bool HoldsNothing(VariableSave variable) =>
            !variable.SetsValue && variable.Value == null && string.IsNullOrEmpty(variable.ExposedAsName) && !variable.IsCustomVariable;

        // Category is compared only for a custom variable; for any other the load fills it in on one entry alone.
        private static bool AreSame(VariableSave first, VariableSave second) =>
            HoldSameValue(first.Value, second.Value) &&
            first.SetsValue == second.SetsValue &&
            AreSameText(first.Type, second.Type) &&
            AreSameText(first.ExposedAsName, second.ExposedAsName) &&
            first.IsCustomVariable == second.IsCustomVariable &&
            (!first.IsCustomVariable || AreSameText(first.Category, second.Category)) &&
            first.IsFile == second.IsFile &&
            first.IsFont == second.IsFont &&
            first.IsHiddenInPropertyGrid == second.IsHiddenInPropertyGrid &&
            AreSameText(first.StandardizedName, second.StandardizedName) &&
            AreSameText(first.ShaderParameter, second.ShaderParameter) &&
            AreSameText(first.Description, second.Description);

        // Type and Category are left out: the load corrects them on one entry alone.
        private static bool AreSame(VariableListSave first, VariableListSave second) =>
            first.IsFile == second.IsFile &&
            first.IsHiddenInPropertyGrid == second.IsHiddenInPropertyGrid &&
            first.ValueAsIList.Cast<object>().SequenceEqual(second.ValueAsIList.Cast<object>());

        private static bool AreSameText(string? first, string? second) => (first ?? "") == (second ?? "");

        // The load converts an int stored for a float variable on one entry alone, so 20 and 20f are the same value.
        private static bool HoldSameValue(object? first, object? second) =>
            Equals(first, second) ||
            (first is int or float or double && second is int or float or double && Convert.ToDouble(first) == Convert.ToDouble(second));

        /// <summary>
        /// Returns the standard-element default state to use when back-filling a loaded element,
        /// with any variable whose <see cref="VariableSave.MinimumGumxVersion"/> exceeds
        /// <paramref name="projectVersion"/> removed. Variables default to MinimumGumxVersion 0, so
        /// pre-v3 variables and every non-shape standard pass through untouched (the original state
        /// is returned with no clone). Only when a gated variable is actually present does this clone
        /// and prune, so an older project is not injected with newer standard variables its (older,
        /// pinned) runtime can't compile. See FlatRedBall issue #1881.
        /// </summary>
        private static StateSave? FilterDefaultStateForProjectVersion(StateSave? defaultState, int projectVersion)
        {
            if (defaultState == null)
            {
                return null;
            }

            // Gather the gated names off the canonical (un-cloned) default first, then prune by
            // name — the version tag is read here, before any Clone, so the prune doesn't depend on
            // whether StateSave.Clone preserves the transient MinimumGumxVersion.
            HashSet<string> gatedVariableNames = defaultState.Variables
                .Where(variable => variable.MinimumGumxVersion > projectVersion)
                .Select(variable => variable.Name)
                .ToHashSet();

            if (gatedVariableNames.Count == 0)
            {
                return defaultState;
            }

            StateSave filtered = defaultState.Clone();
            filtered.Variables.RemoveAll(variable => gatedVariableNames.Contains(variable.Name));
            return filtered;
        }

        public static void FixStandardVariables(this GumProjectSave gumProjectSave)
        {
            foreach (var element in gumProjectSave.StandardElements)
            {
                var defaultState = StandardElementsManager.Self.GetDefaultStateFor(element.Name, throwExceptionOnMissing:false);
                if(defaultState != null)
                {
                    foreach (var variable in defaultState.Variables)
                    {
                        var variableInLoadedElement = element.DefaultState!.GetVariableSave(variable.Name);

                        if (variableInLoadedElement == null)
                        {
                            // A version-gated variable that wasn't back-filled into this (older)
                            // project — there is nothing on the loaded element to reconcile. See
                            // FilterDefaultStateForProjectVersion / FRB #1881.
                            continue;
                        }

                        variableInLoadedElement.CanOnlyBeSetInDefaultState = variable.CanOnlyBeSetInDefaultState;
                        variableInLoadedElement.DesiredOrder = variable.DesiredOrder;
                    }
                }
            }

        }

        /// <summary>
        /// Adds, as DefinedByBase instances, every instance an element inherits from its screen or component
        /// ancestors but does not hold itself (#6597). An element is expected to carry all of its base's
        /// instances; a file saved without one would otherwise lose that child in the tool, in generated
        /// code and in <c>ToGraphicalUiElement</c>. This only edits the loaded project in memory: it never
        /// writes to disk, and the returned bool lets a caller that owns the files (the tool) decide to re-save.
        /// Repaired instances are inserted where a correct file has them: base instances in the base's order ahead of the element's own.
        /// </summary>
        /// <returns>True if any instance was added. A second call returns false.</returns>
        public static bool RepairMissingDefinedByBaseInstances(this GumProjectSave gumProjectSave) =>
            gumProjectSave.RepairMissingDefinedByBaseInstances(null);

        /// <inheritdoc cref="RepairMissingDefinedByBaseInstances(GumProjectSave)"/>
        /// <param name="gumProjectSave">The project to repair.</param>
        /// <param name="repairs">When not null, receives one entry per instance added (#7059), so a caller can report that the file on disk was out of date.</param>
        public static bool RepairMissingDefinedByBaseInstances(this GumProjectSave gumProjectSave, List<MissingBaseInstanceRepair>? repairs)
        {
            // The project is searched directly, not through ObjectFinder, because the headless loader and
            // the runtimes call Initialize before (or without) pointing ObjectFinder at the project.
            bool wasAnythingAdded = RepairMissingBaseInstances(gumProjectSave, gumProjectSave.Screens, repairs);
            wasAnythingAdded |= RepairMissingBaseInstances(gumProjectSave, gumProjectSave.Components, repairs);
            return wasAnythingAdded;
        }

        private static bool RepairMissingBaseInstances<T>(GumProjectSave project, List<T> elements, List<MissingBaseInstanceRepair>? repairs) where T : ElementSave
        {
            Dictionary<string, ElementSave>? elementsByName = null;
            bool wasAnythingAdded = false;

            foreach (T element in elements)
            {
                if (string.IsNullOrWhiteSpace(element.BaseType))
                {
                    continue;
                }

                if (elementsByName == null)
                {
                    elementsByName = new Dictionary<string, ElementSave>(StringComparer.OrdinalIgnoreCase);
                    foreach (T candidate in elements)
                    {
                        elementsByName[candidate.Name] = candidate;
                    }
                }

                // Walk up the whole chain: a base that is itself missing instances still passes down
                // everything its own bases define. The visited set stops a circular BaseType.
                List<InstanceSave>? inherited = null;
                Dictionary<InstanceSave, string>? ownerNames = repairs != null ? new Dictionary<InstanceSave, string>() : null;
                HashSet<ElementSave> visited = new HashSet<ElementSave> { element };
                ElementSave current = element;
                while (!string.IsNullOrWhiteSpace(current.BaseType) &&
                    elementsByName.TryGetValue(current.BaseType, out ElementSave? baseElement) &&
                    visited.Add(baseElement))
                {
                    // Higher ancestors go first, so the list reads grandparent, parent, as a correct file would.
                    inherited ??= new List<InstanceSave>();
                    inherited.InsertRange(0, baseElement.Instances);
                    if (ownerNames != null)
                    {
                        foreach (InstanceSave baseInstance in baseElement.Instances)
                        {
                            ownerNames[baseInstance] = baseElement.Name;
                        }
                    }
                    current = baseElement;
                }

                if (inherited == null)
                {
                    continue;
                }

                // The repair below is always applied, but a broken chain (a loop, a base with no BaseType or an
                // unknown one) already has its own error, so it is not also reported as an out-of-date file.
                bool isChainValid = repairs != null && IsBaseChainValid(project, elementsByName, current);

                // A missing instance goes right after the previous inherited instance the element holds (at the
                // front when none precedes it), so base instances end up in the base's order ahead of the
                // element's own, and everything already present keeps its relative order.
                int insertIndex = 0;
                foreach (InstanceSave instanceInBase in inherited)
                {
                    int existingIndex = IndexOfInstance(element, instanceInBase.Name);
                    if (existingIndex >= 0)
                    {
                        // Never move back: a base that is itself missing instances repeats names in the inherited list.
                        insertIndex = Math.Max(insertIndex, existingIndex + 1);
                    }
                    else
                    {
                        InstanceSave instance = instanceInBase.Clone();
                        instance.DefinedByBase = true;
                        instance.ParentContainer = element;
                        element.Instances.Insert(insertIndex, instance);
                        insertIndex++;
                        wasAnythingAdded = true;
                        if (isChainValid)
                        {
                            repairs!.Add(new MissingBaseInstanceRepair(element, instanceInBase.Name, instanceInBase.BaseType, ownerNames![instanceInBase]));
                        }
                    }
                }
            }

            return wasAnythingAdded;
        }

        // The walk up from an element stopped at last. The chain is sound when it ends at a screen with no BaseType
        // or at a standard element; it is not when it stopped on a loop, on a component with no BaseType or on an unknown name.
        private static bool IsBaseChainValid(GumProjectSave project, Dictionary<string, ElementSave> elementsByName, ElementSave last)
        {
            if (string.IsNullOrWhiteSpace(last.BaseType))
            {
                return last is ScreenSave;
            }

            if (elementsByName.ContainsKey(last.BaseType))
            {
                return false;
            }

            return project.StandardElements.Any(standard => string.Equals(standard.Name, last.BaseType, StringComparison.OrdinalIgnoreCase));
        }

        private static int IndexOfInstance(ElementSave element, string name)
        {
            for (int i = 0; i < element.Instances.Count; i++)
            {
                if (element.Instances[i].Name == name)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Issue #2947 — Circle used to expose a "Radius" variable. It now sizes via Width/Height
        /// like every other visual (the rendered radius is min(Width, Height)/2), so saved
        /// "Radius" values are converted to Width = Height = Radius * 2 to preserve existing sizes.
        /// </summary>
        /// <remarks>
        /// Only variables whose final name segment is exactly "Radius" are migrated, so
        /// GradientInnerRadius, GradientOuterRadius, and CornerRadius are left untouched. Handles
        /// both an unqualified "Radius" (a Circle-derived element overriding it in its own state)
        /// and a qualified "Instance.Radius" (a Circle instance inside another element).
        /// </remarks>
        public static bool MigrateCircleRadiusToWidthHeight(this GumProjectSave gumProjectSave)
        {
            bool didChange = false;
            foreach (var element in gumProjectSave.AllElements)
            {
                foreach (var state in element.AllStates)
                {
                    if (MigrateRadiusInState(state))
                    {
                        didChange = true;
                    }
                }
            }
            return didChange;
        }

#if !FRB
        /// <summary>
        /// Issue #6252 — a ScrollBar's orientation used to be authored only through its visual state
        /// (OrientationCategoryState = Horizontal), which the Forms control never read, so the bar
        /// looked horizontal while its Orientation stayed Vertical. ScrollBarBehavior now declares an
        /// Orientation property that drives that state. Gives every ScrollBar (and ScrollBar-derived
        /// element) whose default state authors the Horizontal state the matching Orientation value,
        /// so the bar keeps its orientation and the control now follows it.
        /// </summary>
        /// <remarks>
        /// Does nothing for a project whose ScrollBarBehavior predates the Orientation property: it
        /// has nothing to read the value. The default state only, because that is the state Forms
        /// properties are read from.
        /// </remarks>
        public static bool MigrateScrollBarOrientationStateToProperty(this GumProjectSave gumProjectSave)
        {
            const string stateVariableName = "OrientationCategoryState";
            const string propertyName = "Orientation";

            BehaviorSave? behavior = gumProjectSave.Behaviors.FirstOrDefault(
                item => item.Name == StandardFormsBehaviorNames.ScrollBarBehaviorName);
            if (behavior == null || behavior.FormsProperties.All(item => item.Name != propertyName))
            {
                return false;
            }

            bool didChange = false;
            foreach (ElementSave element in gumProjectSave.AllElements)
            {
                StateSave? defaultState = element.DefaultState;
                if (defaultState == null)
                {
                    continue;
                }

                List<VariableSave> horizontalStates = defaultState.Variables
                    .Where(item => item.Name != null
                        && GetLastNameSegment(item.Name) == stateVariableName
                        && item.Value is string value && value == "Horizontal")
                    .ToList();

                foreach (VariableSave horizontalState in horizontalStates)
                {
                    string prefix = horizontalState.Name.Substring(0, horizontalState.Name.Length - stateVariableName.Length);
                    string? scrollBarTypeName = prefix.Length == 0
                        ? (element is ComponentSave ? element.Name : null)
                        : element.Instances.FirstOrDefault(item => item.Name == prefix.TrimEnd('.'))?.BaseType;

                    bool alreadyAuthored = defaultState.Variables.Any(item => item.Name == prefix + propertyName);
                    if (alreadyAuthored || !HasBehaviorInBaseChain(gumProjectSave, scrollBarTypeName, StandardFormsBehaviorNames.ScrollBarBehaviorName))
                    {
                        continue;
                    }

                    defaultState.Variables.Add(new VariableSave
                    {
                        Name = prefix + propertyName,
                        Type = propertyName,
                        Value = Gum.Forms.Controls.Orientation.Horizontal,
                        SetsValue = true,
                    });
                    didChange = true;
                }
            }
            return didChange;
        }

        private static bool HasBehaviorInBaseChain(GumProjectSave gumProjectSave, string? componentName, string behaviorName)
        {
            HashSet<string> visited = new HashSet<string>();
            ComponentSave? current = FindComponent(gumProjectSave, componentName);
            while (current != null && visited.Add(current.Name))
            {
                if (current.Behaviors.Any(item => item.BehaviorName == behaviorName))
                {
                    return true;
                }
                current = FindComponent(gumProjectSave, current.BaseType);
            }
            return false;
        }

        private static ComponentSave? FindComponent(GumProjectSave gumProjectSave, string? name) =>
            string.IsNullOrEmpty(name) ? null : gumProjectSave.Components.FirstOrDefault(item => item.Name == name);
#endif

        /// <summary>
        /// Issue #3009 — Circle and Rectangle no longer store a standalone gradient start color
        /// (Red1/Green1/Blue1/Alpha1 / Color1); the gradient start is now the active body color
        /// (FillColor when filled, StrokeColor otherwise). Strips any orphaned Red1/Green1/Blue1/
        /// Alpha1 variables left on Circle/Rectangle elements (and Circle/Rectangle-derived
        /// elements) and on their instances. Arc — which keeps Color1 as an obsolete back-compat
        /// shim — and the legacy RoundedRectangle/ColoredCircle shapes are left untouched.
        /// </summary>
        /// <remarks>
        /// Uses <see cref="ObjectFinder.GetRootStandardElementSave(ElementSave?)"/> to resolve the
        /// root standard type, so it correctly targets only Circle/Rectangle (and derived) and skips
        /// Arc / legacy shapes. Color2 (Red2/Green2/Blue2/Alpha2 — the standalone second gradient
        /// stop) is preserved.
        /// </remarks>
        public static bool StripCircleRectangleGradientColor1(this GumProjectSave gumProjectSave)
        {
            bool didChange = false;
            foreach (var element in gumProjectSave.AllElements)
            {
                // Unqualified (element-level) channels are stripped when the element itself roots
                // at Circle/Rectangle (e.g. the standard Circle/Rectangle, or a component derived
                // from one overriding the value in its own state).
                bool elementIsCircleOrRectangle =
                    IsCircleOrRectangleRoot(ObjectFinder.Self.GetRootStandardElementSave(element));

                foreach (var state in element.AllStates)
                {
                    if (StripGradientColor1InState(state, element, elementIsCircleOrRectangle))
                    {
                        didChange = true;
                    }
                }
            }
            return didChange;
        }

        private static readonly string[] GradientColor1ChannelNames =
            new[] { "Red1", "Green1", "Blue1", "Alpha1" };

        private static bool IsCircleOrRectangleRoot(StandardElementSave? root)
        {
            return root != null && (root.Name == "Circle" || root.Name == "Rectangle");
        }

        private static bool StripGradientColor1InState(StateSave state, ElementSave element, bool elementIsCircleOrRectangle)
        {
            var toRemove = state.Variables
                .Where(v => v.Name != null && GradientColor1ChannelNames.Contains(GetLastNameSegment(v.Name)))
                .Where(v =>
                {
                    var sourceObject = v.SourceObject;
                    if (string.IsNullOrEmpty(sourceObject))
                    {
                        // Element-level channel: strip only when this element is a Circle/Rectangle.
                        return elementIsCircleOrRectangle;
                    }
                    // Instance-qualified channel: strip only when the instance roots at Circle/Rectangle.
                    var instance = element.Instances.FirstOrDefault(i => i.Name == sourceObject);
                    return instance != null
                        && IsCircleOrRectangleRoot(ObjectFinder.Self.GetRootStandardElementSave(instance));
                })
                .ToList();

            foreach (var variable in toRemove)
            {
                state.Variables.Remove(variable);
            }

            return toRemove.Count > 0;
        }

        private static bool MigrateRadiusInState(StateSave state)
        {
            const string radiusName = "Radius";

            // Snapshot first because Width/Height variables are added while iterating.
            var radiusVariables = state.Variables
                .Where(v => v.Name != null && GetLastNameSegment(v.Name) == radiusName && v.Value is float)
                .ToList();

            foreach (var radiusVariable in radiusVariables)
            {
                var prefix = radiusVariable.Name.Substring(0, radiusVariable.Name.Length - radiusName.Length);
                var diameter = (float)radiusVariable.Value! * 2f;

                SetOrAddFloat(state, prefix + "Width", diameter);
                SetOrAddFloat(state, prefix + "Height", diameter);

                state.Variables.Remove(radiusVariable);
            }

            return radiusVariables.Count > 0;
        }

        private static void SetOrAddFloat(StateSave state, string variableName, float value)
        {
            var existing = state.Variables.FirstOrDefault(v => v.Name == variableName);
            if (existing != null)
            {
                existing.Type = "float";
                existing.Value = value;
                existing.SetsValue = true;
            }
            else
            {
                state.Variables.Add(new VariableSave { Name = variableName, Type = "float", Value = value, SetsValue = true });
            }
        }

        private static string GetLastNameSegment(string variableName)
        {
            var lastDotIndex = variableName.LastIndexOf('.');
            return lastDotIndex < 0 ? variableName : variableName.Substring(lastDotIndex + 1);
        }
    }

    /// <summary>One instance a derived element's file did not list, which the loader added as DefinedByBase (#6597, #7059).</summary>
    /// <param name="Element">The derived screen or component whose file was out of date.</param>
    /// <param name="InstanceName">The instance's name.</param>
    /// <param name="InstanceBaseType">The instance's base type.</param>
    /// <param name="OwnerName">The name of the base element that owns the instance.</param>
    public record MissingBaseInstanceRepair(ElementSave Element, string InstanceName, string InstanceBaseType, string OwnerName);
}
