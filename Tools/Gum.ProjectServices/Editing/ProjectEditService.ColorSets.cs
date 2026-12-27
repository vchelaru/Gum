using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gum.ColorPicking;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

// The named color sets of an operations file. They become operations a file could have itself: instances in Styles that
// hold the colors, a category with one state per set, and variable references from those states to Styles.
public partial class ProjectEditService
{
    /// <summary>The field of the operations file that holds the color sets.</summary>
    public const string ColorSetsField = "colorSets";

    private const string ColorSetCategory = "ColorSet";
    private const string StylesComponent = "Styles";
    private const string StylesColorParent = "Colors";
    private const string StylesColorVariable = "FillColor";

    private sealed record ColorSet(string Name, IReadOnlyDictionary<string, string> Colors);

    // A color variable the current operation set to a color name.
    private sealed record ColorUse(ElementSave Element, string? InstanceName, string RootName, string ColorName, bool AllowHidden);

    private static readonly Regex ColorSetName = new Regex(@"^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    private readonly List<ColorSet> _colorSets = new List<ColorSet>();
    private readonly List<ColorUse> _colorUses = new List<ColorUse>();

    // Fills _colorSets and returns what is wrong with the field, or null.
    private string? ReadColorSets(JsonElement root)
    {
        if (!root.TryGetProperty(ColorSetsField, out JsonElement sets))
        {
            return null;
        }
        if (sets.ValueKind != JsonValueKind.Object || !sets.EnumerateObject().Any())
        {
            return $"{ColorSetsField}: must be an object of sets, such as {{ \"Dark\": {{ \"accent\": \"#3FA7D6\" }} }}.";
        }

        HashSet<string> stylesNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty set in sets.EnumerateObject())
        {
            if (set.Value.ValueKind != JsonValueKind.Object || !set.Value.EnumerateObject().Any())
            {
                return $"{ColorSetsField}: the set \"{set.Name}\" must be an object of color names and values.";
            }
            if (set.Value.EnumerateObject().Select(color => color.Name).Prepend(set.Name)
                .FirstOrDefault(name => !ColorSetName.IsMatch(name)) is { } badName)
            {
                return $"{ColorSetsField}: \"{badName}\" is not a valid name. Use letters, digits and underscores, and start with a letter.";
            }

            Dictionary<string, string> colors = new Dictionary<string, string>();
            foreach (JsonProperty color in set.Value.EnumerateObject())
            {
                string stylesName = GetStylesName(set.Name, color.Name);
                if (!stylesNames.Add(stylesName))
                {
                    return $"{ColorSetsField}: two colors would be named \"{stylesName}\" in \"{StylesComponent}\".";
                }
                try
                {
                    HexColorParseResult parsed = VariableValueConverter.ParseColor(color.Value, alphaName: null, color.Name);
                    colors.Add(color.Name, HexColor.Format(parsed.Red, parsed.Green, parsed.Blue));
                }
                catch (EditException ex)
                {
                    return $"{ColorSetsField}: the set \"{set.Name}\": {ex.Message}";
                }
            }
            _colorSets.Add(new ColorSet(set.Name, colors));
        }

        foreach (ColorSet set in _colorSets)
        {
            foreach (ColorSet other in _colorSets)
            {
                if (other.Colors.Keys.FirstOrDefault(name => !set.Colors.ContainsKey(name)) is { } missing)
                {
                    return $"{ColorSetsField}: the set \"{set.Name}\" has no color \"{missing}\", which \"{other.Name}\" has.";
                }
            }
        }
        return null;
    }

    private static string GetStylesName(string setName, string colorName) =>
        setName + char.ToUpperInvariant(colorName[0]) + colorName.Substring(1);

    // A color that is there already keeps its value, which other elements may use.
    private void AddColorsToStyles(GumProjectSave project)
    {
        if (_colorSets.Count == 0)
        {
            return;
        }
        ComponentSave styles = project.Components.FirstOrDefault(item => item.Name == StylesComponent)
            ?? throw new EditException($"the project has no component named \"{StylesComponent}\", which holds the colors.");

        foreach (ColorSet set in _colorSets)
        {
            foreach ((string colorName, string color) in set.Colors)
            {
                string name = GetStylesName(set.Name, colorName);
                if (styles.GetInstance(name) != null && GetStylesColor(styles, name) is { } existing)
                {
                    if (existing != color)
                    {
                        throw new EditException($"\"{StylesComponent}\" already has a \"{name}\", and its color is {existing}, not {color}. "
                            + $"To change it, set \"{name}.{StylesColorVariable}\" in \"{StylesComponent}\".");
                    }
                    continue;
                }
                ApplyGenerated(project, "addInstance", new Dictionary<string, object>
                {
                    ["element"] = StylesComponent,
                    ["name"] = name,
                    ["type"] = "Rectangle",
                    ["parent"] = StylesColorParent,
                    ["values"] = new Dictionary<string, object> { ["IsFilled"] = true, [StylesColorVariable] = color },
                });
            }
        }
    }

