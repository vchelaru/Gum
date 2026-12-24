using Gum.Bundle;
using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.StateAnimation.SaveClasses;
using GumRuntime;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ToolsUtilities;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public partial class HeadlessErrorChecker : IHeadlessErrorChecker
{
    private static readonly HashSet<string> KnownBaseTypes = new HashSet<string>
    {
        "int",
        "int?",
        "bool",
        "bool?",
        "float",
        "float?",
        "double",
        "double?",
        "string",
        "string?",
        "State",
    };

    private readonly ITypeResolver _typeResolver;
    private readonly List<IAdditionalErrorSource> _additionalErrorSources;
    private readonly Dictionary<string, Type?> _enumTypesByName;
    // Shared across calls so a check doesn't re-list every directory an element references.
    private readonly IFileNameCaseChecker _caseChecker;
    private readonly IOrphanCodeFileProvider? _orphanCodeFileProvider;

    // The font cache a check shares between its walks; the tool hands out one per unchanged project.
    private readonly IFontReferenceCacheSource _fontReferences;

    public HeadlessErrorChecker(ITypeResolver typeResolver)
        : this(typeResolver, Array.Empty<IAdditionalErrorSource>())
    {
    }

    public HeadlessErrorChecker(ITypeResolver typeResolver, IEnumerable<IAdditionalErrorSource> additionalErrorSources,
        IOrphanCodeFileProvider? orphanCodeFileProvider = null, IFontReferenceCacheSource? fontReferences = null)
    {
        _typeResolver = typeResolver;
        _additionalErrorSources = new List<IAdditionalErrorSource>(additionalErrorSources);
        _enumTypesByName = new Dictionary<string, Type?>();
        _caseChecker = new FileNameCaseChecker();
        _orphanCodeFileProvider = orphanCodeFileProvider;
        _fontReferences = fontReferences ?? new NewFontReferenceCacheEachCall();
    }

    // ObjectFinder.Self is the project of the current GumService (or the tool), which other threads keep
    // reading during the check and which must still be that project afterwards. A different project gets a
    // finder of its own on this thread. The same project uses the caller's finder, so a cache the caller
    // enabled around a per-element loop is built once, not per call.
    private static IDisposable? UseOwnFinder(GumProjectSave project) =>
        ReferenceEquals(ObjectFinder.Self.GumProjectSave, project)
            ? null
            : ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = project });

    /// <inheritdoc/>
    public IReadOnlyList<ErrorResult> GetErrorsFor(ElementSave element, GumProjectSave project)
    {
        using IDisposable? finderScope = UseOwnFinder(project);
        ObjectFinder.Self.EnableCache();
        try
        {
            return GetErrorsForInternal(element, project, caseMismatchPaths: null, _fontReferences.For(project));
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<ErrorResult> GetAllErrors(GumProjectSave project)
    {
        var errors = new List<ErrorResult>();
        // Paths the element checks already reported as GUM0008, so the project pass skips them.
        var caseMismatchPaths = new HashSet<string>(StringComparer.Ordinal);
        // The element walks and the project walk read the same fonts; nothing changes between them.
        var fontReferences = _fontReferences.For(project);

        using IDisposable? finderScope = UseOwnFinder(project);
        ObjectFinder.Self.EnableCache();
        try
        {
            foreach (var screen in project.Screens)
            {
                errors.AddRange(GetErrorsForInternal(screen, project, caseMismatchPaths, fontReferences));
            }
            foreach (var component in project.Components)
            {
                errors.AddRange(GetErrorsForInternal(component, project, caseMismatchPaths, fontReferences));
            }
            foreach (var standard in project.StandardElements)
            {
                errors.AddRange(GetErrorsForInternal(standard, project, caseMismatchPaths, fontReferences));
            }
            errors.AddRange(GetProjectFileCaseMismatchErrors(project, caseMismatchPaths, fontReferences));
            errors.AddRange(GetFontRangeEntryErrors(project));
            errors.AddRange(GetMissingComponentBaseTypeErrors(project));
            errors.AddRange(GetMissingBehaviorFileErrors(project, caseMismatchPaths));
            errors.AddRange(GetDuplicateReferenceErrors(project));
            errors.AddRange(GetConflictingBehaviorVariableErrors(project));
            errors.AddRange(GetMissingDefaultImplementationErrors(project));
            errors.AddRange(GetOrphanCodeFileErrors(project));
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }

        return errors;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ErrorResult> GetProjectErrors(GumProjectSave project)
    {
        ProjectErrorCheck check = new ProjectErrorCheck(this, project, _fontReferences.For(project), _caseChecker);
        while (!check.IsPrepared)
        {
            check.PrepareNext();
        }
        return check.Check();
    }

    /// <inheritdoc/>
    public ProjectErrorCheck BeginProjectErrors(GumProjectSave project) =>
        // A listing cache of its own: the check may run on another thread while element checks use the shared one.
        new ProjectErrorCheck(this, project, _fontReferences.For(project), new FileNameCaseChecker());

    internal IDisposable? UseOwnFinderFor(GumProjectSave project) => UseOwnFinder(project);

    internal List<ErrorResult> GetFontRangeEntryErrorsFor(GumProjectSave project) => GetFontRangeEntryErrors(project);

    internal List<ErrorResult> GetMissingComponentBaseTypeErrorsFor(GumProjectSave project) => GetMissingComponentBaseTypeErrors(project);

    internal List<ErrorResult> GetDuplicateReferenceErrorsFor(GumProjectSave project) => GetDuplicateReferenceErrors(project);

    internal List<ErrorResult> GetOrphanCodeFileErrorsFor(GumProjectSave project) => GetOrphanCodeFileErrors(project);

    // GUM0005: code files no element accounts for. Only when the caller supplied a provider, since finding
    // them walks the code output folder.
    private List<ErrorResult> GetOrphanCodeFileErrors(GumProjectSave project)
    {
        OrphanCodeFileScanResult? scan = _orphanCodeFileProvider?.GetOrphans(project);
        return scan == null ? new List<ErrorResult>() : OrphanCodeFileErrors.Create(scan.Orphans);
    }

    /// <summary>
    /// Internal version that skips ObjectFinder setup (already done by caller).
    /// </summary>
    private List<ErrorResult> GetErrorsForInternal(ElementSave element, GumProjectSave project,
        ISet<string>? caseMismatchPaths = null, FontReferenceCache? fontReferences = null)
    {
        var errors = new List<ErrorResult>();

        var asComponent = element as ComponentSave;
        if (asComponent != null)
        {
            errors.AddRange(GetBehaviorErrorsFor(asComponent, project));
        }
        errors.AddRange(GetMissingSourceFileErrorsFor(element, project, caseMismatchPaths));
        errors.AddRange(GetMissingExternalFileErrorsFor(element, project, caseMismatchPaths, fontReferences));
        errors.AddRange(GetMissingElementBaseTypeErrorFor(element));
        errors.AddRange(GetCircularBaseTypeErrorFor(element));
        errors.AddRange(GetInstanceCycleErrorFor(element));
        errors.AddRange(GetMissingBaseTypeErrorsFor(element));
        errors.AddRange(GetParentErrorsFor(element));
        errors.AddRange(GetExposedParentErrorsFor(element));
        errors.AddRange(GetValueTypeMismatchErrorsFor(element));
        errors.AddRange(GetDuplicateNameErrorsFor(element));
        errors.AddRange(GetParentCycleErrorsFor(element));
        errors.AddRange(GetScreenAsTypeErrorsFor(element));
        errors.AddRange(GetUnknownStateValueErrorsFor(element));
        errors.AddRange(GetMissingInstanceVariableErrorsFor(element));
        errors.AddRange(GetUnknownVariableTypeErrorsFor(element));
        errors.AddRange(GetMissingComponentVariableErrorsFor(element));
        errors.AddRange(GetInvalidVariableTypeErrorsFor(element));
        errors.AddRange(GetInvalidEnumValueErrorsFor(element));
        errors.AddRange(GetAchxOriginErrorsFor(element, project));
        errors.AddRange(GetVariableReferenceConflictErrorsFor(element));
        errors.AddRange(GetDuplicateDirectRowErrorsFor(element));
        errors.AddRange(GetUnresolvableVariableReferenceErrorsFor(element));
        errors.AddRange(GetCircularVariableReferenceErrorsFor(element));
        errors.AddRange(GetCrossElementCircularVariableReferenceErrorsFor(element));
        errors.AddRange(GetSelfReferentialCategoryStateErrorsFor(element));
        errors.AddRange(GetTextOutsideFontRangeErrorsFor(element, project));
        errors.AddRange(GetMissingTextureErrorsFor(element));

        foreach (var source in _additionalErrorSources)
        {
            errors.AddRange(source.GetErrors(element, project));
        }

        return errors;
    }

    #region GUM0002 — VariableReference value disagrees with explicit set

    private List<ErrorResult> GetVariableReferenceConflictErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();
        foreach (var state in element.AllStates)
        {
            CheckLocalReferenceConflicts(element, state, errors);
            CheckInheritedCategorizedReferenceConflicts(element, state, errors);
        }
        CheckInheritedReferenceConflicts(element, errors);
        return errors;
    }

    // A line of a base read with this element's values: the element stores another result, or inherits one.
    private static void CheckInheritedReferenceConflicts(ElementSave element, List<ErrorResult> errors)
    {
        InheritedReferenceRows inheritedRows = new InheritedReferenceRows();
        IReadOnlyList<ReferenceRow> rows = inheritedRows.GetRowsInEffect(element);
        if (rows.Count == 0)
        {
            return;
        }
        StateSave state = element.DefaultState!;
        foreach (InheritedReferenceRows.Result result in inheritedRows.Evaluate(element, rows, liveRoot: null).Where(item => item.IsInherited))
        {
            string name = result.Row.WrittenName;
            object? stored = state.GetValue(name);
            object? shown = stored ?? state.GetValueRecursive(name);
            if (!ValuesEqual(shown, result.Value))
            {
                AddConflict(element, state, name, result.Row.SourceObject, result.Row.Line, shown, result.Value,
                    stored == null ? "is inherited as" : "is set explicitly to", errors);
            }
        }
        ElementSaveExtensions.RejectedCastValue = null;
        ElementSaveExtensions.EvaluationFailure = null;
    }

    // A row in a loop is skipped, so it sets nothing and cannot disagree with a stored value (GUM0013
    // reports the loop).
    private static HashSet<string> GetLoopRowKeys(ElementSave element, StateSave state)
    {
        var keys = new HashSet<string>();
        foreach (var row in VariableReferenceGraph.GetForApply(element, state).CyclicRows)
        {
            keys.Add(row.SourceObject + "|" + row.Line);
        }
        return keys;
    }

    private static void CheckLocalReferenceConflicts(ElementSave element, StateSave state, List<ErrorResult> errors)
    {
        HashSet<string>? loopRows = null;
        foreach (var variableList in state.VariableLists)
        {
            if (variableList.GetRootName() != "VariableReferences" || variableList.ValueAsIList.Count == 0)
            {
                continue;
            }
            string? sourceObject = variableList.SourceObject;
            ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(state, sourceObject);
            foreach (string referenceString in variableList.ValueAsIList)
            {
                // A collapsed composite line (e.g. "Color = Other.Color") never materializes a
                // literal "Color" scalar - only Red/Green/Blue do - so expand to the underlying
                // channels first, the same way ApplyVariableReferences does at apply time.
                foreach (string expandedReferenceString in ElementSaveExtensions.ExpandCompositeReferenceLine(referenceString, channelOwner, variableList.ValueAsIList))
                {
                    loopRows ??= GetLoopRowKeys(element, state);
                    if (loopRows.Contains(sourceObject + "|" + expandedReferenceString))
                    {
                        continue;
                    }
                    if (TryParseReference(expandedReferenceString, sourceObject, out string qualifiedLeft, out string right))
                    {
                        right = ElementSaveExtensions.ResolveOwnerPrefix(right, sourceObject, ElementSaveExtensions.GetReferencableInstanceNames(element));
                        right = ElementSaveExtensions.ResolveParentPaths(right, state, null, out bool readsParentObject);
                        if (!readsParentObject)
                        {
                            EmitConflictIfPresent(element, state, state, qualifiedLeft, right, sourceObject, expandedReferenceString, errors);
                        }
                    }
                }
            }
        }
    }

    private static void CheckInheritedCategorizedReferenceConflicts(ElementSave element, StateSave state, List<ErrorResult> errors)
    {
        // For each instance state assignment in this state (e.g. TextInstance.TextCategoryState = "Title"),
        // walk the matched state on the instance's type (via inheritance) and check its VariableReferences
        // rows against the local explicit overrides on this state.
        for (int i = 0; i < state.Variables.Count; i++)
        {
            var variable = state.Variables[i];
            if (!variable.SetsValue || string.IsNullOrEmpty(variable.SourceObject)) continue;

            InstanceSave? instance = element.GetInstance(variable.SourceObject);
            if (instance == null) continue;
            ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
            if (instanceType == null) continue;

            // Only categorized states own references.
            StateSave? matchedState = instanceType.GetStateSelectedBy(variable.GetRootName(), variable.Value as string);
            if (matchedState == null) continue;

            // If the source state already has a local VariableReferences row for this instance,
            // GetVariableListRecursive returns the local row immediately and the categorized
            // state's refs row never fires at apply time. Don't flag conflicts that won't happen.
            bool hasLocalRefsRow = state.VariableLists.Any(vl =>
                vl.GetRootName() == "VariableReferences" &&
                vl.SourceObject == variable.SourceObject);
            if (hasLocalRefsRow) continue;

            foreach (var variableList in matchedState.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences" || variableList.ValueAsIList.Count == 0)
                {
                    continue;
                }
                // A row on an instance inside the instance's type (e.g. BevelOuterTop.VariableReferences)
                // sets that inner instance's variable, so it is qualified by both instance names.
                string? innerInstance = variableList.SourceObject;
                ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(matchedState, innerInstance);
                foreach (string referenceString in variableList.ValueAsIList)
                {
                    foreach (string expandedReferenceString in ElementSaveExtensions.ExpandCompositeReferenceLine(referenceString, channelOwner, variableList.ValueAsIList))
                    {
                        if (TryParseReference(expandedReferenceString, innerInstance, out string leftOnInstance, out string right))
                        {
                            string qualifiedLeft = $"{variable.SourceObject}.{leftOnInstance}";
                            EmitConflictIfPresent(element, state, matchedState, qualifiedLeft, right, variable.SourceObject, referenceLine: null, errors);
                        }
                    }
                }
            }
        }
    }

    private static bool TryParseReference(string referenceString, string? sourceObject, out string qualifiedLeft, out string right)
    {
        qualifiedLeft = string.Empty;
        right = string.Empty;
        if (string.IsNullOrWhiteSpace(referenceString) || referenceString.StartsWith("//")) return false;
        string[] split = referenceString.Split(new[] { '=' }, 2, StringSplitOptions.RemoveEmptyEntries);
        if (split.Length != 2) return false;
        string left = split[0].Trim();
        right = split[1].Trim();
        qualifiedLeft = string.IsNullOrEmpty(sourceObject) ? left : $"{sourceObject}.{left}";
        return true;
    }

    private static void EmitConflictIfPresent(
        ElementSave element,
        StateSave localState,
        StateSave referenceOwnerState,
        string qualifiedLeft,
        string right,
        string? instanceName,
        string? referenceLine,
        List<ErrorResult> errors)
    {
        VariableSave? materialized = localState.Variables.FirstOrDefault(v => v.Name == qualifiedLeft && v.SetsValue);
        if (materialized == null) return;

        // The Roslyn evaluator (GumExpressionService) returns null when desiredType is null
        // because its CastTo(null) returns false. Pass the materialized scalar's type so
        // type-aware evaluation succeeds for cross-element refs and literal RHSes.
        object? evaluated = EvaluateRightSide(referenceOwnerState, right,
            ElementSaveExtensions.GetReferenceCastType(materialized.Type, qualifiedLeft, element));
        if (evaluated == null) return;

        if (ValuesEqual(materialized.Value, evaluated)) return;

        AddConflict(element, localState, qualifiedLeft, instanceName, referenceLine, materialized.Value, evaluated, "is set explicitly to", errors);
    }

    private static void AddConflict(ElementSave element, StateSave localState, string qualifiedLeft, string? instanceName,
        string? referenceLine, object? current, object evaluated, string howSet, List<ErrorResult> errors)
    {
        errors.Add(new ErrorResult
        {
            ElementName = element.Name,
            Code = "GUM0002",
            Severity = ErrorSeverity.Warning,
            Message = $"{localState.Name}: \"{qualifiedLeft}\" {howSet} {FormatValue(current)}, " +
                $"but the active VariableReference would set it to {FormatValue(evaluated)}. " +
                "The two values conflict, and which one applies depends on where it is read. Remove the local override or change the reference so they agree.",
            ReferenceConflict = new VariableReferenceConflict(
                element, localState, qualifiedLeft, instanceName, current, evaluated, referenceLine)
        });
    }

    private static object? EvaluateRightSide(StateSave ownerState, string right, string? leftType)
    {
        // Mirror ElementSaveExtensions.GetRightSideValue: use the Roslyn-based
        // evaluator if it's wired (tool + CLI both initialize it via
        // GumExpressionService.Initialize), otherwise fall back to dot-path lookup.
        if (ElementSaveExtensions.CustomEvaluateExpression != null)
        {
            try
            {
                // No live wireframe in a headless check, so runtime-computed identifiers like
                // AbsoluteWidth are simply unresolvable here, same as any other unresolvable identifier.
                return ElementSaveExtensions.CustomEvaluateExpression(ownerState, right, leftType, null);
            }
            catch
            {
                return null;
            }
            finally
            {
                // The evaluator leaves a refused value here for TryReadReference; nothing reads it in this check.
                ElementSaveExtensions.RejectedCastValue = null;
                ElementSaveExtensions.EvaluationFailure = null;
            }
        }
        var rfv = new RecursiveVariableFinder(ownerState);
        return rfv.GetValue(right);
    }

    private static bool ValuesEqual(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null) return false;
        // Coerce numeric types so a materialized 14f compares equal to an evaluated 14.0.
        if (IsNumeric(a) && IsNumeric(b))
        {
            return Math.Abs(Convert.ToDouble(a) - Convert.ToDouble(b)) < 1e-6;
        }
        return a.Equals(b);
    }

    private static bool IsNumeric(object value) =>
        value is float || value is double || value is int || value is long || value is decimal;

    private static string FormatValue(object? value) => value?.ToString() ?? "(null)";

    #endregion

    #region GUM0052 — Two rows name the same variable

    // A row naming a variable wins over a composite row (Color =, Typography =) that also sets it, whatever the order,
    // so only two rows naming one variable directly leave the result to line order.
    private static List<ErrorResult> GetDuplicateDirectRowErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();
        foreach (var state in element.AllStates)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences" || variableList.ValueAsIList == null || variableList.ValueAsIList.Count < 2)
                {
                    continue;
                }
                ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(state, variableList.SourceObject);
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
                foreach (object? item in variableList.ValueAsIList)
                {
                    if (item is not string line || line.TrimStart().StartsWith("//") || line.IndexOf('=') < 0
                        || !ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner).SequenceEqual(new[] { line }))
                    {
                        continue;
                    }
                    string left = line.Substring(0, line.IndexOf('=')).Trim();
                    if (!seen.Add(left) && reported.Add(left))
                    {
                        errors.Add(new ErrorResult
                        {
                            ElementName = element.Name,
                            Code = "GUM0052",
                            Severity = ErrorSeverity.Warning,
                            Message = $"\"{state.Name}\": the {variableList.Name} list has more than one row setting \"{left}\", so which one applies depends on their order. Remove all but one.",
                            Details = new VariableReferenceLineDetails { StateName = state.Name, VariableListName = variableList.Name, Line = line }
                        });
                    }
                }
            }
        }
        return errors;
    }

    #endregion

    #region GUM0013 — Circular variable reference

    /// <summary>
    /// Flags rows of one state that read each other in a loop (<c>A = B + 1</c> and <c>B = A + 1</c>, or a
    /// row reading its own result). A cycle has no order to evaluate in, so its rows are skipped and keep
    /// their stored values. A loop through other elements is <see cref="GetCrossElementCircularVariableReferenceErrorsFor"/>.
    /// </summary>
    private static List<ErrorResult> GetCircularVariableReferenceErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();
        foreach (var state in element.AllStates)
        {
            if (!state.VariableLists.Any(list => list.GetRootName() == "VariableReferences"))
            {
                continue;
            }

            var cyclic = VariableReferenceGraph.GetForState(element, state).CyclicRows;
            var reported = new HashSet<ReferenceRow>();
            foreach (var start in cyclic)
            {
                if (reported.Contains(start))
                {
                    continue;
                }
                var loop = FindCycleThrough(start, cyclic);
                if (loop == null)
                {
                    continue;
                }
                foreach (var row in loop)
                {
                    reported.Add(row);
                }
                var path = string.Join(" -> ", loop.Concat(new[] { loop[0] }).Select(row => element.Name + "." + row.WrittenName));
                errors.Add(new ErrorResult
                {
                    ElementName = element.Name,
                    Code = "GUM0013",
                    Severity = ErrorSeverity.Warning,
                    Message = $"\"{state.Name}\": Circular variable reference: {path}. These rows are not evaluated and keep their stored values.",
                    Details = new CycleDetails
                    {
                        Path = loop.Concat(new[] { loop[0] }).Select(row => element.Name + "." + row.WrittenName).ToList(),
                        StateName = state.Name
                    }
                });
            }
        }
        return errors;
    }

    /// <summary>
    /// Flags a loop that runs through the default-state rows of two or more elements
    /// (<c>Panel.A</c> reads <c>Other.B</c>, which reads <c>Panel.A</c>). Reported on every element
    /// that holds a row in the loop, naming each variable in it. A loop through a categorized state of
    /// another element is not detected.
    /// </summary>
    private static List<ErrorResult> GetCrossElementCircularVariableReferenceErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();
        if (element.DefaultState == null)
        {
            return errors;
        }

        var reported = new HashSet<ReferenceRow>();
        foreach (var start in VariableReferenceGraph.GetForState(element, element.DefaultState).CyclicRows)
        {
            if (reported.Contains(start) || start.ElementReads.Count == 0)
            {
                continue;
            }
            var loop = VariableReferenceGraph.FindCrossElementLoop(element, start);
            if (loop == null)
            {
                continue;
            }
            foreach (var step in loop)
            {
                reported.Add(step.Value);
            }
            var names = loop.Select(step => ElementReference.GetQualifiedName(step.Key, step.Key.Name) + "." + step.Value.WrittenName).ToList();
            names.Add(names[0]);
            errors.Add(new ErrorResult
            {
                ElementName = element.Name,
                Code = "GUM0013",
                Severity = ErrorSeverity.Warning,
                Message = $"Default: Circular variable reference: {string.Join(" -> ", names)}. These rows are not evaluated and keep their stored values.",
                Details = new CycleDetails { Path = names, StateName = "Default" }
            });
        }
        return errors;
    }

    // The rows of a loop that contains `start`, each reading the variable the next one writes, or null
    // when `start` only leads into a loop.
    private static List<ReferenceRow>? FindCycleThrough(ReferenceRow start, IReadOnlyList<ReferenceRow> rows)
    {
        var path = new List<ReferenceRow>();
        var visited = new HashSet<ReferenceRow>();
        return Search(start);

        List<ReferenceRow>? Search(ReferenceRow current)
        {
            path.Add(current);
            visited.Add(current);
            foreach (var next in rows)
            {
                if (!current.Reads.Contains(next.WrittenName))
                {
                    continue;
                }
                if (next == start)
                {
                    return new List<ReferenceRow>(path);
                }
                if (!visited.Contains(next))
                {
                    var found = Search(next);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }
            path.RemoveAt(path.Count - 1);
            return null;
        }
    }

    #endregion

    #region GUM0009 — Variable reference reads from something the project does not have

    // An element-qualified path such as "Components/Folder/Styles.Primary.Red". Group 1 is the
    // element's path, group 2 the variable path after it (empty when the path names only the element).
    private static readonly Regex QualifiedReferencePathRegex = new Regex(
        @"(?<![\w.])((?:Components|Screens|Standards)/[\w/]+)((?:\.\w+)*)", RegexOptions.Compiled);

    // An unqualified path such as "Background.Width" or "Width", read from the reference's own element.
    private static readonly Regex LocalReferencePathRegex = new Regex(
        @"(?<![\w.:])[A-Za-z_]\w*(?:\.\w+)*", RegexOptions.Compiled);

    // String literals, and the reserved global:: identifiers (global::Localization.CurrentLanguage),
    // name nothing in the project.
    private static readonly Regex NonReferenceTextRegex = new Regex(
        @"""(?:[^""\\]|\\.)*""|global::[\w.]+", RegexOptions.Compiled);

    // A call to a supported function such as "Max(". Only the callee is matched
    // (the arguments are still scanned), so "Sin(Ghost.Width)" still reports Ghost.Width.
    private static readonly Regex FunctionCalleeRegex = new Regex(
        @"(?<![\w.:])(?:" + string.Join("|", Gum.Expressions.ExpressionFunctions.Names) + @")(?=\s*\()",
        RegexOptions.Compiled);

    // A bare Parent.X reads the element's own parent, which is known only where the element is placed (the canvas
    // when nowhere).
    private static readonly Regex BareParentPathRegex = new Regex(@"(?<![\w.:])Parent\.\w+", RegexOptions.Compiled);

    // Instance.Name is the instance's name, which every instance has.
    private static bool IsInstanceNameRead(ElementSave owner, string path) =>
        path.EndsWith(".Name", StringComparison.Ordinal)
        && FindInstanceInInheritance(owner, path.Substring(0, path.IndexOf('.'))) != null;

    // Spr.Texture.Width (or Texture.Width on a Sprite element) reads the texture a Sprite or NineSlice shows.
    private static bool IsTextureRead(ElementSave owner, string path) => LiveReferenceNames.IsSavedTextureRead(owner, path);

    private static readonly HashSet<string> ReferenceKeywords = new HashSet<string>(StringComparer.Ordinal)
    {
        "true", "false", "null",
    };

    // Resolved from the live layout in the tool (see EvaluatedSyntax), never stored on a state.
    private static readonly HashSet<string> RuntimeComputedVariableNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "AbsoluteX", "AbsoluteY", "AbsoluteLeft", "AbsoluteTop",
        "AbsoluteRight", "AbsoluteBottom", "AbsoluteWidth", "AbsoluteHeight",
        "Index",
        VariableReferenceGraph.CanvasWidthReadName, VariableReferenceGraph.CanvasHeightReadName,
    };

    /// <summary>
    /// Flags a <c>VariableReferences</c> line whose right side reads from an element, instance or
    /// variable the project does not have. Such a line never resolves, so the value it should set
    /// silently stays at its default. The usual causes are external edits and partial imports,
    /// since the tool's own renames keep references in sync. A line that sets a variable its object does not
    /// have is GUM0055.
    /// </summary>
    private static List<ErrorResult> GetUnresolvableVariableReferenceErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();
        foreach (var state in element.AllStates)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences" || variableList.ValueAsIList == null)
                {
                    continue;
                }
                ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(state, variableList.SourceObject);
                foreach (object? item in variableList.ValueAsIList)
                {
                    if (item is not string line || string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("//"))
                    {
                        continue;
                    }
                    List<string> expandedLines = ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner, variableList.ValueAsIList).ToList();
                    if (!TryResolveTokenLines(expandedLines, channelOwner, state, out DesignTokenFailure? tokenFailure))
                    {
                        if (tokenFailure != null)
                        {
                            errors.Add(new ErrorResult
                            {
                                ElementName = element.Name,
                                Code = "GUM0051",
                                Severity = ErrorSeverity.Warning,
                                Message = $"\"{state.Name}\": the {variableList.Name} line \"{line}\" reads {tokenFailure.Reference}, which gives no value: {tokenFailure.Message}",
                                Details = new DesignTokenDetails
                                {
                                    StateName = state.Name, VariableListName = variableList.Name, Line = line,
                                    Reference = tokenFailure.Reference, Kind = tokenFailure.Kind
                                }
                            });
                        }
                        continue;
                    }
                    string? problem = expandedLines
                        .Select(expanded => FindUnresolvableReference(element, variableList.SourceObject, expanded))
                        .FirstOrDefault(found => found != null);
                    if (problem == null && FindMissingTarget(element, variableList.SourceObject, channelOwner, expandedLines, line) is { } missingTarget)
                    {
                        errors.Add(new ErrorResult
                        {
                            ElementName = element.Name,
                            Code = "GUM0055",
                            Severity = ErrorSeverity.Warning,
                            Message = $"\"{state.Name}\": the {variableList.Name} line \"{line}\" sets \"{missingTarget}\", which \"{channelOwner!.Name}\" does not have, so it does nothing.",
                            Details = new VariableReferenceLineDetails { StateName = state.Name, VariableListName = variableList.Name, Line = line }
                        });
                        continue;
                    }
                    if (problem == null)
                    {
                        // Every name exists, so Gum.Expressions gives no value only when it cannot evaluate the line.
                        string? evaluationProblem = expandedLines
                            .Select(expanded => FindEvaluationProblem(element, state, variableList.SourceObject, expanded))
                            .FirstOrDefault(found => found != null);
                        if (evaluationProblem != null)
                        {
                            errors.Add(new ErrorResult
                            {
                                ElementName = element.Name,
                                Code = "GUM0047",
                                Severity = ErrorSeverity.Warning,
                                Message = $"\"{state.Name}\": the {variableList.Name} line \"{line}\" {evaluationProblem}, so it never applies.",
                                Details = new VariableReferenceLineDetails { StateName = state.Name, VariableListName = variableList.Name, Line = line }
                            });
                        }
                        continue;
                    }
                    errors.Add(new ErrorResult
                    {
                        ElementName = element.Name,
                        Code = "GUM0009",
                        Severity = ErrorSeverity.Warning,
                        Message = $"\"{state.Name}\": the {variableList.Name} line \"{line}\" reads {problem}, so it never applies.",
                        Details = new VariableReferenceLineDetails { StateName = state.Name, VariableListName = variableList.Name, Line = line }
                    });
                }
            }
        }
        return errors;
    }

    private static readonly IVariableDefinedByTypeLogic _variableDefinedByType = new VariableDefinedByTypeLogic();

    // GUM0055: the variable a line sets when the object it is on (typeElement, the element or its instance's type) does
    // not have it, or null. Anything the tool accepts when the line is typed counts as had.
    private static string? FindMissingTarget(ElementSave element, string? instanceName, ElementSave? typeElement,
        List<string> expandedLines, string line)
    {
        // A missing type anywhere in the chain is reported on its own, and says nothing about what the object has.
        if (typeElement == null || SelfAndBaseElements(typeElement).Any(inChain => inChain.IsSourceFileMissing || inChain.DefaultState == null)
            || SelfAndBaseElements(typeElement).Last() is not StandardElementSave and { BaseType.Length: > 0 })
        {
            return null;
        }
        return expandedLines.Any(expanded => !HasTarget(element, instanceName, typeElement, GetLeftSide(expanded)))
            ? GetLeftSide(line)
            : null;
    }

    // The position of the = that assigns, or -1 for a line that assigns nothing.
    private static int GetAssignmentIndex(string line)
    {
        int equalsIndex = line.IndexOf('=');
        return equalsIndex <= 0 || equalsIndex + 1 >= line.Length || line[equalsIndex + 1] == '=' || "!<>".IndexOf(line[equalsIndex - 1]) >= 0
            ? -1
            : equalsIndex;
    }

    private static string GetLeftSide(string line)
    {
        int equalsIndex = GetAssignmentIndex(line);
        return equalsIndex < 0 ? string.Empty : line.Substring(0, equalsIndex).Trim();
    }

    private static bool HasTarget(ElementSave element, string? instanceName, ElementSave typeElement, string left)
    {
        // A dotted left side (Box.X) is stored data no new row can hold, which VariableReferenceValidator tolerates too.
        if (left.Length == 0 || left.Contains('.') || BaseTypeVariableRemover.ObjectVariableNames.Contains(left)
            || _variableDefinedByType.GetIfVariableIsDefinedByType(left, typeElement))
        {
            return true;
        }
        // A color name the project's own standard file has no channels for, but the built-in defaults do.
        if (left.Contains("Color") && _variableDefinedByType.GetIfVariableIsDefinedByType(left.Replace("Color", "Red"), typeElement))
        {
            return true;
        }
        VariableSave? stored = ObjectFinder.Self.GetRootVariable(left, typeElement)
            ?? (instanceName == null ? null : ObjectFinder.Self.GetShaderParameterDefinition(instanceName + "." + left, element));
        // The line itself stores the selector of a deleted category on its own element, as a string when the category is
        // already gone, so that value proves nothing.
        return stored != null && !(left.EndsWith("State", StringComparison.Ordinal)
            && (stored.Type == "string" || stored.Type == left || stored.Type + "State" == left));
    }

    private static readonly HashSet<string> NumberTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "int", "float", "double", "decimal", "long", "short", "byte", "int?", "float?", "double?",
        "System.Int32", "System.Single", "System.Double", "System.Decimal",
    };

    // Replaces the design tokens in each line with their values, so the GUM0009 and GUM0047 checks see what the tool
    // evaluates. False when a token gives no value or one the variable cannot take (failure says why, GUM0051), or
    // nothing resolves tokens (a project below GumxVersions.DesignTokens, failure null), as the apply then skips the row.
    private static bool TryResolveTokenLines(List<string> lines, ElementSave? channelOwner, StateSave state, out DesignTokenFailure? failure)
    {
        failure = null;
        DesignTokenResolveHandler? resolve = ElementSaveExtensions.CustomResolveDesignTokens;
        for (int i = 0; i < lines.Count; i++)
        {
            int equalsIndex = lines[i].IndexOf('=');
            string rightSide = equalsIndex < 0 ? string.Empty : lines[i].Substring(equalsIndex + 1);
            if (!DesignTokenReferences.IsTokenReference(rightSide))
            {
                continue;
            }
            if (resolve == null)
            {
                return false;
            }
            string left = lines[i].Substring(0, equalsIndex).Trim();
            string token = rightSide.Trim();
            // ExpandCompositeReferenceLine leaves a whole color or typography token row unexpanded only when the object
            // has no variables for it, so the resolver's own hint (write Color = ...) would name the line already written.
            bool isSingleToken = DesignTokenReferences.IsSingleToken(rightSide);
            bool resolves = resolve(rightSide, out string resolved, out failure);
            if (left == "Typography" && (resolves || (isSingleToken && resolve(token + ".FontSize", out _, out _))))
            {
                failure = new DesignTokenFailure
                {
                    Reference = token, Kind = "WrongType",
                    Message = "Typography sets Font, FontSize, IsBold, LetterSpacing and LineHeightMultiplier, and this object has none of them."
                };
                return false;
            }
            if (left.Contains("Color") && isSingleToken && resolve(token + ".Red", out _, out _))
            {
                failure = NoColorChannelsFailure(left, token, channelOwner);
                return false;
            }
            if (!resolves)
            {
                return false;
            }
            failure = FindWrongTypeToken(left, rightSide, resolved, channelOwner, state, resolve);
            if (failure != null)
            {
                return false;
            }
            lines[i] = lines[i].Substring(0, equalsIndex + 1) + resolved;
        }
        return true;
    }

    // A color token on a color name the object lacks (Color on a Rectangle): names the color rows it does have.
    private static DesignTokenFailure NoColorChannelsFailure(string left, string token, ElementSave? channelOwner)
    {
        List<VariableSave> rootVariables = (channelOwner == null ? null
            : ObjectFinder.Self.GetRootStandardElementSave(channelOwner)?.DefaultState?.Variables) ?? new List<VariableSave>();
        HashSet<string> names = new HashSet<string>(rootVariables.Select(variable => variable.Name), StringComparer.Ordinal);
        List<string> colorRows = new List<string>();
        foreach (string name in names)
        {
            int redIndex = name.IndexOf("Red", StringComparison.Ordinal);
            if (redIndex < 0)
            {
                continue;
            }
            string prefix = name.Substring(0, redIndex);
            string suffix = name.Substring(redIndex + "Red".Length);
            if (names.Contains(prefix + "Green" + suffix) && names.Contains(prefix + "Blue" + suffix))
            {
                colorRows.Add($"{prefix}Color{suffix} = {token}");
            }
        }
        string fix = colorRows.Count == 0
            ? "a color token has nothing to set here"
            : "write " + string.Join(" or ", colorRows);
        return new DesignTokenFailure
        {
            Reference = token, Kind = "WrongType",
            Message = $"this object has no {left} (no Red, Green and Blue for it), so {fix}."
        };
    }

    // A token whose value is not of the kind a number or bool variable takes: always for a row that is only the token,
    // and for a token operand when the expression it is in then gives no value (a bool token in "{T} ? 1 : 2" is fine).
    private static DesignTokenFailure? FindWrongTypeToken(string left, string rightSide, string resolved, ElementSave? channelOwner,
        StateSave state, DesignTokenResolveHandler resolve)
    {
        string? variableType = channelOwner == null ? null : ObjectFinder.Self.GetRootVariable(left, channelOwner)?.Type;
        string? targetKind = variableType == null ? null
            : NumberTypes.Contains(variableType) ? "number"
            : variableType is "bool" or "System.Boolean" ? "bool"
            : null;
        if (targetKind == null)
        {
            return null;
        }

        string? mismatched = null;
        string? mismatchedKind = null;
        DesignTokenReferences.ReplaceTokens(rightSide, (token, member) =>
        {
            string written = member == null ? token : token + "." + member;
            if (mismatched == null && resolve(written, out string literal, out _))
            {
                string kind = literal.StartsWith("\"", StringComparison.Ordinal) ? "string"
                    : literal is "true" or "false" ? "bool"
                    : "number";
                if (kind != targetKind)
                {
                    mismatched = written;
                    mismatchedKind = kind;
                }
            }
            return "0";
        });
        if (mismatched == null)
        {
            return null;
        }
        bool isWholeRow = DesignTokenReferences.ReplaceTokens(rightSide, (_, _) => string.Empty)!.Trim().Length == 0;
        if (!isWholeRow && ElementSaveExtensions.CustomEvaluateExpression?.Invoke(state, resolved, variableType, null) != null)
        {
            return null;
        }
        return new DesignTokenFailure
        {
            Reference = mismatched, Kind = "WrongType",
            Message = $"{mismatched} gives a {mismatchedKind}, and {left} takes a {targetKind}."
        };
    }

    // GUM0047: why Gum.Expressions cannot evaluate the right side of a line whose names all exist, read against the
    // state that holds it, or null. The runtime reports the same failure when it applies the line.
    private static string? FindEvaluationProblem(ElementSave owner, StateSave state, string? ownerInstanceName, string line)
    {
        int equalsIndex = GetAssignmentIndex(line);
        if (equalsIndex < 0)
        {
            return null;
        }
        string rightSide = ElementSaveExtensions.ResolveOwnerPrefix(line.Substring(equalsIndex + 1).Trim(), ownerInstanceName,
            ElementSaveExtensions.GetReferencableInstanceNames(owner));
        return ElementSaveExtensions.FindEvaluationProblem(state, rightSide);
    }

    /// <summary>
    /// Returns a description of the first thing the right side of <paramref name="line"/> reads
    /// that does not exist, or null when every path it reads resolves. An <c>@</c> prefix is resolved
    /// against <paramref name="ownerInstanceName"/>, the instance that owns the line (null on an
    /// element-level line, where <c>@</c> means the element itself).
    /// </summary>
    public static string? FindUnresolvableReference(ElementSave owner, string? ownerInstanceName, string line)
    {
        int equalsIndex = GetAssignmentIndex(line);
        if (equalsIndex < 0)
        {
            // Not an assignment; the tool comments such lines out and there is nothing to resolve.
            return null;
        }

        string rightSide = ElementSaveExtensions.ResolveOwnerPrefix(line.Substring(equalsIndex + 1), ownerInstanceName, ElementSaveExtensions.GetReferencableInstanceNames(owner));
        // Instance.Parent.X reads the saved parent's X; a bare Parent.X reads whatever the element is placed in.
        if (owner.DefaultState != null)
        {
            rightSide = ElementSaveExtensions.ResolveParentPaths(rightSide, owner.DefaultState, null, out _);
        }
        rightSide = BareParentPathRegex.Replace(rightSide, " ");
        rightSide = NonReferenceTextRegex.Replace(rightSide, " ");
        rightSide = FunctionCalleeRegex.Replace(rightSide, " ");

        string? problem = null;
        rightSide = QualifiedReferencePathRegex.Replace(rightSide, match =>
        {
            if (problem == null)
            {
                string qualifiedElementName = match.Groups[1].Value;
                string elementName = qualifiedElementName.Substring(qualifiedElementName.IndexOf('/') + 1);
                string variablePath = match.Groups[2].Value.TrimStart('.');
                ElementSave? referencedElement = ObjectFinder.Self.GetElementSave(elementName);
                if (referencedElement == null || referencedElement.IsSourceFileMissing)
                {
                    problem = $"from \"{qualifiedElementName}\", which the project does not have";
                }
                else if (variablePath.Length > 0 && !VariableExists(referencedElement, variablePath))
                {
                    string cause = DescribeBrokenExposedVariable(referencedElement, variablePath)
                        ?? "has no such variable" + GetSavedShaderNameHint(referencedElement, variablePath);
                    problem = $"\"{variablePath}\" from \"{qualifiedElementName}\", which {cause}";
                }
            }
            return " ";
        });
        if (problem != null)
        {
            return problem;
        }

        foreach (Match match in LocalReferencePathRegex.Matches(rightSide))
        {
            string referencedName = ElementSaveExtensions.DecodeOwnerName(match.Value);
            if (!ReferenceKeywords.Contains(referencedName) && !IsInstanceNameRead(owner, referencedName)
                && !IsTextureRead(owner, referencedName) && Gum.Expressions.EvaluatedSyntax.TryGetEnumValue(owner, referencedName) == null
                && !VariableExists(owner, referencedName, readFromOwnInstance: true))
            {
                string? brokenCause = DescribeBrokenExposedVariable(owner, referencedName);
                return brokenCause != null
                    ? $"\"{referencedName}\", which \"{owner.Name}\" exposes as {brokenCause.Substring("exposes ".Length)}"
                    : $"\"{referencedName}\", which \"{owner.Name}\" does not have{GetSavedShaderNameHint(owner, referencedName)}";
            }
        }
        return null;
    }

    /// <summary>
    /// Whether <paramref name="variablePath"/> (e.g. <c>Width</c> or <c>Instance.Red</c>) names a
    /// variable of <paramref name="element"/>, walking into instance types and base types the way
    /// reference evaluation does.
    /// </summary>
    private static bool VariableExists(ElementSave element, string variablePath, bool readFromOwnInstance = false)
    {
        // Computed from the layout; the canvas size (GraphicalUiElement.CanvasWidth) belongs to no instance.
        if (RuntimeComputedVariableNames.Contains(variablePath))
        {
            return true;
        }

        VariableSave? exposed = FindExposedVariable(element, variablePath);
        if (exposed != null)
        {
            // A stored value on an exposed Forms property (Slider.Minimum exposed as SliderMin) is
            // read by the evaluator even though the instance's type declares no such variable.
            if (exposed.Value != null && exposed.SetsValue && ExposesBehaviorProperty(element, exposed.Name))
            {
                return true;
            }

            // An exposed variable is read through the instance variable it exposes. Only a dotted
            // name is followed: each step then shortens the path, so a hand-edited file where two
            // variables expose each other cannot recurse forever.
            return !exposed.Name.Contains('.') || VariableExists(element, exposed.Name);
        }

        int dot = variablePath.IndexOf('.');
        if (dot >= 0)
        {
            InstanceSave? instance = FindInstanceInInheritance(element, variablePath.Substring(0, dot));
            if (instance == null)
            {
                return false;
            }
            // A value the element (or a base) saved on one of its instances, such as "Slider.Minimum",
            // is stored under the full dotted name and resolves even when the instance's type
            // declares no such variable (a Forms property shown under the Behavior category). An exposed
            // variable is left to the exposed-variable check, which reports one whose type lost the variable.
            if (SelfAndBaseElements(element).Any(inChain =>
                inChain.AllStates.Any(state => state.Variables.Any(variable => variable.Name == variablePath && variable.SetsValue && string.IsNullOrEmpty(variable.ExposedAsName)))))
            {
                return true;
            }
            ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
            // A missing instance type is already reported as a missing base type.
            if (instanceType == null || VariableExists(instanceType, variablePath.Substring(dot + 1)))
            {
                return true;
            }
            // A behavior-declared default is what a reference reads when nothing is stored, but only for a read of
            // an instance of the reading element itself (the lookup the resolver makes), not one that passes through
            // an exposed name, another element or a nested instance.
            string property = variablePath.Substring(dot + 1);
            if (readFromOwnInstance && property.IndexOf('.') < 0
                && FormsBehaviorChain.GetFormsPropertyDeclarations(instanceType)
                .Any(declaration => declaration.Name == property && declaration.Value != null))
            {
                return true;
            }
            // A shader parameter is declared by no type; it exists only where something saved it.
            return ObjectFinder.Self.GetShaderParameterDefinition(variablePath, element) != null;
        }

        if (ObjectFinder.Self.GetRootVariable(variablePath, element) != null
            || ObjectFinder.Self.GetRootVariableList(variablePath, element) != null)
        {
            return true;
        }

        foreach (ElementSave inChain in SelfAndBaseElements(element))
        {
            if (inChain.AllStates.Any(state => state.Variables.Any(variable => variable.Name == variablePath)))
            {
                return true;
            }
            // Category selectors ("State", "ButtonCategoryState") are not stored until set.
            if (variablePath == "State"
                || (variablePath.EndsWith("State") && inChain.Categories.Any(category => category.Name + "State" == variablePath)))
            {
                return true;
            }
            // A project whose standard file predates a variable still has it through the defaults.
            if (inChain is StandardElementSave
                && StandardElementsManager.Self.TryGetDefaultStateFor(inChain.Name, throwExceptionOnMissing: false)?.Variables
                    .Any(variable => variable.Name == variablePath) == true)
            {
                return true;
            }
        }

        // A composite color name ("FillColor") stands for its channels ("FillRed", ...).
        if (variablePath.EndsWith("Color"))
        {
            return VariableExists(element, variablePath.Substring(0, variablePath.Length - "Color".Length) + "Red");
        }
        return false;
    }

    /// <summary>
    /// Whether <paramref name="exposedTarget"/> (<c>Instance.Property</c>) names a FormsProperty declared by a
    /// behavior on the instance type or its bases.
    /// </summary>
    private static bool ExposesBehaviorProperty(ElementSave element, string exposedTarget)
    {
        int dot = exposedTarget.IndexOf('.');
        if (dot < 0)
        {
            return false;
        }
        InstanceSave? instance = FindInstanceInInheritance(element, exposedTarget.Substring(0, dot));
        ElementSave? instanceType = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
        string property = exposedTarget.Substring(dot + 1);
        return instanceType != null
            && FormsBehaviorChain.GetFormsPropertyDeclarations(instanceType).Any(declaration => declaration.Name == property);
    }

    private static VariableSave? FindExposedVariable(ElementSave element, string exposedName) =>
        SelfAndBaseElements(element)
            .Select(inChain => inChain.DefaultState?.Variables.FirstOrDefault(variable => variable.ExposedAsName == exposedName))
            .FirstOrDefault(found => found != null);

    /// <summary>
    /// When <paramref name="variablePath"/> is an exposed variable of <paramref name="element"/> that still exists
    /// but reads an instance variable the instance's current type lacks (the usual result of changing an
    /// instance's base type, which keeps the exposed variable), returns the cause, such as
    /// <c>exposes Caption.Text, but Caption's type (Container) has no Text variable</c>; otherwise null.
    /// </summary>
    private static string? DescribeBrokenExposedVariable(ElementSave element, string variablePath)
    {
        VariableSave? exposed = FindExposedVariable(element, variablePath);
        if (exposed == null || !exposed.Name.Contains('.'))
        {
            return null;
        }
        string target = exposed.Name;
        int dot = target.IndexOf('.');
        string instanceName = target.Substring(0, dot);
        string instanceVariable = target.Substring(dot + 1);
        InstanceSave? instance = FindInstanceInInheritance(element, instanceName);
        if (instance == null)
        {
            return $"exposes \"{target}\", but \"{element.Name}\" has no instance \"{instanceName}\"";
        }
        ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
        string? nested = instanceType == null ? null : DescribeBrokenExposedVariable(instanceType, instanceVariable);
        string typeText = $"\"{instanceName}\"'s type (\"{instance.BaseType}\")";
        return nested != null
            ? $"exposes \"{target}\", and {typeText} {nested}"
            : $"exposes \"{target}\", but {typeText} has no \"{instanceVariable}\" variable";
    }

    /// <summary>
    /// When <paramref name="variablePath"/> names a shader parameter by its plain name (<c>Icon.Thickness</c>) and
    /// the element saved it under its full name, returns text naming the saved form; otherwise an empty string.
    /// </summary>
    private static string GetSavedShaderNameHint(ElementSave element, string variablePath)
    {
        int dot = variablePath.IndexOf('.');
        if (dot <= 0)
        {
            return string.Empty;
        }
        string instancePrefix = variablePath.Substring(0, dot + 1);
        string plainName = variablePath.Substring(dot + 1);

        List<string> savedNames = new List<string>();
        foreach (ElementSave inChain in SelfAndBaseElements(element))
        {
            foreach (VariableSave variable in inChain.DefaultState?.Variables ?? new List<VariableSave>())
            {
                if (variable.Name.StartsWith(instancePrefix, StringComparison.Ordinal)
                    && ShaderParameterMarker.TryParse(variable.ShaderParameter, out ShaderParameterMarker marker)
                    && marker.Parameter == plainName
                    && !savedNames.Contains(variable.Name))
                {
                    savedNames.Add(variable.Name);
                }
            }
        }
        return savedNames.Count == 0 ? string.Empty : $" (it is saved as {string.Join(", ", savedNames)})";
    }

    private static InstanceSave? FindInstanceInInheritance(ElementSave element, string instanceName)
    {
        foreach (ElementSave inChain in SelfAndBaseElements(element))
        {
            InstanceSave? instance = inChain.GetInstance(instanceName);
            if (instance != null)
            {
                return instance;
            }
        }
        return null;
    }

    private static IEnumerable<ElementSave> SelfAndBaseElements(ElementSave element)
    {
        // GetBaseElement ends the walk at a BaseType cycle (GUM0014).
        ElementSave? current = element;
        while (current != null)
        {
            yield return current;
            current = ObjectFinder.Self.GetBaseElement(current);
        }
    }

    #endregion

    #region GUM0003 — Category state sets its own category's selector

    /// <summary>
    /// Flags a state inside a category that sets that same category's selector variable
    /// (e.g. a <c>TextBoxCategory</c> state assigning <c>TextBoxCategoryState</c>). Such a
    /// self-reference is circular: applying the state re-drives the whole category, discarding
    /// the state's own authored values. It is never valid - the runtime only avoids an infinite
    /// loop via a recursion guard - and is the data corruption behind issue #3055.
    /// A child instance's selector (with a SourceObject, e.g. <c>Border.ColorCategoryState</c>)
    /// is the intended cascade and is deliberately not flagged.
    /// </summary>
    private static List<ErrorResult> GetSelfReferentialCategoryStateErrorsFor(ElementSave element)
    {
        var errors = new List<ErrorResult>();

        foreach (var category in element.Categories)
        {
            foreach (var state in category.States)
            {
                foreach (var variable in state.Variables)
                {
                    if (!variable.SetsValue || !string.IsNullOrEmpty(variable.SourceObject))
                    {
                        continue;
                    }

                    if (variable.IsState(element, out _, out StateSaveCategory? referencedCategory)
                        && referencedCategory != null
                        && referencedCategory.Name == category.Name)
                    {
                        errors.Add(new ErrorResult
                        {
                            ElementName = element.Name,
                            Code = "GUM0003",
                            Severity = ErrorSeverity.Warning,
                            Message = $"Category \"{category.Name}\" state \"{state.Name}\" sets its own " +
                                $"category selector \"{variable.Name}\". A state cannot select a state within " +
                                $"its own category - this is a circular reference that re-drives the category " +
                                $"when the state is applied, discarding the state's authored values. " +
                                $"Remove \"{variable.Name}\" from this state.",
                            Details = new StateVariableDetails
                            {
                                StateName = state.Name,
                                CategoryName = category.Name,
                                VariableName = variable.Name,
                                VariableType = variable.Type,
                                Value = variable.Value?.ToString()
                            }
                        });
                    }
                }
            }
        }

        return errors;
    }

    #endregion

    #region Behavior Errors

    private List<ErrorResult> GetBehaviorErrorsFor(ComponentSave component, GumProjectSave project)
    {
        var errors = new List<ErrorResult>();

        foreach (var behaviorReference in component.Behaviors)
        {
            var behavior = project.Behaviors.FirstOrDefault(item => item.Name == behaviorReference.BehaviorName);

            if (behavior == null)
            {
                errors.Add(new ErrorResult
                {
                    ElementName = component.Name,
                    Code = "GUM0032",
                    Message = $"Missing reference to behavior \"{behaviorReference.BehaviorName}\"",
                    Details = new MissingBehaviorDetails { BehaviorName = behaviorReference.BehaviorName }
                });
            }
            else
            {
                AddBehaviorErrors(component, errors, behavior);
            }
        }

        return errors;
    }

    private static void AddBehaviorErrors(ComponentSave component, List<ErrorResult> errors, BehaviorSave behavior)
    {
        foreach (var behaviorInstance in behavior.RequiredInstances)
        {
            AddErrorsForBehaviorInstance(component, errors, behavior, behaviorInstance);
        }

        foreach (var behaviorVariable in behavior.RequiredVariables.Variables)
        {
            AddErrorsForBehaviorVariable(component, errors, behavior, behaviorVariable);
        }
    }

    private static void AddErrorsForBehaviorVariable(ComponentSave component, List<ErrorResult> errors, BehaviorSave behavior, VariableSave behaviorVariable)
    {
        if (BehaviorVariableRequirement.IsMet(component, behaviorVariable, out VariableSave? variable))
        {
            return;
        }

        if (variable == null)
        {
            errors.Add(new ErrorResult
            {
                ElementName = component.Name,
                Code = "GUM0033",
                Message = $"The behavior \"{behavior}\" " +
                        $"requires a variable named \"{behaviorVariable.Name}\" but this variable doesn't exist. " +
                        $"Add a custom variable or expose a variable and give it the required name to solve this error.",
                Details = new BehaviorVariableRequirementDetails
                {
                    BehaviorName = behavior.Name,
                    VariableName = behaviorVariable.Name,
                    RequiredType = behaviorVariable.Type
                }
            });
        }
        else
        {
            errors.Add(new ErrorResult
            {
                ElementName = component.Name,
                Code = "GUM0033",
                Message = $"The behavior \"{behavior}\" " +
                        $"requires a variable named \"{behaviorVariable.Name}\" with type {behaviorVariable.Type}. " +
                        $"This variable exists but it has the wrong type {variable.Type};",
                Details = new BehaviorVariableRequirementDetails
                {
                    BehaviorName = behavior.Name,
                    VariableName = behaviorVariable.Name,
                    RequiredType = behaviorVariable.Type,
                    ActualType = variable.Type
                }
            });
        }
    }

    private static void AddErrorsForBehaviorInstance(ComponentSave component, List<ErrorResult> errors, BehaviorSave behavior, BehaviorInstanceSave behaviorInstance)
    {
        var candidateInstances = component.Instances.Where(item => item.Name == behaviorInstance.Name).ToList();
        if (!string.IsNullOrEmpty(behaviorInstance.BaseType))
        {
            candidateInstances = candidateInstances.Where(item => item.IsOfType(behaviorInstance.BaseType)).ToList();
        }

        if (behaviorInstance.Behaviors.Any())
        {
            var requiredBehaviorNames = behaviorInstance.Behaviors.Select(item => item.Name);
            candidateInstances = candidateInstances.Where(item =>
            {
                var element = ObjectFinder.Self.GetComponent(item.BaseType);
                if (element != null)
                {
                    var implementedBehaviorNames = element.Behaviors.Select(b => b.BehaviorName);
                    return requiredBehaviorNames.All(required => implementedBehaviorNames.Contains(required));
                }
                return false;
            }).ToList();
        }

        if (!candidateInstances.Any())
        {
            string message = $"Missing instance with name \"{behaviorInstance.Name}\"";
            if (!string.IsNullOrEmpty(behaviorInstance.BaseType))
            {
                message += $" of type \"{behaviorInstance.BaseType}\"";
            }
            if (behaviorInstance.Behaviors.Any())
            {
                if (behaviorInstance.Behaviors.Count == 1)
                {
                    message += " with behavior type ";
                }
                else
                {
                    message += " with behavior types ";
                }
                var behaviorsJoined = string.Join(", ", behaviorInstance.Behaviors.Select(item => item.Name).ToArray());
                message += behaviorsJoined;
            }

            message += $" needed by behavior \"{behavior.Name}\"";

            errors.Add(new ErrorResult
            {
                ElementName = component.Name,
                Message = message,
                Code = "GUM0001",
                Details = new BehaviorInstanceRequirementDetails
                {
                    BehaviorName = behavior.Name,
                    InstanceName = behaviorInstance.Name,
                    InstanceType = string.IsNullOrEmpty(behaviorInstance.BaseType) ? null : behaviorInstance.BaseType,
                    RequiredBehaviors = behaviorInstance.Behaviors.Select(item => item.Name).ToList()
                }
            });
        }
    }

    #endregion

    #region Parent Errors

    private static List<ErrorResult> GetParentErrorsFor(ElementSave elementSave)
    {
        var errors = new List<ErrorResult>();

        foreach (var state in elementSave.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                if (!string.IsNullOrEmpty(variable.SourceObject) && variable.GetRootName() == "Parent")
                {
                    var value = variable.Value as string;

                    if (!string.IsNullOrEmpty(value))
                    {
                        var instanceName = value!;
                        if (value?.Contains('.') == true)
                        {
                            instanceName = value.Substring(0, value.IndexOf('.'));
                        }

                        var instance = elementSave.GetInstance(instanceName);
                        // "Menu.FillArea": Menu exists, but its type may have no FillArea.
                        MissingNestedInstance? missingNested = instance == null ? null : FindMissingNestedInstance(elementSave, value!);

                        if (instance == null || missingNested != null)
                        {
                            // Only reclassifies a variable that already errored: a stale source with a valid parent stays silent.
                            if (elementSave.GetInstance(variable.SourceObject) == null)
                            {
                                errors.Add(new ErrorResult
                                {
                                    ElementName = elementSave.Name,
                                    Code = "GUM0048",
                                    Message = $"\"{elementSave.Name}\" has a stale variable \"{variable.Name}\": no instance \"{variable.SourceObject}\" exists in this element (state \"{state.Name}\")",
                                    Details = new StaleVariableDetails
                                    {
                                        InstanceName = variable.SourceObject!,
                                        VariableName = variable.Name,
                                        StateName = state.Name
                                    }
                                });
                                continue;
                            }

                            errors.Add(new ErrorResult
                            {
                                ElementName = elementSave.Name,
                                Code = "GUM0034",
                                Message = missingNested == null
                                    ? $"\"{variable.SourceObject}\" has a parent set to \"{instanceName}\" which does not exist in the state \"{state.Name}\""
                                    : $"\"{variable.SourceObject}\" has a parent set to \"{value}\", but {missingNested.Describe()}, in the state \"{state.Name}\"",
                                Details = new MissingParentDetails
                                {
                                    InstanceName = variable.SourceObject!,
                                    ParentValue = value!,
                                    StateName = state.Name
                                }
                            });
                        }
                    }
                }
            }
        }

        return errors;
    }

    // An instance's exposed Parent names an instance inside the component, so it is checked there (GUM0034 and GUM0024).
    private static List<ErrorResult> GetExposedParentErrorsFor(ElementSave element)
    {
        List<ErrorResult> errors = new List<ErrorResult>();
        ParentRule rule = new ParentRule();
        foreach (StateSave state in element.AllStates)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (string.IsNullOrEmpty(variable.SourceObject) || variable.Value is not string { Length: > 0 } parentName ||
                    element.GetInstance(variable.SourceObject) is not { } instance ||
                    rule.FindExposed(variable.GetRootName(), instance) is not { } exposed)
                {
                    continue;
                }

                string firstName = parentName.Split('.')[0];
                MissingNestedInstance? missingNested = null;
                bool isMissing = VariableBehindName.FindInstance(exposed.Owner!, firstName) == null ||
                    (missingNested = FindMissingNestedInstance(exposed.Owner!, parentName)) != null;
                if (isMissing)
                {
                    errors.Add(new ErrorResult
                    {
                        ElementName = element.Name,
                        Code = "GUM0034",
                        Message = $"\"{variable.Name}\" sets the parent of \"{exposed.Instance!.Name}\" to \"{parentName}\", but " +
                            (missingNested?.Describe() ?? $"\"{exposed.Owner!.Name}\" has no instance \"{firstName}\"") +
                            $", in the state \"{state.Name}\"",
                        Details = new MissingParentDetails
                        {
                            InstanceName = instance.Name,
                            ParentValue = parentName,
                            StateName = state.Name
                        }
                    });
                }
                else if (rule.GetLoop(exposed, instance, state, parentName) is { } loop)
                {
                    errors.Add(new ErrorResult
                    {
                        ElementName = element.Name,
                        Code = "GUM0024",
                        Message = $"\"{variable.Name}\" makes the parents in \"{exposed.Owner!.Name}\" form a loop: {string.Join(" -> ", loop)}. " +
                            "Clear or change it.",
                        Details = new CycleDetails { Path = loop, StateName = state.Name }
                    });
                }
            }
        }
        return errors;
    }

    /// <summary>A step of a dotted instance path whose type has no child instance of the next name.</summary>
    private sealed class MissingNestedInstance
    {
        public string OwnerPath { get; }
        public string OwnerType { get; }
        public string MissingName { get; }

        public MissingNestedInstance(string ownerPath, string ownerType, string missingName)
        {
            OwnerPath = ownerPath;
            OwnerType = ownerType;
            MissingName = missingName;
        }

        public string Describe(string noun = "instance") => $"\"{OwnerPath}\"'s type (\"{OwnerType}\") has no {noun} \"{MissingName}\"";
    }

    /// <summary>
    /// Walks "A.B.C" from <paramref name="element"/> through each instance's type (bases included) and returns the first
    /// step whose type has no such child instance. Null when every step resolves, the first instance is missing (callers
    /// report that themselves), or a type is missing (reported as a missing base type).
    /// </summary>
    private static MissingNestedInstance? FindMissingNestedInstance(ElementSave element, string instancePath)
    {
        string[] parts = instancePath.Split('.');
        InstanceSave? instance = FindInstanceInInheritance(element, parts[0]);
        for (int i = 1; i < parts.Length && instance != null; i++)
        {
            ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
            if (instanceType == null)
            {
                return null;
            }
            InstanceSave? child = FindInstanceInInheritance(instanceType, parts[i]);
            if (child == null)
            {
                return new MissingNestedInstance(string.Join(".", parts, 0, i), instanceType.Name, parts[i]);
            }
            instance = child;
        }
        return null;
    }

    #endregion

    #region GUM0004 — Missing source file

    /// <summary>
    /// Surfaces elements whose backing file (.gusx/.gucx/.gutx) was not found on disk when the
    /// project loaded. <see cref="ElementReference.ToElementSave{T}"/> sets
    /// <see cref="ElementSave.IsSourceFileMissing"/> in that case and the tree shows a red "!",
    /// but without this check the Errors tab stays empty - leaving the user no way to find out
    /// why the element is flagged (issue #3309).
    /// This is intentionally a listed error only; it must not block saving (see the historical
    /// comment in ElementReference.ToElementSave), because saving the element is exactly what
    /// recreates the missing file.
    /// </summary>
    internal static string GetExpectedRelativePath(ElementSave element, GumProjectSave? project) =>
        $"{element.Subfolder}/{element.Name}." +
        element.GetFileExtension(GumProjectSave.IsJsonFormat(project?.FullFileName ?? ""));

    private List<ErrorResult> GetMissingSourceFileErrorsFor(ElementSave element, GumProjectSave project, ISet<string>? caseMismatchPaths)
    {
        var errors = new List<ErrorResult>();

        var expectedRelativePath = GetExpectedRelativePath(element, project);

        // A file that exists under a different case is GUM0008, whether or not this file system found it.
        if (TryGetCaseMismatchError(element.Name, project, element.Name, expectedRelativePath, caseMismatchPaths, out var caseMismatch))
        {
            errors.Add(caseMismatch);
            return errors;
        }

        if (element.IsSourceFileMissing)
        {
            errors.Add(new ErrorResult
            {
                ElementName = element.Name,
                Code = "GUM0004",
                Severity = ErrorSeverity.Error,
                Message = $"The source file for \"{element.Name}\" is missing. Gum expected it at " +
                    $"\"{expectedRelativePath}\" but could not find it on disk. The element still exists " +
                    $"in the project in memory - saving it will recreate the file, or restore the file " +
                    $"to resolve this error.",
                Details = new MissingFileDetails { ExpectedPath = expectedRelativePath }
            });
        }

        return errors;
    }

    #endregion

    #region GUM0006 — Missing referenced external file

    /// <summary>
    /// Surfaces instance/element variables flagged IsFile (Sprite/Svg/LottieAnimation SourceFile,
    /// custom font files, etc.) whose value does not resolve to an existing file on disk. Reuses
    /// <see cref="GumProjectDependencyWalker"/> scoped to a single element - the same walk
    /// `gumcli pack` already performs to catch these before bundling - so missing references are
    /// no longer silently ignored by the interactive Errors tab / tree "!" (issue #4493).
    /// A Warning, not an Error: unlike a missing element/behavior file, a missing texture/font
    /// doesn't affect codegen correctness, and <c>CodegenCommand</c> treats any Error as blocking
    /// generation for that element - the same reasoning <see cref="GetAchxOriginErrorsFor"/>
    /// already uses for its content-drift warning.
    /// </summary>
    private List<ErrorResult> GetMissingExternalFileErrorsFor(ElementSave element, GumProjectSave project,
        ISet<string>? reportedCaseMismatchPaths, FontReferenceCache? fontReferences = null)
    {
        var errors = new List<ErrorResult>();

        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return errors;
        }

        return CheckExternalFiles(element.Name, project.FullFileName!, PrepareExternalFiles(element, project, fontReferences)!.Run(),
            reportedCaseMismatchPaths, _caseChecker);
    }

    /// <summary>The model half of <see cref="GetMissingExternalFileErrorsFor"/>; null for a project with no file.</summary>
    internal static PreparedWalk? PrepareExternalFiles(ElementSave element, GumProjectSave project, FontReferenceCache? fontReferences)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return null;
        }
        var projectRootDirectory = FileManager.GetDirectory(project.FullFileName);
        return new GumProjectDependencyWalker { FontReferences = fontReferences }
            .Prepare(project, projectRootDirectory, GumBundleInclusion.ExternalFiles, element);
    }

    /// <summary>The disk half of <see cref="GetMissingExternalFileErrorsFor"/>, which uses only strings.</summary>
    internal List<ErrorResult> CheckExternalFiles(string elementName, string projectFullFileName, WalkResult result,
        ISet<string>? reportedCaseMismatchPaths, IFileNameCaseChecker caseChecker)
    {
        var errors = new List<ErrorResult>();
        // A case-sensitive file system lists a mismatched file as missing and may also include it;
        // one GUM0008 per path, attributed to the instance when the walker names one.
        var caseMismatchPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var warning in result.MissingFiles)
        {
            if (TryGetCaseMismatchError(elementName, projectFullFileName, caseChecker, warning.ReferencedFromElementName, warning.ReferencedPath, reportedCaseMismatchPaths, out var caseMismatch))
            {
                if (caseMismatchPaths.Add(warning.ReferencedPath))
                {
                    errors.Add(caseMismatch);
                }
                continue;
            }

            errors.Add(new ErrorResult
            {
                ElementName = elementName,
                Code = "GUM0006",
                Severity = ErrorSeverity.Warning,
                Message = $"{warning.ReferencedFromElementName} references \"{warning.ReferencedPath}\", " +
                    $"which was not found on disk.",
                Details = new MissingExternalFileDetails
                {
                    ReferencedFrom = warning.ReferencedFromElementName,
                    ReferencedPath = warning.ReferencedPath
                }
            });
        }

        // Files this file system found may still be spelled differently on disk (GUM0008).
        foreach (var includedFile in result.ExternalFiles.Concat(result.FontCacheFiles))
        {
            if (!caseMismatchPaths.Contains(includedFile)
                && TryGetCaseMismatchError(elementName, projectFullFileName, caseChecker,
                    result.ReferencedFrom.GetValueOrDefault(includedFile, elementName), includedFile, reportedCaseMismatchPaths, out var caseMismatch))
            {
                caseMismatchPaths.Add(includedFile);
                errors.Add(caseMismatch);
            }
        }

        return errors;
    }

    #endregion

    #region GUM0008 — Referenced file name differs from the file on disk only by case

    /// <summary>
    /// A reference that resolves on Windows but not on a case-sensitive file system (Linux). Reported
    /// on every OS so the project is fixed where it was authored: a Warning where the file still
    /// loads, an Error where it does not. Replaces GUM0004/GUM0006 for that file, since "missing"
    /// would send the user looking for a file that is there. A found mismatch's path is added to
    /// <c>reportedPaths</c>.
    /// </summary>
    private bool TryGetCaseMismatchError(
        string elementName,
        GumProjectSave? project,
        string referencedFrom,
        string relativePath,
        ISet<string>? reportedPaths,
        out ErrorResult error,
        bool failsOnEveryFileSystem = false) =>
        TryGetCaseMismatchError(elementName, project?.FullFileName, _caseChecker, referencedFrom, relativePath, reportedPaths,
            out error, failsOnEveryFileSystem);

    private static bool TryGetCaseMismatchError(
        (string ElementName, string ReferencedFrom) owner,
        string? projectFullFileName,
        IFileNameCaseChecker caseChecker,
        string relativePath,
        ISet<string>? reportedPaths,
        out ErrorResult error,
        bool failsOnEveryFileSystem = false) =>
        TryGetCaseMismatchError(owner.ElementName, projectFullFileName, caseChecker, owner.ReferencedFrom, relativePath, reportedPaths,
            out error, failsOnEveryFileSystem);

    internal static bool TryGetCaseMismatchError(
        string elementName,
        string? projectFullFileName,
        IFileNameCaseChecker caseChecker,
        string referencedFrom,
        string relativePath,
        ISet<string>? reportedPaths,
        out ErrorResult error,
        bool failsOnEveryFileSystem = false)
    {
        error = null!;
        if (string.IsNullOrEmpty(projectFullFileName))
        {
            return false;
        }

        var projectRootDirectory = FileManager.GetDirectory(projectFullFileName);
        var onDiskPath = caseChecker.FindCaseMismatch(projectRootDirectory, relativePath);
        if (onDiskPath == null)
        {
            return false;
        }

        reportedPaths?.Add(relativePath);
        bool loadsHere = !failsOnEveryFileSystem && File.Exists(Path.Combine(projectRootDirectory, relativePath));
        error = new ErrorResult
        {
            ElementName = elementName,
            Code = "GUM0008",
            Severity = loadsHere ? ErrorSeverity.Warning : ErrorSeverity.Error,
            Message = $"{referencedFrom} references \"{relativePath}\", but the file on disk is named " +
                $"\"{onDiskPath}\". The names must match exactly on case-sensitive file systems.",
            FilePath = Path.Combine(projectRootDirectory, onDiskPath),
            Details = new FileNameCaseMismatchDetails
            {
                ReferencedFrom = referencedFrom,
                ReferencedPath = relativePath,
                OnDiskPath = onDiskPath
            }
        };
        return true;
    }

    /// <summary>
    /// GUM0008 for the files the element checks don't reach: behavior and localization files,
    /// element animation files, and the files a referenced file loads (<c>.fnt</c> pages,
    /// <c>.achx</c> frames). Skips paths already in <paramref name="reportedPaths"/>.
    /// </summary>
    private List<ErrorResult> GetProjectFileCaseMismatchErrors(GumProjectSave project, ISet<string> reportedPaths,
        FontReferenceCache fontReferences)
    {
        PreparedProjectFiles? prepared = PrepareProjectFiles(project, fontReferences);
        return prepared == null ? new List<ErrorResult>() : CheckProjectFiles(prepared, reportedPaths, _caseChecker);
    }

    /// <summary>What <see cref="GetProjectFileCaseMismatchErrors"/> reads from the project.</summary>
    internal sealed class PreparedProjectFiles
    {
        public PreparedProjectFiles(string projectFullFileName, PreparedWalk walk, HashSet<string> animationFiles,
            Dictionary<string, (string ElementName, string ReferencedFrom)> owners, HashSet<string> elementNames)
        {
            ProjectFullFileName = projectFullFileName;
            Walk = walk;
            AnimationFiles = animationFiles;
            Owners = owners;
            ElementNames = elementNames;
        }

        public string ProjectFullFileName { get; }
        public PreparedWalk Walk { get; }
        public HashSet<string> AnimationFiles { get; }

        /// <summary>Who owns the files the walk does not attribute: element animations, behaviors and localization files.</summary>
        public Dictionary<string, (string ElementName, string ReferencedFrom)> Owners { get; }

        /// <summary>Every element name, to split a walk owner (<c>Element.Instance</c>) back into its element.</summary>
        public HashSet<string> ElementNames { get; }
    }

    internal static PreparedProjectFiles? PrepareProjectFiles(GumProjectSave project, FontReferenceCache fontReferences)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return null;
        }

        var projectRootDirectory = FileManager.GetDirectory(project.FullFileName);
        var walk = new GumProjectDependencyWalker { FontReferences = fontReferences }.Prepare(
            project, projectRootDirectory, GumBundleInclusion.Core | GumBundleInclusion.ExternalFiles, scopeElement: null);

        // The walker lists an animation file only when File.Exists finds it, which a case-sensitive
        // file system doesn't for a mismatched name, so they are listed here too. A mismatch is an
        // Error everywhere: the runtime names the animations after the file on disk and matches
        // that name to the element case-sensitively, so they never attach.
        var animationSuffix = ElementAnimationsSave.GetFileNameSuffix(GumProjectSave.IsJsonFormat(project.FullFileName));
        var animationFiles = new HashSet<string>(
            project.AllElements.Select(element => $"{element.Subfolder}/{element.Name}{animationSuffix}"),
            StringComparer.Ordinal);

        var owners = new Dictionary<string, (string ElementName, string ReferencedFrom)>(StringComparer.Ordinal);
        foreach (var element in project.AllElements)
        {
            owners[$"{element.Subfolder}/{element.Name}{animationSuffix}"] = (element.Name, $"The animations of \"{element.Name}\"");
        }
        bool isJson = GumProjectSave.IsJsonFormat(project.FullFileName);
        foreach (var behavior in project.BehaviorReferences)
        {
            owners[behavior.GetRelativeFilePath(isJson)] = (behavior.Name, $"Behavior \"{behavior.Name}\"");
        }
        foreach (var localizationFile in project.LocalizationFiles)
        {
            owners[localizationFile.Replace('\\', '/')] = ("(project)", "The project's localization list");
        }

        return new PreparedProjectFiles(project.FullFileName!, walk, animationFiles, owners,
            new HashSet<string>(project.AllElements.Select(element => element.Name), StringComparer.Ordinal));
    }

    /// <summary>
    /// Where a project-level path is referenced from, as the element it belongs to (or "(project)") and
    /// text for the message. A file loaded by another file (<c>.fnt</c> page, <c>.achx</c> frame) is named
    /// with the file that loads it, then the owner of that file.
    /// </summary>
    private static (string ElementName, string ReferencedFrom) DescribeOwner(PreparedProjectFiles prepared,
        WalkResult result, string relativePath)
    {
        if (prepared.Owners.TryGetValue(relativePath, out var known))
        {
            return known;
        }

        if (!result.ReferencedFrom.TryGetValue(relativePath, out string? owner))
        {
            return ("(project)", "The project");
        }

        string? viaFile = null;
        for (int hops = 0; hops < 8 && result.ReferencedFrom.TryGetValue(owner, out string? next); hops++)
        {
            viaFile ??= owner;
            owner = next;
        }

        string elementName = "(project)";
        string display = owner;
        if (owner == "(project)")
        {
            display = "the project's single pixel texture file";
        }
        else if (prepared.ElementNames.Contains(owner))
        {
            elementName = owner;
        }
        else
        {
            string? element = prepared.ElementNames.Where(name => owner.StartsWith(name + ".", StringComparison.Ordinal))
                .OrderByDescending(name => name.Length).FirstOrDefault();
            if (element != null)
            {
                elementName = element;
            }
        }

        if (viaFile != null)
        {
            return (elementName, $"{viaFile} (used by {display})");
        }
        return (elementName, owner == "(project)" ? "The project's single pixel texture file" : display);
    }

    /// <summary>The disk half of <see cref="GetProjectFileCaseMismatchErrors"/>, which uses only strings.</summary>
    internal static List<ErrorResult> CheckProjectFiles(PreparedProjectFiles prepared, ISet<string> reportedPaths,
        IFileNameCaseChecker caseChecker)
    {
        var errors = new List<ErrorResult>();
        var result = prepared.Walk.Run();
        var animationFiles = prepared.AnimationFiles;

        // The .gumx is opened by whatever path the caller passes, so its own name is not checked.
        var projectFileName = Path.GetFileName(prepared.ProjectFullFileName);

        var candidates = result.CoreFiles
            .Concat(result.ExternalFiles)
            .Concat(result.MissingFiles.Select(missing => missing.ReferencedPath))
            .Concat(animationFiles);

        foreach (var relativePath in candidates)
        {
            if (relativePath != projectFileName
                && !reportedPaths.Contains(relativePath)
                && TryGetCaseMismatchError(DescribeOwner(prepared, result, relativePath), prepared.ProjectFullFileName, caseChecker, relativePath, reportedPaths, out var caseMismatch,
                    failsOnEveryFileSystem: animationFiles.Contains(relativePath)))
            {
                errors.Add(caseMismatch);
            }
        }

        return errors;
    }

    #endregion

    #region GUM0010 / GUM0011 — Font range entries that match no font or hold an invalid range

    /// <summary>
    /// Flags <see cref="GumProjectSave.FontRangeEntries"/> that do nothing. An entry that matches no
    /// font a Text uses (GUM0010) and an entry whose range the font generators cannot read (GUM0011; BMFont
    /// bakes the default instead, KernSmith drops the unreadable parts) are otherwise silent, so a typo in a hand-edited project looks like the
    /// setting having no effect. The font collection behind GUM0010 only runs when a font-specific
    /// entry exists.
    /// </summary>
    private static List<ErrorResult> GetFontRangeEntryErrors(GumProjectSave project)
    {
        var errors = new List<ErrorResult>();

        foreach (FontRangeEntry entry in project.FontRangeEntries)
        {
            if (!BmfcSave.GetIfIsValidRange(entry.Ranges))
            {
                string owner = string.IsNullOrWhiteSpace(entry.FontFamily)
                    ? "The project-wide font range"
                    : $"The font range for \"{entry.FontFamily}\"";
                errors.Add(new ErrorResult
                {
                    ElementName = "(project)",
                    Code = "GUM0011",
                    Severity = ErrorSeverity.Warning,
                    Message = $"{owner} is \"{entry.Ranges}\", which is not a valid range. The BMFont generator " +
                        $"bakes the default {BmfcSave.GetEffectiveDefaultRanges()} instead, and the KernSmith generator skips the parts it " +
                        "cannot read. Use comma-separated codepoints or start-end pairs with no spaces, such as 32-126,160-255.",
                    Details = new FontRangeDetails
                    {
                        Font = string.IsNullOrWhiteSpace(entry.FontFamily) ? null : entry.FontFamily,
                        Ranges = entry.Ranges
                    }
                });
            }
        }

        foreach (FontRangeEntry entry in FontRangeEntryChecker.FindUnmatchedEntries(project))
        {
            errors.Add(new ErrorResult
            {
                ElementName = "(project)",
                Code = "GUM0010",
                Severity = ErrorSeverity.Warning,
                Message = $"The font range entry for \"{entry.FontFamily}\" matches no font in the project, so it " +
                    "never applies. A system font matches by family name ignoring case, and a font file matches by its " +
                    "project-relative path exactly as a Text names it.",
                Details = new FontRangeDetails { Font = entry.FontFamily, Ranges = entry.Ranges }
            });
        }

        return errors;
    }

    #endregion

    #region GUM0012 — Literal Text value has characters outside its font's ranges

    /// <summary>
    /// Warns, once per Text, about characters a literal <c>Text</c> value (in any state) uses that its
    /// font's ranges leave out. The font is generated without them, so at runtime they draw as '?'.
    /// The font comes from the same state, else the default state. A pre-baked .fnt and an invalid
    /// range (GUM0011) are skipped, since the ranges don't say what that font holds.
    /// </summary>
    private static List<ErrorResult> GetTextOutsideFontRangeErrorsFor(ElementSave element, GumProjectSave project)
    {
        var errors = new List<ErrorResult>();
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return errors;
        }

        // Owner name ("" for the element itself) -> font -> missing code points, in first-seen order.
        var missingByOwner = new Dictionary<string, (string Font, List<int> CodePoints)>();
        var codePointsByRanges = new Dictionary<string, HashSet<int>>();

        foreach (StateSave state in element.AllStates)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (!variable.SetsValue || variable.Value is not string text || text.Length == 0 || variable.GetRootName() != "Text")
                {
                    continue;
                }
                string owner = variable.SourceObject ?? "";
                string prefix = owner.Length > 0 ? owner + "." : "";
                object? GetValue(string name) => state.GetValueRecursive(prefix + name) ?? defaultState.GetValueRecursive(prefix + name);

                string? font = GetValue("Font") as string;
                if (font == null)
                {
                    continue;
                }
                if (GetValue("UseCustomFont") as bool? == true)
                {
                    font = BmfcSave.ResolveTtfSourcePath(useCustomFont: true, GetValue("CustomFontFile") as string, font);
                    if (font == null)
                    {
                        continue;
                    }
                }

                string ranges = project.GetFontRanges(font) ?? BmfcSave.GetEffectiveDefaultRanges();
                if (!BmfcSave.GetIfIsValidRange(ranges))
                {
                    continue;
                }
                if (!codePointsByRanges.TryGetValue(ranges, out HashSet<int>? inRange))
                {
                    inRange = new HashSet<int>(BmfcSave.ParseCharRanges(BmfcSave.EnsureRangesContainSpace(ranges)));
                    codePointsByRanges[ranges] = inRange;
                }

                // A [Glyph=...] tag draws as its character, so that is the character the font needs.
                foreach (System.Text.Rune rune in Gum.Wireframe.BbCodeParser.ReplaceGlyphTags(text).EnumerateRunes())
                {
                    // Line breaks and tabs are layout, not glyphs.
                    if (System.Text.Rune.IsControl(rune) || inRange.Contains(rune.Value))
                    {
                        continue;
                    }
                    if (!missingByOwner.TryGetValue(owner, out var entry))
                    {
                        entry = (font, new List<int>());
                        missingByOwner[owner] = entry;
                    }
                    if (!entry.CodePoints.Contains(rune.Value))
                    {
                        entry.CodePoints.Add(rune.Value);
                    }
                }
            }
        }

        foreach (KeyValuePair<string, (string Font, List<int> CodePoints)> pair in missingByOwner)
        {
            string textName = pair.Key.Length > 0 ? pair.Key : element.Name;
            string characters = string.Join(", ", pair.Value.CodePoints.Select(c => $"'{char.ConvertFromUtf32(c)}' (U+{c:X4})"));
            string codes = string.Join(",", pair.Value.CodePoints);
            errors.Add(new ErrorResult
            {
                ElementName = element.Name,
                Code = "GUM0012",
                Severity = ErrorSeverity.Warning,
                Message = $"Text \"{textName}\" uses {characters}, which the ranges of font \"{pair.Value.Font}\" leave out, " +
                    $"so they draw as '?'. Add {codes} to the font's ranges on the Fonts page.",
                Details = new FontRangeDetails
                {
                    Font = pair.Value.Font,
                    InstanceName = pair.Key.Length > 0 ? pair.Key : null,
                    CodePoints = pair.Value.CodePoints.ToList()
                }
            });
        }

        return errors;
    }

    #endregion

    #region Element BaseType Errors

    private static List<ErrorResult> GetMissingElementBaseTypeErrorFor(ElementSave elementSave)
    {
        var errors = new List<ErrorResult>();

        if (!string.IsNullOrEmpty(elementSave.BaseType))
        {
            var baseElement = ObjectFinder.Self.GetElementSave(elementSave.BaseType);
            if (baseElement == null)
            {
                errors.Add(new ErrorResult
                {
                    ElementName = elementSave.Name,
                    Code = "GUM0030",
                    Message = $"\"{elementSave.Name}\" has a base type of \"{elementSave.BaseType}\" which does not exist",
                    Details = new TypeReferenceDetails { Type = elementSave.BaseType }
                });
            }
        }

        return errors;
    }

    // GUM0014: an element whose BaseType chain comes back to itself. The tool treats every element in the cycle as
    // having no base until the cycle is broken, so each one gets the row and names the whole cycle.
    private static List<ErrorResult> GetCircularBaseTypeErrorFor(ElementSave elementSave)
    {
        IReadOnlyList<ElementSave> cycle = ObjectFinder.Self.GetBaseTypeCycle(elementSave);
        List<ErrorResult> errors = new List<ErrorResult>();

        if (cycle.Count > 0)
        {
            string path = string.Join(" -> ", cycle.Concat(new[] { cycle[0] }).Select(item => item.Name));
            errors.Add(new ErrorResult
            {
                ElementName = elementSave.Name,
                Code = "GUM0014",
                Severity = ErrorSeverity.Error,
                Message = $"Circular base type: {path}. These elements are treated as having no base type until the cycle is broken.",
                Details = new CycleDetails { Path = cycle.Concat(new[] { cycle[0] }).Select(item => item.Name).ToList() }
            });
        }

        return errors;
    }

    // GUM0015: a component with no BaseType loads fine, but codegen then writes a class with no base class.
    // Screens and standards legitimately have none. A component whose file is missing was never read (GUM0004 reports it), so its BaseType is unknown, not empty.
    // It is a project-level row, so the Errors tab lists it whichever element is selected.
    private static List<ErrorResult> GetMissingComponentBaseTypeErrors(GumProjectSave project)
    {
        List<ErrorResult> errors = new List<ErrorResult>();
        bool isJsonFormat = GumProjectSave.IsJsonFormat(project.FullFileName ?? "");

        foreach (ComponentSave elementSave in project.Components.Where(component => !component.IsSourceFileMissing && string.IsNullOrWhiteSpace(component.BaseType)))
        {
            string fix = isJsonFormat
                ? $"set \"BaseType\" in its .{GumProjectSave.ComponentJsonExtension} file"
                : $"set <BaseType> in its .{GumProjectSave.ComponentExtension} file";
            errors.Add(new ErrorResult
            {
                ElementName = elementSave.Name,
                Code = "GUM0015",
                Severity = ErrorSeverity.Error,
                Message = $"Component \"{elementSave.Name}\" has no BaseType, so generated code gives its class no base class. " +
                    $"In the Gum tool, pick a Base Type (for example Container) in the BaseType dropdown, or {fix} to Container or to the component it derives from."
            });
        }

        return errors;
    }

    // GUM0018: an element that contains an instance of itself, directly or through other elements' instances.
    // Such an element can never finish building, so each element on the cycle gets the row and names the path.
    private static List<ErrorResult> GetInstanceCycleErrorFor(ElementSave elementSave)
    {
        List<ErrorResult> errors = new List<ErrorResult>();
        List<ElementSave>? path = FindInstanceCyclePath(elementSave, elementSave, new List<ElementSave> { elementSave }, new HashSet<ElementSave>());

        if (path != null)
        {
            errors.Add(new ErrorResult
            {
                ElementName = elementSave.Name,
                Code = "GUM0018",
                Severity = ErrorSeverity.Error,
                Message = $"{elementSave.Name} contains itself: {string.Join(" -> ", path.Select(item => item.Name))}. " +
                    "Remove the instance that closes the loop; an element that instantiates itself can never finish building.",
                Details = new CycleDetails { Path = path.Select(item => item.Name).ToList() }
            });
        }

        return errors;
    }

    private static List<ElementSave>? FindInstanceCyclePath(ElementSave target, ElementSave current, List<ElementSave> path, HashSet<ElementSave> visited)
    {
        foreach (InstanceSave instance in current.Instances)
        {
            ElementSave? instanceElement = ObjectFinder.Self.GetElementSave(instance);
            if (instanceElement == null)
            {
                continue;
            }

            if (instanceElement == target)
            {
                return new List<ElementSave>(path) { target };
            }

            if (visited.Add(instanceElement))
            {
                path.Add(instanceElement);
                List<ElementSave>? found = FindInstanceCyclePath(target, instanceElement, path, visited);
                if (found != null)
                {
                    return found;
                }
                path.RemoveAt(path.Count - 1);
            }
        }

        return null;
    }

    #endregion

    #region Instance BaseType Errors

    private static List<ErrorResult> GetMissingBaseTypeErrorsFor(ElementSave elementSave)
    {
        var errors = new List<ErrorResult>();

        foreach (var instance in elementSave.Instances)
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instance);

            if (instanceElement == null)
            {
                errors.Add(new ErrorResult
                {
                    ElementName = elementSave.Name,
                    Code = "GUM0035",
                    Message = $"\"{instance.Name}\" references \"{instance.BaseType}\" which is an invalid element",
                    Details = new TypeReferenceDetails { InstanceName = instance.Name, Type = instance.BaseType }
                });
            }
        }

        return errors;
    }

    #endregion

    #region Invalid Variable Type Errors

    private IEnumerable<ErrorResult> GetInvalidVariableTypeErrorsFor(ElementSave elementSave)
    {
        var errors = new List<ErrorResult>();

        foreach (var state in elementSave.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                var variableType = variable.Type;

                if (string.IsNullOrEmpty(variableType))
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(variable.SourceObject))
                {
                    continue;
                }
                if (KnownBaseTypes.Contains(variableType))
                {
                    continue;
                }
                if (variable.IsState(elementSave))
                {
                    continue;
                }
                if (_typeResolver.GetTypeFromString(variableType) != null)
                {
                    continue;
                }

                // It's possible that this is an old variable that was created before "State" suffix was needed for state variables.
                // Therefore, we should check for that. If so, let's notify the user that this is the case:
                var variableClone = FileManager.CloneSaveObject<VariableSave>(variable);
                variableClone.Type += "State";
                if (variableClone.IsState(elementSave))
                {
                    errors.Add(new ErrorResult
                    {
                        ElementName = elementSave.Name,
                        Message =
                                $"The variable \"{variable.Name}\" uses a type of {variable.Type}. " +
                                $"This type is probably referencing a category, but the type should be {variableClone.Type} (with the word State suffix). " +
                                $"This can cause code generation problems.",
                        Severity = ErrorSeverity.Warning,
                        Code = "GUM0036",
                        Details = new StateSuffixDetails
                        {
                            VariableName = variable.Name,
                            VariableType = variable.Type,
                            SuggestedVariableType = variableClone.Type
                        }
                    });
                    continue;
                }

                variableClone.Name += "State";
                if (variableClone.IsState(elementSave))
                {
                    errors.Add(new ErrorResult
                    {
                        ElementName = elementSave.Name,
                        Message =
                                $"The variable \"{variable.Name}\" uses a type of {variable.Type}. " +
                                $"This type is probably referencing a category, but name should be \"{variableClone.Name}\" (with the word State suffix). " +
                                $"This can cause code generation problems.",
                        Severity = ErrorSeverity.Warning,
                        Code = "GUM0036",
                        Details = new StateSuffixDetails
                        {
                            VariableName = variable.Name,
                            VariableType = variable.Type,
                            SuggestedVariableName = variableClone.Name
                        }
                    });
                    continue;
                }
            }
        }

        return errors;
    }

    #endregion

    #region GUM0007 — Enum variable value is not defined

    /// <summary>
    /// Enum variables are persisted as raw ints, so a hand-edited file, a merge, or a file written
    /// by a different Gum version can hold a number the enum does not define. Nothing on the load
    /// path rejects it, and the failure otherwise surfaces far from the data as a layout exception
    /// naming only the number.
    /// </summary>
    private IEnumerable<ErrorResult> GetInvalidEnumValueErrorsFor(ElementSave elementSave)
    {
        var errors = new List<ErrorResult>();

        foreach (var state in elementSave.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                if (variable.Value == null || string.IsNullOrEmpty(variable.Type))
                {
                    continue;
                }

                var variableType = ResolveEnumType(variable.Type);
                if (variableType == null)
                {
                    continue;
                }

                if (IsDefinedValue(variableType, variable.Value))
                {
                    continue;
                }

                errors.Add(new ErrorResult
                {
                    ElementName = elementSave.Name,
                    Code = "GUM0007",
                    Severity = ErrorSeverity.Error,
                    Message =
                        $"The variable \"{variable.Name}\" in state \"{state.Name}\" has a value of " +
                        $"{variable.Value}, which is not a valid {variableType.Name}.",
                    Details = new StateVariableDetails
                    {
                        StateName = state.Name,
                        VariableName = variable.Name,
                        VariableType = variable.Type,
                        Value = variable.Value.ToString()
                    }
                });
            }
        }

        return errors;
    }

    /// <summary>
    /// Resolves a variable's type name to the enum behind it, unwrapping a nullable enum
    /// (<c>"Orientation?"</c>) to the enum itself, and returns null for anything that is not one.
    /// Results are cached because <see cref="ITypeResolver.GetTypeFromString"/> is a linear scan
    /// over every type in several assemblies, and this runs for every variable in every state.
    /// </summary>
    private Type? ResolveEnumType(string typeName)
    {
        if (_enumTypesByName.TryGetValue(typeName, out Type? cached))
        {
            return cached;
        }

        Type? resolved = _typeResolver.GetTypeFromString(typeName);
        resolved = Nullable.GetUnderlyingType(resolved ?? typeof(object)) ?? resolved;

        Type? toReturn = resolved?.IsEnum == true ? resolved : null;
        _enumTypesByName[typeName] = toReturn;
        return toReturn;
    }

    /// <summary>
    /// Returns whether <paramref name="value"/> names a member of <paramref name="enumType"/>.
    /// Values arrive either as the enum itself (once coerced on load) or as a raw number read from
    /// the file, which XML and JSON box as different integral types. Anything else - a string, a
    /// float - cannot be measured and is left to the variable-type checks. A combination of flags
    /// names no single member, so flags enums are treated as always valid.
    /// </summary>
    private static bool IsDefinedValue(Type enumType, object value)
    {
        if (enumType.IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return true;
        }

        if (value.GetType() == enumType)
        {
            return Enum.IsDefined(enumType, value);
        }

        if (value is not (byte or sbyte or short or ushort or int or uint or long or ulong))
        {
            return true;
        }

        try
        {
            return Enum.IsDefined(enumType, Convert.ChangeType(value, Enum.GetUnderlyingType(enumType)));
        }
        catch (OverflowException)
        {
            // Too large to be any member of the enum, so it is exactly the bad value being hunted.
            return false;
        }
    }

    #endregion

    #region ACHX Origin Errors

    private static List<ErrorResult> GetAchxOriginErrorsFor(ElementSave elementSave, GumProjectSave project)
    {
        var errors = new List<ErrorResult>();

        if (elementSave.DefaultState == null)
        {
            return errors;
        }

        var rfv = new RecursiveVariableFinder(elementSave.DefaultState);

        if (elementSave.IsOfType("Sprite"))
        {
            AddAchxOriginErrorIfNeeded(errors, elementSave, project, rfv, instanceName: null);
        }

        foreach (var instance in elementSave.Instances)
        {
            if (instance.IsOfType("Sprite"))
            {
                AddAchxOriginErrorIfNeeded(errors, elementSave, project, rfv, instance.Name);
            }
        }

        return errors;
    }

    private static void AddAchxOriginErrorIfNeeded(
        List<ErrorResult> errors,
        ElementSave elementSave,
        GumProjectSave project,
        RecursiveVariableFinder rfv,
        string? instanceName)
    {
        var prefix = instanceName == null ? string.Empty : instanceName + ".";

        var sourceFile = rfv.GetValue<string>(prefix + "SourceFile");
        if (string.IsNullOrEmpty(sourceFile) ||
            !(sourceFile.EndsWith(".achx", StringComparison.OrdinalIgnoreCase) ||
              sourceFile.EndsWith(".achj", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var absolutePath = sourceFile;
        if (FileManager.IsRelative(absolutePath) && !string.IsNullOrEmpty(project.FullFileName))
        {
            absolutePath = FileManager.GetDirectory(project.FullFileName) + sourceFile;
        }

        if (!System.IO.File.Exists(absolutePath))
        {
            // A missing source file is surfaced separately by IsSourceFileMissing.
            return;
        }

        AnimationChainListSave? achx;
        try
        {
            achx = AnimationChainListSave.FromFile(absolutePath);
        }
        catch
        {
            return;
        }

        if (achx?.AnimationChains == null || !HasAnyNonZeroFrameOffset(achx))
        {
            return;
        }

        var xOrigin = rfv.GetValue<HorizontalAlignment>(prefix + "XOrigin");
        var yOrigin = rfv.GetValue<VerticalAlignment>(prefix + "YOrigin");

        if (xOrigin == HorizontalAlignment.Center && yOrigin == VerticalAlignment.Center)
        {
            return;
        }

        var who = instanceName ?? elementSave.Name;
        errors.Add(new ErrorResult
        {
            ElementName = elementSave.Name,
            Message =
                $"Sprite \"{who}\" references an .achx ({sourceFile}) with per-frame offsets, " +
                $"but XOrigin/YOrigin is not Center. The FlatRedBall AnimationEditor authors " +
                $"RelativeX/RelativeY values against a center-anchored Sprite, so a non-Center " +
                $"origin will cause the animation to drift as frames change size. " +
                $"Set XOrigin and YOrigin to Center.",
            Severity = ErrorSeverity.Warning,
            Code = "GUM0037",
            Details = new AnimationChainOriginDetails { InstanceName = instanceName, SourceFile = sourceFile }
        });
    }

    private static bool HasAnyNonZeroFrameOffset(AnimationChainListSave achx)
    {
        foreach (var chain in achx.AnimationChains)
        {
            if (chain.Frames == null) continue;
            foreach (var frame in chain.Frames)
            {
                if (frame.RelativeX != 0 || frame.RelativeY != 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    #endregion
}
