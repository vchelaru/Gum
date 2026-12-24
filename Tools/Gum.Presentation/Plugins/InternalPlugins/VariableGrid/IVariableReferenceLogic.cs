using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Undo;
using System;
using System.Collections.Generic;
using Gum.DataTypes.Variables;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>Handles variable reference parsing, validation, and assignment reactions.</summary>
public interface IVariableReferenceLogic
{
    AssignmentExpressionSyntax? GetAssignmentSyntax(string item);

    /// <param name="oldValue">The edited member's value before the edit. For a <c>VariableReferences</c> list, its rows
    /// before the edit: a removed row whose target is on an instance inside a component instance also has the value it
    /// wrote removed.</param>
    void DoVariableReferenceReaction(ElementSave parentElement, InstanceSave? leftSideInstance, string unqualifiedMember,
        StateSave stateSave, string qualifiedName, bool trySave, bool isFullCommit = true, object? oldValue = null);

    /// <summary>
    /// Re-evaluates every variable reference in other elements that reads <paramref name="element"/>,
    /// so their stored values follow it, and optionally auto-saves the elements that hold them.
    /// </summary>
    /// <returns>The values that changed, so a caller can refresh what shows them and keep undo snapshots current;
    /// empty when nothing changed.</returns>
    StoredValueChange[] ApplyReferencesToElement(ElementSave element, bool trySave, bool isFullCommit = true);

    /// <summary>
    /// After an undo or redo restored <paramref name="element"/>, does what typing the restored values would
    /// have done: the rows that read a variable the restore changed (and rows it added) are re-read in
    /// dependency order, then the cascade runs into the elements that read <paramref name="element"/>. A
    /// restored variable's own row is left alone, so a value the user typed over a stale reference stays.
    /// </summary>
    /// <param name="element">The element after the restore.</param>
    /// <param name="before">A copy of the element taken just before the restore.</param>
    /// <param name="otherSide">The snapshot of the same action that was not applied (the redo snapshot of an
    /// undo, the undo snapshot of a redo). A fed variable the action itself did not change keeps the value it
    /// held before the restore, because a removed or null source never resets a value; one the action did
    /// change takes the restored value. Null counts as no change.</param>
    /// <param name="derivesBehaviorValues">False for an element that only followed its base in the step: the restore already
    /// brought back its behavior values, and the ones it does not store stay inherited.</param>
    /// <returns>What the restore changed, by variable name. When it is not empty, other elements can hold an old value until
    /// <see cref="ApplyReferencesToElementsReadingRestored"/> runs.</returns>
    string[] ReapplyReferences(ElementSave element, ElementSave before, ElementSave? otherSide, bool derivesBehaviorValues = true);

    /// <summary>
    /// Once an undo or redo has restored every element of its step, re-reads and saves the elements that read the ones in
    /// <paramref name="changed"/>, each with the names <see cref="ReapplyReferences"/> gave for it. The ones in <paramref name="restored"/> keep the values the step gave them. Running this
    /// between two restores would read a half-restored project.
    /// </summary>
    void ApplyReferencesToElementsReadingRestored(IReadOnlyDictionary<ElementSave, IReadOnlyCollection<string>> changed, IReadOnlyCollection<ElementSave> restored);

    /// <summary>
    /// Re-applies what depends on the place of an instance (its <c>Index</c> or parent) in <paramref name="element"/> and in
    /// the elements that inherit from it, after paste, delete, reorder, or a Parent or base type change moved instances
    /// around. Call it once the inheriting elements have the element's instances. Does nothing, and does not touch the
    /// wireframe, when nothing depends on a place.
    /// </summary>
    void ReapplySiblingDependentReferences(ElementSave element);

    /// <summary>
    /// Holds back <see cref="ReapplySiblingDependentReferences"/> until the returned scope ends, then runs it once per
    /// element, for a gesture that moves instances in steps (a drop sets the parent, then the order). End it inside the
    /// gesture's undo lock.
    /// </summary>
    IDisposable BeginSiblingBatch();

