using Gum.DataTypes;

namespace Gum.Logic;

/// <summary>
/// Narrow headless port <see cref="CopyPasteLogic"/> uses to create new screens/components when
/// pasting or promoting an instance into a component, so the copy/paste logic no longer needs to
/// depend on the concrete, WinForms-entangled <c>ProjectCommands</c> — whose wider surface covers
/// the whole project mutation API — for these three calls (ADR-0005 Phase 3). The live
/// implementation is <c>ProjectCommands</c>, bridged via DI to the same singleton.
/// </summary>
public interface ICopyPasteProjectCommands
{
    /// <summary>Adds the screen as one undo step (History text <c>Add screen: Name</c>) and saves it.</summary>
    void AddScreen(ScreenSave screenSave);

    /// <summary>Adds the component as one undo step (History text <c>Add component: Name</c>), saves and selects it.</summary>
    void AddComponent(ComponentSave componentSave);

    /// <summary>
    /// Adds <paramref name="copy"/>, a copy of <paramref name="source"/>, as one undo step whose History text starts with
    /// <paramref name="historyVerb"/> (<c>Duplicate</c>, <c>Paste</c>). Plugins hear ElementDuplicate before the add,
    /// so they write the copy's sidecar files first.
    /// </summary>
    void AddCopy(ElementSave source, ElementSave copy, string historyVerb);

    void PrepareNewComponentSave(ComponentSave componentSave, string componentName, string baseType = "Container");
}
