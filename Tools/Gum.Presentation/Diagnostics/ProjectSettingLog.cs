using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Gum.DataTypes;

namespace Gum.Diagnostics;

/// <summary>
/// Writes a <c>project.setting</c> line to <see cref="ToolLog"/> for each project or font setting that changes,
/// with its old and new value, and for one that is shown in the Settings window but did not reach the project. Also
/// writes a <c>project.open</c> line for each project that opens.
/// </summary>
public static class ProjectSettingLog
{
    private const string Stage = "project.setting";

    // Read only once the log is on, so a Release build never builds it.
    private static readonly Lazy<PropertyInfo[]> _settings = new Lazy<PropertyInfo[]>(() => typeof(GumProjectSave)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.CanRead && property.CanWrite && IsSetting(property.PropertyType)
            // Older names for a part of LocalizationFiles and FontRangeEntries.
            && property.Name is not (nameof(GumProjectSave.LocalizationFile) or nameof(GumProjectSave.FontRanges)))
        .ToArray());

    /// <summary>The project's settings as text, to pass to <see cref="WriteChanges"/>; null when the log is off.</summary>
    public static Dictionary<string, string>? Read(GumProjectSave? project) =>
        ToolLog.IsEnabled && project != null
            ? _settings.Value.ToDictionary(property => property.Name, property => Format(property.GetValue(project)))
            : null;

    /// <summary>Writes one line for each setting of <paramref name="project"/> that differs from <paramref name="before"/>.</summary>
    /// <returns>Whether any did.</returns>
    public static bool WriteChanges(Dictionary<string, string>? before, GumProjectSave? project)
    {
        Dictionary<string, string>? after = before == null ? null : Read(project);
        if (before == null || after == null)
        {
            return false;
        }

        bool changed = false;
        foreach ((string name, string value) in after)
        {
            if (before[name] != value)
            {
                ToolLog.Write(Stage, detail: $"{name}: {before[name]} -> {value} in {FileOf(project)}");
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>
    /// Writes a line when <paramref name="viewModel"/> shows a value for <paramref name="propertyName"/> that
    /// <paramref name="project"/> does not have. A value it shares with the project writes nothing.
    /// </summary>
    public static void WriteIfNotApplied(object viewModel, string? propertyName, GumProjectSave? project, string reason)
    {
        if (!ToolLog.IsEnabled || propertyName == null || project == null)
        {
            return;
        }

        // Some view model properties leave out a part of the project's name.
        string[] names = { propertyName, "Default" + propertyName, "Current" + propertyName, propertyName + "InGum" };
        PropertyInfo? setting = _settings.Value.FirstOrDefault(property => names.Contains(property.Name));
        PropertyInfo? shown = viewModel.GetType().GetProperty(propertyName);
        if (setting == null || shown == null)
        {
            return;
        }

        string shownValue = Format(shown.GetValue(viewModel));
        string projectValue = Format(setting.GetValue(project));
        if (shownValue != projectValue)
        {
            ToolLog.Write(Stage, detail: $"{setting.Name}: NOT APPLIED, shown as {shownValue} but {FileOf(project)} has {projectValue} ({reason})");
        }
    }

    /// <summary>Writes the <c>project.open</c> line: the project, and whether its zoomed canvas text is made sharp.</summary>
    public static void WriteOpened(GumProjectSave project)
    {
        if (ToolLog.IsEnabled)
        {
            string? whyNot = WhyZoomedTextIsNotSharp(project);
            ToolLog.Write("project.open", detail: $"{FileOf(project)}: "
                + (whyNot == null ? "zoomed text is made sharp" : "zoomed text is not made sharp, " + whyNot));
        }
    }

    /// <summary>Why the canvas does not make zoomed text sharp for <paramref name="project"/>, or null when it does.</summary>
    public static string? WhyZoomedTextIsNotSharp(GumProjectSave? project)
    {
        if (project == null)
        {
            return "no project is open";
        }
        if (project.AppliesFontOversampling)
        {
            return null;
        }

        string? wrongGenerator = project.FontGenerator == FontGeneratorType.KernSmith ? null
            : $"the font generator is {project.FontGenerator}, not {FontGeneratorType.KernSmith}";
        string? settingOff = project.UseFontOversampling ? null : "the project setting UseFontOversampling is off";
        return string.Join(", and ", new[] { settingOff, wrongGenerator }.Where(reason => reason != null));
    }

    private static string FileOf(GumProjectSave? project) => project?.FullFileName ?? "(a project never saved)";

    private static bool IsSetting(Type type)
    {
        Type value = Nullable.GetUnderlyingType(type) ?? type;
        return value.IsPrimitive || value.IsEnum || value == typeof(string) || value == typeof(List<string>) || value == typeof(List<FontRangeEntry>);
    }

    private static string Format(object? value) => value switch
    {
        null => "(none)",
        string text => $"\"{text}\"",
        FontRangeEntry entry => $"{entry.FontFamily ?? "(default)"}: {entry.Ranges}",
        Enum => $"\"{value}\"",
        IEnumerable items => "[" + string.Join("; ", items.Cast<object?>().Select(Format)) + "]",
        _ => value.ToString() ?? "",
    };
}
