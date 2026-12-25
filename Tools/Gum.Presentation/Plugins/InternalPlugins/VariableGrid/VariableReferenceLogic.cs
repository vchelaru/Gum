using Gum.Diagnostics;
using Gum.Commands;
using Gum.Expressions;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Undo;
using ToolsUtilities;
using System.Diagnostics.CodeAnalysis;

namespace Gum.Plugins.InternalPlugins.VariableGrid;
public class VariableReferenceLogic : IVariableReferenceLogic
{
    #region Fields/Properties

    private readonly IGuiCommands _guiCommands;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IDialogService _dialogService;
    private readonly IFileCommands _fileCommands;
    private readonly IVariableReferenceValidator _validator;
    private readonly IVariableReferenceCascade _cascade;
    private readonly IDispatcher _dispatcher;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly Lazy<IUndoManager>? _undoManager;

    #endregion

    public VariableReferenceLogic(IGuiCommands guiCommands,
        IWireframeCommands wireframeCommands,
        IDialogService dialogService,
        IFileCommands fileCommands,
        IVariableReferenceValidator validator,
        IVariableReferenceCascade cascade,
        IDispatcher dispatcher,
        IWireframeObjectManager wireframeObjectManager,
        Lazy<IUndoManager>? undoManager = null)
    {
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _wireframeCommands = wireframeCommands;
        _dialogService =  dialogService;
        _fileCommands = fileCommands;
        _validator = validator;
        _cascade = cascade;
        _dispatcher = dispatcher;
        _wireframeObjectManager = wireframeObjectManager;
    }

    public AssignmentExpressionSyntax? GetAssignmentSyntax(string item) => VariableReferenceValidator.ParseAssignment(item);

    #region Validation (failures)

    private static void CommentFailures(VariableListSave newDirectValue, List<(string, GeneralResponse)> failures)
    {
        foreach (var failure in failures)
        {

            var count = newDirectValue.ValueAsIList.Count;

            // find the failure, comment it out:
            for (int i = 0; i < count; i++)
            {
                if (newDirectValue.ValueAsIList[i] as string == failure.Item1)
                {
                    newDirectValue.ValueAsIList[i] = "//" + newDirectValue.ValueAsIList[i];
                }
            }
        }
    }

    private void ShowFailureMessage(List<(string, GeneralResponse)> failures)
    {
        if (failures.Count > 0)
        {
            string message = "";

            foreach (var failure in failures)
            {
                var generalResponseMessage = failure.Item2.Message;
                if (string.IsNullOrEmpty(generalResponseMessage))
                {
                    message += $"[{failure.Item1}]\n";
                }
                else
                {
                    message += $"[{failure.Item1}] {failure.Item2.Message} \n";
                }
            }

            message += "\n\nInvalid lines will be commented out";

            _dialogService.ShowMessage(message, "Invalid Variable Reference");
        }
    }

    #endregion

    #region Assignment Reactions

    /// <summary>The deferred state-wide work for one state of one element.</summary>
    private sealed class PendingReaction
    {
        public PendingReaction(ElementSave element, StateSave state, Dictionary<string, object?> valuesBefore)
        {
            Element = element;
            State = state;
            ValuesBefore = valuesBefore;
        }

        public ElementSave Element { get; }
        public StateSave State { get; }
        public Dictionary<string, object?> ValuesBefore { get; }
        public bool TrySave { get; set; }
        public List<EditedMember> Edits { get; } = new List<EditedMember>();
    }

    private List<PendingReaction>? _pendingReactions;
    private int _batchDepth;

    /// <summary>
    /// Elements scanned for readers plus components whose behavior lines were evaluated, summed over every
    /// reaction so far. Tests compare it across project sizes instead of timing a drag tick.
    /// </summary>
    internal int ScanCount { get; private set; }

    /// <inheritdoc/>
    public IDisposable BeginReferenceBatch()
    {
        _batchDepth++;
        _pendingReactions ??= new List<PendingReaction>();
        return new BatchScope(EndBatch);
    }

    private sealed class BatchScope : IDisposable
    {
        private Action? _onEnd;

        public BatchScope(Action onEnd) => _onEnd = onEnd;

        public void Dispose()
        {
            Action? onEnd = _onEnd;
            _onEnd = null;
            onEnd?.Invoke();
        }
    }

    private void EndBatch()
    {
        _batchDepth--;
        if (_batchDepth > 0)
        {
            return;
        }

        List<PendingReaction> pending = _pendingReactions ?? new List<PendingReaction>();
        _pendingReactions = null;
        foreach (PendingReaction reaction in pending)
        {
            using (ToolLog.Begin("ReferenceBatchReaction", count: reaction.Edits.Count))
            {
                RunStateWideReaction(reaction.Element, reaction.State, reaction.ValuesBefore, reaction.Edits,
                    reaction.TrySave, isFullCommit: true);
            }
        }
    }

