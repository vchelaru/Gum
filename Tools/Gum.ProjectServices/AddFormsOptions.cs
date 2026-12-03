namespace Gum.ProjectServices;

/// <summary>
/// Options for <see cref="IAddFormsToProjectService.AddFormsTo"/>.
/// </summary>
public class AddFormsOptions
{
    /// <summary>
    /// Merge only the Forms template's behaviors: no components, standards, fonts or sprite sheet.
    /// </summary>
    public bool BehaviorsOnly { get; set; }

    /// <summary>
    /// Replace each behavior the project already has under a template behavior's name with the
    /// template's version, when the two differ. Behaviors the template does not have, and behaviors
    /// linked through SourcePath, are never touched.
    /// </summary>
    public bool OverwriteBehaviors { get; set; }
}