    // Null when the instance has no such color.
    private string? GetStylesColor(ComponentSave styles, string instanceName)
    {
        if (_values.FindColor(styles, $"{instanceName}.{StylesColorVariable}") is not { } row)
        {
            return null;
        }
        List<int?> channels = row.Channels.Select(channel => styles.GetDefaultStateOrThrow().GetValueRecursive(channel) as int?).ToList();
        return channels.All(channel => channel != null)
            ? HexColor.Format((byte)channels[0]!.Value, (byte)channels[1]!.Value, (byte)channels[2]!.Value)
            : null;
    }

    // Whether the value of a color variable is the name of a color of the sets, which is then linked after the operation.
    private bool TryUseColorSet(ElementSave element, StateSave state, string name, IReadOnlyList<string> channels, JsonElement value, bool allowHidden)
    {
        if (_colorSets.Count == 0 || value.ValueKind != JsonValueKind.String || value.GetString() is not { } text || !text.StartsWith('@'))
        {
            return false;
        }

        string colorName = text.Substring(1);
        if (!_colorSets[0].Colors.ContainsKey(colorName))
        {
            throw new EditException($"the color sets have no color \"{colorName}\". They have: {string.Join(", ", _colorSets[0].Colors.Keys)}.");
        }
        if (element is StandardElementSave)
        {
            throw new EditException($"\"{element.Name}\" is a standard element, so it cannot use \"{text}\". Set it in a Screen or Component.");
        }
        if (element is ComponentSave && element.Name == StylesComponent)
        {
            throw new EditException($"\"{StylesComponent}\" holds the colors of the sets, so it cannot use \"{text}\".");
        }
        if (state != element.DefaultState)
        {
            throw new EditException($"\"{text}\" can only be set in the default state. The \"{ColorSetCategory}\" states hold the color of each set.");
        }
        element.GetStateSaveCategoryRecursively(ColorSetCategory, out IStateContainer? owner);
        if (owner != null && owner != element)
        {
            throw new EditException($"the category \"{ColorSetCategory}\" comes from \"{owner.Name}\", so \"{text}\" cannot be set in \"{element.Name}\".");
        }
        if (ObjectFinder.Self.GetElementsInheritingFrom(element)
            .FirstOrDefault(item => item.Categories.Any(category => category.Name == ColorSetCategory)) is { } derived)
        {
            throw new EditException($"\"{derived.Name}\" derives from \"{element.Name}\" and has its own category \"{ColorSetCategory}\", "
                + $"so \"{text}\" cannot be set in \"{element.Name}\".");
        }
        List<string> setNames = _colorSets.Select(set => set.Name).ToList();
        if (element.Categories.FirstOrDefault(item => item.Name == ColorSetCategory) is { } category
            && !category.States.Select(item => item.Name).SequenceEqual(setNames))
        {
            throw new EditException($"\"{element.Name}\" already has a category \"{ColorSetCategory}\" with the states "
                + $"{string.Join(", ", category.States.Select(item => item.Name))}, but the color sets are {string.Join(", ", setNames)}.");
        }

        string? instanceName = VariableSave.GetSourceObject(name);
        InstanceSave? instance = string.IsNullOrEmpty(instanceName) ? null : element.GetInstance(instanceName);
        RefuseColorLineThatNeverShows(element, instance, state, name, channels);
        if (element.Categories.FirstOrDefault(item => item.Name == ColorSetCategory) is { } colorSetCategory)
        {
            foreach (StateSave setState in colorSetCategory.States)
            {
                RefuseLineOnOneChannel(element, instance, setState, name, channels);
            }
            if (!IsLinkedToOneColor(element, instance, colorSetCategory, name, channels))
            {
                throw new EditException($"\"{element.Name}\"'s category \"{ColorSetCategory}\" already has its own values for \"{name}\", "
                    + $"which \"{text}\" would replace. Clear them first, or rename the category.");
            }
        }
        _colorUses.Add(new ColorUse(element, string.IsNullOrEmpty(instanceName) ? null : instanceName, VariableSave.GetRootName(name), colorName, allowHidden));
        return true;
    }

    // A color line replaces the instance's own line for the color, and wins over the lines of its type and its base.
    private void RefuseColorLineThatNeverShows(ElementSave element, InstanceSave? instance, StateSave state, string name,
        IReadOnlyList<string> channels)
    {
        // The category sets the variable behind an exposed name.
        (string storedName, InstanceSave? storedInstance) = _values.ResolveVariable(element, channels[0], "set");
        if (new VariableLocks(element, storedInstance, state).FindForcedCategory(VariableSave.GetRootName(storedName)) is { } locked)
        {
            throw LockedVariable(name, locked);
        }
        RefuseLineOnOneChannel(element, instance, state, name, channels);
    }

