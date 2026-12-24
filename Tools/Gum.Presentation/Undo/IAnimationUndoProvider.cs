using Gum.DataTypes;
using Gum.StateAnimation.SaveClasses;

namespace Gum.Undo;

/// <summary>
/// Headless seam that lets <see cref="ElementUndoStrategy"/> capture and restore an element's
/// animations without knowing how they are stored (the <c>.ganx</c> sidecar) or rendered (the WPF
/// Animations tab). Implemented by the animation plugin and injected into the strategy via DI.
/// Animations are folded into the element's undo snapshot so element edits and animation edits
/// share one atomic timeline — required because animation keyframes reference element states by
/// name and would otherwise desync from a rename/delete. See #3406 (PR 2 of 2 toward #3399).
/// </summary>
public interface IAnimationUndoProvider
{
    /// <summary>
    /// Returns the element's animations as last recorded for undo when its Animations tab is loaded,
    /// which leaves out an edit still being made, otherwise the deserialized <c>.ganx</c>. Returns null
    /// when the element has no animations (so a null-vs-null diff compares equal and records nothing).
    /// </summary>
    ElementAnimationsSave? GetCurrentAnimations(ElementSave element);

    /// <summary>
    /// Writes <paramref name="animations"/> back as the element's animations (persisting the
    /// <c>.ganx</c> and repainting the tab). An empty <see cref="ElementAnimationsSave"/> restores
    /// the element to having no animations. Returns false, with nothing changed, when the file cannot be written.
    /// </summary>
    bool ApplyAnimations(ElementSave element, ElementAnimationsSave animations);

    /// <summary>
    /// Reads the element's animation file again if it changed on disk and the tool has not noticed yet, and tells undo
    /// through <see cref="IUndoManager.HandleAnimationsChangedOnDisk"/>.
    /// </summary>
    void ReadAnimationsChangedOnDisk(ElementSave element);

    /// <summary>Whether the element has an animation file that cannot be read, which is not the same as no animations.</summary>
    bool IsAnimationFileUnreadable(ElementSave element);

    /// <summary>
    /// Removes the keyframes of <paramref name="element"/> that play an animation of the instance
    /// named <paramref name="instanceName"/>, and saves. Called by Create Component for instances that
    /// moved out of the element. The caller holds an undo lock, so the change joins that record.
    /// </summary>
    void RemoveKeyframesPlaying(ElementSave element, string instanceName);

    /// <summary>
    /// Whether <paramref name="element"/>'s animation can be renamed to <paramref name="toName"/> now,
    /// which fails when a different animation of the element already uses that name. Tells the user
    /// why when it can't; the caller then leaves everything as it is.
    /// </summary>
    bool CanRenameAnimation(ElementSave element, string toName);

    /// <summary>
    /// Re-points the keyframes of the other elements that play <paramref name="element"/>'s animation
    /// <paramref name="fromName"/> to <paramref name="toName"/>, for the references that exist now.
    /// Used to undo and redo an animation rename.
    /// </summary>
    void RenameAnimationReferences(ElementSave element, string fromName, string toName);
}

/// <summary>
/// Lets the animation plugin register itself as the active <see cref="IAnimationUndoProvider"/> at
/// plugin StartUp — after <see cref="UndoManager"/> (and its <see cref="ElementUndoStrategy"/>) have
/// already been constructed by DI. The registrar and the provider resolve to the same late-bound
/// relay singleton (see <c>AnimationUndoProviderRelay</c>).
/// </summary>
public interface IAnimationUndoProviderRegistrar
{
    void Register(IAnimationUndoProvider provider);
}
