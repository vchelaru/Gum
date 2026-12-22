using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Localization;
using ToolsUtilities;

namespace Gum.ProjectServices.Upgrading;

/// <summary>Reads every entry of a project's localization files, in every language, instead of looking up one key.</summary>
internal sealed class LocalizationEntryCollector : ILocalizationService
{
    /// <summary>Each string ID with its text in every language.</summary>
    public Dictionary<string, string[]> Entries { get; } = new Dictionary<string, string[]>();

    /// <summary>Fills <see cref="Entries"/>. Returns false when a file was missing, skipped or could not be parsed.</summary>
    public bool TryLoad(GumProjectSave project)
    {
        bool isComplete = true;
        try
        {
            ProjectLocalizationLoader.Load(project, FileManager.GetDirectory(project.FullFileName!), this,
                new ProjectLocalizationLoadOptions { OnSkipped = _ => isComplete = false });
        }
        catch (Exception)
        {
            return false;
        }
        return isComplete;
    }

    /// <inheritdoc/>
    public int CurrentLanguage { get; set; }

    /// <inheritdoc/>
    public IReadOnlyList<string> Languages => Array.Empty<string>();

    /// <inheritdoc/>
    public event Action? CurrentLanguageChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    public void AddDatabase(Dictionary<string, string[]> entryDictionary, List<string> headerList)
    {
        foreach (KeyValuePair<string, string[]> entry in entryDictionary)
        {
            Entries[entry.Key] = entry.Value;
        }
    }

    /// <inheritdoc/>
    public void Clear() => Entries.Clear();

    /// <inheritdoc/>
    public string Translate(string stringId) => stringId;
}
