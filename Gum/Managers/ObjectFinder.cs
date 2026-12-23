using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using ToolsUtilities;

namespace Gum.Managers;

#region ReferenceType Enum
public enum ReferenceType
{
    InstanceOfType,
    ElementOfType,
    ContainedTypeInList,
    VariableReference,
    /// <summary>A variable whose value names the element, such as a ListBox's FrameworkElementTemplate. Found by the tool, not by ObjectFinder.</summary>
    ComponentVariable
}
#endregion

#region TypedElementReference

public class TypedElementReference
{
    /// <summary>
    /// The owner of the reference. This may be the owner of the StateSave that has a variable referending the type, 
    /// or the owner of the instance. If the element is an instance of the type, then this is the element that is referenced.
    /// </summary>
    public ElementSave? OwnerOfReferencingObject { get; set; }
    public StateSave? StateSave { get; set; }

    /// <summary>
    /// The object that is doing the referencing. This could be an InstanceSave, a VariableSave, a VariableListSave, or a BehaviorReference.
    /// </summary>
    public object ReferencingObject { get; set; }
    public ReferenceType ReferenceType { get; set; }

    public TypedElementReference(object referencingObject, ReferenceType referenceType)
    {
        ReferencingObject = referencingObject;
        ReferenceType = referenceType;
    }

    public override string ToString()
    {
        if(OwnerOfReferencingObject == null)
        {
            return $"{ReferenceType} {ReferencingObject}";
        }
        else
        {
            return $"{ReferenceType} {ReferencingObject} in {OwnerOfReferencingObject}";
        }
    }
}

#endregion

public interface IObjectFinder
{
    GumProjectSave? GumProjectSave { get; }
    ElementSave? GetElementSave(InstanceSave instance);
    ElementSave? GetElementSave(string elementName);
    List<ElementSave> GetBaseElements(ElementSave elementSave);

    /// <summary>
    /// The element named by <paramref name="element"/>'s <see cref="ElementSave.BaseType"/>, or null when it
    /// has no base type, the base is missing, or <paramref name="element"/> is part of a <c>BaseType</c> cycle
    /// (see <see cref="GetBaseTypeCycle"/>). Every walk up a base chain takes its next step through this method
    /// so a cycle ends the walk instead of overflowing the stack.
    /// </summary>
    ElementSave? GetBaseElement(ElementSave element);

    /// <summary>
    /// The elements of the <c>BaseType</c> cycle <paramref name="element"/> belongs to, starting with
    /// <paramref name="element"/> and following each base in turn (an element that is its own base returns just
    /// itself). Empty when <paramref name="element"/> is not part of a cycle, including when it only derives from one.
    /// </summary>
    IReadOnlyList<ElementSave> GetBaseTypeCycle(ElementSave element);

    /// <summary>
    /// Returns true if <paramref name="variableName"/> appears in <see cref="ElementSave.VariablesHiddenFromInstances"/>
    /// on <paramref name="elementSave"/> or any of its base types.
    /// </summary>
    bool IsVariableHiddenRecursively(ElementSave elementSave, string variableName);

    /// <summary>
    /// True when <paramref name="variableName"/> is the left-hand side of a
    /// <see cref="BehaviorSave.ToolOnlyVariableReferences"/> entry on any behavior of
    /// <paramref name="elementSave"/> or of any element in its <c>BaseType</c> chain. Such a
    /// variable is derived from a Forms property (and materialized for design-time preview), not
    /// authored by the user.
    /// </summary>
    bool IsVariableDrivenByToolOnlyReference(ElementSave elementSave, string variableName);
}

public class ObjectFinder : IObjectFinder
{
    #region Fields/Properties


    /// <summary>
    /// While the cache is on, maps a name (ignoring case) to every element a lookup by that name can return,
    /// so each lookup is one hash and returns what the uncached scan returns. Elements do not prefix their type
    /// so a Screen would be "MainScreen" rather than "Screens/MainScreen"
    /// </summary>
    Dictionary<string, CachedElements>? cachedDictionary;

    /// <summary>
    /// The elements whose names match one cache key ignoring case. Screens and Components keep the first match
    /// in project order, as the uncached scans do. Standards are compared by exact name, so every case variant
    /// is kept, in project order.
    /// </summary>
    private sealed class CachedElements
    {
        public ScreenSave? Screen;
        public ComponentSave? Component;
        public StandardElementSave? FirstStandard;
        public List<StandardElementSave>? OtherStandards;

