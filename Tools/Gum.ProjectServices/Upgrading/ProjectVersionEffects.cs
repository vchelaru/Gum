using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;
using GumxVersions = Gum.DataTypes.GumProjectSave.GumxVersions;

namespace Gum.ProjectServices.Upgrading;

/// <summary>
/// The effect of every <see cref="GumxVersions"/> value on an existing project. A new version needs an entry here:
/// a check when it can change what a game shows, otherwise the reason it can't. The checks run with
/// <see cref="ObjectFinder.Self"/> on the project, at the version it is upgraded from.
/// </summary>
internal static class ProjectVersionEffects
{
    private static readonly HashSet<string> FontTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Font" };

    /// <summary>One entry for each version, by version.</summary>
    public static IReadOnlyDictionary<GumxVersions, ProjectVersionEffect> All { get; } = new Dictionary<GumxVersions, ProjectVersionEffect>
    {
        [GumxVersions.InitialVersion] = ProjectVersionEffect.ChangesNothing("it is the first version"),
        [GumxVersions.AttributeVersion] = ProjectVersionEffect.Checked(FindLinkedElements),
        [GumxVersions.ShapeVariableExpansion] = ProjectVersionEffect.Checked(FindLinkedShapeStandards),
        [GumxVersions.LocalizeTextExpansion] = ProjectVersionEffect.ChangesNothing("the added LocalizeText is on, as a Text already behaves"),
        [GumxVersions.ColorOperationExpansion] = ProjectVersionEffect.ChangesNothing("the added ColorOperation is Modulate, as Sprite and NineSlice already draw"),
        [GumxVersions.FontCachePathHash] = ProjectVersionEffect.Checked(FindFontFileTexts, codeSubject: "fonts"),
        [GumxVersions.ShaderParametersExpansion] = ProjectVersionEffect.ChangesNothing("the added shader parameters and border scales start unset"),
        [GumxVersions.RaiseChildrenEventsExpansion] = ProjectVersionEffect.ChangesNothing("the added RaiseChildrenEventsOutsideOfBounds is off, as events already behave"),
        [GumxVersions.BbCodeTextEffects] = ProjectVersionEffect.Checked(FindEffectTags, codeSubject: "text"),
        [GumxVersions.PolygonFillExpansion] = ProjectVersionEffect.ChangesNothing("the added Polygon fill is off and LetterSpacing is 0"),
        [GumxVersions.ExplicitAnimationFileReferences] = ProjectVersionEffect.Checked(FindChangedAnimationFiles),
        [GumxVersions.DesignTokens] = ProjectVersionEffect.Checked(FindChangedTokenValues),
    };

    #region Linked files

    private static IEnumerable<ProjectUpgradeWarning> FindLinkedElements(GumProjectSave project)
    {
        List<string> linked = GetLinkedReferences(project).Select(reference => $"{reference.Name} ({reference.Link})").ToList();
        if (linked.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These files belong to another project, which this upgrade does not change. Upgrade that project too", linked);
        }
    }