    public void DoVariableReferenceReaction(ElementSave parentElement, InstanceSave? leftSideInstance, string unqualifiedMember,
        StateSave stateSave, string qualifiedName, bool trySave, bool isFullCommit = true, object? oldValue = null)
    {
        // The currently-rendered wireframe representation of parentElement, if any. Lets a right
        // side like "Root.AbsoluteWidth" resolve against the live, already-laid-out object - null
        // when nothing is rendered for this element, in which case such identifiers stay
        // unresolved, same as any other unresolvable identifier.
        var liveRoot = _wireframeObjectManager.GetRepresentation(parentElement);

        if (unqualifiedMember == "VariableReferences")
        {
            var newDirectValue = stateSave.GetVariableListSave(qualifiedName);

            if (newDirectValue != null)
            {
                List<(string, GeneralResponse)> failures;
                using (ToolLog.Begin("GetFailures", count: newDirectValue.ValueAsIList?.Count ?? 0))
                {
                    failures = _validator.GetFailures(parentElement, leftSideInstance, newDirectValue.ValueAsIList?.Cast<string>() ?? Enumerable.Empty<string>(), liveRoot);
                }

                if (failures.Count > 0)
                {
                    // Comment the invalid lines synchronously so the data model is consistent
                    // before any refresh runs.
                    CommentFailures(newDirectValue, failures);

                    // Defer the failure dialog instead of showing it inline. A VariableReferences
                    // edit is frequently committed by focus loss when the user clicks a different
                    // instance; a synchronous modal here pumps the WPF message loop in the middle
                    // of the commit, interleaving the pending selection change and leaving the
                    // variable grid painted for the previously-selected instance (issue #566).
                    // Posting at background priority lets the commit and the selection change
                    // settle first, then shows the dialog and re-refreshes the grid against the
                    // now-current selection.
                    _dispatcher.Post(() =>
                    {
                        ShowFailureMessage(failures);
                        _guiCommands.RefreshVariables(force: true);
                    });
                }
            }
        }

        // apply references on this element first, then apply the values to the other references:
        Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(stateSave);

        IEnumerable<string>? oldRows = unqualifiedMember == "VariableReferences" ? (oldValue as IEnumerable<object>)?.OfType<string>().ToList() : null;
        EditedMember edit = new EditedMember(leftSideInstance, unqualifiedMember, qualifiedName, oldRows, OldValue: oldValue);

        // In a multi-select commit every selected instance would re-apply all references of the state (and
        // cascade into the other elements) for a result that only the last edit settles, so it runs once when
        // the batch ends (#7509). The edit itself is already in the state; only the reaction waits.
        if (_batchDepth > 0 && isFullCommit && _pendingReactions != null)
        {
            PendingReaction? pending = _pendingReactions.FirstOrDefault(item => item.Element == parentElement && item.State == stateSave);
            if (pending == null)
            {
                pending = new PendingReaction(parentElement, stateSave, valuesBefore);
                _pendingReactions.Add(pending);
            }
            pending.TrySave |= trySave;
            pending.Edits.Add(edit);
            return;
        }

        RunStateWideReaction(parentElement, stateSave, valuesBefore, new[] { edit }, trySave, isFullCommit);
    }

