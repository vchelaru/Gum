using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

public interface ISetVariableLogic
{
    bool AttemptToPersistPositionsOnUnitChanges { get; set; }

    /// <summary>
    /// True while the change to react to is a Make Default. A Texture Address that becomes Custom then stores no
    /// coordinates, so the inherited crop shows.
    /// </summary>
    bool IsMakingDefault { get; set; }

    GeneralResponse PropertyValueChanged(string unqualifiedMemberName, object? oldValue,
        InstanceSave? instance, StateSave? stateContainingVariable, bool refresh = true, bool recordUndo = true,
        bool trySave = true, bool isFullCommit = true);

    GeneralResponse ReactToPropertyValueChanged(string unqualifiedMember, object? oldValue, IInstanceContainer? instanceContainer,
        InstanceSave? instance, StateSave? currentState, bool refresh, bool recordUndo = true, bool trySave = true, bool isFullCommit = true);

    /// <summary>
    /// Reacts to an edit that wrote into a state directly, such as a canvas drag or an arrow-key nudge: runs the reaction of
    /// a typed edit for each variable of <paramref name="state"/> that differs from <paramref name="before"/>, one that is no
    /// longer stored included, and applies the lines that read them once. Saves <paramref name="element"/> and every element
    /// that follows it. The caller holds the undo lock and the save batch.
    /// </summary>
    void ReactToChangedVariables(ElementSave element, StateSave state, StateSave before, bool refresh);

    /// <summary>
    /// Performs the structural refresh a committed change to <paramref name="unqualifiedMember"/>
    /// needs (tree view and/or Variables grid rebuild), or nothing when the change only affects a
    /// value. Called once per edit by the set path, and once per element or behavior a multi-select edit changed.
    /// </summary>
    void RefreshInResponseToVariableChange(string unqualifiedMember, IInstanceContainer container, InstanceSave? instance);

    /// <summary>
    /// Sets a pre-made copy decision for the current batch of file drops. When non-null,
    /// the "copy or reference?" dialog is suppressed and this value is used instead.
    /// Pass null to clear the batch decision and restore per-file dialog prompts.
    /// </summary>
    void SetBatchFileCopyDecision(bool? shouldCopy);

    /// <summary>
    /// Opens the edit of several instances: until it is disposed, the user is asked what to do with a file outside
    /// the project once, and the answer holds for every instance given that file.
    /// </summary>
    IDisposable BeginFileCopyBatch();

    /// <summary>
    /// Why <paramref name="value"/> cannot be a SourceFile for <paramref name="instance"/> (or the
    /// element itself when null), or null when it can: the same check a committed SourceFile passes.
    /// </summary>
    string? GetWhySourcefileIsInvalid(string value, ElementSave parentElement, InstanceSave? instance, string changedMember);
}
