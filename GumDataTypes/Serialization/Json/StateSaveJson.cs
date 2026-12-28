using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Gum.DataTypes.Variables;

namespace Gum.DataTypes.Serialization.Json;

/// <summary>JSON-serializable shape of a <see cref="StateSave"/>.</summary>
internal sealed class StateSaveJson
{
    public string Name { get; set; } = "";
    private List<VariableSaveJson> _variables = new List<VariableSaveJson>();
    public List<VariableSaveJson> Variables { get => _variables; set => _variables = JsonNull.RequireListOfObjects(value, nameof(Variables)); }
    private List<VariableListSaveJson> _variableLists = new List<VariableListSaveJson>();
    public List<VariableListSaveJson> VariableLists { get => _variableLists; set => _variableLists = JsonNull.RequireListOfObjects(value, nameof(VariableLists)); }
}

/// <summary>JSON-serializable shape of a <see cref="StateSaveCategory"/>.</summary>
internal sealed class StateSaveCategoryJson
{
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? ColorName { get; set; }
    private List<StateSaveJson> _states = new List<StateSaveJson>();
    public List<StateSaveJson> States { get => _states; set => _states = JsonNull.RequireListOfObjects(value, nameof(States)); }
}

internal static class StateSaveJsonMapper
{
    public static StateSaveJson ToJson(StateSave source)
    {
        return new StateSaveJson
        {
            Name = source.Name,
            Variables = source.VariablesInFile.Select(VariableSaveJsonMapper.ToJson).ToList(),
            VariableLists = source.VariableListsInFile.Select(VariableListSaveJsonMapper.ToJson).ToList(),
        };
    }

    public static StateSave FromJson(StateSaveJson dto)
    {
        StateSave result = new StateSave { Name = dto.Name };
        result.Variables = dto.Variables.Select(VariableSaveJsonMapper.FromJson).ToList();
        result.VariableLists = dto.VariableLists.Select(VariableListSaveJsonMapper.FromJson).ToList();
        result.KeepOneEntryPerName();
        return result;
    }

    public static StateSaveCategoryJson ToJson(StateSaveCategory source)
    {
        return new StateSaveCategoryJson
        {
            Name = source.Name,
            ColorName = string.IsNullOrEmpty(source.ColorName) ? null : source.ColorName,
            States = (source.States ?? new List<StateSave>()).Select(ToJson).ToList(),
        };
    }

    public static StateSaveCategory FromJson(StateSaveCategoryJson dto)
    {
        StateSaveCategory result = new StateSaveCategory { Name = dto.Name, ColorName = dto.ColorName };
        result.States = dto.States.Select(FromJson).ToList();
        return result;
    }
}