    /// <summary>
    /// The part of a reaction that covers the whole state and what reads it: re-applies the references of
    /// <paramref name="stateSave"/>, the other states, and the elements that read this one. Runs once per edit,
    /// or once per batch for every edit in <paramref name="edits"/>.
    /// </summary>
    private void RunStateWideReaction(ElementSave parentElement, StateSave stateSave, Dictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits, bool trySave, bool isFullCommit)
    {
        EditedMember first = edits[0];
        InstanceSave? leftSideInstance = first.Instance;
        string unqualifiedMember = first.UnqualifiedMember;
        bool containsReferencesEdit = edits.Any(item => item.UnqualifiedMember == "VariableReferences");
        // A tick of a drag applies only the references inside the current element (its own rows, the
        // behavior's tool-only lines, its other states), so a followed value is live and the cost does not grow
        // with the project. The part that reaches other elements, files or the whole canvas runs once, on the
        // full commit that ends the drag, so the result is the one a typed edit gives. Every drag, scrub and
        // slider ends with a full commit (#6888, #7438).
        bool isWide = isFullCommit || containsReferencesEdit;
        var liveRoot = _wireframeObjectManager.GetRepresentation(parentElement);

        if (!isWide)
        {
            // A tick touches only the lines that read the dragged member, on the instance dragged.
            using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
            using (ToolLog.Begin("ApplyVariableReferences(state)", count: stateSave.Variables.Count))
            {
                _cascade.ApplyRows(parentElement, stateSave, liveRoot, isFullCommit);
            }
            ScanCount += BehaviorToolOnlyReferencesApplier.ApplyDrivenBy(parentElement, leftSideInstance, unqualifiedMember, stateSave);

            // A categorized state's rows read the same instances, so they follow too (#6886).
            HashSet<string> changedNames = _cascade.GetChangedNames(stateSave, valuesBefore, edits.Select(item => item.QualifiedName));
            _cascade.ApplyOtherStatesReading(parentElement, stateSave, changedNames, liveRoot, isFullCommit);
            return;
        }

        Dictionary<string, object?> valuesBeforeEdit = new Dictionary<string, object?>(valuesBefore);
        // The snapshot already has the first edit in it. A member edited twice in a batch had its first edit's old value.
        foreach (EditedMember edit in edits.Reverse())
        {
            valuesBeforeEdit[edit.QualifiedName] = edit.OldValue;
        }

        // The same reaction gumcli edit runs: this state's references, the behaviors' tool-only lines (so the
        // wireframe reflects FormsProperty values), the other states, the elements that read this one, and
        // references inside the edited instances' types.
        EditReaction reaction;
        IReadOnlyCollection<ElementSave> changedDependents;
        LayoutReferences? layoutLines = FindShownLayoutLines(parentElement, stateSave);
        if (liveRoot != null)
        {
            layoutLines?.BeforeEvaluation(liveRoot);
        }
        using (ToolLog.Begin("ReactToEdit", count: parentElement.Instances.Count))
        using (_wireframeObjectManager.LayoutWithoutSnapping())
        using (OffCanvasElements offCanvas = new OffCanvasElements(_wireframeObjectManager.BuildOffCanvas))
        {
            reaction = _cascade.ReactToEdit(parentElement, stateSave, valuesBefore, edits,
                _wireframeObjectManager.GetRepresentation, isFullCommit,
                IncludeInUndo, layOut: offCanvas.GetRoot);
            changedDependents = SiblingDependentReferences.ApplyEditToDependentElements(parentElement, stateSave, edits,
                reaction.ChangedNames, valuesBeforeEdit, _cascade, _wireframeObjectManager.GetRepresentation,
                IncludeInUndo);
        }
        ScanCount += reaction.BehaviorLinesScanned + reaction.Cascade.ElementsScanned;
        bool didSetDeepReference = reaction.DidSetDeepReference;

        // The reaction read the layout from before the edit.
        if (layoutLines != null && SettleLayoutReferences(parentElement, stateSave, layoutLines, reaction.ChangedNames, isFullCommit) is { } settled)
        {
            changedDependents = changedDependents.Union(settled.Cascade.ChangedElements).ToList();
            didSetDeepReference |= settled.DidSetDeepReference;
        }

        if (containsReferencesEdit)
        {
            using (ToolLog.Begin("RefreshVariableValues"))
            {
                _guiCommands.RefreshVariableValues();
            }
        }

        if (trySave)
        {
            foreach (ElementSave elementToSave in reaction.Cascade.ChangedElements.Union(changedDependents))
            {
                _fileCommands.TryAutoSaveElement(elementToSave);
            }
        }

        // now force save it if it's a variable reference:
        if (containsReferencesEdit && trySave)
        {
            _fileCommands.TryAutoSaveElement(parentElement);
        }

        // The MainEditorTabPlugin handles refreshing in most cases, but if there was a "deep" set due to variable references,
        // then we forcefully change the values here.
        if (didSetDeepReference)
        {
            using (ToolLog.Begin("WireframeRefresh(forceLayout)"))
            {
                _wireframeCommands.Refresh(forceLayout: true);
            }
        }
    }

    /// <inheritdoc/>
    public string[] SettleLayoutReferences(ElementSave element)
    {
        StateSave? state = FindShownState(element);
        return state == null || LayoutReferences.Find(element, state) is not { } lines
            ? Array.Empty<string>()
            : SettleOnCanvas(element, state, lines, changedNames: null, isFullCommit: true).ToArray();
    }

    private LayoutReferences? FindShownLayoutLines(ElementSave element, StateSave state) =>
        LayoutReferences.Find(element, state) is { } lines && _wireframeObjectManager.IsShowing(element, state) ? lines : null;

