using Gum.DataTypes;

namespace Gum.ProjectServices;

/// <summary>
/// Says that a project's <see cref="GumProjectSave.UseFontOversampling"/> does nothing.
/// </summary>
public static class FontOversamplingNote
{
    /// <summary>
    /// Why the setting has no effect in <paramref name="project"/>, or null when it is off or applies.
    /// </summary>
    public static string? Get(GumProjectSave project) => project.UseFontOversampling && !project.AppliesFontOversampling
        ? $"UseFontOversampling has no effect while FontGenerator is {project.FontGenerator}, in a game or in a picture. Set FontGenerator to KernSmith."
        : null;
}
