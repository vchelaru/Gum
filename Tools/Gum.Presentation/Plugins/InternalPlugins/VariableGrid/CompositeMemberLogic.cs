using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Collapses sets of sibling channel variables (declared by <see cref="ICompositeMemberRegistry"/>) into
/// single composite rows in the variable grid; color (Red/Green/Blue -&gt; one swatch) is just the first
/// registered descriptor. Invoked from <c>PropertyGridManager.CustomizeVariables</c> after the categories
/// have been built (and after exclusion has already removed irrelevant channels).
/// </summary>
public class CompositeMemberLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IExposeVariableService _exposeVariableService;
    private readonly IUndoManager _undoManager;
    private readonly IGuiCommands _guiCommands;
    private readonly ObjectFinder _objectFinder;
    private readonly ICompositeMemberRegistry _registry;
    private readonly IDialogService _dialogService;
    private readonly INameVerifier _nameVerifier;
    private readonly IClipboardService _clipboardService;
    private readonly Lazy<IDesignTokenPicker>? _designTokenPicker;
    private readonly IVariableReferenceLinkLogic? _referenceLinkLogic;

    public CompositeMemberLogic(
        ISelectedState selectedState,
        IExposeVariableService exposeVariableService,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        ObjectFinder objectFinder,
        ICompositeMemberRegistry registry,
        IDialogService dialogService,
        INameVerifier nameVerifier,
        IClipboardService clipboardService,
        Lazy<IDesignTokenPicker>? designTokenPicker = null,
        IVariableReferenceLinkLogic? referenceLinkLogic = null)
    {
        _referenceLinkLogic = referenceLinkLogic;
        _selectedState = selectedState;
        _exposeVariableService = exposeVariableService;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _objectFinder = objectFinder;
        _registry = registry;
        _dialogService = dialogService;
        _nameVerifier = nameVerifier;
        _clipboardService = clipboardService;
        _designTokenPicker = designTokenPicker;
    }

    /// <summary>
    /// Applies every registered descriptor to every category, collapsing each complete channel triple into a
    /// composite row (exposed or not; exposure is surfaced via subtext and an Un-expose menu item).
    /// </summary>
    public void Apply(List<MemberCategory> categories, ElementSave element, InstanceSave? instance)
    {
        foreach (CompositeMemberDescriptor descriptor in _registry.Descriptors)
        {
            foreach (MemberCategory category in categories)
            {
                if (category != null)
                {
                    ApplyDescriptorToCategory(descriptor, category, element, instance);
                }
            }
        }
    }

    private void ApplyDescriptorToCategory(CompositeMemberDescriptor descriptor, MemberCategory category,
        ElementSave element, InstanceSave? instance)
    {
        Dictionary<string, InstanceMember> membersByRootName = new();
        foreach (InstanceMember member in category.Members)
        {
            string? rootName = GetRootVariableName(member, element, instance);
            if (rootName != null && !membersByRootName.ContainsKey(rootName))
            {
                membersByRootName[rootName] = member;
            }
        }

        List<CompositeTriple> triples = GroupTriples(descriptor, membersByRootName);

        foreach (CompositeTriple triple in triples)
        {
            // Always collapse a complete triple to a swatch, even when channels are exposed. Exposure is
            // surfaced via the composite's subtext and an Un-expose context menu item rather than by falling
            // back to raw channel rows.
            BuildAndInsertComposite(descriptor, category, triple, element, instance);
        }
    }

    /// <summary>
    /// Pure grouping of channel members into complete triples. Each root name containing the first channel
    /// token (e.g. "Red") defines a candidate triple keyed by the affix surrounding the token (prefix
    /// "Stroke" from "StrokeRed", suffix "1" from "Red1"); the remaining channels must share that exact
    /// affix. Incomplete sets (a missing channel) produce no triple. Exposed in internal scope for testing.
    /// </summary>
    internal List<CompositeTriple> GroupTriples(CompositeMemberDescriptor descriptor,
        IReadOnlyDictionary<string, InstanceMember> membersByRootName)
    {
        string firstToken = descriptor.ChannelRootNames[0];

        List<CompositeTriple> triples = new();
        foreach (KeyValuePair<string, InstanceMember> kvp in membersByRootName)
        {
            if (!TrySplitAroundToken(kvp.Key, firstToken, out string prefix, out string suffix))
            {
                continue;
            }

            List<InstanceMember> channelMembers = new();
            List<string> channelRootNames = new();
            bool allChannelsPresent = true;
            foreach (string token in descriptor.ChannelRootNames)
            {
                string siblingRootName = prefix + token + suffix;
                if (membersByRootName.TryGetValue(siblingRootName, out InstanceMember? siblingMember))
                {
                    channelMembers.Add(siblingMember);
                    channelRootNames.Add(siblingRootName);
                }
                else
                {
                    allChannelsPresent = false;
                    break;
                }
            }

            if (allChannelsPresent)
            {
                triples.Add(new CompositeTriple(prefix, suffix, channelMembers, channelRootNames));
            }
        }

        return triples;
    }

    private void BuildAndInsertComposite(CompositeMemberDescriptor descriptor, MemberCategory category,
        CompositeTriple triple, ElementSave element, InstanceSave? instance)
    {
        string compositeName = descriptor.CompositeNameFormat
            .Replace("{prefix}", triple.Prefix)
            .Replace("{suffix}", triple.Suffix);

        CompositeInstanceMember composite = new(
            compositeName,
            triple.ChannelMembers,
            descriptor.CompositeType,
            descriptor.Compose,
            descriptor.Decompose);

        composite.PreferredDisplayer = descriptor.Displayer;
        composite.SupportsMakeDefault = false;
        composite.DisplayName = ToolsUtilities.StringFunctions.InsertSpacesInCamelCaseString(compositeName);
        composite.MarkerColorName = GetMarkerColorName(triple.ChannelMembers, element);
        // The swatch is read-only when a channel is; it says why the way that channel does.
        composite.ToolTipText = triple.ChannelMembers
            .Where(channel => channel.IsReadOnly)
            .Select(channel => channel.ToolTipText)
            .FirstOrDefault(text => !string.IsNullOrEmpty(text));

        // Collapsing the triple removes the per-channel rows, taking their subtext with them. A channel is
        // disabled (read-only) when it's driven by a variable reference, so surface each disabled channel's
        // message on the swatch - otherwise the swatch is correctly disabled but with no explanation of why
        // (issue #3058). Prefixing with the channel root name reconstructs the per-channel assignment line
        // (e.g. "Red=A.Red") so the user sees every value being assigned individually.
        List<List<CategorySetting>> channelSettings = triple.ChannelMembers
            .Select(channel => SubtextLogic.GetCategorySettings(GetUnqualifiedName(channel, instance), element, instance))
            .ToList();
        List<List<StateSaveCategory>> channelCategories = channelSettings
            .Select(settings => settings.Select(setting => setting.Category).ToList())
            .ToList();
        List<string> detailSegments = BuildChannelDetailSegments(descriptor, triple, composite, channelCategories);
        // Like a plain row, the swatch says which categories set it: any category setting any channel, listed once.
        // Each links to the category's first state, in category order, that sets any channel.
        List<CategorySetting> compositeSettings = InheritedCategories.GetCategories(element)
            .Select(category => channelSettings.SelectMany(settings => settings)
                .Where(setting => setting.Category == category)
                .OrderBy(setting => category.States.IndexOf(setting.FirstState))
                .FirstOrDefault())
            .OfType<CategorySetting>()
            .ToList();
        string? setByLine = SubtextLogic.AppendSetBy(null, compositeSettings.Select(setting => setting.Category).ToList());
        if (setByLine != null)
        {
            detailSegments.Add(setByLine);
        }
        composite.DetailAction = BuildUnlinkAction(triple.ChannelMembers);

        // When channels are exposed the swatch stays, but we surface the exposure as subtext so the user can
        // see it's exposed and under which names (the raw per-channel rows used to carry this).
        List<VariableSave> exposedChannelVariables = GetExposedChannelVariables(triple, element, instance);
        if (exposedChannelVariables.Count > 0)
        {
            detailSegments.Add("Exposed as " +
                string.Join(", ", exposedChannelVariables.Select((variable) => variable.ExposedAsName)));
        }

        if (detailSegments.Count > 0)
        {
            composite.DetailText = string.Join("\n", detailSegments);
            IEnumerable<DetailTextLink> links = setByLine == null
                ? Enumerable.Empty<DetailTextLink>()
                : _referenceLinkLogic?.GetCategoryLinks(compositeSettings, triple.ChannelMembers[0].Name, composite.DetailText)
                    ?? Enumerable.Empty<DetailTextLink>();
            List<DetailTextLink> allLinks = links.Concat(GetSharedLineLinks(triple.ChannelMembers, composite.DetailText))
                .GroupBy(link => link.Start)
                .Select(group => group.First())
                .ToList();
            composite.MoreDetailLinks = allLinks.Count > 0 ? allLinks : null;
        }

        // Single undo for the whole composite write. The undo lock must live here because the grid's
        // member model (DataUi.Core) has no access to the undo manager.
        IDisposable? undoLock = null;
        composite.BeforeComposite += (args) =>
        {
            if (args.CommitType == SetPropertyCommitType.Full)
            {
                undoLock = _undoManager.RequestLock();
            }
        };
        composite.AfterComposite += (args) =>
        {
            if (undoLock != null)
            {
                undoLock.Dispose();
                undoLock = null;
            }
            if (args.CommitType == SetPropertyCommitType.Full)
            {
                _guiCommands.RefreshVariables();
            }
        };

        // Multi-select note: when several instances are selected, DataUiGrid.TryCreateMultiGroup wraps each
        // per-instance composite (matched by DisplayName) inside one MultiSelectInstanceMember, so editing the
        // swatch calls SetValue on every wrapped composite in turn. Each one fires this AfterComposite, so
        // RefreshVariables runs once per selected instance rather than once total. That is redundant but safe:
        // the undo lock is reference-counted (UndoManager fires RecordUndo only when the lock count reaches
        // zero, so the outer MultiSelect lock + these inner composite locks still yield a single undo), and a
        // refresh rebuilds the grid's UI members from the same underlying StateSave/VariableSave data, so it
        // does not corrupt the in-flight multi-set. Unlike the per-channel StateReferencingInstanceMember rows
        // (which MultiSelectCommitLogic suppresses via IsCallingRefresh = false and refreshes once per batch),
        // the composite is not a StateReferencingInstanceMember and does not participate in that batching.
        // Folding the composite into that batching is a possible future optimization; today the extra
        // refreshes are an accepted, harmless cost.

        composite.ContextMenuEvents.Add("Make Default", (_, _) => HandleMakeDefault(triple.ChannelMembers));

        // "Copy Qualified Variable Name" copies the swatch's qualified name (e.g.
        // Components/MyComp.MyInstance.Color, or ...StrokeColor for an affixed color) so it can be pasted as the
        // right-hand side of a variable reference. VariableReferenceLogic expands any composite reference back
        // into its channels via the same registry that built this swatch, so every composite color - plain,
        // affixed (StrokeColor/FillColor), or gradient (Color2) - is a valid copy target (issue #3061).
        composite.ContextMenuEvents.Add("Copy Qualified Variable Name",
            (_, _) => _clipboardService.SetText(GetCompositeQualifiedName(element, instance, compositeName)));

        TryAddExposeMenu(composite, descriptor, triple, element, instance, exposedChannelVariables);

        // Save as Token on an unbound color row's right-click menu; other rows get it in PropertyGridManager.SaveAsTokenActions.
        IDesignTokenPicker? picker = _designTokenPicker?.Value;
        if (picker != null && picker.GetRow(composite) is DesignTokenRow tokenRow && picker.CanSaveAsToken(tokenRow))
        {
            composite.ContextMenuEvents.Add(DesignTokenPicker.SaveAsTokenHeader, (_, _) => picker.SaveAsToken(tokenRow));
        }

        int insertIndex = triple.ChannelMembers.Min((member) => category.Members.IndexOf(member));
        foreach (InstanceMember channelMember in triple.ChannelMembers)
        {
            category.Members.Remove(channelMember);
        }
        insertIndex = Math.Min(insertIndex, category.Members.Count);
        category.Members.Insert(insertIndex, composite);
    }

    /// <summary>
    /// The color bar of the first colored category, in category order, that sets any channel. Each channel
    /// already carries the first colored category that sets it; this picks the earliest among them.
    /// </summary>
    private static string? GetMarkerColorName(IReadOnlyList<InstanceMember> channelMembers, ElementSave element)
    {
        string? best = null;
        int bestIndex = int.MaxValue;
        foreach (InstanceMember channel in channelMembers)
        {
            string? name = channel.MarkerColorName;
            if (name == null)
            {
                continue;
            }

            int index = element.Categories.FindIndex(category => category.ColorName == name);
            if (best == null || (index >= 0 && index < bestIndex))
            {
                best = name;
                bestIndex = index >= 0 ? index : bestIndex;
            }
        }
        return best;
    }

    private void HandleMakeDefault(IReadOnlyList<InstanceMember> channelMembers)
    {
        // Route through each channel's IsDefault so the standard reset path runs (selected state,
        // categories, variable references). One undo lock coalesces the per-channel resets.
        using IDisposable undoLock = _undoManager.RequestLock();
        foreach (InstanceMember channelMember in channelMembers)
        {
            channelMember.IsDefault = true;
        }
    }

    private void TryAddExposeMenu(CompositeInstanceMember composite, CompositeMemberDescriptor descriptor,
        CompositeTriple triple, ElementSave element, InstanceSave? instance,
        IReadOnlyList<VariableSave> exposedChannelVariables)
    {
        if (instance == null)
        {
            return;
        }

        string compositeBaseName = descriptor.CompositeNameFormat
            .Replace("{prefix}", triple.Prefix)
            .Replace("{suffix}", triple.Suffix);

        if (exposedChannelVariables.Count > 0)
        {
            // Already exposed: offer to un-expose. The raw channel rows used to carry this action.
            composite.ContextMenuEvents.Add($"Un-expose {compositeBaseName}",
                (_, _) => HandleUnexpose(exposedChannelVariables, element));
        }
        else
        {
            string channelList = string.Join(", ", descriptor.ChannelRootNames);
            List<string> channelRootNames = triple.ChannelRootNames.ToList();
            composite.ContextMenuEvents.Add($"Expose {compositeBaseName} ({channelList})",
                (_, _) => HandleExpose(channelRootNames, instance));
        }
    }

    private void HandleUnexpose(IReadOnlyList<VariableSave> exposedChannelVariables, ElementSave element)
    {
        // One undo lock coalesces the per-channel un-expose calls into a single undo.
        using IDisposable undoLock = _undoManager.RequestLock();
        foreach (VariableSave exposedVariable in exposedChannelVariables)
        {
            _exposeVariableService.HandleUnexposeVariableClick(exposedVariable, element);
        }
    }

    private void HandleExpose(IReadOnlyList<string> channelRootNames, InstanceSave instance)
    {
        ElementSave? element = _selectedState.SelectedElement;

        ////////////////////////Early Out////////////////////////
        if (element == null)
        {
            return;
        }
        //////////////////////End Early Out/////////////////////

        // One prompt for a base name; each channel is exposed as base + channelRootName, previewed live in the
        // dialog. An empty base exposes the raw root names (e.g. FillRed/FillGreen/FillBlue). Suffixing the full
        // root name reproduces the historical per-channel default and keeps affixed colors (Stroke/Fill/gradient)
        // from colliding. The dialog owns the name derivation (ExposedNames); we read it back here.
        ExposeColorDialogViewModel dialogViewModel = new(
            defaultBaseName: instance.Name,
            channelRootNames: channelRootNames,
            validateExposedName: (exposedName) => ValidateExposedName(exposedName, element));

        if (!_dialogService.Show(dialogViewModel))
        {
            // User cancelled: expose nothing.
            return;
        }

        IReadOnlyList<string> exposedNames = dialogViewModel.ExposedNames;

        using IDisposable undoLock = _undoManager.RequestLock();

        List<VariableSave> toRevert = new();
        bool shouldRevert = false;

        for (int i = 0; i < channelRootNames.Count; i++)
        {
            if (shouldRevert)
            {
                break;
            }

            OptionallyAttemptedGeneralResponse<VariableSave> response =
                _exposeVariableService.ExposeVariable(instance, channelRootNames[i], exposedNames[i]);

            if (response.DidAttempt && response.Succeeded == false)
            {
                shouldRevert = true;
            }
            if (response.Data != null)
            {
                toRevert.Add(response.Data);
            }
        }

        if (shouldRevert)
        {
            foreach (VariableSave variableToRevert in toRevert)
            {
                _exposeVariableService.HandleUnexposeVariableClick(variableToRevert, element);
            }
        }
    }

    /// <summary>
    /// Validates a single exposed channel name against the element. Returns the failure reason, or null if valid.
    /// </summary>
    private string? ValidateExposedName(string exposedName, ElementSave element)
    {
        return _nameVerifier.IsVariableNameValid(exposedName, element, null, out string? whyNot)
            ? null
            : whyNot;
    }

    /// <summary>
    /// Returns the exposed channel variables of the triple (those whose <see cref="VariableSave.ExposedAsName"/>
    /// is set), in channel order. Empty when nothing is exposed.
    /// </summary>
    private List<VariableSave> GetExposedChannelVariables(CompositeTriple triple, ElementSave element,
        InstanceSave? instance)
    {
        List<VariableSave> exposed = new();
        foreach (string channelRootName in triple.ChannelRootNames)
        {
            VariableSave? variable = GetChannelVariable(channelRootName, element, instance);
            if (!string.IsNullOrEmpty(variable?.ExposedAsName))
            {
                exposed.Add(variable);
            }
        }
        return exposed;
    }

    private VariableSave? GetChannelVariable(string channelRootName, ElementSave element, InstanceSave? instance)
    {
        // An exposure declared on a base type counts for the derived element too (#7650).
        if (instance != null)
        {
            return ExposedVariableLookup.GetExposure(element, instance, channelRootName)
                ?? element.GetDefaultStateOrThrow().GetVariableSave($"{instance.Name}.{channelRootName}");
        }

        return new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element))
            .Select(chainElement => chainElement.DefaultState?.GetVariableSave(channelRootName))
            .FirstOrDefault(variable => !string.IsNullOrEmpty(variable?.ExposedAsName))
            ?? element.GetDefaultStateOrThrow().GetVariableSave(channelRootName);
    }

    /// <summary>
    /// Builds the project-qualified name of a composite swatch, e.g. <c>Components/MyComp.MyInstance.Color</c>
    /// (or <c>Components/MyComp.Color</c> when the composite belongs to the element itself). Unlike the
    /// per-channel rows — whose variable name already bakes in the instance name — the composite must prepend
    /// the instance name itself. Exposed in internal scope for testing.
    /// </summary>
    internal string GetCompositeQualifiedName(ElementSave element, InstanceSave? instance, string compositeName)
    {
        string qualifiedName = _objectFinder.GetQualifiedElementName(element) + ".";
        if (instance != null)
        {
            qualifiedName += instance.Name + ".";
        }
        return qualifiedName + compositeName;
    }

    // An instance's rows are named "Inner.Red"; the category lookup wants the name the instance shows ("Red").
    private static string GetUnqualifiedName(InstanceMember member, InstanceSave? instance) =>
        instance != null && member.Name.StartsWith(instance.Name + ".", StringComparison.Ordinal)
            ? member.Name.Substring(instance.Name.Length + 1)
            : member.Name;

    private string? GetRootVariableName(InstanceMember member, ElementSave element, InstanceSave? instance)
    {
        VariableSave? rootVariable = instance != null
            ? _objectFinder.GetRootVariable(member.Name, instance, element)
            : _objectFinder.GetRootVariable(member.Name, element);

        return rootVariable?.Name;
    }

    /// <summary>
    /// Builds the swatch's detail lines from its disabled channels. A channel's text is a source line
    /// ("Set by X") followed by shared lines; shared lines are listed once. Each channel's "Set by &lt;category&gt;"
    /// line is dropped here because the caller adds one for all channels, editable ones included.
    /// When every channel links to the matching channel of one composite source (FillRed/FillGreen/FillBlue
    /// for a stored <c>Color = ...FillColor</c>), the three source lines collapse into one and the composite
    /// gets a <see cref="InstanceMember.DetailLink"/> to it.
    /// </summary>
    private static List<string> BuildChannelDetailSegments(CompositeMemberDescriptor descriptor, CompositeTriple triple,
        CompositeInstanceMember composite, IReadOnlyList<List<StateSaveCategory>> channelCategories)
    {
        List<string> sourceLines = new();
        List<string> firstLines = new();
        List<string> sharedLines = new();
        for (int i = 0; i < triple.ChannelMembers.Count; i++)
        {
            InstanceMember channelMember = triple.ChannelMembers[i];
            if (!channelMember.IsReadOnly || string.IsNullOrEmpty(channelMember.DetailText))
            {
                continue;
            }

            // The channel's own "Set by <category>" line is left out; the caller adds one line for every channel.
            string? channelSetByLine = SubtextLogic.AppendSetBy(null, channelCategories[i]);
            string[] lines = channelMember.DetailText.Split('\n')
                .Where(line => line != channelSetByLine)
                .ToArray();
            if (lines.Length == 0)
            {
                continue;
            }
            sourceLines.Add(triple.ChannelRootNames[i] + ": " + lines[0]);
            firstLines.Add(lines[0]);
            foreach (string line in lines.Skip(1))
            {
                if (!sharedLines.Contains(line))
                {
                    sharedLines.Add(line);
                }
            }
        }

        List<string> segments = new();
        string? compositeSource = TryGetCompositeSource(descriptor, triple);
        if (compositeSource != null)
        {
            segments.Add("Set by " + compositeSource);
            composite.DetailLink = new DetailTextLink(compositeSource, triple.ChannelMembers[0].DetailLink!.Navigate);
        }
        else if (firstLines.Count == triple.ChannelMembers.Count && firstLines.Distinct().Count() == 1)
        {
            // Every channel set by the same thing (Color = {Brand:c} captions each channel with the token): say it once.
            segments.Add(firstLines[0]);
        }
        else
        {
            segments.AddRange(sourceLines);
        }

        segments.AddRange(sharedLines);
        return segments;
    }

    /// <summary>
    /// The channels' placed links (such as "Set in Default state") that sit on a line the swatch's text repeats, moved to
    /// that line of <paramref name="compositeText"/>. A channel's first line is never repeated as is, so its source link is not carried.
    /// </summary>
    private static IEnumerable<DetailTextLink> GetSharedLineLinks(List<InstanceMember> channelMembers, string compositeText)
    {
        List<string> compositeLines = compositeText.Split('\n').ToList();
        foreach (InstanceMember channel in channelMembers)
        {
            string? text = channel.DetailText;
            if (text == null || channel.MoreDetailLinks == null)
            {
                continue;
            }

            foreach (DetailTextLink link in channel.MoreDetailLinks)
            {
                if (link.Start is not int start || start > text.Length)
                {
                    continue;
                }

                int lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
                if (lineStart == 0)
                {
                    continue;
                }
                int lineEnd = text.IndexOf('\n', start);
                string line = text.Substring(lineStart, (lineEnd < 0 ? text.Length : lineEnd) - lineStart);
                int compositeLineIndex = compositeLines.IndexOf(line);
                if (compositeLineIndex < 0)
                {
                    continue;
                }

                int compositeLineStart = compositeLines.Take(compositeLineIndex).Sum(item => item.Length + 1);
                yield return link with { Start = compositeLineStart + start - lineStart };
            }
        }
    }

    /// <summary>
    /// Returns the composite's source (e.g. <c>Components/Styles.Primary.FillColor</c>) when every channel
    /// links to the same-named channel of one source variable, or null.
    /// </summary>
    private static string? TryGetCompositeSource(CompositeMemberDescriptor descriptor, CompositeTriple triple)
    {
        string? path = null;
        string? compositeName = null;
        for (int i = 0; i < triple.ChannelMembers.Count; i++)
        {
            string? linkText = triple.ChannelMembers[i].DetailLink?.Text;
            if (linkText == null)
            {
                return null;
            }

            int lastDot = linkText.LastIndexOf('.');
            string channelPath = lastDot < 0 ? "" : linkText.Substring(0, lastDot + 1);
            string sourceName = linkText.Substring(lastDot + 1);
            if (!TrySplitAroundToken(sourceName, descriptor.ChannelRootNames[i], out string prefix, out string suffix))
            {
                return null;
            }

            string name = descriptor.CompositeNameFormat.Replace("{prefix}", prefix).Replace("{suffix}", suffix);
            if ((path != null && path != channelPath) || (compositeName != null && compositeName != name))
            {
                return null;
            }

            path = channelPath;
            compositeName = name;
        }

        return path + compositeName;
    }

    /// <summary>
    /// One "Unlink" for the swatch that runs the Unlink of every channel that has one, as a single undo.
    /// A stored <c>Color = ...</c> line is commented out by the first channel; the rest find nothing left to do.
    /// </summary>
    private DetailTextLink? BuildUnlinkAction(List<InstanceMember> channelMembers)
    {
        List<DetailTextLink> channelActions = channelMembers
            .Select(channel => channel.DetailAction)
            .OfType<DetailTextLink>()
            .ToList();
        if (channelActions.Count == 0)
        {
            return null;
        }

        DetailTextLink first = channelActions[0];
        return first with
        {
            Navigate = () =>
            {
                using IDisposable undoLock = _undoManager.RequestLock();
                foreach (DetailTextLink action in channelActions)
                {
                    action.Navigate();
                }
            }
        };
    }

    private static bool TrySplitAroundToken(string rootName, string token, out string prefix, out string suffix)
    {
        int index = rootName.IndexOf(token, StringComparison.Ordinal);
        if (index < 0)
        {
            prefix = "";
            suffix = "";
            return false;
        }

        prefix = rootName.Substring(0, index);
        suffix = rootName.Substring(index + token.Length);
        return true;
    }

    internal record CompositeTriple(
        string Prefix,
        string Suffix,
        List<InstanceMember> ChannelMembers,
        List<string> ChannelRootNames);
}