    private static IEnumerable<ProjectUpgradeWarning> FindLinkedShapeStandards(GumProjectSave project)
    {
        List<string> linked = project.StandardElementReferences
            .Where(IsLinked)
            .Select(reference => reference.Name)
            .Where(name => name is "Circle" or "Rectangle")
            .ToList();
        if (linked.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These shapes belong to another project, so their outline may change " +
                "until that project is upgraded too", linked);
        }
    }

    private static IEnumerable<ElementReference> GetLinkedReferences(GumProjectSave project) =>
        project.ScreenReferences.Concat(project.ComponentReferences).Concat(project.StandardElementReferences).Where(IsLinked);

    private static bool IsLinked(ElementReference reference) => !string.IsNullOrWhiteSpace(reference.Link);

    #endregion

    #region Font files

    private static IEnumerable<ProjectUpgradeWarning> FindFontFileTexts(GumProjectSave project)
    {
        List<string> names = GetStrings(project)
            .Where(item => BmfcSave.IsFontFilePath(item.Value) || HasFontFileTag(item.Value))
            .Select(item => item.Owner)
            .ToList();
        if (names.Count == 0)
        {
            // A font reached only through a translation or a variable reference.
            FontReferenceCollector collector = new FontReferenceCollector(instance => ObjectFinder.Self.GetElementSave(instance))
            {
                TranslationsOf = ProjectTranslations.CreateLookup(project)
            };
            names = project.AllElements
                .Where(element => collector.Collect(project, new[] { element }).Values.Any(font => !string.IsNullOrEmpty(font.FontFile)))
                .Select(element => element.Name)
                .ToList();
        }
        if (names.Count > 0)
        {
            yield return new ProjectUpgradeWarning("The generated files of fonts loaded from a font file get new names. Copy the new files in FontCache to your game, " +
                "or these texts fall back to the default font", names);
        }
    }

    private static bool HasFontFileTag(string text) =>
        text.Contains('[') && BbCodeParser.Parse(text, FontTags).Any(tag => BmfcSave.IsFontFilePath(tag.Open.Argument));

    #endregion

    #region Text effect tags

    private static IEnumerable<ProjectUpgradeWarning> FindEffectTags(GumProjectSave project)
    {
        SortedSet<string> tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> texts = GetStrings(project).Where(item => AddEffectTags(item.Value, tags)).Select(item => item.Owner).ToList();
        if (texts.Count > 0)
        {
            yield return new ProjectUpgradeWarning($"These texts use {JoinTags(tags)}, which will start animating", texts);
        }

        if (project.LocalizationFiles.Count == 0 || string.IsNullOrEmpty(project.FullFileName))
        {
            yield break;
        }
        LocalizationEntryCollector localization = new LocalizationEntryCollector();
        bool isReadable = localization.TryLoad(project);
        tags.Clear();
        List<string> keys = localization.Entries
            .Where(entry => entry.Value.Prepend(entry.Key).Count(text => AddEffectTags(text, tags)) > 0)
            .Select(entry => entry.Key)
            .ToList();
        if (keys.Count > 0)
        {
            yield return new ProjectUpgradeWarning($"These entries in the localization files use {JoinTags(tags)}, which will start animating", keys);
        }
        if (!isReadable)
        {
            yield return new ProjectUpgradeWarning($"Gum could not read every localization file. Text in them that uses {JoinTags(BbCodeTextEffect.EffectTagNames)} will start animating.");
        }
    }

    private static bool AddEffectTags(string? text, ISet<string> tags)
    {
        if (text == null || !text.Contains('['))
        {
            return false;
        }
        List<FoundTag> found = BbCodeParser.Parse(text, BbCodeTextEffect.EffectTagSet);
        foreach (FoundTag tag in found)
        {
            tags.Add(BbCodeTextEffect.EffectTagNames.First(name => string.Equals(name, tag.Name, StringComparison.OrdinalIgnoreCase)));
        }
        return found.Count > 0;
    }

    private static string JoinTags(IEnumerable<string> tags) => string.Join(", ", tags.Select(tag => $"[{tag}]"));

    #endregion

    #region Animation files

    private static IEnumerable<ProjectUpgradeWarning> FindChangedAnimationFiles(GumProjectSave project)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            yield break;
        }
        string directory = FileManager.GetDirectory(project.FullFileName);
        Dictionary<string, string> filesByElementName = FindAnimationFilesByName(directory);
        HashSet<string> linkedElements = GetLinkedReferences(project).Select(reference => reference.Subfolder + "/" + reference.Name).ToHashSet();

        List<string> stopping = new List<string>();
        List<string> changing = new List<string>();
        List<string> linked = new List<string>();
        foreach (ElementSave element in project.AllElements)
        {
            string? newFile = ElementAnimationFiles.FindSidecarToList(element, project);
            filesByElementName.TryGetValue(element.Name.Replace('\\', '/'), out string? oldFile);
            if (newFile != null && linkedElements.Contains(element.Subfolder + "/" + element.Name))
            {
                linked.Add(element.Name);
            }
            else if (oldFile != null && newFile == null)
            {
                stopping.Add($"{element.Name} ({oldFile})");
            }
            else if (oldFile != null && newFile != null && !string.Equals(oldFile, newFile, StringComparison.OrdinalIgnoreCase)
                && !HasSameAnimations(Path.Combine(directory, oldFile), Path.Combine(directory, newFile)))
            {
                changing.Add($"{element.Name} ({newFile} instead of {oldFile})");
            }
        }

        if (stopping.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These animations stop playing, because their file is not in the same folder as the element's file", stopping);
        }
        if (changing.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These elements will play a different animation file", changing);
        }
        if (linked.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These elements belong to another project, so their animations stop playing until that project is upgraded too", linked);
        }
    }

    // The file each element name plays below version 11: the first one the runtime's search by name finds.
    private static Dictionary<string, string> FindAnimationFilesByName(string directory)
    {
        Dictionary<string, string> files = new Dictionary<string, string>();
        LooseFileGumFileProvider provider = new LooseFileGumFileProvider(directory);
        foreach (bool isJsonFormat in new[] { false, true })
        {
            foreach (string path in provider.EnumerateFiles("*" + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat)))
            {
                files.TryAdd(GumAnimationLoader.ElementNameFromPath(path), path.Replace('\\', '/'));
            }
        }
        return files;
    }

    private static bool HasSameAnimations(string firstPath, string secondPath)
    {
        try
        {
            return Serialize(firstPath) == Serialize(secondPath);
        }
        catch (Exception)
        {
            // A file that cannot be read cannot be shown to be the same.
            return false;
        }

        static string Serialize(string path)
        {
            ElementAnimationsSave animations = ElementAnimationsSave.Load(path);
            animations.ElementName = "";
            return GumAnimationJsonFileSerializer.SerializeElementAnimations(animations);
        }
    }

    #endregion

    #region Design tokens

    private static IEnumerable<ProjectUpgradeWarning> FindChangedTokenValues(GumProjectSave project)
    {
        if (project.DesignTokenFiles.Count == 0)
        {
            yield break;
        }

        List<string> changing = DesignTokenReapplier.FindElementsWithTokenRows(project)
            .SelectMany(element => element.AllStates.SelectMany(state => FindChangedVariables(project, element, state)))
            .ToList();
        if (changing.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These variables read a design token and will take its value", changing);
        }

        List<string> texts = GetStrings(project)
            .Where(item => item.Value.Contains('[') && DesignTokenReferences.IsTokenReference(item.Value))
            .Select(item => item.Owner)
            .ToList();
        if (texts.Count > 0)
        {
            yield return new ProjectUpgradeWarning("These texts have a design token in a tag, which will start applying", texts);
        }
    }

    // Applies the state's rows at the old and the new version and compares. The state is put back each time.
    private static List<string> FindChangedVariables(GumProjectSave project, ElementSave element, StateSave state)
    {
        Dictionary<string, object?> before = ApplyAndRestore(element, state);
        Dictionary<string, object?> after;
        int oldVersion = project.Version;
        project.Version = (int)GumxVersions.DesignTokens;
        try
        {
            DesignTokenResolution.Invalidate();
            after = ApplyAndRestore(element, state);
        }
        finally
        {
            project.Version = oldVersion;
            DesignTokenResolution.Invalidate();
        }
        return after
            .Where(pair => !before.TryGetValue(pair.Key, out object? old) || !Equals(old, pair.Value))
            .Select(pair => $"{element.Name}.{pair.Key}{DescribeState(element, state)}")
            .ToList();
    }

    private static Dictionary<string, object?> ApplyAndRestore(ElementSave element, StateSave state)
    {
        List<(VariableSave Variable, object? Value, bool SetsValue)> original =
            state.Variables.Select(variable => (variable, variable.Value, variable.SetsValue)).ToList();
        // A row that cannot apply is reported by the real apply, not by this read.
        ElementSaveExtensions.QuietReadDepth++;
        try
        {
            element.ApplyVariableReferences(state, notifyChanges: false);
            Dictionary<string, object?> values = new Dictionary<string, object?>();
            foreach (VariableSave variable in state.Variables.Where(variable => variable.SetsValue))
            {
                values[variable.Name] = variable.Value;
            }
            return values;
        }
        finally
        {
            ElementSaveExtensions.QuietReadDepth--;
            state.Variables.Clear();
            foreach ((VariableSave variable, object? value, bool setsValue) in original)
            {
                variable.Value = value;
                variable.SetsValue = setsValue;
                state.Variables.Add(variable);
            }
        }
    }

    #endregion

    #region Shared

    // Every string a state sets or a variable reference line holds, with the element or instance it belongs to.
    private static IEnumerable<(string Owner, string Value)> GetStrings(GumProjectSave project)
    {
        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableSave variable in state.Variables)
                {
                    if (variable.Value is string { Length: > 0 } text)
                    {
                        yield return (DescribeOwner(element, state, variable.SourceObject), text);
                    }
                }
                foreach (VariableListSave list in state.VariableLists)
                {
                    foreach (string line in (list.ValueAsIList ?? Array.Empty<object>()).OfType<string>())
                    {
                        yield return (DescribeOwner(element, state, list.SourceObject), line);
                    }
                }
            }
        }
    }

    private static string DescribeOwner(ElementSave element, StateSave state, string? instanceName) =>
        (string.IsNullOrEmpty(instanceName) ? element.Name : $"{element.Name}.{instanceName}") + DescribeState(element, state);

    private static string DescribeState(ElementSave element, StateSave state) =>
        state == element.DefaultState ? "" : $" (state {state.Name})";

    #endregion
}