    // Settles the state's lines that read the layout, then updates what reads their results. Null when nothing changed.
    // changedNames: what the edit changed in the state, or null when that is not known.
    private EditReaction? SettleLayoutReferences(ElementSave element, StateSave state, LayoutReferences lines,
        IReadOnlyCollection<string>? changedNames, bool isFullCommit)
    {
        Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(state);
        IReadOnlyCollection<string> changed = SettleOnCanvas(element, state, lines, changedNames, isFullCommit);
        if (changed.Count == 0)
        {
            return null;
        }
        List<EditedMember> edits = changed
            .Select(name => new EditedMember(element.GetInstance(VariableSave.GetSourceObject(name) ?? ""), VariableSave.GetRootName(name), name, KeepsValue: true))
            .ToList();
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        using OffCanvasElements offCanvas = new OffCanvasElements(_wireframeObjectManager.BuildOffCanvas);
        return _cascade.ReactToEdit(element, state, valuesBefore, edits, _wireframeObjectManager.GetRepresentation, isFullCommit,
            IncludeInUndo, areRowsApplied: true, layOut: offCanvas.GetRoot);
    }

    private void IncludeInUndo(IReadOnlyCollection<ElementSave> dependents) => _undoManager?.Value.IncludeDependentElements(dependents);

    private IReadOnlyCollection<string> SettleOnCanvas(ElementSave element, StateSave state, LayoutReferences lines,
        IReadOnlyCollection<string>? changedNames, bool isFullCommit)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        if (changedNames == null || !TryShowOnCanvas(element, state, changedNames.Where(name => !lines.Writes(name))))
        {
            _wireframeObjectManager.RefreshAll(forceLayout: true);
        }
        return lines.Settle(() => _wireframeObjectManager.GetRepresentation(element), isFullCommit);
    }

    // Puts a position, size or rotation on the canvas, which is much faster than a rebuild. False when something else changed
    // that the canvas does not show yet, or a category state on top can hide the value.
    private bool TryShowOnCanvas(ElementSave element, StateSave state, IEnumerable<string> names)
    {
        if (_wireframeObjectManager.GetRepresentation(element) is not { } root ||
            (state == element.DefaultState && BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(element).Count > 0))
        {
            return false;
        }
        foreach (string name in names)
        {
            string? instanceName = VariableSave.GetSourceObject(name);
            string member = VariableSave.GetRootName(name);
            GraphicalUiElement? visual = instanceName == null ? root : root.GetGraphicalUiElementByName(instanceName);
            object? value = state.GetValue(name);
            if (visual == null || value == null)
            {
                return false;
            }
            if (visual.TryGetPropertyExact(member, out object? shown) && VariableReferenceCascade.IsSameValue(shown, value))
            {
                continue;
            }
            if (member is not ("X" or "Y" or "Width" or "Height" or "Rotation"))
            {
                return false;
            }
            visual.SetProperty(member, value);
        }
        return true;
    }

    // The elements to re-apply when the outermost batch ends; null outside a batch.
    private HashSet<ElementSave>? _siblingBatch;

    /// <inheritdoc/>
    public IDisposable BeginSiblingBatch()
    {
        if (_siblingBatch != null)
        {
            return new BatchScope(() => { });
        }
        _siblingBatch = new HashSet<ElementSave>();
        return new BatchScope(() =>
        {
            HashSet<ElementSave> elements = _siblingBatch;
            _siblingBatch = null;
            foreach (ElementSave element in elements)
            {
                ReapplySiblingDependentReferences(element);
            }
            if (elements.Count > 0)
            {
                // The grid read the values when the variable was set, before this wrote them.
                _guiCommands.RefreshVariableValues();
            }
        });
    }

    /// <inheritdoc/>
    public void ReapplySiblingDependentReferences(ElementSave element)
    {
        // A Parent change reaches the inheriting elements only here.
        _undoManager?.Value.IncludeInheritingElements(element);
        if (_siblingBatch != null)
        {
            _siblingBatch.Add(element);
            return;
        }
        Func<ElementSave, ElementSave?> beforeEdit = item => _undoManager?.Value.GetElementBeforeEdit(item);
        if (SiblingDependentReferences.AnyWithInheritingElements(element, beforeEdit))
        {
            ReapplyAgainstRefreshedWireframe(element, () => SiblingDependentReferences.ApplyWithInheritingElements(
                element, beforeEdit, _cascade, _wireframeObjectManager.GetRepresentation,
                users => _undoManager?.Value.IncludeDependentElements(users)));
        }

        // An instance that came, left or moved can move the others, as in a stack.
        if (FindShownState(element) is { } shown && LayoutReferences.Find(element, shown) is { } lines &&
            SettleLayoutReferences(element, shown, lines, changedNames: null, isFullCommit: true) is { } settled)
        {
            foreach (ElementSave changed in settled.Cascade.ChangedElements.Prepend(element).Distinct())
            {
                _fileCommands.TryAutoSaveElement(changed);
            }
        }
        // The elements that read this one lay the instances out too.
        else if (_cascade.HasLayoutReader(element))
        {
            ApplyReferencesToElement(element, trySave: true, isFullCommit: true, restored: null, changedNames: Array.Empty<string>());
        }
    }

    private StateSave? FindShownState(ElementSave element) =>
        element.AllStates.FirstOrDefault(state => _wireframeObjectManager.IsShowing(element, state));

    /// <inheritdoc/>
    public void ApplyPastedReferences(ElementSave element, IEnumerable<StateSave> states, IReadOnlyCollection<InstanceSave>? pastedInstances = null)
    {
        bool didApply = false;
        foreach (StateSave state in states.ToList())
        {
            VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, state);
            List<ReferenceRow> rows = graph.OrderedRows.Concat(graph.CyclicRows)
                .Where(row => pastedInstances == null || pastedInstances.Any(pasted => row.SourceObject == pasted.Name ||
                    row.Reads.Any(read => read.StartsWith(pasted.Name + ".", StringComparison.Ordinal))))
                .ToList();
            if (rows.Count == 0)
            {
                continue;
            }

            if (!didApply)
            {
                // A pasted row can also write into the elements with an instance of this one.
                _undoManager?.Value.IncludeDependentElements(ObjectFinder.Self.GetElementsReferencing(element));
                didApply = true;
            }

            List<EditedMember> edits = rows.Select(row => row.SourceObject).Distinct()
                .Select(owner => new EditedMember(
                    string.IsNullOrEmpty(owner) ? null : element.GetInstance(owner),
                    "VariableReferences",
                    string.IsNullOrEmpty(owner) ? "VariableReferences" : owner + ".VariableReferences",
                    // A pasted instance had no rows here before.
                    OldReferenceRows: pastedInstances?.Any(pasted => pasted.Name == owner) == true ? Array.Empty<string>() : null))
                .ToList();
            RunStateWideReaction(element, state, VariableReferenceCascade.SnapshotValues(state), edits, trySave: true, isFullCommit: true);
        }

        if (didApply)
        {
            _wireframeObjectManager.RefreshAll(forceLayout: true);
        }
    }

    /// <inheritdoc/>
    public void ReapplyTextureDependentReferences(ElementSave element)
    {
        List<StateSave> states = SiblingDependentReferences.FindStatesWithRow(element, TextureDependentName).ToList();
        if (states.Count > 0)
        {
            ReapplyAgainstRefreshedWireframe(element, () =>
            {
                foreach (StateSave state in states)
                {
                    ElementSaveExtensions.ApplyVariableReferences(element, state, _wireframeObjectManager.GetRepresentation(element));
                }
                return Array.Empty<ElementSave>();
            });
        }
    }

    // apply returns the other elements it changed.
    private void ReapplyAgainstRefreshedWireframe(ElementSave element, Func<IReadOnlyCollection<ElementSave>> apply)
    {
        // Index and Texture read the live tree, so the wireframe must already reflect the change.
        _wireframeObjectManager.RefreshAll(forceLayout: true);
        IReadOnlyCollection<ElementSave> changedElements;
        using (_wireframeObjectManager.LayoutWithoutSnapping())
        {
            changedElements = apply();
        }

        // The values written above are what the wireframe should now show.
        _wireframeObjectManager.RefreshAll(forceLayout: true);
        foreach (ElementSave changed in changedElements.Prepend(element).Distinct())
        {
            _fileCommands.TryAutoSaveElement(changed);
        }
    }

    private static readonly System.Text.RegularExpressions.Regex TextureDependentName =
        new System.Text.RegularExpressions.Regex(@"\bTexture\.(Width|Height|Name)\b");

    /// <inheritdoc/>
    public string[] ReapplyReferences(ElementSave element, ElementSave before, ElementSave? otherSide, bool derivesBehaviorValues = true)
    {
        RestoredChanges restored = RestoredChanges.Find(element, before);
        if (restored.IsEmpty)
        {
            return Array.Empty<string>();
        }

        GraphicalUiElement? liveRoot = _wireframeObjectManager.GetRepresentation(element);
        foreach (StateSave state in element.AllStates)
        {
            foreach (string removed in RestoredChanges.RemovedWrittenNames(state, RestoredChanges.FindState(before, state, element)))
            {
                KeepHeldValue(state, RestoredChanges.FindState(before, state, element), RestoredChanges.FindState(otherSide, state, element), removed);
            }
            // Any variable the action itself left alone keeps what it holds: a cascade (or an earlier undo)
            // may have changed it since the snapshot was taken, and undoing this action must not undo that.
            StateSave? heldState = RestoredChanges.FindState(before, state, element);
            StateSave? otherState = RestoredChanges.FindState(otherSide, state, element);
            // A state the action added or removed has no counterpart to compare with and is restored whole.
            if (heldState != null && otherState != null)
            {
                foreach (string name in state.Variables.Select(item => item.Name)
                    .Concat(heldState.Variables.Select(item => item.Name)).Distinct().ToList())
                {
                    KeepHeldValue(state, heldState, otherState, name);
                }
            }

            VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, state);
            if (graph.HasRows)
            {
                List<ReferenceRow> rows = graph.OrderedRows.Concat(graph.CyclicRows)
                    .Where(row => restored.AddedRows.Contains(RestoredChanges.RowKey(row.SourceObject, row.Line)))
                    .ToList();
                HashSet<ReferenceRow> toApply = VariableReferenceCascade.FindRowsToApply(graph, restored.VariableNames, rows);
                if (toApply.Count > 0)
                {
                    // A row whose source is gone or null writes nothing, and the variable keeps its last value:
                    // start each fed variable from the value it held before the restore, as a typed edit does,
                    // not from the snapshot's.
                    StateSave? old = RestoredChanges.FindState(before, state, element);
                    foreach (ReferenceRow row in toApply)
                    {
                        KeepHeldValue(state, old, RestoredChanges.FindState(otherSide, state, element), row.WrittenName);
                    }
                    using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
                    ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot, onlyRows: toApply);
                }
            }

            // As a typed edit does, derive again what the behaviors' tool-only references write from the
            // restored Forms values. The snapshot may hold what a reload from disk has since replaced (#6907).
            // A value the snapshot does not store and the element inherits stays unstored, as it was in the file.
            if (derivesBehaviorValues)
            {
                // The rows applied above can have changed a Forms value too.
                HashSet<string> changedNames = RestoredChanges.Find(element, before).VariableNames;
                changedNames.UnionWith(restored.VariableNames);
                BehaviorToolOnlyReferencesApplier.Apply(element, state, skipsInherited: true,
                    StoredValuesToKeep.AfterChangeOf(changedNames));
            }
        }

        return RestoredChanges.FindNamesForReaders(element, before).ToArray();
    }

    /// <inheritdoc/>
    public void ApplyReferencesToElementsReadingRestored(IReadOnlyDictionary<ElementSave, IReadOnlyCollection<string>> changed, IReadOnlyCollection<ElementSave> restored)
    {
        foreach ((ElementSave element, IReadOnlyCollection<string> changedNames) in changed)
        {
            ApplyReferencesToElement(element, trySave: true, isFullCommit: true, restored, changedNames);
        }
    }

    private static void KeepHeldValue(StateSave state, StateSave? held, StateSave? otherSide, string variableName)
    {
        // The action changed this variable itself (it was typed, reset on purpose, or written by the cascade of
        // a row it added): take the snapshot's value, as typing the old value would.
        if (otherSide != null && !HoldsSameValue(state, otherSide, variableName))
        {
            return;
        }

        VariableSave? was = held?.Variables.FirstOrDefault(item => item.Name == variableName);
        VariableSave? now = state.Variables.FirstOrDefault(item => item.Name == variableName);
        if (was == null)
        {
            if (now != null)
            {
                state.Variables.Remove(now);
            }
            return;
        }

        if (now == null)
        {
            now = new VariableSave { Name = was.Name, Type = was.Type };
            state.Variables.Add(now);
        }
        now.Value = was.Value;
        now.SetsValue = was.SetsValue;
    }

    private static bool HoldsSameValue(StateSave first, StateSave second, string variableName)
    {
        VariableSave? a = first.Variables.FirstOrDefault(item => item.Name == variableName);
        VariableSave? b = second.Variables.FirstOrDefault(item => item.Name == variableName);
        return a == null || b == null ? a == b : VariableReferenceCascade.IsSameValue(a.Value, b.Value);
    }

    /// <inheritdoc/>
    public StoredValueChange[] ReapplyToolOnlyReferences(BehaviorSave behavior, BehaviorSave? previous, bool trySave)
    {
        return previous == null
            ? ReapplyToolOnlyReferences(Array.Empty<ElementSave>(), new[] { behavior }, _ => null, trySave)
            : ReapplyToolOnlyReferences(new Dictionary<ElementSave, ElementSave>(),
                new Dictionary<BehaviorSave, BehaviorSave> { [behavior] = previous }, trySave);
    }

    /// <inheritdoc/>
    public StoredValueChange[] ReapplyToolOnlyReferences(IReadOnlyDictionary<ElementSave, ElementSave> previousElements,
        IReadOnlyDictionary<BehaviorSave, BehaviorSave> previousBehaviors, bool trySave) =>
        ReapplyToolOnlyReferences(previousElements.Keys, previousBehaviors.Keys,
            project => new ProjectBeforeReload(project, previousElements, previousBehaviors), trySave);

    /// <summary>
    /// Re-applies the tool-only references to each reloaded element, each element that inherits from one, each component
    /// implementing a reloaded behavior and every element with an instance of one of those, which is where
    /// <see cref="BehaviorToolOnlyReferencesApplier.Apply"/> materializes a component's references. First, the variables a
    /// component's removed references wrote are removed from it and from those instances. Elements whose stored values
    /// changed are saved and their readers updated. A value the lines did not write stays
    /// (<see cref="StoredValuesToKeep"/>), unless there is no project before the reload to tell.
    /// </summary>
    private StoredValueChange[] ReapplyToolOnlyReferences(IEnumerable<ElementSave> reloadedElements, IEnumerable<BehaviorSave> reloadedBehaviors,
        Func<GumProjectSave, ProjectBeforeReload?> getProjectBefore, bool trySave)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        if (project == null)
        {
            return Array.Empty<StoredValueChange>();
        }
        // Each element looks up its bases and instance types several times.
        ObjectFinder.Self.EnableCache();
        try
        {
            return ReapplyToolOnlyReferencesWithCache(project, reloadedElements, reloadedBehaviors, getProjectBefore(project), trySave);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    private StoredValueChange[] ReapplyToolOnlyReferencesWithCache(GumProjectSave project, IEnumerable<ElementSave> reloadedElements,
        IEnumerable<BehaviorSave> reloadedBehaviors, ProjectBeforeReload? projectBefore, bool trySave)
    {
        HashSet<ElementSave> reloaded = new HashSet<ElementSave>(reloadedElements);
        // A standard element holds no Forms value, and most components inherit from one.
        bool InheritsFromReloaded(ElementSave element) =>
            ObjectFinder.Self.GetBaseElements(element).Any(item => item is not StandardElementSave && reloaded.Contains(item));
        HashSet<ElementSave> affected = new HashSet<ElementSave>(reloaded);
        if (reloaded.Any(item => item is not StandardElementSave))
        {
            affected.UnionWith(project.Components.Where(InheritsFromReloaded));
            affected.UnionWith(project.Screens.Where(InheritsFromReloaded));
        }
        HashSet<string> behaviorNames = reloadedBehaviors.Select(behavior => behavior.Name).ToHashSet();
        // For each component whose lines may have changed, the names no line of it writes any more.
        Dictionary<ComponentSave, ISet<string>> staleNames = new Dictionary<ComponentSave, ISet<string>>();
        foreach (ComponentSave component in project.Components)
        {
            if (affected.Contains(component) ||
                (behaviorNames.Count > 0 && FormsBehaviorChain.GetBehaviors(component).Any(item => behaviorNames.Contains(item.Name))))
            {
                ISet<string> removed = projectBefore?.GetDrivenVariableNames(component) ?? new HashSet<string>();
                removed.ExceptWith(BehaviorToolOnlyReferencesApplier.GetDrivenVariableNames(component));
                staleNames[component] = removed;
            }
        }
        affected.UnionWith(staleNames.Keys);
        if (staleNames.Count > 0)
        {
            foreach (ElementSave container in project.Components.Cast<ElementSave>().Concat(project.Screens))
            {
                if (container.Instances.Any(instance => ObjectFinder.Self.GetElementSave(instance) is ComponentSave baseComponent && staleNames.ContainsKey(baseComponent)))
                {
                    affected.Add(container);
                }
            }
        }

        List<StoredValueChange> changes = new List<StoredValueChange>();
        List<ElementSave> changedElements = new List<ElementSave>();
        // A value an element inherits is not stored again, so what it inherits has to be up to date first.
        foreach (ElementSave element in ElementOrder.SourcesFirst(affected))
        {
            StateSave? state = element.DefaultState;
            if (state == null)
            {
                continue;
            }

            Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
            StoredValuesToKeep? storedValues = projectBefore == null ? null : StoredValuesToKeep.AfterReload(projectBefore, element);
            RemoveStaleValues(element, state, staleNames, storedValues);
            BehaviorToolOnlyReferencesApplier.Apply(element, state, skipsInherited: true, storedValues);

            int countBefore = changes.Count;
            foreach (VariableSave variable in state.Variables)
            {
                if (!before.TryGetValue(variable.Name, out object? oldValue) || !Equals(oldValue, variable.Value))
                {
                    changes.Add(new StoredValueChange(element, null, state.Name, variable.Name, variable.Type, variable.Value));
                }
            }
            // A reference that now resolves to a resting value removes the value an instance held.
            foreach (string removed in before.Keys.Where(name => state.Variables.All(variable => variable.Name != name)))
            {
                changes.Add(new StoredValueChange(element, null, state.Name, removed, null, null));
            }
            if (changes.Count > countBefore)
            {
                changedElements.Add(element);
            }
        }

        foreach (ElementSave element in changedElements)
        {
            changes.AddRange(ApplyReferencesToElement(element, trySave));
            if (trySave)
            {
                _fileCommands.TryAutoSaveElement(element);
            }
        }

        return changes.ToArray();
    }

    /// <summary>
    /// Removes from <paramref name="state"/> the values a removed reference wrote: the component's own variable
    /// when <paramref name="element"/> is the component, and <c>Instance.Variable</c> for each of its instances.
    /// </summary>
    private static void RemoveStaleValues(ElementSave element, StateSave state, Dictionary<ComponentSave, ISet<string>> staleNames,
        StoredValuesToKeep? storedValues)
    {
        bool IsStale(VariableSave variable) => storedValues == null || storedValues.IsWrittenByLine(variable.Name, variable.Value);
        if (element is ComponentSave self && staleNames.TryGetValue(self, out ISet<string>? own))
        {
            state.Variables.RemoveAll(variable => own.Contains(variable.Name) && IsStale(variable));
        }
        foreach (InstanceSave instance in element.Instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is ComponentSave baseComponent &&
                staleNames.TryGetValue(baseComponent, out ISet<string>? names) && names.Count > 0)
            {
                state.Variables.RemoveAll(variable => names.Any(name => variable.Name == instance.Name + "." + name) && IsStale(variable));
            }
        }
    }

    /// <inheritdoc/>
    public StoredValueChange[] ApplyReferencesToElement(ElementSave element, bool trySave, bool isFullCommit = true) =>
        ApplyReferencesToElement(element, trySave, isFullCommit, restored: null, changedNames: null);

    private StoredValueChange[] ApplyReferencesToElement(ElementSave element, bool trySave, bool isFullCommit,
        IReadOnlyCollection<ElementSave>? restored, IReadOnlyCollection<string>? changedNames)
    {
        using OffCanvasElements offCanvas = new OffCanvasElements(_wireframeObjectManager.BuildOffCanvas);
        ReferenceCascadeResult result = _cascade.ApplyToElementsReading(element, _wireframeObjectManager.GetRepresentation, isFullCommit,
            restored, changedNames, isFullCommit ? offCanvas.GetRoot : null, IncludeInUndo);
        ScanCount += result.ElementsScanned;

        if (trySave)
        {
            foreach (var elementToSave in result.ChangedElements)
            {
                _fileCommands.TryAutoSaveElement(elementToSave);
            }
        }

        return result.Changes;
    }

    public void ReactIfChangedMemberIsVariableReference(InstanceSave? instance, StateSave stateSave, string changedMember, object? oldValue)
    {
        ///////////////////// Early Out/////////////////////////////////////
        if (changedMember != "VariableReferences") return;

        var changedMemberWithPrefix = changedMember;
        if (instance != null)
        {
            changedMemberWithPrefix = instance.Name + "." + changedMember;
        }

        var newValueList = stateSave.GetVariableListSave(changedMemberWithPrefix);
        var newValueAsList = newValueList?.ValueAsIList as List<string>;

        ///////////////////End Early Out/////////////////////////////////////

        List<string>? storedLines = (oldValue as IEnumerable<object>)?.OfType<string>().ToList();
        bool didChange = ModifyLines(oldValue, newValueAsList, stateSave.ParentContainer, instance, storedLines);

        // A newly typed row that sets another instance's variable or a unit of the other axis is refused; a stored one stays.
        if (newValueList != null && newValueAsList != null && stateSave.ParentContainer is { } parentElement)
        {
            List<(string, GeneralResponse)> failures = _validator.GetNewRowFailures(
                parentElement, instance, newValueAsList, storedLines);
            if (failures.Count > 0)
            {
                CommentFailures(newValueList, failures);
                _dispatcher.Post(() => ShowFailureMessage(failures));
                didChange = true;
            }
        }

        if (didChange)
        {
            using (ToolLog.Begin("RefreshVariables(force) after line expansion"))
            {
                _guiCommands.RefreshVariables(force: true);
            }
        }
    }

    #endregion

    #region Line Assignment Expansion / Modifications

    bool ModifyLines(object? oldValue, List<string>? newValueAsList, ElementSave? element, InstanceSave? owner, List<string>? storedLines)
    {
        var oldValueAsList = oldValue as List<string>;


        if (newValueAsList != null)
        {
            _validator.NormalizeLines(newValueAsList, element, owner, storedLines);
        }

        var didChange = false;
        if (oldValueAsList == null || newValueAsList == null)
        {
            // Changed unless both are null.
            didChange = oldValueAsList != newValueAsList;
        }
        else if (oldValueAsList.Count != newValueAsList.Count)
        {
            didChange = true;
        }
        else
        {
            // not null, same items, so let's loop
            for (int i = 0; i < oldValueAsList.Count; i++)
            {
                if (oldValueAsList[i] != newValueAsList[i])
                {
                    didChange = true;
                    break;
                }
            }
        }

        return didChange;
    }

    #endregion
}