    /// <summary>
    /// After a paste, does what typing the pasted rows in their new place would have done, so the stored values are the
    /// ones the rows give there. A row whose source does not exist there stays as it is and keeps the pasted value. Call it
    /// under the paste's undo lock, once the wireframe shows the paste. Does nothing when no row depends on the paste.
    /// </summary>
    /// <param name="element">The element pasted into, or the pasted element itself.</param>
    /// <param name="states">The states that can hold pasted rows.</param>
    /// <param name="pastedInstances">The pasted instances, whose rows and the rows reading them are applied; null when the
    /// whole states were pasted.</param>
    void ApplyPastedReferences(ElementSave element, IEnumerable<StateSave> states, IReadOnlyCollection<InstanceSave>? pastedInstances = null);

    /// <summary>
    /// Re-applies the rows of <paramref name="element"/> that read a Sprite's or NineSlice's texture
    /// (<c>@Texture.Width</c>) once the wireframe shows a new <c>SourceFile</c>. Does nothing, and does
    /// not touch the wireframe, when no row reads a texture.
    /// </summary>
    void ReapplyTextureDependentReferences(ElementSave element);

    /// <summary>
    /// Lays out <paramref name="element"/> again and brings the lines that read a layout result (<c>AbsoluteWidth</c>) up to date
    /// in the state the canvas shows. Does nothing when it shows another element or the state has no such line. The caller
    /// saves the element and updates what reads it. Returns the names of the values that changed.
    /// </summary>
    string[] SettleLayoutReferences(ElementSave element);

    /// <summary>
    /// After <paramref name="behavior"/> was reloaded from disk, re-applies its tool-only references to the
    /// components that implement it and to every element holding an instance of one, the same pass an edit
    /// of those elements runs, then updates the elements whose variable references read what changed.
    /// Files reloaded together go through the other overload.
    /// </summary>
    /// <param name="behavior">The behavior as it is now loaded.</param>
    /// <param name="previous">The copy the reload replaced. A variable only its lines wrote, and no remaining line of
    /// the component writes, is removed; null when unknown.</param>
    /// <param name="trySave">True to auto-save each element whose stored values changed.</param>
    /// <returns>Every stored value that changed, in the re-applied elements and in the elements that read them
    /// (a value a reference removed is reported with a null value); empty when nothing changed.</returns>
    StoredValueChange[] ReapplyToolOnlyReferences(BehaviorSave behavior, BehaviorSave? previous, bool trySave);

    /// <summary>
    /// After a batch of element and behavior files was reloaded from disk, re-applies the tool-only references of the
    /// behaviors involved to the reloaded elements, the elements inheriting from them, the components implementing a
    /// reloaded behavior and every element holding an instance of one, because an outside edit may have changed a line, a
    /// Forms value it reads or the behaviors a component implements. A line replaces only a value it gave in the project before the whole batch.
    /// </summary>
    /// <param name="previousElements">The copy the reload replaced, by the element as it is now loaded.</param>
    /// <param name="previousBehaviors">The copy the reload replaced, by the behavior as it is now loaded.</param>
    /// <param name="trySave">True to auto-save each element whose stored values changed.</param>
    /// <returns>See <see cref="ReapplyToolOnlyReferences(BehaviorSave, BehaviorSave?, bool)"/>.</returns>
    StoredValueChange[] ReapplyToolOnlyReferences(IReadOnlyDictionary<ElementSave, ElementSave> previousElements,
        IReadOnlyDictionary<BehaviorSave, BehaviorSave> previousBehaviors, bool trySave);

    void ReactIfChangedMemberIsVariableReference(InstanceSave? instance, StateSave stateSave, string changedMember, object? oldValue);

    /// <summary>
    /// Opens a batch (a multi-select commit). While open, <see cref="DoVariableReferenceReaction"/> checks the
    /// edited value as usual but defers the state-wide work (re-applying every reference of the state, the
    /// cascade into other elements, the save) until the outermost scope is disposed, where it runs once.
    /// </summary>
    IDisposable BeginReferenceBatch();
}