        public StandardElementSave? GetStandard(string exactName)
        {
            if (FirstStandard != null && FirstStandard.Name == exactName)
            {
                return FirstStandard;
            }
            if (OtherStandards != null)
            {
                foreach (StandardElementSave standard in OtherStandards)
                {
                    if (standard.Name == exactName)
                    {
                        return standard;
                    }
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Standard Elements registered via <see cref="RegisterFallbackStandardElements"/>, consulted by
    /// <see cref="GetStandardElement"/> only when no match is found in <see cref="GumProjectSave"/>.
    /// </summary>
    Dictionary<string, StandardElementSave>? _fallbackStandardElements;

    static ObjectFinder _processWide = new ObjectFinder();

    /// <summary>
    /// The project lookup of the current <see cref="GumContext"/>. With one service, or none (the Gum
    /// tool, FlatRedBall), this is the single process-wide instance it always was; each further service
    /// has its own, so loading a second project does not replace the first one's.
    /// </summary>
    public static ObjectFinder Self
    {
        get
        {
            if (_threadOverride != null)
            {
                return _threadOverride;
            }

            GumContext? context = GumContext.Current;
            if (context == null || context.AdoptsProcessStatics)
            {
                return _processWide;
            }
            return context.ObjectFinder ??= new ObjectFinder();
        }
        private set => _processWide = value;
    }

    [ThreadStatic]
    static ObjectFinder? _threadOverride;

    /// <summary>
    /// Makes <see cref="Self"/> return <paramref name="finder"/> on the calling thread until the result is
    /// disposed, leaving every other thread on the real one. Work that must look up elements in a project it
    /// is loading uses this instead of assigning <see cref="GumProjectSave"/> on <see cref="Self"/>, which is
    /// the tool's own project and which another thread (the UI) is reading at the same time. Dispose on the
    /// thread that called this.
    /// </summary>
    public static IDisposable UseOnThisThread(ObjectFinder finder) => new ThreadOverrideScope(finder);

    private sealed class ThreadOverrideScope : IDisposable
    {
        private readonly ObjectFinder? _previous;

        public ThreadOverrideScope(ObjectFinder finder)
        {
            _previous = _threadOverride;
            _threadOverride = finder;
        }

        public void Dispose() => _threadOverride = _previous;
    }

    /// <summary>
    /// The currently-loaded GumProjectSave.
    /// </summary>
    public GumProjectSave? GumProjectSave
    {
        get;
        set;
    }

    #endregion

    #region Cache enable/disable

    private int cacheEnableCount;

    public void ForceResetCache()
    {
        cacheEnableCount = 0;
        EnableCache();
    }

    /// <summary>
    /// Enables caching of all elements in the project. If cache was previously disabled,
    /// then this creates the cache and holds it until DisableCache is called. If cache was
    /// already enabled, this increments the count. Any call to enable cache should be paired
    /// with a DisableCache call.
    /// </summary>
    public void EnableCache()
    {
        cacheEnableCount++;
        if (cacheEnableCount == 1)
        {
            cachedDictionary = BuildElementCache(GumProjectSave);
            _cachedVariableContainers = null;
        }
    }

    private static Dictionary<string, CachedElements> BuildElementCache(GumProjectSave? gumProject)
    {
        Dictionary<string, CachedElements> cache = new(StringComparer.OrdinalIgnoreCase);
        if (gumProject == null)
        {
            return cache;
        }

        // Duplicate names are not valid, but they must not break the cache: the first one wins, as in the scans.
        foreach (var screen in gumProject.Screens)
        {
            if (screen.Name == null)
            {
                throw new InvalidOperationException("The Gum project includes a screen with a null name");
            }
            GetOrAddCacheEntry(cache, screen.Name).Screen ??= screen;
        }

        foreach (var component in gumProject.Components)
        {
            GetOrAddCacheEntry(cache, component.Name).Component ??= component;
        }

        foreach (var standard in gumProject.StandardElements)
        {
            CachedElements entry = GetOrAddCacheEntry(cache, standard.Name);
            if (entry.FirstStandard == null)
            {
                entry.FirstStandard = standard;
            }
            else
            {
                (entry.OtherStandards ??= new List<StandardElementSave>()).Add(standard);
            }
        }

        return cache;
    }

    private static CachedElements GetOrAddCacheEntry(Dictionary<string, CachedElements> cache, string name)
    {
        if (!cache.TryGetValue(name, out CachedElements? entry))
        {
            entry = new CachedElements();
            cache.Add(name, entry);
        }
        return entry;
    }

    /// <summary>
    /// Disables the in-memory cache for dictionary lookups, releasing any cached data if no other cache enables
    /// remain active. This should be called every time EnableCache is called.
    /// </summary>
    /// <remarks>If multiple cache enable calls have been made, the cache will only be disabled after
    /// all corresponding disables have been called. Once disabled, subsequent lookups will not use cached data
    /// until the cache is re-enabled.</remarks>
    public void DisableCache()
    {
        if(cacheEnableCount > 0)
        {
            cacheEnableCount--;
            if (cacheEnableCount == 0)
            {
                cachedDictionary = null;
                _cachedVariableContainers = null;
            }
        }
        else
        {
            cachedDictionary = null;
            _cachedVariableContainers = null;
        }
    }

    #endregion

    #region Fallback Standard Elements

    /// <summary>
    /// Registers Standard Element definitions to fall back to when <see cref="GetStandardElement"/>
    /// can't find a match in the currently-loaded <see cref="GumProjectSave"/> (typically because no
    /// project is loaded at all, as happens in a code-only game). An entry with the same
    /// <see cref="ElementSave.Name"/> as an existing registration overwrites it (last write wins),
    /// matching the idempotent-registration convention used by
    /// <c>GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType</c>. A loaded project's own
    /// Standard Elements always take priority over these fallbacks.
    /// </summary>
    public void RegisterFallbackStandardElements(IEnumerable<StandardElementSave> standards)
    {
        _fallbackStandardElements ??= new Dictionary<string, StandardElementSave>();

        foreach (StandardElementSave standard in standards)
        {
            _fallbackStandardElements[standard.Name] = standard;
        }
    }

    /// <summary>
    /// Clears all Standard Elements registered via <see cref="RegisterFallbackStandardElements"/>.
    /// Since <see cref="Self"/> is a cross-test singleton, unit tests must call this between runs so
    /// a fallback registered by one test doesn't leak into an unrelated one.
    /// </summary>
    public void ClearFallbackStandardElements()
    {
        _fallbackStandardElements = null;
    }

    #endregion

    #region Get Element (Screen/Component/StandardElement)

    /// <summary>
    /// Returns the ScreenSave with matching name in the current glue project. Case is ignored when making name comparisons
    /// </summary>
    /// <param name="screenName"></param>
    /// <returns></returns>
    public ScreenSave? GetScreen(string? screenName)
    {
        if(cachedDictionary != null)
        {
            if (screenName != null && cachedDictionary.TryGetValue(screenName, out CachedElements? cached))
            {
                return cached.Screen;
            }
        }
        else
        {
            GumProjectSave? gps = GumProjectSave;

            if (gps != null)
            {
                foreach (ScreenSave screenSave in gps.Screens)
                {
                    // Since the screen name may come from a file we want to ignore case:
                    //if (screenSave.Name == screenName)
                    if (screenSave.Name.Equals(screenName, StringComparison.OrdinalIgnoreCase))
                    {
                        return screenSave;
                    }
                }

            }
        }

        return null;
    }

    public ComponentSave? GetComponent(InstanceSave instance) => GetComponent(instance.BaseType);

    public ComponentSave? GetComponent(string? componentName)
    {
        if (cachedDictionary != null)
        {
            if (componentName != null && cachedDictionary.TryGetValue(componentName, out CachedElements? cached))
            {
                return cached.Component;
            }
        }
        else
        {
            GumProjectSave? gps = GumProjectSave;

            if (gps != null)
            {
                foreach (ComponentSave componentSave in gps.Components)
                {
                    // Since the component name may come from a file name we want
                    // to ignore case:
                    //if (componentSave.Name == componentName)
                    if (componentSave.Name.Equals(componentName, StringComparison.OrdinalIgnoreCase))
                    {
                        return componentSave;
                    }
                }

            }
        }

        return null;
    }

    public StandardElementSave? GetStandardElement(string? elementName)
    {
        if (elementName == null)
        {
            return null;
        }
        if (cachedDictionary != null)
        {
            if (cachedDictionary.TryGetValue(elementName, out CachedElements? cached)
                && cached.GetStandard(elementName) is StandardElementSave cachedStandard)
            {
                return cachedStandard;
            }
        }
        else
        {
            GumProjectSave? gps = GumProjectSave;

            if (gps != null)
            {
                foreach (StandardElementSave elementSave in gps.StandardElements)
                {
                    if (elementSave.Name == elementName)
                    {
                        return elementSave;
                    }
                }

            }
        }

        if (_fallbackStandardElements != null && _fallbackStandardElements.TryGetValue(elementName, out StandardElementSave? fallback))
        {
            return fallback;
        }

        return null;
    }

    /// <summary>
    /// Returns the Component or Standard Element the argument instance is made from. Screens are skipped
    /// because an instance can never be a Screen, so a Screen sharing the name does not hide the Component.
    /// </summary>
    /// <param name="instance">The instance to find the matching element for</param>
    /// <returns>The matching ElementSave, or null if none is found</returns>
    public ElementSave? GetElementSave(InstanceSave instance)
    {
        return (ElementSave?)GetComponent(instance.BaseType) ?? GetStandardElement(instance.BaseType);
    }

    /// <summary>
    /// Returns the ElementSave (Screen, Component, or Standard Element) for the argument elementName. The name should be relative to its directory, so
    /// if looking for MainMenu, then this should pass "MainMenu" and not "Screens/MainMenu"
    /// </summary>
    /// <param name="elementName">The name of the ElementSave to search for</param>
    /// <returns>The matching ElementSave, or null if none is found</returns>
    public ElementSave? GetElementSave(string? elementName)
    {
        if(elementName == null)
        {
            return null;
        }
        if(cachedDictionary != null)
        {
            if(cachedDictionary.TryGetValue(elementName, out CachedElements? cached))
            {
                ElementSave? match = (ElementSave?)cached.Screen ?? (ElementSave?)cached.Component ?? cached.GetStandard(elementName);
                if (match != null)
                {
                    return match;
                }
            }
            if(_fallbackStandardElements != null && _fallbackStandardElements.TryGetValue(elementName, out StandardElementSave? fallback))
            {
                return fallback;
            }
        }
        else
        {
            var screenSave = GetScreen(elementName);
            if (screenSave != null)
            {
                return screenSave;
            }

            var componentSave = GetComponent(elementName);
            if (componentSave != null)
            {
                return componentSave;
            }

            var standardElementSave = GetStandardElement(elementName);
            if (standardElementSave != null)
            {
                return standardElementSave;
            }
        }

        // If we got here there's nothing by the argument name
        return null;

    }

    /// <summary>
    /// Returns the element named <paramref name="elementName"/>, or throws when the loaded project has
    /// none. The message says whether <c>gumcli pack --shake</c> trimmed it (listed in
    /// <see cref="GumProjectSave.TrimmedElements"/>) or it was never there. Generated code uses this;
    /// <see cref="GetElementSave(string?)"/> keeps returning null for callers that probe.
    /// </summary>
    public ElementSave GetRequiredElementSave(string elementName)
    {
        ElementSave? element = GetElementSave(elementName);
        if (element != null)
        {
            return element;
        }

        if (GumProjectSave?.TrimmedElements.Contains(elementName) == true)
        {
            throw new InvalidOperationException(
                $"'{elementName}' was trimmed by gumcli pack --shake because nothing in the project reaches it. " +
                $"Pack with --keep {elementName}, or list it in the --roots file.");
        }
        throw new InvalidOperationException(
            $"Could not find an element named {elementName} - did you forget to load a Gum project?");
    }

    /// <summary>
    /// Returns a list of Elements that include InstanceSaves that use the argument
    /// elementSave as their BaseType, or that use an ElementSave deriving from elementSave
    /// as their BaseType.
    /// </summary>
    /// <param name="elementSave">The ElementSave to search for.</param>
    /// <param name="list">An optional list to fill. If null, a new list will be created. This can help reduce allocation if this method is called frequently.</param>
    /// <param name="foundInstances">An optional list of InstanceSaves to fill with the instances that reference the argument elementSave. If null, instances will not be recorded.</param>
    /// <returns>A List containing all Elements</returns>
    public List<ElementSave> GetElementsReferencing(ElementSave elementSave, List<ElementSave>? list = null, List<InstanceSave>? foundInstances = null)
    {
        System.Diagnostics.Debug.Assert(this.GumProjectSave != null, "GumProjectSave cannot be null when calling GetElementsReferencing");
        if(elementSave == null)
        {
            throw new ArgumentNullException(nameof(elementSave));
        }
        if (list == null)
        {
            list = new List<ElementSave>();
        }

        foreach (ElementSave screen in this.GumProjectSave.Screens)
        {
            foreach (InstanceSave instanceSave in screen.Instances)
            {
                ElementSave? elementForInstance = this.GetElementSave(instanceSave);

                if (elementForInstance != null && elementForInstance.IsOfType(elementSave.Name))
                {
                    list.Add(screen);

                    // If we want a list of instances
                    // then we don't want to break on a
                    // found instance - we want to continue
                    // to find all of them.
                    if (foundInstances != null)
                    {
                        foundInstances.Add(instanceSave);
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }

        foreach (ComponentSave component in this.GumProjectSave.Components)
        {
            foreach (InstanceSave instanceSave in component.Instances)
            {
                ElementSave? elementForInstance = this.GetElementSave(instanceSave);
                
                if (elementForInstance != null && elementForInstance.IsOfType(elementSave.Name))
                {
                    list.Add(component);

                    // If we want a list of instances
                    // then we don't want to break on a
                    // found instance - we want to continue
                    // to find all of them.
                    if (foundInstances != null)
                    {
                        foundInstances.Add(instanceSave);
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }



        return list;
    }

    public List<ElementSave> GetElementsReferencing(string partialFileName)
    {
        if (GumProjectSave == null)
        {
            return new List<ElementSave>();
        }

        partialFileName = partialFileName.ToLower().Replace("\\", "/");

        List<ElementSave> referencingElements = new List<ElementSave>();
        foreach (ElementSave element in GumProjectSave.AllElements)
        {
            List<string> files = GetFilesReferencedBy(element);
            if (files.Any(file => file.ToLower().Replace("\\", "/").Contains(partialFileName)))
            {
                referencingElements.Add(element);
            }
        }

        return referencingElements;
    }

    public List<ElementSave> GetElementsReferencingRecursively(ElementSave elementSave)
    {
        List<ElementSave> typesToGoThrough = new List<ElementSave>();
        List<ElementSave> toReturn = new List<ElementSave>();
        List<ElementSave> typesFoundOnLastPass = new List<ElementSave>();

        typesToGoThrough.Add(elementSave);

        while (typesToGoThrough.Count != 0)
        {
            typesFoundOnLastPass.Clear();

            GetElementsReferencing(typesToGoThrough[0], typesFoundOnLastPass);

            foreach (var type in typesFoundOnLastPass)
            {
                if (!toReturn.Contains(type))
                {

                    toReturn.Add(type);
                    typesToGoThrough.Add(type);
                }
            }


            typesToGoThrough.RemoveAt(0);
        }

        return toReturn;
    }

    public ElementSave? GetContainerOf(StateSaveCategory category)
    {
        if(GumProjectSave != null)
        {
            foreach(var screen in GumProjectSave.Screens)
            {
                if(screen.Categories.Contains(category))
                {
                    return screen;
                }
            }
            foreach (var component in GumProjectSave.Components)
            {
                if (component.Categories.Contains(category))
                {
                    return component;
                }
            }
            foreach (var standardElement in GumProjectSave.StandardElements)
            {
                if (standardElement.Categories.Contains(category))
                {
                    return standardElement;
                }
            }
        }

        return null;
    }

    public BehaviorSave? GetBehaviorContainerOf(InstanceSave instance)
    {
        if (GumProjectSave != null)
        {
            foreach (var behavior in GumProjectSave.Behaviors)
            {
                if (behavior.RequiredInstances.Contains(instance))
                {
                    return behavior;
                }
            }
        }
        return null;
    }

    public ElementSave? GetElementContainerOf(InstanceSave instanceSave)
    {
        if (GumProjectSave != null)
        {
            foreach (var screen in GumProjectSave.Screens)
            {
                if (screen.Instances.Contains(instanceSave))
                {
                    return screen;
                }
            }
            foreach (var component in GumProjectSave.Components)
            {
                if (component.Instances.Contains(instanceSave))
                {
                    return component;
                }
            }
            // Standard elements don't have instances... for now?
            //foreach (var standardElement in GumProjectSave.StandardElements)
            //{
            //    if (standardElement.Instances.Contains(instance))
            //    {
            //        return standardElement;
            //    }
            //}
        }
        return null;
    }

    [Obsolete("GetElementContainerOf to clearly indicate that the method does not return behaviors. ")]
    public ElementSave? GetContainerOf(InstanceSave instance) =>
        GetElementContainerOf(instance);

    public ElementSave? GetContainerOf(VariableSave variable)
    {
        if (GumProjectSave == null)
        {
            return null;
        }

        // While the cache is on, a map from each variable to its owner replaces the scan of every state in the
        // project. A hit is confirmed against the owner because variables can move while the cache is on; a miss
        // or a stale hit falls back to the scan, so the result is always the scan's.
        if (cachedDictionary != null)
        {
            _cachedVariableContainers ??= BuildVariableContainerMap(GumProjectSave);
            if (_cachedVariableContainers.TryGetValue(variable, out ElementSave? cachedOwner)
                && ElementOwnsVariable(cachedOwner, variable))
            {
                return cachedOwner;
            }
        }

        foreach (var element in GumProjectSave.AllElements)
        {
            if (ElementOwnsVariable(element, variable))
            {
                return element;
            }
        }
        return null;
    }

    private Dictionary<VariableSave, ElementSave>? _cachedVariableContainers;

    private static Dictionary<VariableSave, ElementSave> BuildVariableContainerMap(GumProjectSave project)
    {
        // The default comparer, like the scan's List.Contains.
        Dictionary<VariableSave, ElementSave> map = new();
        foreach (var element in project.AllElements)
        {
            foreach (var state in element.AllStates)
            {
                foreach (var variable in state.Variables)
                {
                    // First owner wins, matching the scan's order.
                    map.TryAdd(variable, element);
                }
            }
        }
        return map;
    }

    private static bool ElementOwnsVariable(ElementSave element, VariableSave variable)
    {
        foreach (var state in element.AllStates)
        {
            if (state.Variables.Contains(variable))
            {
                return true;
            }
        }
        return false;
    }

    public ElementSave? GetElementContainerOf(VariableListSave variableList)
    {
        if (GumProjectSave == null)
        {
            return null;
        }
        foreach (var element in GumProjectSave.AllElements)
        {
            foreach (var state in element.AllStates)
            {
                if (state.VariableLists.Contains(variableList))
                {
                    return element;
                }
            }
        }
        return null;
    }

    public List<ElementSave> GetElementsReferencing(BehaviorSave behavior)
    {
        List<ElementSave> referencingElements = new List<ElementSave>();
        if (GumProjectSave == null)
        {
            return referencingElements;
        }
        foreach(var component in GumProjectSave.Components)
        {
            if(component.Behaviors.Any(item => item.BehaviorName == behavior.Name))
            {
                referencingElements.Add(component);
            }
        }

        foreach (var screen in GumProjectSave.Screens)
        {
            if (screen.Behaviors.Any(item => item.BehaviorName == behavior.Name))
            {
                referencingElements.Add(screen);
            }
        }


        return referencingElements;
    }


    #endregion

    #region Get Elements by inheritance

    public StandardElementSave? GetRootStandardElementSave(ElementSave? elementSave)
    {
        if (elementSave == null)
        {
            return null;
        }

        if (elementSave is ScreenSave)
        {
            // This will be null at the time of this writing, but may change in the future so we'll leave it here to do a proper check.

            return ObjectFinder.Self.GetElementSave("Screen") as StandardElementSave;
        }
        while (!(elementSave is StandardElementSave) && !string.IsNullOrEmpty(elementSave?.BaseType))
        {
            elementSave = GetBaseElement(elementSave);
        }

        return elementSave as StandardElementSave;
    }

    public StandardElementSave? GetRootStandardElementSave(InstanceSave instanceSave)
    {
        return GetRootStandardElementSave(instanceSave.GetBaseElementSave());
    }

    public ICollection<ElementSave> GetElementsInheritingFrom(ElementSave element)
    {
        List<ElementSave> toReturn = new List<ElementSave>();

        FillListWithElementsInheriting(element, toReturn);

        return toReturn;
    }

    private void FillListWithElementsInheriting(ElementSave element, List<ElementSave> listToAddTo)
    {
        if(element == null)
        {
            throw new ArgumentNullException(nameof(element));
        }
        if (GumProjectSave == null)
        {
            return;
        }

        if(element is ScreenSave)
        {
            // An element in a BaseType cycle has no base, so nothing inherits through it.
            var screensInheriting = GumProjectSave.Screens
                .Where(item => item.BaseType == element.Name && !IsInBaseTypeCycle(item))
                .ToArray();

            listToAddTo.AddRange(screensInheriting);

            foreach(var screen in screensInheriting)
            {
                FillListWithElementsInheriting(screen, listToAddTo);
            }
        }
        else
        {
            var componentsInheriting = GumProjectSave.Components
                .Where(item => item.BaseType == element.Name && !IsInBaseTypeCycle(item))
                .ToArray();

            listToAddTo.AddRange(componentsInheriting);

            foreach(var component in componentsInheriting)
            {
                FillListWithElementsInheriting(component, listToAddTo);
            }
        }

    }

    private void FillListWithBaseElements(ElementSave element, List<ElementSave> listToAddTo)
    {
        // An element in a BaseType cycle has no base, so this ends even for a circular project.
        ElementSave? baseElement = GetBaseElement(element);

        while (baseElement != null)
        {
            listToAddTo.Add(baseElement);

            baseElement = GetBaseElement(baseElement);
        }
    }

    /// <inheritdoc/>
    public ElementSave? GetBaseElement(ElementSave element)
    {
        if (string.IsNullOrWhiteSpace(element.BaseType))
        {
            return null;
        }

        ElementSave? baseElement = GetElementSave(element.BaseType);

        return baseElement != null && !IsInBaseTypeCycle(element) ? baseElement : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> GetBaseTypeCycle(ElementSave element)
    {
        List<ElementSave> cycle = new List<ElementSave>();

        if (IsInBaseTypeCycle(element))
        {
            ElementSave? current = element;
            do
            {
                cycle.Add(current!);
                current = GetElementSave(current!.BaseType);
            }
            while (current != null && current != element);
        }

        return cycle;
    }

    private bool IsInBaseTypeCycle(ElementSave element)
    {
        // Following BaseType from an element on a cycle returns to the element within as many steps as the
        // project has elements; a walk that has not returned by then is on a tail leading into a cycle.
        int maxSteps = GumProjectSave != null
            ? GumProjectSave.Screens.Count + GumProjectSave.Components.Count + GumProjectSave.StandardElements.Count
            : 0;

        ElementSave? current = element;
        for (int step = 0; step <= maxSteps; step++)
        {
            current = string.IsNullOrWhiteSpace(current!.BaseType) ? null : GetElementSave(current.BaseType);

            if (current == null)
            {
                return false;
            }
            if (current == element)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns a list of ElementSaves inheriting from the argument elementSave, with the most derived first in the list, and the most base last in the list
    /// </summary>
    /// <param name="elementSave">The element for which to get the inheritance list.</param>
    /// <returns>The list, with the most derived (direct inheritance) first.</returns>
    public List<ElementSave> GetBaseElements(ElementSave elementSave)
    {
        var toReturn = new List<ElementSave>();

        FillListWithBaseElements(elementSave, toReturn);

        return toReturn;
    }

    /// <inheritdoc/>
    public bool IsVariableDrivenByToolOnlyReference(ElementSave elementSave, string variableName)
    {
        ElementSave? current = elementSave;
        while (current != null)
        {
            foreach (ElementBehaviorReference behaviorReference in current.Behaviors)
            {
                BehaviorSave? behavior = GetBehavior(behaviorReference);
                if (behavior == null)
                {
                    continue;
                }

                foreach (string referenceLine in behavior.ToolOnlyVariableReferences)
                {
                    int equalsIndex = referenceLine.IndexOf('=');
                    if (equalsIndex >= 0 && referenceLine.Substring(0, equalsIndex).Trim() == variableName)
                    {
                        return true;
                    }
                }
            }

            current = GetBaseElement(current);
        }

        return false;
    }

    /// <inheritdoc/>
    public bool IsVariableHiddenRecursively(ElementSave elementSave, string variableName)
    {
        var current = elementSave;
        while (current != null)
        {
            if (current.VariablesHiddenFromInstances?.Contains(variableName) == true)
            {
                return true;
            }
            current = GetBaseElement(current);
        }
        return false;
    }

    #endregion

    #region Get Files

    private const Gum.Bundle.GumBundleInclusion AllInclusions =
        Gum.Bundle.GumBundleInclusion.Core |
        Gum.Bundle.GumBundleInclusion.FontCache |
        Gum.Bundle.GumBundleInclusion.ExternalFiles;

    public IEnumerable<string> GetAllFilesInProject()
    {
        return GetAllFilesInProject(AllInclusions);
    }

    /// <summary>
    /// Enumerates the project's referenced files, restricted to the given categories. Excluding
    /// <see cref="Gum.Bundle.GumBundleInclusion.FontCache"/> is dramatically cheaper - font-cache
    /// enumeration resolves every text instance's effective font, which dominates the walk - so
    /// callers that don't need individual .fnt/.png paths should leave that flag off.
    /// </summary>
    public IEnumerable<string> GetAllFilesInProject(Gum.Bundle.GumBundleInclusion inclusion)
    {
        return CollectReferencedFilesViaWalker(scopeElement: null, inclusion).Distinct();
    }

    /// <param name="inclusion">The categories of files to list.</param>
    /// <param name="fontReferences">Fonts already collected for this project, reused by the walk; see
    /// <see cref="Gum.Bundle.FontReferenceCache"/> for when sharing one is valid. Null collects them.</param>
    public IEnumerable<string> GetAllFilesInProject(Gum.Bundle.GumBundleInclusion inclusion, Gum.Bundle.FontReferenceCache? fontReferences)
    {
        return CollectReferencedFilesViaWalker(scopeElement: null, inclusion, fontReferences: fontReferences).Distinct();
    }

    /// <param name="inclusion">The categories of file to report.</param>
    /// <param name="resolveFontFiles">
    /// False skips resolving every Text instance's effective font (see
    /// <see cref="Gum.Bundle.GumProjectDependencyWalker.ResolveFontFiles"/>), the bulk of the walk's cost.
    /// </param>
    public IEnumerable<string> GetAllFilesInProject(Gum.Bundle.GumBundleInclusion inclusion, bool resolveFontFiles)
    {
        return CollectReferencedFilesViaWalker(scopeElement: null, inclusion, resolveFontFiles).Distinct();
    }

    public List<string> GetFilesReferencedBy(ElementSave element)
    {
        return CollectReferencedFilesViaWalker(scopeElement: element, AllInclusions).Distinct().ToList();
    }

    private List<string> CollectReferencedFilesViaWalker(ElementSave? scopeElement, Gum.Bundle.GumBundleInclusion inclusion,
        bool resolveFontFiles = true, Gum.Bundle.FontReferenceCache? fontReferences = null) =>
        PrepareReferencedFiles(scopeElement, inclusion, resolveFontFiles, fontReferences)();

    /// <summary>
    /// Reads from the project what <see cref="GetAllFilesInProject(Gum.Bundle.GumBundleInclusion, Gum.Bundle.FontReferenceCache?)"/>
    /// needs and returns the rest, which checks the disk using only strings, so it may run on another thread
    /// and lists the files the project referenced when this was called.
    /// </summary>
    public Func<List<string>> PrepareAllFilesInProject(Gum.Bundle.GumBundleInclusion inclusion, Gum.Bundle.FontReferenceCache? fontReferences)
    {
        Func<List<string>> files = PrepareReferencedFiles(scopeElement: null, inclusion, resolveFontFiles: true, fontReferences);
        return () => files().Distinct().ToList();
    }

    private Func<List<string>> PrepareReferencedFiles(ElementSave? scopeElement, Gum.Bundle.GumBundleInclusion inclusion,
        bool resolveFontFiles, Gum.Bundle.FontReferenceCache? fontReferences)
    {
        // Referenced files resolve relative to the project file; a project without one (new and unsaved) has none to report.
        if (GumProjectSave == null || string.IsNullOrEmpty(GumProjectSave.FullFileName))
        {
            return () => new List<string>();
        }

        string gumProjectDirectory = FileManager.GetDirectory(GumProjectSave.FullFileName!);

        Gum.Bundle.GumProjectDependencyWalker walker = new Gum.Bundle.GumProjectDependencyWalker
        {
            ResolveFontFiles = resolveFontFiles,
            FontReferences = fontReferences
        };
        Gum.Bundle.PreparedWalk walk = walker.Prepare(
            GumProjectSave,
            gumProjectDirectory,
            inclusion,
            scopeElement);

        // Walker emits relative-to-project paths (forward-slashed). Existing callers expect
        // absolute paths normalized through FilePath. Skip the .gumx itself to match the
        // historical contract — it was never returned by these methods.
        string gumxFileName = string.IsNullOrEmpty(GumProjectSave.FullFileName)
            ? string.Empty
            : Path.GetFileName(GumProjectSave.FullFileName);

        return () => ToAbsolutePaths(walk.Run(), gumProjectDirectory, gumxFileName);
    }

    private static List<string> ToAbsolutePaths(Gum.Bundle.WalkResult walkResult, string gumProjectDirectory, string gumxFileName)
    {
        List<string> result = new List<string>();
        foreach (string relative in walkResult.AllIncludedFiles)
        {
            if (!string.IsNullOrEmpty(gumxFileName)
                && string.Equals(relative, gumxFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            // Paths stored in SourceFile/CustomFontFile may be absolute (rooted) — preserve those
            // verbatim. Pure-relative walker output (e.g. "Components/X.gucx", "FontCache/foo.fnt")
            // gets the project directory prepended so callers see absolute paths as before.
            string absolute = Path.IsPathRooted(relative) ? relative : gumProjectDirectory + relative;
            result.Add(new FilePath(absolute).StandardizedCaseSensitive);
        }
        return result;
    }

    #endregion

    #region Get Instance

    /// <summary>
    /// The instance a dotted path such as "Outer.Middle.Slot" names, one instance per segment, the way
    /// GraphicalUiElement.GetGraphicalUiElementByName resolves it at runtime. Null when any segment is missing.
    /// </summary>
    public InstanceSave? GetInstanceRecursively(ElementSave element, string instanceName)
    {
        var indexOfDot = instanceName.IndexOf('.');
        var firstName = indexOfDot == -1 ? instanceName : instanceName.Substring(0, indexOfDot);
        InstanceSave? instance = element.Instances.FirstOrDefault(item => item.Name == firstName);
        if (instance == null || indexOfDot == -1)
        {
            return instance;
        }

        var instanceElement = GetElementSave(instance);
        return instanceElement == null
            ? null
            : GetInstanceRecursively(instanceElement, instanceName.Substring(indexOfDot + 1));
    }

    public string? GetDefaultChildName(InstanceSave targetInstance, StateSave? stateSave = null)
    {
        string? defaultChild = null;
        // check if the target instance is a ComponentSave. If so, use the RecursiveVariableFinder to get its DefaultChildContainer property
        var targetInstanceComponent = ObjectFinder.Self.GetComponent(targetInstance);
        if (targetInstanceComponent != null)
        {
            var instanceContainer = ObjectFinder.Self.GetElementContainerOf(targetInstance);

            // A component instance lives in a screen or component, so the container is found.
            var recursiveVariableFinder = new RecursiveVariableFinder(stateSave ?? instanceContainer!.DefaultState!);
            defaultChild = recursiveVariableFinder.GetValue<string>($"{targetInstance.Name}.DefaultChildContainer");


            if (defaultChild != null)
            {
                var instanceInComponent = targetInstanceComponent.GetInstance(defaultChild);

                if (instanceInComponent != null)
                {
                    var innerChild = GetDefaultChildName(instanceInComponent, targetInstanceComponent.DefaultState);

                    if (!string.IsNullOrEmpty(innerChild))
                    {
                        defaultChild += "." + innerChild;
                    }
                }
            }

        }

        return defaultChild;
    }

    #endregion

    #region Get BehaviorSave

    public BehaviorSave? GetBehavior(ElementBehaviorReference behaviorReference)
    {
        var behaviorName = behaviorReference.BehaviorName;
        if(behaviorName != null)
        {
            return GetBehavior(behaviorName);
        }
        else
        {
            return null;
        }
    }

    public BehaviorSave? GetBehavior(string behaviorName)
    {
        var behaviors = GumProjectSave!.Behaviors;

        foreach (var behavior in behaviors)
        {
            if (behavior.Name == behaviorName)
            {
                return behavior;
            }
        }

        return null;
    }

    #endregion

    /// <summary>
    /// Returns the project-qualified name of <paramref name="element"/> — the element-path prefix
    /// (<c>Screens/</c>, <c>Components/</c>, or <c>Standards/</c>) followed by the element name, e.g.
    /// <c>Components/MyComp</c>. This is the form used as the left part of qualified variable names and as
    /// the element segment of variable references.
    /// </summary>
    public string GetQualifiedElementName(ElementSave element)
    {
        return ElementReference.GetQualifiedName(element, element.Name);
    }

    /// <summary>
    /// Returns a list of TypedElementReferences which include all items that reference the argument element.
    /// </summary>
    /// <param name="element">The argument element.</param>
    /// <returns>All referenced to this.</returns>
    public List<TypedElementReference> GetElementReferencesToThis(ElementSave element)
    {
        var elementName = element.Name;
        var elementQualifiedName = GetQualifiedElementName(element);

        List<TypedElementReference> references = new List<TypedElementReference>();
        if (GumProjectSave == null)
        {
            return references;
        }
        foreach (var screen in GumProjectSave.Screens)
        {
            foreach (var instanceInScreen in screen.Instances)
            {
                if (instanceInScreen.BaseType == elementName)
                {
                    references.Add(new TypedElementReference(instanceInScreen, ReferenceType.InstanceOfType)
                    {
                        OwnerOfReferencingObject = screen
                    });
                }
            }

            foreach (var variable in screen.DefaultState!.Variables.Where(item => item.GetRootName() == "ContainedType" || item.GetRootName() == "Contained Type"))
            {
                if (variable.Value as string == elementName)
                {
                    references.Add(new TypedElementReference(variable, ReferenceType.ContainedTypeInList)
                    {
                        OwnerOfReferencingObject = screen
                    });
                }
            }

            AddVariableReferences(references, screen, elementQualifiedName);
        }

        foreach (var component in GumProjectSave.Components)
        {
            if (component.BaseType == elementName)
            {
                references.Add(new TypedElementReference(component, ReferenceType.ElementOfType));
            }

            foreach (var instanceInScreen in component.Instances)
            {
                if (instanceInScreen.BaseType == elementName)
                {
                    references.Add(new TypedElementReference(instanceInScreen, ReferenceType.InstanceOfType)
                    {
                        OwnerOfReferencingObject = component
                    });
                }
            }

            foreach (var variable in component.DefaultState!.Variables.Where(item => item.GetRootName() == "ContainedType" || item.GetRootName() == "Contained Type"))
            {
                if (variable.Value as string == elementName)
                {
                    references.Add(new TypedElementReference(variable, ReferenceType.ContainedTypeInList)
                    {
                        OwnerOfReferencingObject = component
                    });
                }
            }

            AddVariableReferences(references, component, elementQualifiedName);
        }

        foreach(var standard in GumProjectSave.StandardElements)
        {
            AddVariableReferences(references, standard, elementQualifiedName);
        }

        return references;
    }

    /// <summary>
    /// The <see cref="ReferenceType.VariableReference"/> entries of <see cref="GetElementReferencesToThis"/>, without
    /// looking at every instance and variable in the project.
    /// </summary>
    public List<TypedElementReference> GetVariableReferencesToThis(ElementSave element)
    {
        List<TypedElementReference> references = new List<TypedElementReference>();
        if (GumProjectSave is { } project)
        {
            string elementQualifiedName = GetQualifiedElementName(element);
            foreach (ElementSave owner in project.Screens.Cast<ElementSave>().Concat(project.Components).Concat(project.StandardElements))
            {
                AddVariableReferences(references, owner, elementQualifiedName);
            }
        }
        return references;
    }

    private static void AddVariableReferences(List<TypedElementReference> references, ElementSave ownerElement, string elementQualifiedName)
    {
        foreach (var state in ownerElement.AllStates)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() == "VariableReferences")
                {
                    foreach (string reference in variableList.ValueAsIList)
                    {
                        if (reference != null && GumRuntime.ReferenceDependencies.RowReadsElement(reference, elementQualifiedName))
                        {
                            var newReference = new TypedElementReference(variableList, ReferenceType.VariableReference);
                            newReference.OwnerOfReferencingObject = ownerElement;
                            newReference.StateSave = state;
                            references.Add(newReference);
                        }
                    }
                }
            }
        }
    }

    /// <remarks>Contains null for a referenced type that is missing from the project.</remarks>
    public List<ElementSave?> GetElementsReferencedByThis(ElementSave elementSave)
    {
        Dictionary<string, ElementSave?> elementNames = new();
        GetElementReferencesByThisInternal(elementSave, elementNames);

        return elementNames.Values.ToList();
    }

    private void GetElementReferencesByThisInternal(ElementSave elementSave, Dictionary<string, ElementSave?> elementNames)
    {
        if (!string.IsNullOrEmpty(elementSave.BaseType) && elementNames.ContainsKey(elementSave.BaseType) == false)
        {
            elementNames.Add(elementSave.BaseType, null);
        }

        foreach (var instance in elementSave.Instances)
        {
            if(elementNames.ContainsKey(instance.BaseType) == false)
            {
                elementNames.Add(instance.BaseType, null);
            }
        }

        var names = elementNames.Keys.ToList();

        foreach (var name in names)
        {
            if (elementNames[name] == null)
            {
                var element = GetElementSave(name);

                elementNames[name] = element;

                if(element != null)
                {
                    GetElementReferencesByThisInternal(element, elementNames);
                }
            }
        }
    }

    /// <summary>
    /// Returns the root variable (defined on the standard element usually) for the argument instance.
    /// </summary>
    /// <param name="name">The name, including the period such as "InstanceName.X"</param>
    /// <param name="instance">The instance, which should match the instance in the variable name.</param>
    /// <returns>The root VariableSave</returns>
    public VariableSave? GetRootVariable(string name, InstanceSave instance)
    {
        return GetRootVariable(name, instance, null);
    }

    /// <summary>
    /// Returns the root variable for the argument instance, also finding a shader parameter variable saved by
    /// <paramref name="editingElement"/>, which can derive from the element that owns the instance.
    /// </summary>
    /// <param name="name">The name, qualified with the instance ("Icon.X") or the root name ("X").</param>
    /// <param name="instance">The instance the variable belongs to.</param>
    /// <param name="editingElement">The element whose state is being read or edited, if it is not the instance's container.</param>
    public VariableSave? GetRootVariable(string name, InstanceSave instance, ElementSave? editingElement)
    {
        // This could be referencing an invalid type
        var instanceElement = GetElementSave(instance);
        var afterDot = name.Substring(name.IndexOf('.') + 1);
        if(instanceElement == null)
        {
            return null;
        }
        else
        {
            VariableSave? declaredByType = GetRootVariable(afterDot, instanceElement);

            if (declaredByType == null)
            {
                // A shader parameter is not declared by the instance's type; the container that saved it under
                // "Instance.Parameter" is the only place that knows it. A derived element can save the entry
                // for an instance its base owns, so the editing element's chain is searched first.
                string savedName = instance.Name + "." + afterDot;
                ElementSave? searchFrom = editingElement ?? instance.ParentContainer;
                VariableSave? definition = searchFrom == null ? null : GetShaderParameterDefinition(savedName, searchFrom);
                if (definition == null && instance.ParentContainer != null && instance.ParentContainer != searchFrom)
                {
                    definition = GetShaderParameterDefinition(savedName, instance.ParentContainer);
                }
                return definition;
            }

            return declaredByType;
        }
    }

    // A helper rather than a lambda: a lambda capturing the instance name allocates its closure on every call of
    // GetRootVariable, including the hot path for ordinary variables.
    private bool BaseElementOwnsInstance(ElementSave element, string instanceName)
    {
        foreach (ElementSave baseElement in GetBaseElements(element))
        {
            if (baseElement.GetInstance(instanceName) != null)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Returns the definition of a shader parameter variable saved on <paramref name="container"/> or one of its
    /// base elements, or null when none is saved.
    /// </summary>
    /// <param name="qualifiedVariableName">The saved name, such as <c>Icon.Outline_Thickness</c>.</param>
    /// <param name="container">The element to start searching from.</param>
    public VariableSave? GetShaderParameterDefinition(string qualifiedVariableName, ElementSave container)
    {
        int dot = qualifiedVariableName.IndexOf('.');
        if (dot <= 0)
        {
            return null;
        }

        VariableSave? saved = FindMarkedVariable(container, qualifiedVariableName);
        if (saved == null)
        {
            foreach (ElementSave baseElement in GetBaseElements(container))
            {
                saved = FindMarkedVariable(baseElement, qualifiedVariableName);
                if (saved != null)
                {
                    break;
                }
            }
        }

        if (saved == null)
        {
            return null;
        }

        // FindMarkedVariable only returns entries whose marker parses.
        global::RenderingLibrary.Graphics.ShaderParameterMarker.TryParse(saved.ShaderParameter, out global::RenderingLibrary.Graphics.ShaderParameterMarker marker);

        // Shaped like a variable the instance's type declares: the root name, not the saved one.
        return new VariableSave
        {
            Name = qualifiedVariableName.Substring(dot + 1),
            Type = saved.Type,
            ShaderParameter = marker.Format()
        };
    }

    private static VariableSave? FindMarkedVariable(ElementSave element, string savedName)
    {
        List<VariableSave>? variables = element.DefaultState?.Variables;
        if (variables == null)
        {
            return null;
        }

        for (int i = 0; i < variables.Count; i++)
        {
            VariableSave variable = variables[i];
            if (variable.Name == savedName && global::RenderingLibrary.Graphics.ShaderParameterMarker.TryParse(variable.ShaderParameter, out _))
            {
                return variable;
            }
        }
        return null;
    }

    public VariableListSave? GetRootVariableList(string name, ElementSave element)
    {
        var effectiveName = name;

        VariableListSave? toReturn = null;

        if (effectiveName.Contains('.'))
        {
            var beforeDot = effectiveName.Substring(0, effectiveName.IndexOf('.'));
            var instance = element.GetInstance(beforeDot);

            if (instance != null)
            {
                return GetRootVariableList(effectiveName, instance);
            }
            // this has a dot, but no instance, so it's a bad variable...
        }
        else
        {
            var baseElement = GetBaseElement(element);

            if (baseElement != null)
            {
                toReturn = GetRootVariableList(effectiveName, baseElement);
            }
            else
            {
                toReturn = element.DefaultState!.VariableLists.FirstOrDefault(item => item.Name == effectiveName);
            }
        }

        return toReturn;
    }

    public VariableListSave? GetRootVariableList(string name, InstanceSave instance)
    {
        // This could be referencing an invalid type
        var instanceElement = GetElementSave(instance);
        var afterDot = name.Substring(name.IndexOf('.') + 1);
        if (instanceElement == null)
        {
            return null;
        }
        else
        {
            return GetRootVariableList(afterDot, instanceElement);
        }
    }

    /// <summary>
    /// Returns the root variable (defined on the standard element usually) for the argument instance.
    /// </summary>
    /// <param name="name">Fully qualified variable name</param>
    /// <param name="element">The element containing the variable</param>
    /// <returns>The root variable if found</returns>
    public VariableSave? GetRootVariable(string name, ElementSave element)
    {
        // Plain loops rather than FirstOrDefault lambdas: a live variable reference looks a type up through here.
        List<VariableSave> variables = element.DefaultState!.Variables;
        VariableSave? exposedVariable = null;
        for (int i = 0; i < variables.Count; i++)
        {
            if (variables[i].ExposedAsName == name)
            {
                exposedVariable = variables[i];
                break;
            }
        }

        var effectiveName = exposedVariable?.Name ?? name;

        VariableSave? toReturn = null;

        if(effectiveName.Contains('.'))
        {
            var beforeDot = effectiveName.Substring(0, effectiveName.IndexOf('.'));
            var instance = element.GetInstance(beforeDot);

            if(instance != null)
            {
                return GetRootVariable(effectiveName, instance, element);
            }

            // GetInstance only sees this element's own instances. A derived element can still save a shader
            // parameter entry for an instance its base owns.
            if (BaseElementOwnsInstance(element, beforeDot))
            {
                return GetShaderParameterDefinition(effectiveName, element);
            }
            // this has a dot, but no instance, so it's a bad variable...
        }
        else
        {
            // Is this a custom variable?
            VariableSave? customVariable = null;
            for (int i = 0; i < variables.Count; i++)
            {
                if (variables[i].Name == name && variables[i].IsCustomVariable)
                {
                    customVariable = variables[i];
                    break;
                }
            }

            if(customVariable != null)
            {
                toReturn = customVariable;
            }
            else
            {
                var baseElement = GetBaseElement(element);

                // Give the base a chance first since we want the root-most
                if(baseElement != null)
                {
                    toReturn = GetRootVariable(effectiveName, baseElement);
                }
                
                if(toReturn == null)
                {
                    for (int i = 0; i < variables.Count; i++)
                    {
                        if (variables[i].Name == effectiveName)
                        {
                            toReturn = variables[i];
                            break;
                        }
                    }
                }
            }
        }

        return toReturn;
    }

    public ElementSave? GetElementContainerOf(StateSave? stateSave)
    {
        if(stateSave == null) return null;

        if (GumProjectSave != null)
        {
            foreach (var screen in GumProjectSave.Screens)
            {
                if (screen.AllStates.Contains(stateSave))
                {
                    return screen;
                }
            }
            foreach (var component in GumProjectSave.Components)
            {
                if (component.AllStates.Contains(stateSave))
                {
                    return component;
                }
            }
            foreach (var standardElement in GumProjectSave.StandardElements)
            {
                if (standardElement.AllStates.Contains(stateSave))
                {
                    return standardElement;
                }
            }
        }

        return null;
    }

    public IStateContainer? GetStateContainerOf(StateSave? stateSave)
    {
        if (stateSave == null) return null;

        var element = GetElementContainerOf(stateSave);

        if(element != null)
        {
            return element;
        }
        else
        {
            if(GumProjectSave != null)
            {
                foreach(var behavior in GumProjectSave.Behaviors)
                {
                    if (behavior.AllStates.Contains(stateSave))
                    {
                        return behavior;
                    }
                }
            }
        }
        return null;
    }

    [Obsolete("GetElementContainerOf to clearly indicate that the method does return behaviors. ")]
    public ElementSave? GetContainerOf(StateSave stateSave) => GetElementContainerOf(stateSave);

    public bool IsVariableOrphaned(VariableSave variable, StateSave defaultState)
    {
        // Callers pass the default state of an element in the project.
        var container = GetElementContainerOf(defaultState)!;

        if(!string.IsNullOrEmpty(variable.SourceObject))
        {
            var instance = container.GetInstance(variable.SourceObject);
            if(instance == null)
            {
                return true;
            }
            else
            {
                var instanceElement = ObjectFinder.Self.GetElementSave(instance);
                var variableRootName = variable.GetRootName();
                var foundVariable = instanceElement?.DefaultState!.GetVariableRecursive(variableRootName);

                if(foundVariable == null)
                {
                    return true;
                }
                else
                {
                    return IsVariableOrphaned(foundVariable, instanceElement!.DefaultState!);
                }
            }
        }

        if(container is StandardElementSave)
        {
            // If it's a standard element, then check if the default state contains this variable name
            var standardelementDefault = StandardElementsManager.Self.GetDefaultStateFor(container.Name);
            return standardelementDefault!.Variables.Any(item => item.Name == variable.Name) == false;
        }
        else
        {
            // See if this is an exposed variable that is not DefindByBase
            var exposedVariable = defaultState.Variables.FirstOrDefault(item =>
                item.ExposedAsName == variable.Name);

            if(exposedVariable != null)
            {
                return IsVariableOrphaned(exposedVariable, defaultState);
            }
            else
            {
                var baseElement = GetBaseElement(container);
                if(baseElement == null)
                {
                    return false;
                }
                else
                {
                    return IsVariableOrphaned(variable, baseElement.DefaultState!);
                }
            }
        }
    }

    public bool IsInstanceRecursivelyReferencingElement(InstanceSave instance, ElementSave element)
    {
        if(instance == null)
        {
            throw new ArgumentNullException(nameof(instance));
        }
        if(element == null)
        {
            throw new ArgumentNullException(nameof(element));
        }

        if(instance.BaseType == element.Name)
        {
            return true;
        }
        else
        {
            var baseElement = GetBaseElement(element);

            if(baseElement is StandardElementSave)
            {
                return false;
            }
            else if(element.BaseType == null)
            {
                // this would be a screen...
                return false;
            }
            else if(baseElement != null)
            {
                return IsInstanceRecursivelyReferencingElement(instance, baseElement);
            }
            else
            {
                return false;
            }
        }
    }
}




public static class InstanceExtensionMethods
{
    public static ElementSave? GetBaseElementSave(this InstanceSave instanceSave)
    {
        if (string.IsNullOrEmpty(instanceSave.BaseType))
        {
            // We tolerate instances with empty base types in behaviors...but should we?
            //throw new InvalidOperationException("The instance with the name " + instanceSave.Name + " doesn't have a BaseType");
            return null;
        }
        else
        {
            return ObjectFinder.Self.GetElementSave(instanceSave);
        }
    }

    public static InstanceSave? GetParentInstance(this InstanceSave instanceSave)
    {
        var container = instanceSave.ParentContainer;
        if(container == null)
        {
            // do something with behaviors?
            return null;
        }
        else
        {
            var defaultState = container.DefaultState!;
            var thisParentValue = defaultState.GetValueOrDefault<string>($"{instanceSave.Name}.Parent");

            return container.Instances.FirstOrDefault(item => item.Name == thisParentValue);

        }

    }

    public static List<InstanceSave> GetSiblingsIncludingThis(this InstanceSave thisInstance)
    {
        var container = thisInstance.ParentContainer;
        BehaviorSave? containerBehavior = null;

        StateSave? defaultState = null;
        if(container != null)
        {
            defaultState = container.DefaultState!;


            List<InstanceSave> toReturn = new List<InstanceSave>();

            var rfv = new RecursiveVariableFinder(defaultState);

            var thisParentValueIgnoringInnerParents = rfv.GetValue($"{thisInstance.Name}.Parent") as string;

            if (thisParentValueIgnoringInnerParents?.Contains(".") == true)
            {
                thisParentValueIgnoringInnerParents =
                    thisParentValueIgnoringInnerParents.Substring(0, thisParentValueIgnoringInnerParents.IndexOf("."));
            }

            // Need to only consider the parent if it actually exists (also done below)
            if (container.GetInstance(thisParentValueIgnoringInnerParents) == null)
            {
                thisParentValueIgnoringInnerParents = null;
            }

            foreach (var instance in container.Instances)
            {
                var parentVariableName = $"{instance.Name}.Parent";
                //var instanceParentVariable = defaultState.GetValueOrDefault<string>(parentVariableName);
                var instanceParentVariable = rfv.GetValue(parentVariableName) as string;
                if (instanceParentVariable?.Contains(".") == true)
                {
                    instanceParentVariable = instanceParentVariable.Substring(0, instanceParentVariable.IndexOf("."));
                }
                if (container.GetInstance(instanceParentVariable) == null)
                {
                    instanceParentVariable = null;
                }

                if (thisParentValueIgnoringInnerParents == instanceParentVariable)
                {
                    toReturn.Add(instance);
                }
            }

            return toReturn;
        }
        else
        {
            foreach(var behavior in ObjectFinder.Self.GumProjectSave?.Behaviors ?? new List<BehaviorSave>())
            {
                if(behavior.RequiredInstances.Contains(thisInstance))
                {
                    containerBehavior = behavior;
                    break;
                }
            }

            if(containerBehavior != null)
            {
                return containerBehavior.RequiredInstances.ToList<InstanceSave>();
            }
            else
            {
                return new List<InstanceSave>() { thisInstance};
            }
        }
    }
}

public static class ObjectFinderExt
{
    public static bool IsProjectSaved(this ObjectFinder objectFinder) =>
        objectFinder.GumProjectSave is { FullFileName.Length: > 0 };
}