    // A line for one channel wins over a line for the whole color.
    private static void RefuseLineOnOneChannel(ElementSave element, InstanceSave? instance, StateSave state, string name, IReadOnlyList<string> channels)
    {
        if (state.GetVariableListSave(OwnReferenceLines.GetListName(instance)) is not { } list)
        {
            return;
        }
        foreach (string channel in channels.Select(VariableSave.GetRootName))
        {
            if (OwnReferenceLines.Get(state, instance).FirstOrDefault(line => GetLeftSide(line) == channel) is { } channelLine)
            {
                ReferenceListDeclaration declaration = new ReferenceListDeclaration(element, state, list, IsInstanceType: false);
                throw LockedVariable(name, new VariableLock(Setter: new ReferenceSetter(declaration, channelLine, channelLine)));
            }
        }
    }

    // Whether the states of the category have no value for the color, or each has the line a file with color sets writes:
    // the same color of the state's own set.
    private bool IsLinkedToOneColor(ElementSave element, InstanceSave? instance, StateSaveCategory category, string name, IReadOnlyList<string> channels)
    {
        HashSet<string> storedNames = channels.Select(channel => _values.ResolveVariable(element, channel, "set").VariableName).ToHashSet();
        string colorVariable = VariableSave.GetRootName(name);
        List<string?> colors = new List<string?>();
        foreach (StateSave state in category.States)
        {
            string? line = OwnReferenceLines.Get(state, instance).FirstOrDefault(item => GetLeftSide(item) == colorVariable);
            if (line == null)
            {
                if (state.Variables.Any(variable => variable.SetsValue && storedNames.Contains(variable.Name)))
                {
                    return false;
                }
                colors.Add(null);
                continue;
            }
            string start = GetStylesPath(state.Name);
            string end = "." + StylesColorVariable;
            string source = line.Split('=', 2)[1].Trim();
            if (!source.StartsWith(start, StringComparison.Ordinal) || !source.EndsWith(end, StringComparison.Ordinal))
            {
                return false;
            }
            colors.Add(source.Substring(start.Length, source.Length - start.Length - end.Length));
        }
        return colors.Distinct().Count() <= 1;
    }

    private static string GetStylesPath(string stylesName) => $"Components/{StylesComponent}.{stylesName}";

    private static string GetLeftSide(string line) => line.Split('=', 2)[0].Trim();

    // The default state shows the first set.
    private void LinkUsedColors(GumProjectSave project)
    {
        foreach (IGrouping<(ElementSave Element, string? InstanceName), ColorUse> uses in _colorUses.GroupBy(use => (use.Element, use.InstanceName)).ToList())
        {
            ElementSave element = uses.Key.Element;
            if (element.Categories.All(item => item.Name != ColorSetCategory))
            {
                ApplyGenerated(project, "addCategory", new Dictionary<string, object> { ["element"] = element.Name, ["name"] = ColorSetCategory });
                foreach (ColorSet set in _colorSets)
                {
                    ApplyGenerated(project, "addState", new Dictionary<string, object>
                    {
                        ["element"] = element.Name, ["category"] = ColorSetCategory, ["name"] = set.Name,
                    });
                }
            }

            SetColorReferences(project, uses.ToList(), _colorSets[0], isDefaultState: true);
            foreach (ColorSet set in _colorSets)
            {
                SetColorReferences(project, uses.ToList(), set, isDefaultState: false);
            }
        }
        _colorUses.Clear();
    }

    private void SetColorReferences(GumProjectSave project, List<ColorUse> uses, ColorSet set, bool isDefaultState)
    {
        ElementSave element = uses[0].Element;
        InstanceSave? instance = uses[0].InstanceName is { } instanceName ? element.GetInstance(instanceName) : null;
        StateSave state = isDefaultState
            ? element.GetDefaultStateOrThrow()
            : GetCategory(element, ColorSetCategory).States.First(item => item.Name == set.Name);

        List<string> lines = OwnReferenceLines.Get(state, instance);
        foreach (ColorUse use in uses)
        {
            string line = $"{use.RootName} = {GetStylesPath(GetStylesName(set.Name, use.ColorName))}.{StylesColorVariable}";
            int index = lines.FindIndex(item => GetLeftSide(item) == use.RootName);
            if (index < 0)
            {
                lines.Add(line);
            }
            else
            {
                lines[index] = line;
            }
        }

        Dictionary<string, object> operation = new Dictionary<string, object>
        {
            ["element"] = element.Name,
            ["lines"] = lines,
            [AllowHidden.Name] = uses.Any(use => use.AllowHidden),
        };
        if (instance != null)
        {
            operation["instance"] = instance.Name;
        }
        if (!isDefaultState)
        {
            operation["category"] = ColorSetCategory;
            operation["state"] = set.Name;
        }
        ApplyGenerated(project, "setVariableReferences", operation);
    }

    private void ApplyGenerated(GumProjectSave project, string op, Dictionary<string, object> fields)
    {
        JsonElement operation = JsonSerializer.SerializeToElement(fields);
        ApplyAndCompleteCategories(project, _operations[op], operation);
        AddNamedElements(project, op, operation);
    }
}
